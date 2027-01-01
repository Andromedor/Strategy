#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.VFX;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Strategy.Tests
{
    // Запускати окремим фільтром із графікою. Порівнюємо однакові залпи за однакової кількості живих бійців.
    public sealed class CombatFxBenchmark
    {
        private const int Hz = 60, Warmup = 120, Samples = 240;
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static Type Script(string type) => Type.GetType("Strategy." + type + ", Assembly-CSharp", true);
        private static readonly Type Combat = Script("Units.UnitCombat");
        private static readonly string[] Profiles = { "Iris", "LightTank", "MeadleTank", "SelfPropelledArtillery" };
        private int _renders, _hits;

        private sealed class Gun
        {
            public Component Unit;
            public Transform Target;
            public Func<Transform, IEnumerator> Fire;
            public int Interval, Phase;
        }

        private void CountFrame(ScriptableRenderContext context, Camera camera)
        {
            if (camera == _camera) _renders++;
        }
        private Camera _camera;
        private void Hit(float damage) => _hits++;

        [UnityTest, Explicit("Окремий графічний тест продуктивності на 100, 250 і 500 юнітів")]
        public IEnumerator MixedFirefight()
        {
            Assert.AreNotEqual(GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType);
            var oldStep = Time.captureDeltaTime;
            var oldSync = QualitySettings.vSyncCount;
            var oldLimit = Application.targetFrameRate;
            var random = UnityEngine.Random.state;
            var root = new GameObject("Combat benchmark");
            GameObject runtime = null;
            var data = new Object[Profiles.Length];
            var rt = RenderTexture.GetTemporary(1920, 1080, 24, RenderTextureFormat.ARGB32);
            try
            {
                Time.captureFramerate = Hz;
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
                Debug.Log($"FXBENCH {Application.unityVersion} {SystemInfo.processorType} {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType} {rt.width}x{rt.height}");
                var view = new GameObject("Overview");
                view.transform.SetParent(root.transform);
                view.tag = "MainCamera";
                _camera = view.AddComponent<Camera>();
                _camera.orthographic = true;
                _camera.aspect = rt.width / (float)rt.height;
                _camera.targetTexture = rt;
                _camera.transform.position = new Vector3(0, 88, -66);
                _camera.transform.LookAt(Vector3.zero);
                RenderPipelineManager.endCameraRendering += CountFrame;
                var light = new GameObject("Sun").AddComponent<Light>();
                light.transform.SetParent(root.transform);
                light.type = LightType.Directional;
                light.shadows = LightShadows.Soft;
                light.transform.rotation = Quaternion.Euler(55, 30, 0);
                var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.transform.SetParent(root.transform);
                ground.transform.localScale = Vector3.one * 25;
                ground.transform.position = Vector3.down * .02f;
                ground.layer = LayerMask.NameToLayer("Ground");
                var pool = new GameObject("Ammunition");
                pool.SetActive(false);
                pool.transform.SetParent(root.transform);
                var bulletPool = pool.AddComponent(Script("Units.BulletPool"));
                var config = new SerializedObject(bulletPool);
                config.FindProperty("_poolSize").intValue = 400;
                config.FindProperty("bulletPrefab").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bullet.prefab");
                config.ApplyModifiedPropertiesWithoutUndo();
                Assert.IsNull(GameObject.Find("Runtime Objects"), "Для вимірювання потрібна порожня тестова сцена.");
                pool.SetActive(true);
                runtime = ((Transform)bulletPool.GetType().GetField("_bulletContainer", Private).GetValue(bulletPool)).root.gameObject;
                // Поріг оглушення залежить від максимального здоров’я. Збільшуємо його лише
                // в тестових копіях, щоб друга серія мала стільки ж озброєних стрільців.
                for (int i = 0; i < data.Length; i++)
                {
                    data[i] = Object.Instantiate(AssetDatabase.LoadMainAssetAtPath("Assets/Balance/" + Profiles[i] + ".asset"));
                    var profile = new SerializedObject(data[i]);
                    profile.FindProperty("_maxHealth").floatValue = 100000;
                    profile.ApplyModifiedPropertiesWithoutUndo();
                }
                int[] counts = Environment.GetEnvironmentVariable("STRATEGY_FX_BENCH_COUNTS") == "100" ? new[] { 100 } : new[] { 100, 250, 500 };
                foreach (int count in counts)
                {
                    var formation = new GameObject("Formation");
                    formation.transform.SetParent(root.transform);
                    var guns = Arrange(formation, count, data);
                    var type = Script("Presentation.CombatFx");
                    var fx = (Component)type.GetMethod("InScene", BindingFlags.NonPublic | BindingFlags.Static)
                        .Invoke(null, null);
                    var skip = type.GetProperty("SkipBurstsForProfiling", Private);
                    // Прогріваємо обидва режими за однаковим розкладом. Розсіювання САУ також повторюється.
                    foreach (bool enabled in new[] { false, true })
                    {
                        skip.SetValue(fx, !enabled);
                        UnityEngine.Random.InitState(429);
                        yield return Measure(guns, fx, enabled);
                        // Даємо снарядам попередньої серії долетіти до початку наступної.
                        yield return new WaitForSeconds(2.4f);
                    }
                    Object.Destroy(formation);
                    Object.Destroy(fx.gameObject);
                    yield return null;
                }
            }
            finally
            {
                RenderPipelineManager.endCameraRendering -= CountFrame;
                Time.captureDeltaTime = oldStep;
                QualitySettings.vSyncCount = oldSync;
                Application.targetFrameRate = oldLimit;
                UnityEngine.Random.state = random;
                if (_camera != null) _camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(root);
                if (runtime != null) Object.DestroyImmediate(runtime);
                foreach (var d in data) if (d != null) Object.DestroyImmediate(d);
            }
        }

        private void SaveOverview(int count)
        {
            // Синхронне читання GPU виконуємо лише після останнього виміряного кадру.
            var previous = RenderTexture.active;
            var target = _camera.targetTexture;
            var frame = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = target;
                frame.ReadPixels(new Rect(0, 0, frame.width, frame.height), 0, 0);
                Directory.CreateDirectory("Logs");
                File.WriteAllBytes($"Logs/CombatOverview-{count}.jpg", frame.EncodeToJPG(95));
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(frame);
            }
        }

        private Gun[] Arrange(GameObject formation, int count, Object[] data)
        {
            int pairs = count / 2;
            int width = count == 100 ? 10 : count == 250 ? 18 : 25;
            _camera.orthographicSize = Mathf.Max(27, width * 1.72f);
            var guns = new Gun[count];
            formation.SetActive(false);
            var prefabs = Array.ConvertAll(data, d => (GameObject)new SerializedObject(d).FindProperty("_prefab").objectReferenceValue);
            var team = Script("Units.TeamComponent");
            var sides = new[] { Enum.ToObject(Script("Units.TeamType"), 0), Enum.ToObject(Script("Units.TeamType"), 1) };
            var phases = new System.Random(52);
            for (int i = 0; i < count; i++)
            {
                int pair = i / 2;
                int side = i % 2;
                int kind = pair < pairs * .5f ? 0 : pair < pairs * .7f ? 1 : pair < pairs * .9f ? 2 : 3;
                int line = pair / width;
                float depth = kind == 0 ? 4 + line * .82f : kind == 1 ? 8.7f + (line % 2) * 4.5f :
                    kind == 2 ? 15.5f + (line % 2) * 5.3f : 26f;
                var go = Object.Instantiate(prefabs[kind], formation.transform);
                go.transform.SetPositionAndRotation(new Vector3((pair % width - (width - 1) * .5f) * 5.45f,
                    0, side == 0 ? -depth : depth), Quaternion.Euler(0, 180 * side, 0));
                if (go.TryGetComponent<NavMeshAgent>(out var nav)) nav.enabled = false;
                team.GetMethod("SetTeam").Invoke(go.GetComponent(team), new[] { sides[side] });
                var unit = go.GetComponent(Combat);
                Combat.GetField("_unitData", Private).SetValue(unit, data[kind]);
                int interval = Mathf.RoundToInt((float)data[kind].GetType().GetProperty("AttackDelay").GetValue(data[kind]) * Hz);
                guns[i] = new Gun { Unit = unit, Interval = interval, Phase = phases.Next(interval),
                    Fire = (Func<Transform, IEnumerator>)unit.GetType().GetMethod("FireAtTarget", Private)
                        .CreateDelegate(typeof(Func<Transform, IEnumerator>), unit) };
            }
            formation.SetActive(true);
            for (int i = 0; i < guns.Length; i++)
            {
                var g = guns[i];
                Combat.GetEvent("Damaged").AddEventHandler(g.Unit, (Action<float>)Hit);
                g.Target = guns[i ^ 1].Unit.transform;
                Combat.GetMethod("SetManualAttackTarget").Invoke(g.Unit, new object[] { g.Target });
            }
            Physics.SyncTransforms();
            return guns;
        }

        private IEnumerator Measure(Gun[] guns, Component fx, bool effects)
        {
            var times = new double[Samples];
            var timing = new FrameTiming[1];
            using var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            using var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            using var memory = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            using var queries = ProfilerRecorder.StartNew(ProfilerCategory.Physics, "Physics Queries");
            long memorySum = 0, querySum = 0;
            long previous = 0, calls = 0, bytes = 0;
            int shots = 0, rendered = 0;
            double cpu = 0, gpu = 0, total = 0;
            for (int frame = -Warmup; frame < Samples; frame++)
            {
                if (frame == 0)
                {
                    _hits = 0;
                    rendered = _renders;
                    previous = Stopwatch.GetTimestamp();
                }
                foreach (var g in guns)
                {
                    if ((frame + Warmup + g.Phase) % g.Interval != 0) continue;
                    g.Fire(g.Target).MoveNext();
                    if (frame >= 0) shots++;
                }
                FrameTimingManager.CaptureFrameTimings();
                yield return null;
                if (frame < 0) continue;
                long now = Stopwatch.GetTimestamp();
                total += times[frame] = (now - previous) * 1000d / Stopwatch.Frequency;
                previous = now;
                calls += draws.LastValue;
                bytes += gc.LastValue;
                memorySum += memory.LastValue;
                querySum += queries.LastValue;
                if (FrameTimingManager.GetLatestTimings(1, timing) != 0)
                {
                    cpu += timing[0].cpuFrameTime;
                    gpu += timing[0].gpuFrameTime;
                }
            }
            Array.Sort(times);
            int active = fx.GetComponentsInChildren<VisualEffect>().Length;
            int particles = 0;
            foreach (var p in fx.GetComponentsInChildren<ParticleSystem>()) particles += p.particleCount;
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "FXBENCH n={0} fx={1} fps={2:F2} ms={3:F3} p95={4:F3} p99={5:F3} cpu={6:F3} gpu={7:F3} draws={8:F0} gc={9:F0} shots={10} hits={11} renders={12} graphs={13} particles={14} MiB={15:F1} queries={16:F1}",
                guns.Length, effects, Samples * 1000 / total, total / Samples, times[227], times[237], cpu / Samples,
                gpu / Samples, calls / (double)Samples, bytes / (double)Samples, shots, _hits, _renders - rendered, active, particles,
                memorySum / (1048576d * Samples), querySum / (double)Samples));
            Assert.GreaterOrEqual(_renders - rendered, Samples);
            Assert.Positive(_hits);
            if (effects)
            {
                Assert.Positive(particles);
                SaveOverview(guns.Length);
            }
            foreach (var g in guns)
            {
                Assert.IsTrue(g.Unit != null && g.Unit.gameObject.activeInHierarchy);
                Assert.IsNotNull(Combat.GetProperty("WeaponData").GetValue(g.Unit));
            }
        }
    }
}
#endif
