using System;
using System.Collections.Generic;
using Strategy.Core;
using Strategy.Buildings;
using Strategy.Maps;
using Strategy.Networking;
using Strategy.Units;
using Strategy.Weather;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Strategy.Presentation
{
    internal enum AudioCue { Rifle, MachineGun, Launcher, Cannon, Artillery, Impact, Explosion, Ricochet, Death, Reload, Melee, Step, Ui, ConstructionStart, ConstructionComplete, BuildingSelect, ConstructionProgress }
    public enum AudioChannel { Master, Combat, Vehicles, Weather, Interface }

    public static class AudioVolumes
    {
        private static readonly float[] Values = new float[5];
        private static readonly float[] Defaults = { .8f, .8f, .7f, .65f, .75f };
        private static bool _loaded;
        public static float Get(AudioChannel channel)
        {
            if (!_loaded)
            {
                for (int i = 0; i < Values.Length; i++)
                    Values[i] = Mathf.Clamp01(PlayerPrefs.GetFloat("Strategy.Audio." + (AudioChannel)i, Defaults[i]));
                _loaded = true;
            }
            return Values[(int)channel];
        }
        public static void Set(AudioChannel channel, float value)
        {
            Get(channel);
            Values[(int)channel] = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat("Strategy.Audio." + channel, Values[(int)channel]);
            if (channel == AudioChannel.Master) AudioListener.volume = Values[(int)channel];
        }
        public static void Save() => PlayerPrefs.Save();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => _loaded = false;
    }

    /// <summary>Звукова презентація, незалежна від симуляції. Обмежена кількість джерел на сцену.</summary>
    internal sealed class BattleAudio : MonoBehaviour
    {
        private sealed class Voice
        {
            public AudioSource Source;
            public float Gain;
            public int Priority;
            public double EndsAt;
        }
        private static BattleAudio _active;
        private static readonly string[][] Names =
        {
            new[] { "rifle_1", "rifle_2" }, new[] { "mg_1", "mg_2" },
            new[] { "launcher" }, new[] { "cannon" }, new[] { "artillery" },
            new[] { "impact" }, new[] { "explosion" }, new[] { "ricochet" },
            new[] { "death_1", "death_2", "death_3" }, new[] { "reload" },
            new[] { "melee" }, new[] { "step" }, new[] { "ui" },
            new[] { "construction_start" }, new[] { "construction_complete" }, new[] { "building_select" }, new[] { "construction_progress" },
        };
        private readonly AudioClip[][] _clips = new AudioClip[Names.Length][];
        private readonly float[] _windowStart = new float[Names.Length];
        private readonly int[] _windowCount = new int[Names.Length];
        private readonly System.Random _random = new(14923);
        private Voice[] _voices;
        private AudioSource _ui, _rain, _nature, _distant;
        private AudioClip[] _distantClips;
        private float _nextDistantAt, _lastCombatAt = -100f;
        private bool _distantEnabled;
        private Rain _weather;
        private BattlefieldMovementAudio _movement;
        private UnityEngine.Camera _camera;
        private float _nextUi;
        private readonly Vector3[] _blastPoints = new Vector3[4];
        private readonly float[] _blastTimes = { -10f, -10f, -10f, -10f };
        private int _nextBlast;
        private bool _battle;
        private bool _paused;
        internal int VoiceCapacity => _voices?.Length ?? 0;
        internal int AvailableCueCount
        {
            get
            {
                int count = 0;
                foreach (var clips in _clips)
                    if (clips != null && Array.Exists(clips, c => c != null)) count++;
                return count;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            _active = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            AudioListener.pause = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize() => SceneManager.sceneLoaded += OnSceneLoaded;

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            bool battle = scene.name.StartsWith("Battlefield_", StringComparison.Ordinal) || scene.name == "mainScene";
            if (!battle && scene.name != "MainMenu") return;
            if (_active) return;
            var root = new GameObject("Battle Audio");
            SceneManager.MoveGameObjectToScene(root, scene);
            root.AddComponent<BattleAudio>().Setup(battle);
        }

        internal void Setup(bool battle)
        {
            if (_active && _active != this) { Destroy(gameObject); return; }
            _active = this;
            _battle = battle;
            AudioListener.volume = AudioVolumes.Get(AudioChannel.Master);
            _camera = UnityEngine.Camera.main;
            if (!FindAnyObjectByType<AudioListener>()) gameObject.AddComponent<AudioListener>();
            for (int i = 0; i < Names.Length; i++)
            {
                _clips[i] = new AudioClip[Names[i].Length];
                for (int j = 0; j < Names[i].Length; j++) _clips[i][j] = Load(Names[i][j]);
            }
            _ui = CreateSource(transform, "Interface", false);
            _ui.ignoreListenerPause = true;
            _ui.priority = 40;
            _voices = new Voice[battle ? (Application.isMobilePlatform ? 16 : 24) : 0];
            for (int i = 0; i < _voices.Length; i++)
                _voices[i] = new Voice { Source = CreateSource(transform, "SFX " + i, true) };
            if (battle)
            {
                _weather = FindAnyObjectByType<Rain>();
                _rain = CreateSource(transform, "Rain ambience", false);
                _rain.clip = Load("rain");
                _rain.loop = true;
                _rain.priority = 180;
                _nature = CreateSource(transform, "Nature ambience", false);
                _nature.clip = Load("nature");
                _nature.loop = true;
                _nature.priority = 205;
                _distant = CreateSource(transform, "Distant battlefield ambience", false);
                _distant.priority = 220;
                _distantClips = new[] { Load("distant_battle_1"), Load("distant_battle_2") };
                _distantEnabled = gameObject.scene.name != "Battlefield_MechanicsRange";
                _nextDistantAt = Time.time + RandomDelay(15f, 30f);
                _movement = new BattlefieldMovementAudio(this, transform, Load("engine_idle"), Load("engine_move"));
                EventManager.OnSelectionChanged += SelectionChanged;
                EventManager.OnBuildingSelected += BuildingSelected;
                EventManager.OnOutpostSelected += OutpostSelected;
            }
            // Прив'язуємо вже авторизовані UI-кнопки, щоб звук відповідав справжньому кліку.
            foreach (var button in FindObjectsByType<Button>(FindObjectsInactive.Include))
                if (button.gameObject.scene == gameObject.scene) button.onClick.AddListener(PlayUi);
        }

        private static AudioClip Load(string name) => Resources.Load<AudioClip>("Audio/Battlefield/" + name);

        internal static AudioSource CreateSource(Transform parent, string name, bool spatial)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = spatial ? 1f : 0f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 14f;
            source.maxDistance = 80f;
            source.volume = 0f;
            return source;
        }

        internal static AudioCue Shot(ShotKind kind, bool machineGun = false) => kind switch
        {
            ShotKind.Tank => AudioCue.Cannon, ShotKind.Artillery => AudioCue.Artillery,
            ShotKind.Launcher => AudioCue.Launcher, ShotKind.Autocannon => AudioCue.MachineGun,
            _ => machineGun ? AudioCue.MachineGun : AudioCue.Rifle
        };

        internal static bool IsNetworkCue(AudioCue cue) =>
            ((int)cue >= 0 && (int)cue <= (int)AudioCue.Melee) ||
            cue is AudioCue.ConstructionStart or AudioCue.ConstructionComplete or AudioCue.ConstructionProgress;

        internal static void Emit(AudioCue cue, Vector3 point)
        {
            if (NetworkSessionService.IsReplica) return;
            // На хості подія передається окремо; невидимому гостю координати не надсилаються.
            if (NetworkCommandBridge.Active is { } bridge) bridge.QueueAudio(cue, point);
            Receive(cue, point);
        }

        internal static void Receive(AudioCue cue, Vector3 point)
        {
            // Поки пакет був у дорозі, точка могла зникнути з поля зору гостя.
            if (_active && _active._battle && FogOfWar.CanSee(LocalPlayerContext.LocalTeam, point))
                _active.Play(cue, point);
        }

        internal bool Play(AudioCue cue, Vector3 point)
        {
            if (!_battle || Time.timeScale <= 0f || (int)cue < 0 || (int)cue >= Names.Length || cue == AudioCue.Ui || cue == AudioCue.BuildingSelect ||
                AudioVolumes.Get(AudioChannel.Combat) <= .001f || AudioVolumes.Get(AudioChannel.Master) <= .001f) return false;
            if (!_camera) _camera = UnityEngine.Camera.main;
            if (!_camera || (point - _camera.transform.position).sqrMagnitude > 80f * 80f) return false;
            int index = (int)cue;
            if (cue is AudioCue.Rifle or AudioCue.MachineGun or AudioCue.Launcher or AudioCue.Cannon or AudioCue.Artillery or AudioCue.Explosion)
                _lastCombatAt = Time.time;
            float now = Time.unscaledTime;
            if (cue == AudioCue.Explosion)
                for (int i = 0; i < _blastTimes.Length; i++)
                    if (now - _blastTimes[i] < .12f && (point - _blastPoints[i]).sqrMagnitude < 25f) return false;
            if (now - _windowStart[index] >= .09f) { _windowStart[index] = now; _windowCount[index] = 0; }
            int priority = Priority(cue);
            if (_windowCount[index] >= (priority >= 3 ? 3 : 4)) return false;
            var clip = Pick(cue);
            if (!clip) return false;
            Voice selected = null;
            double dsp = AudioSettings.dspTime;
            foreach (var voice in _voices)
            {
                if (voice.EndsAt <= dsp || !voice.Source.isPlaying) { selected = voice; break; }
                if (voice.Priority < priority && (selected == null || voice.Priority < selected.Priority ||
                    voice.Priority == selected.Priority && voice.EndsAt < selected.EndsAt)) selected = voice;
            }
            if (selected == null) return false;
            _windowCount[index]++;
            if (cue == AudioCue.Explosion)
            {
                _blastTimes[_nextBlast] = now;
                _blastPoints[_nextBlast] = point;
                _nextBlast = (_nextBlast + 1) % _blastTimes.Length;
            }
            var audio = selected.Source;
            audio.Stop();
            audio.transform.position = point;
            audio.clip = clip;
            audio.pitch = (float)(.94 + _random.NextDouble() * .12);
            audio.priority = 180 - priority * 30;
            selected.Gain = Gain(cue);
            selected.Priority = priority;
            selected.EndsAt = dsp + clip.length / audio.pitch;
            audio.volume = selected.Gain * AudioVolumes.Get(AudioChannel.Combat);
            audio.Play();
            return true;
        }

        private AudioClip Pick(AudioCue cue)
        {
            var clips = _clips[(int)cue];
            return clips == null || clips.Length == 0 ? null : clips[_random.Next(clips.Length)];
        }

        private static int Priority(AudioCue cue) => cue switch
        {
            AudioCue.Cannon or AudioCue.Artillery or AudioCue.Explosion => 4,
            AudioCue.Launcher or AudioCue.Death or AudioCue.ConstructionStart or AudioCue.ConstructionComplete => 3,
            AudioCue.Rifle or AudioCue.MachineGun or AudioCue.Melee => 2,
            _ => 1
        };

        private static float Gain(AudioCue cue) => cue switch
        {
            AudioCue.Cannon => .47f, AudioCue.Artillery => .50f,
            AudioCue.Explosion => .52f, AudioCue.Launcher => .38f,
            AudioCue.Rifle => .24f, AudioCue.MachineGun => .22f,
            AudioCue.Death => .27f, AudioCue.Melee => .25f,
            AudioCue.Ricochet => .18f, AudioCue.Reload => .15f,
            AudioCue.Impact => .14f, AudioCue.Step => .09f,
            AudioCue.ConstructionStart => .31f, AudioCue.ConstructionComplete => .30f, AudioCue.ConstructionProgress => .19f,
            _ => .2f
        };

        private void SelectionChanged(IReadOnlyList<GameObject> selection)
        {
            foreach (var item in selection)
                if (item && item.TryGetComponent<UnitCombat>(out _)) { PlayUi(); return; }
        }
        private void BuildingSelected(GameObject building) { if (building) PlayUiCue(AudioCue.BuildingSelect); }
        private void OutpostSelected(Outpost point) { if (point) PlayUiCue(AudioCue.BuildingSelect); }
        internal static void AcknowledgeOrder() { if (_active) _active.PlayUi(); }

        private void PlayUi() => PlayUiCue(AudioCue.Ui);

        private void PlayUiCue(AudioCue cue)
        {
            if (!_ui || Time.unscaledTime < _nextUi) return;
            var clip = Pick(cue);
            if (!clip) return;
            _nextUi = Time.unscaledTime + .08f;
            _ui.volume = (cue == AudioCue.BuildingSelect ? .38f : .45f) * AudioVolumes.Get(AudioChannel.Interface);
            _ui.Stop();
            _ui.clip = clip;
            _ui.Play();
        }

        private void LateUpdate()
        {
            if (_voices == null) return;
            bool paused = _battle && Time.timeScale <= 0f;
            if (_paused != paused) { _paused = paused; AudioListener.pause = paused; }
            float combat = AudioVolumes.Get(AudioChannel.Combat);
            foreach (var voice in _voices) voice.Source.volume = combat * voice.Gain;
            if (!_battle || paused) return;
            if (!_camera) _camera = UnityEngine.Camera.main;
            if (_camera) _movement?.Update(_camera.transform.position, Time.unscaledDeltaTime);
            UpdateAmbience(Time.unscaledDeltaTime);
        }

        // Фонові звуки не залежать від ворогів чи координат і не видають позицій під туманом.
        private void UpdateAmbience(float delta)
        {
            float ambience = AudioVolumes.Get(AudioChannel.Weather);
            float weather = _weather ? _weather.Strength : 0f;
            bool quiet = Time.time - _lastCombatAt > 6f;
            FadeLoop(_rain, weather * .42f * ambience, delta);
            FadeLoop(_nature, .17f * ambience * (1f - weather * .8f) * (quiet ? 1f : .5f), delta);
            if (!_distant || !_distantEnabled || _distantClips == null) return;
            _distant.volume = Mathf.MoveTowards(_distant.volume, quiet ? .065f * ambience : 0f, delta * .15f);
            if (Time.time < _nextDistantAt || _distant.isPlaying || !quiet || ambience <= .001f) return;
            var clip = _distantClips[_random.Next(_distantClips.Length)];
            _nextDistantAt = Time.time + RandomDelay(24f, 48f);
            if (!clip) return;
            _distant.clip = clip;
            _distant.panStereo = RandomDelay(-.3f, .3f);
            _distant.Play();
        }

        private static void FadeLoop(AudioSource source, float target, float delta)
        {
            if (!source || !source.clip) return;
            source.volume = Mathf.MoveTowards(source.volume, target, delta * .35f);
            if (source.volume > .001f && !source.isPlaying) source.Play();
            if (target <= .001f && source.volume <= .001f && source.isPlaying) source.Stop();
        }

        private float RandomDelay(float min, float max) => Mathf.Lerp(min, max, (float)_random.NextDouble());

        private void OnApplicationPause(bool paused) { if (paused) AudioVolumes.Save(); }

        private void OnDestroy()
        {
            if (_active != this) return;
            EventManager.OnSelectionChanged -= SelectionChanged;
            EventManager.OnBuildingSelected -= BuildingSelected;
            EventManager.OnOutpostSelected -= OutpostSelected;
            _active = null;
            if (_paused) AudioListener.pause = false;
        }
    }
}
