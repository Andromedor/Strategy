using Strategy.Core;
using Strategy.Maps;
using Strategy.Units;
using UnityEngine;

namespace Strategy.Presentation
{
    /// <summary>Лише найближчі чутні машини та кроки; без AudioSource на кожного юніта.</summary>
    internal sealed class BattlefieldMovementAudio
    {
        private sealed class EngineVoice
        {
            internal UnitCombat Unit;
            internal AudioSource Idle, Move;
            internal Vector3 Last;
            internal float Motion;
        }
        private sealed class FootVoice
        {
            internal UnitCombat Unit;
            internal Vector3 Last;
            internal float Next;
        }

        private readonly BattleAudio _audio;
        private readonly EngineVoice[] _engines;
        private readonly FootVoice[] _feet;
        private readonly UnitCombat[] _nearestEngines, _nearestFeet;
        private readonly float[] _engineDistances, _footDistances;
        private float _nextScan, _lastScan;
        private const float ScanInterval = .25f;

        internal BattlefieldMovementAudio(BattleAudio audio, Transform root, AudioClip idle, AudioClip move)
        {
            _audio = audio;
            int engineCount = Application.isMobilePlatform ? 3 : 5;
            _engines = new EngineVoice[engineCount];
            _feet = new FootVoice[Application.isMobilePlatform ? 4 : 6];
            _nearestEngines = new UnitCombat[_engines.Length];
            _nearestFeet = new UnitCombat[_feet.Length];
            _engineDistances = new float[_engines.Length];
            _footDistances = new float[_feet.Length];
            for (int i = 0; i < _engines.Length; i++)
            {
                var voice = new EngineVoice
                {
                    Idle = BattleAudio.CreateSource(root, "Engine idle " + i, true),
                    Move = BattleAudio.CreateSource(root, "Engine moving " + i, true)
                };
                Configure(voice.Idle, idle);
                Configure(voice.Move, move);
                _engines[i] = voice;
            }
            for (int i = 0; i < _feet.Length; i++) _feet[i] = new FootVoice();
        }

        private static void Configure(AudioSource source, AudioClip clip)
        {
            source.clip = clip;
            source.loop = true;
            source.priority = 195;
            source.maxDistance = 64f;
        }

        internal void Update(Vector3 listener, float delta)
        {
            float now = Time.unscaledTime;
            if (now >= _nextScan)
            {
                float elapsed = Mathf.Max(.001f, now - _lastScan);
                _lastScan = now;
                _nextScan = now + ScanInterval;
                Scan(listener, elapsed, now);
            }
            float volume = AudioVolumes.Get(AudioChannel.Vehicles);
            foreach (var engine in _engines)
            {
                if (!engine.Unit || engine.Unit.IsDead ||
                    !FogOfWar.CanSee(LocalPlayerContext.LocalTeam, engine.Unit.transform.position))
                {
                    Stop(engine);
                    continue;
                }
                Vector3 point = engine.Unit.transform.position;
                engine.Idle.transform.position = engine.Move.transform.position = point;
                engine.Move.pitch = Mathf.MoveTowards(engine.Move.pitch, .85f + engine.Motion * .35f, delta);
                Adjust(engine.Idle, volume * .16f * (1f - engine.Motion), delta);
                Adjust(engine.Move, volume * .25f * engine.Motion, delta);
            }
        }

        private static void Adjust(AudioSource source, float target, float delta)
        {
            if (!source.clip) return;
            source.volume = Mathf.MoveTowards(source.volume, target, delta * .7f);
            if (source.volume > .001f && !source.isPlaying) source.Play();
            else if (source.volume <= .001f && target <= .001f && source.isPlaying) source.Stop();
        }

        private static void Stop(EngineVoice voice)
        {
            if (!voice.Unit && voice.Idle.volume <= 0f && voice.Move.volume <= 0f &&
                !voice.Idle.isPlaying && !voice.Move.isPlaying) return;
            voice.Unit = null;
            voice.Motion = 0f;
            voice.Idle.Stop();
            voice.Move.Stop();
            voice.Idle.volume = voice.Move.volume = 0f;
        }

        private void Scan(Vector3 listener, float elapsed, float now)
        {
            System.Array.Clear(_nearestEngines, 0, _nearestEngines.Length);
            System.Array.Clear(_nearestFeet, 0, _nearestFeet.Length);
            foreach (var unit in UnitCombat.All)
            {
                if (!unit || !unit.UnitData || unit.IsDead) continue;
                Vector3 point = unit.transform.position;
                float distance = (point - listener).sqrMagnitude;
                if (distance > 64f * 64f || !FogOfWar.CanSee(LocalPlayerContext.LocalTeam, point)) continue;
                if (unit.UnitData.IsInfantry)
                {
                    if (distance < 42f * 42f) Insert(unit, distance, _nearestFeet, _footDistances);
                }
                else Insert(unit, distance, _nearestEngines, _engineDistances);
            }
            foreach (var engine in _engines)
            {
                if (!engine.Unit || System.Array.IndexOf(_nearestEngines, engine.Unit) < 0) Stop(engine);
                else
                {
                    Vector3 current = engine.Unit.transform.position;
                    engine.Motion = Mathf.Clamp01(Vector3.Distance(current, engine.Last) / elapsed / 2.8f);
                    engine.Last = current;
                }
            }
            foreach (var unit in _nearestEngines)
            {
                if (!unit) continue;
                bool assigned = false;
                foreach (var engine in _engines) if (engine.Unit == unit) { assigned = true; break; }
                if (assigned) continue;
                foreach (var engine in _engines)
                    if (!engine.Unit) { engine.Unit = unit; engine.Last = unit.transform.position; break; }
            }
            foreach (var foot in _feet)
            {
                if (!foot.Unit || System.Array.IndexOf(_nearestFeet, foot.Unit) < 0) { foot.Unit = null; continue; }
                var current = foot.Unit.transform.position;
                float speed = Vector3.Distance(current, foot.Last) / elapsed;
                foot.Last = current;
                if (speed > .4f && now >= foot.Next)
                {
                    _audio.Play(AudioCue.Step, current);
                    foot.Next = now + Mathf.Lerp(.65f, .34f, Mathf.Clamp01(speed / 4f));
                }
            }
            foreach (var unit in _nearestFeet)
            {
                if (!unit) continue;
                bool assigned = false;
                foreach (var foot in _feet) if (foot.Unit == unit) { assigned = true; break; }
                if (assigned) continue;
                foreach (var foot in _feet)
                    if (!foot.Unit) { foot.Unit = unit; foot.Last = unit.transform.position; foot.Next = now + .1f; break; }
            }
        }

        private static void Insert(UnitCombat unit, float distance, UnitCombat[] nearest, float[] distances)
        {
            for (int i = 0; i < nearest.Length; i++)
            {
                if (nearest[i] && distances[i] <= distance) continue;
                for (int j = nearest.Length - 1; j > i; j--) { nearest[j] = nearest[j - 1]; distances[j] = distances[j - 1]; }
                nearest[i] = unit; distances[i] = distance; return;
            }
        }
    }
}
