#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Strategy.Tests
{
    public sealed class SquadBenchmark
    {
        private static Type Script(string name) => Type.GetType("Strategy." + name + ", Assembly-CSharp", true);

        [UnityTest, Explicit("Окремий графічний запуск на 100, 250 і 500 бійців")]
        public IEnumerator Infantry()
        {
            var root = new GameObject("Infantry benchmark");
            var oldStep = Time.captureDeltaTime;
            var state = UnityEngine.Random.state;
            var target = RenderTexture.GetTemporary(1920, 1080, 24);
            var camera = root.AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.orthographic = true;
            camera.orthographicSize = 36;
            camera.targetTexture = target;
            root.transform.position = new Vector3(0, 84, -55);
            root.transform.LookAt(Vector3.zero);
            var mesh = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0),
                new List<NavMeshBuildSource> { new() { shape = NavMeshBuildSourceShape.Box,
                    size = new Vector3(160, 1, 160), transform = Matrix4x4.Translate(Vector3.down * .5f) } },
                new Bounds(Vector3.zero, new Vector3(165, 10, 165)), Vector3.zero, Quaternion.identity);
            var nav = NavMesh.AddNavMeshData(mesh);
            var profiles = new[] { "Orion", "Orion", "Iris", "Vega", "Bastion" };
            var data = Array.ConvertAll(profiles, n => Object.Instantiate(
                AssetDatabase.LoadMainAssetAtPath("Assets/Balance/" + n + ".asset")));
            var combat = Script("Units.UnitCombat");
            var team = Script("Units.TeamComponent");
            var squad = Type.GetType("Strategy.Units.SquadController, Assembly-CSharp");
            var spec = AssetDatabase.LoadMainAssetAtPath("Assets/Balance/Generalist.asset");
            var pool = new GameObject("Pool");
            pool.transform.SetParent(root.transform);
            pool.SetActive(false);
            var bullets = new SerializedObject(pool.AddComponent(Script("Units.BulletPool")));
            bullets.FindProperty("_poolSize").intValue = 400;
            bullets.FindProperty("bulletPrefab").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bullet.prefab");
            bullets.ApplyModifiedPropertiesWithoutUndo();
            pool.SetActive(true);
            root.AddComponent(Script("Core.GameTickRunner"));
            root.AddComponent<Light>().type = LightType.Directional;
            try
            {
                Time.captureFramerate = 60;
                foreach (var d in data)
                {
                    var config = new SerializedObject(d);
                    config.FindProperty("_maxHealth").floatValue = 100000;
                    config.ApplyModifiedPropertiesWithoutUndo();
                }
                foreach (int count in new[] { 100, 250, 500 })
                {
                    UnityEngine.Random.InitState(429);
                    var army = new GameObject("Army");
                    army.transform.SetParent(root.transform, true);
                    army.SetActive(false);
                    var agents = new NavMeshAgent[count];
                    var goals = new Vector3[count];
                    for (int i = 0; i < count; i++)
                    {
                        int group = i / 5, side = group % 2, slot = i % 5;
                        float sign = side == 0 ? -1 : 1;
                        var point = new Vector3((group / 2 % 10 - 4.5f) * 8, 0, sign * (15 + group / 20 * 5));
                        var offset = new Vector3((slot % 3 - 1) * 1.6f, 0, sign * (slot / 3) * 1.6f);
                        var unit = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                            "Assets/Prefabs/" + profiles[slot] + ".prefab"), point + offset,
                            Quaternion.Euler(0, side * 180, 0), army.transform);
                        team.GetMethod("SetTeam").Invoke(unit.GetComponent(team),
                            new[] { Enum.ToObject(Script("Units.TeamType"), side) });
                        combat.GetField("_unitData", BindingFlags.NonPublic | BindingFlags.Instance)
                            .SetValue(unit.GetComponent(combat), data[slot]);
                        agents[i] = unit.GetComponent<NavMeshAgent>();
                        goals[i] = point + offset - Vector3.forward * (sign * 12);
                    }
                    army.SetActive(true);
                    long initialPaths = Counter(Script("Units.UnitPathQuery"), "Paths");
                    long initialSamples = Counter(Script("Units.UnitPathQuery"), "Samples");
                    for (int i = 0; i < count; i += 5)
                    {
                        if (squad == null)
                        {
                            for (int j = i; j < i + 5; j++) Assert.IsTrue(agents[j].SetDestination(goals[j]));
                            continue;
                        }
                        var members = Array.CreateInstance(combat, 5);
                        for (int j = 0; j < 5; j++) members.SetValue(agents[i+j].GetComponent(combat), j);
                        var controller = squad.GetMethod("Form").Invoke(null, new object[] { spec, members });
                        Assert.IsTrue((bool)squad.GetMethod("Move").Invoke(controller, new object[] { goals[i], false }));
                    }
                    var query = Script("Units.UnitPathQuery");
                    Debug.Log($"SQUAD START n={count} paths={Counter(query, "Paths")-initialPaths} samples={Counter(query, "Samples")-initialSamples}");
                    yield return Measure(agents);
                    Object.Destroy(army);
                    yield return null;
                }
            }
            finally
            {
                Time.captureDeltaTime = oldStep;
                UnityEngine.Random.state = state;
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(root);
                foreach (var d in data) Object.DestroyImmediate(d);
                nav.Remove();
                Object.DestroyImmediate(mesh);
            }
        }

        private static long Counter(Type type, string name) =>
            (long)(type.GetField(name, BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) ?? 0L);

        private static IEnumerator Measure(NavMeshAgent[] agents)
        {
            const int frames = 180;
            using var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            using var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            using var memory = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            using var physics = ProfilerRecorder.StartNew(ProfilerCategory.Physics, "Physics Queries");
            var timing = new FrameTiming[1];
            double cpu = 0, gpu = 0, calls = 0, bytes = 0, queries = 0, pending = 0, used = 0, start = 0;
            var pathType = Script("Units.UnitPathQuery");
            var combatType = Script("Units.UnitCombat");
            long searches = Counter(combatType, "TargetQueries");
            long paths = Counter(pathType, "Paths");
            long positions = Counter(pathType, "Samples");
            int samples = 0;
            for (int i = -45; i < frames; i++)
            {
                if (i == 0) start = Time.realtimeSinceStartupAsDouble;
                FrameTimingManager.CaptureFrameTimings();
                yield return null;
                if (i < 0) continue;
                calls += draws.LastValue;
                bytes += gc.LastValue;
                used += memory.LastValue;
                queries += physics.LastValue;
                foreach (var agent in agents) if (agent.pathPending) pending++;
                if (FrameTimingManager.GetLatestTimings(1, timing) == 0) continue;
                samples++;
                cpu += timing[0].cpuFrameTime;
                gpu += timing[0].gpuFrameTime;
            }
            Debug.Log($"SQUAD QUERIES n={agents.Length} frames={frames+45} targets={Counter(combatType, "TargetQueries") - searches} paths={Counter(pathType, "Paths") - paths} samples={Counter(pathType, "Samples") - positions}");
            Debug.Log(FormattableString.Invariant($"INFANTRY {SystemInfo.graphicsDeviceName} n={agents.Length} ms={(Time.realtimeSinceStartupAsDouble-start)*1000/frames:F2} samples={samples} cpu={cpu/samples:F2} gpu={gpu/samples:F2} draws={calls/frames:F1} gc={bytes/frames:F0} memoryMiB={used/frames/1048576:F1} queries={queries/frames:F1} pathPending={pending/frames:F2}"));
        }
    }
}
#endif
