using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Strategy.Maps
{
    /// <summary>Зони карти, де не можна будувати, незалежно від їх фізичного шару.</summary>
    internal static class BuildingTerrainRestrictions
    {
        private static readonly List<GameObject> SceneRoots = new();
        private static readonly List<Rect> WaterSections = new();
        private static readonly List<Rect> BridgeDecks = new();
        private static Scene _cachedScene;
        private static Rect _waterBounds;
        private static bool _initialized;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _cachedScene = default;
            _initialized = false;
            SceneRoots.Clear();
            WaterSections.Clear();
            BridgeDecks.Clear();
        }

        public static bool Intersects(Vector3 center, float halfWidth, float halfDepth)
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!_initialized || !_cachedScene.Equals(scene))
                Rebuild(scene);

            var area = Rect.MinMaxRect(center.x - halfWidth, center.z - halfDepth,
                center.x + halfWidth, center.z + halfDepth);
            if (WaterSections.Count > 0 && _waterBounds.Overlaps(area))
                foreach (Rect section in WaterSections)
                    if (section.Overlaps(area))
                        return true;

            foreach (Rect deck in BridgeDecks)
                if (deck.Overlaps(area))
                    return true;

            return RoadNetworkNavigation.IntersectsProtected(area, scene);
        }

        private static void Rebuild(Scene scene)
        {
            _cachedScene = scene;
            _initialized = scene.IsValid() && scene.isLoaded;
            WaterSections.Clear();
            BridgeDecks.Clear();
            _waterBounds = default;
            if (!_initialized)
                return;

            SceneRoots.Clear();
            scene.GetRootGameObjects(SceneRoots);
            Transform river = null;
            foreach (GameObject root in SceneRoots)
            {
                if (root.name != "BattlefieldGenerated")
                    continue;
                river = root.transform.Find("RiverLandscape");
                break;
            }
            SceneRoots.Clear();
            if (!river || !river.gameObject.activeInHierarchy)
                return;

            // Поверхня води лише візуальна. Беремо її реальну геометрію, а не NavMesh.
            Transform water = river.Find("WaterSurface");
            if (water && water.gameObject.activeInHierarchy && water.TryGetComponent(out MeshFilter filter))
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh && mesh.isReadable)
                {
                    Vector3[] vertices = mesh.vertices;
                    // Генератор річки записує пари вершин кожного поперечного перерізу.
                    for (int i = 0; i + 3 < vertices.Length; i += 2)
                    {
                        Vector3 a = water.TransformPoint(vertices[i]);
                        Vector3 b = water.TransformPoint(vertices[i + 1]);
                        Vector3 c = water.TransformPoint(vertices[i + 2]);
                        Vector3 d = water.TransformPoint(vertices[i + 3]);
                        Vector3 min = Vector3.Min(Vector3.Min(a, b), Vector3.Min(c, d));
                        Vector3 max = Vector3.Max(Vector3.Max(a, b), Vector3.Max(c, d));
                        WaterSections.Add(Rect.MinMaxRect(min.x, min.z, max.x, max.z));
                    }
                }
                if (water.TryGetComponent(out Renderer renderer))
                {
                    _waterBounds = ToRect(renderer.bounds);
                    if (WaterSections.Count == 0)
                        WaterSections.Add(_waterBounds);
                }
                else if (WaterSections.Count > 0)
                {
                    _waterBounds = WaterSections[0];
                    foreach (Rect part in WaterSections)
                        _waterBounds = Rect.MinMaxRect(Mathf.Min(_waterBounds.xMin, part.xMin),
                            Mathf.Min(_waterBounds.yMin, part.yMin), Mathf.Max(_waterBounds.xMax, part.xMax),
                            Mathf.Max(_waterBounds.yMax, part.yMax));
                }
            }

            // Настили мостів залишаються Ground для руху, але не для споруд.
            foreach (Transform bridge in river)
            {
                if (!bridge.name.StartsWith("Bridge_", System.StringComparison.Ordinal))
                    continue;
                Transform deck = bridge.Find("Deck");
                if (deck && deck.gameObject.activeInHierarchy && deck.TryGetComponent(out Renderer renderer))
                    BridgeDecks.Add(ToRect(renderer.bounds));
            }
        }

        private static Rect ToRect(Bounds bounds) =>
            Rect.MinMaxRect(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z);
    }
}
