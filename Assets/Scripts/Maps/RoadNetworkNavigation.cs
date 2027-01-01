using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace Strategy.Maps
{
    /// <summary>Параметри згенерованої дорожньої мережі та її локальної навігації.</summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(-300)]
    public sealed class RoadNetworkNavigation : MonoBehaviour
    {
        public const string AreaName = "RTSRoad";
        public const string RootName = "RoadNetwork_Generated";
        private const float CellSize = 12f;

        [Serializable]
        public struct Corridor
        {
            public Vector3 A, B;
            public float HalfWidth;
            public bool Asphalt;

            public Corridor(Vector3 a, Vector3 b, float halfWidth, bool asphalt)
            {
                A = a; B = b; HalfWidth = halfWidth; Asphalt = asphalt;
            }
        }

        [SerializeField] private Corridor[] _corridors = Array.Empty<Corridor>();
        [SerializeField] private GameObject[] _clearedClutter = Array.Empty<GameObject>();
        [SerializeField] private bool _preferRoads;
        [SerializeField, Range(1f, 2f)] private float _offRoadCost = 1.35f;
        private readonly Dictionary<Vector2Int, List<int>> _buckets = new();
        private static readonly Dictionary<SceneHandle, RoadNetworkNavigation> Networks = new();

        public IReadOnlyList<Corridor> Corridors => _corridors;
        public IReadOnlyList<GameObject> ClearedClutter => _clearedClutter;

        public void Configure(Corridor[] corridors, GameObject[] clearedClutter, bool preferRoads, float offRoadCost)
        {
            _corridors = corridors ?? Array.Empty<Corridor>();
            _clearedClutter = clearedClutter ?? Array.Empty<GameObject>();
            _preferRoads = preferRoads;
            _offRoadCost = Mathf.Max(1f, offRoadCost);
            BuildIndex();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetNetworks() => Networks.Clear();

        private void OnEnable()
        {
            BuildIndex();
            Networks[gameObject.scene.handle] = this;
        }

        private void OnDisable()
        {
            SceneHandle key = gameObject.scene.handle;
            if (Networks.TryGetValue(key, out var other) && other == this) Networks.Remove(key);
        }

        private static Vector2Int Cell(Vector3 p) =>
            new(Mathf.FloorToInt(p.x / CellSize), Mathf.FloorToInt(p.z / CellSize));

        private void BuildIndex()
        {
            _buckets.Clear();
            for (int i = 0; i < _corridors.Length; i++)
            {
                Corridor segment = _corridors[i];
                var min = Cell(Vector3.Min(segment.A, segment.B) - Vector3.one * segment.HalfWidth);
                var max = Cell(Vector3.Max(segment.A, segment.B) + Vector3.one * segment.HalfWidth);
                for (int z = min.y; z <= max.y; z++)
                for (int x = min.x; x <= max.x; x++)
                {
                    var key = new Vector2Int(x, z);
                    if (!_buckets.TryGetValue(key, out var indices))
                        _buckets.Add(key, indices = new List<int>());
                    indices.Add(i);
                }
            }
        }

        public static float DistanceSquaredXZ(Vector3 point, Vector3 a, Vector3 b)
        {
            var p = new Vector2(point.x, point.z);
            var start = new Vector2(a.x, a.z);
            var edge = new Vector2(b.x - a.x, b.z - a.z);
            float t = edge.sqrMagnitude > .00001f ? Mathf.Clamp01(Vector2.Dot(p - start, edge) / edge.sqrMagnitude) : 0f;
            return (p - (start + edge * t)).sqrMagnitude;
        }

        private bool Contains(Vector3 point, float extra, bool asphaltOnly)
        {
            var min = Cell(point - Vector3.one * extra);
            var max = Cell(point + Vector3.one * extra);
            for (int z = min.y; z <= max.y; z++)
            for (int x = min.x; x <= max.x; x++)
            {
                if (!_buckets.TryGetValue(new Vector2Int(x, z), out var indices)) continue;
                foreach (int i in indices)
                {
                    Corridor s = _corridors[i];
                    if (asphaltOnly && !s.Asphalt) continue;
                    float radius = s.HalfWidth + extra;
                    if (DistanceSquaredXZ(point, s.A, s.B) <= radius * radius) return true;
                }
            }
            return false;
        }

        private static RoadNetworkNavigation InScene(Scene scene) =>
            Networks.TryGetValue(scene.handle, out var network) && network ? network : null;

        public static bool IsPaved(Vector3 point) =>
            InScene(SceneManager.GetActiveScene()) is { } network && network.Contains(point, 0f, true);

        public static bool IsProtected(Vector3 point, float radius, Scene scene) =>
            InScene(scene) is { } network && network.Contains(point, Mathf.Max(0f, radius), false);

        // NavMesh costs мають бути >= 1. Пріоритет дороги задається лише на техніці у
        // сцені з мережею: дорожня площа 1, звичайна місцевість трохи дорожча.
        public static void ApplyToVehicle(NavMeshAgent agent, Scene scene)
        {
            if (!agent || InScene(scene) is not { } network || !network._preferRoads) return;
            int road = NavMesh.GetAreaFromName(AreaName);
            int walkable = NavMesh.GetAreaFromName("Walkable");
            if (road < 0 || walkable < 0 || (agent.areaMask & (1 << road)) == 0) return;
            agent.SetAreaCost(road, 1f);
            agent.SetAreaCost(walkable, Mathf.Max(agent.GetAreaCost(walkable), network._offRoadCost));
        }
    }
}
