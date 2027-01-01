using System;
using System.Collections.Generic;
using System.Linq;
using Strategy.Buildings;
using Strategy.Core;
using Strategy.Maps;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Strategy.Editor
{
    /// <summary>Знімок поверхні та перешкод лише активної сцени редактора.</summary>
    internal sealed class RoadNetworkSurface
    {
        internal readonly Scene Scene;
        internal readonly Terrain Terrain;
        internal readonly Rect BoundsXZ;
        internal readonly List<GameObject> RemovableClutter = new();
        private readonly List<Rect> _blocked = new();
        private readonly List<Rect> _oldRoads = new();
        private readonly RaycastHit[] _hits = new RaycastHit[32];
        private readonly float _rayTop, _rayLength, _grade, _normalLimit;
        private readonly int _groundMask;

        internal RoadNetworkSurface(Scene scene, bool clearClutter, float maxSlope)
        {
            Scene = scene;
            var roots = scene.GetRootGameObjects();
            Terrain = roots.SelectMany(r => r.GetComponentsInChildren<Terrain>())
                .FirstOrDefault(t => t && t.terrainData);
            _groundMask = LayerMask.GetMask("Ground");
            Bounds bounds;
            if (Terrain)
            {
                Vector3 size = Terrain.terrainData.size;
                bounds = new Bounds(Terrain.transform.position + size * .5f, size);
            }
            else
            {
                var plane = roots.FirstOrDefault(g => g.name == "Plane" && g.GetComponent<Collider>());
                if (plane) bounds = plane.GetComponent<Collider>().bounds;
                else
                {
                    var ground = roots.SelectMany(r => r.GetComponentsInChildren<Collider>())
                        .Where(c => c.enabled && !c.isTrigger && (_groundMask & (1 << c.gameObject.layer)) != 0).ToArray();
                    if (ground.Length == 0)
                        throw new InvalidOperationException("Не знайдено активний Terrain або MeshCollider на Ground у цій сцені.");
                    bounds = ground[0].bounds;
                    foreach (var c in ground) bounds.Encapsulate(c.bounds);
                }
            }

            BoundsXZ = ToRect(bounds);
            if (PlayableMapBounds.TryGetBounds(out var map))
            {
                Rect mb = ToRect(map);
                float xmin = Mathf.Max(BoundsXZ.xMin, mb.xMin), zmin = Mathf.Max(BoundsXZ.yMin, mb.yMin);
                float xmax = Mathf.Min(BoundsXZ.xMax, mb.xMax), zmax = Mathf.Min(BoundsXZ.yMax, mb.yMax);
                if (xmax > xmin && zmax > zmin) BoundsXZ = Rect.MinMaxRect(xmin, zmin, xmax, zmax);
            }

            _rayTop = bounds.max.y + 160f;
            _rayLength = bounds.size.y + 320f;
            float angle = Mathf.Clamp(maxSlope, 1f, 45f) * Mathf.Deg2Rad;
            _grade = Mathf.Tan(angle);
            _normalLimit = Mathf.Cos(angle);

            CollectClearable(roots);
            var clearable = new HashSet<GameObject>(RemovableClutter);
            int solidMask = LayerMask.GetMask("Building", "Obstacle");
            foreach (var root in roots)
            {
                if (root.name == RoadNetworkNavigation.RootName && root.GetComponent<RoadNetworkNavigation>())
                    continue;

                foreach (var start in root.GetComponentsInChildren<PlayerStartPoint>(true))
                    Reserve(start.transform.position, 9f);
                foreach (var outpost in root.GetComponentsInChildren<Outpost>(true))
                    Reserve(outpost.transform.position, 5f);

                foreach (var collider in root.GetComponentsInChildren<Collider>(true))
                {
                    if (!collider.enabled || collider.isTrigger ||
                        (solidMask & (1 << collider.gameObject.layer)) == 0) continue;
                    // Для вимкненого декору collider.bounds порожній. Його фактичні межі
                    // нижче відновлює TryBounds, інакше з'являється перешкода в (0, 0).
                    if (!collider.gameObject.activeInHierarchy || IsChildOf(collider.transform, clearable)) continue;
                    _blocked.Add(ToRect(collider.bounds));
                }

                // Окремі стіни не дозволяють трасувати через інтер'єр будівлі. Обвід
                // повного об'єму також захищає входи, якщо будинок не має суцільного колайдера.
                foreach (var building in root.GetComponentsInChildren<BattlefieldInterior>(true))
                {
                    if (!building.gameObject.activeInHierarchy) continue;
                    if (TryBounds(building.gameObject, out var footprint))
                        _blocked.Add(ToRect(footprint));
                }

                int notWalkable = NavMesh.GetAreaFromName("Not Walkable");
                foreach (var volume in root.GetComponentsInChildren<NavMeshModifierVolume>(true))
                {
                    if (!volume.gameObject.activeInHierarchy || !volume.enabled || volume.area != notWalkable) continue;
                    var size = volume.size * .5f;
                    Bounds zone = new Bounds(volume.transform.TransformPoint(volume.center), Vector3.zero);
                    for (int x = -1; x <= 1; x += 2)
                    for (int y = -1; y <= 1; y += 2)
                    for (int z = -1; z <= 1; z += 2)
                        zone.Encapsulate(volume.transform.TransformPoint(volume.center + Vector3.Scale(size, new Vector3(x, y, z))));
                    _blocked.Add(ToRect(zone));
                }

                if (root.name == "BattlefieldGenerated")
                {
                    foreach (Transform child in root.transform)
                        if (child.name.StartsWith("Road", StringComparison.Ordinal))
                        {
                            // Штатні 12x12 плитки доріг уже мають покриття. Нова стрічка
                            // затухає на перетині, а не накладає другу копію асфальту.
                            ReserveOldRoad(child.position, 6f, 6f);
                            var extension = child.Find("BoundaryExtension");
                            if (extension && TryBounds(extension.gameObject, out var existing))
                                _oldRoads.Add(ToRect(existing));
                        }
                }
            }

            // Інакше після регенерації мережі й відновлення прихованого декору
            // стара перешкода могла б залишитись просто посеред нової дороги.
            if (!clearClutter)
                foreach (var clutter in RemovableClutter)
                    if (clutter && TryBounds(clutter, out var footprint)) _blocked.Add(ToRect(footprint));
        }

        private static Rect ToRect(Bounds b) => Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z);
        private void Reserve(Vector3 p, float r) => _blocked.Add(new Rect(p.x - r, p.z - r, 2f * r, 2f * r));
        private void ReserveOldRoad(Vector3 p, float x, float z) => _oldRoads.Add(new Rect(p.x - x, p.z - z, 2f * x, 2f * z));

        private static bool IsChildOf(Transform t, HashSet<GameObject> roots)
        {
            while (t)
            {
                if (roots.Contains(t.gameObject)) return true;
                t = t.parent;
            }
            return false;
        }

        private void CollectClearable(GameObject[] sceneRoots)
        {
            var unique = new HashSet<GameObject>();
            var previouslyCleared = new HashSet<GameObject>();
            foreach (var sceneRoot in sceneRoots)
                if (sceneRoot.name == RoadNetworkNavigation.RootName &&
                    sceneRoot.TryGetComponent<RoadNetworkNavigation>(out var oldNetwork))
                    foreach (var old in oldNetwork.ClearedClutter)
                        if (old && old.scene == Scene) previouslyCleared.Add(old);
            foreach (var sceneRoot in sceneRoots)
            {
                if (sceneRoot.name == "BattlefieldGenerated")
                {
                    foreach (Transform child in sceneRoot.transform)
                    {
                        string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(child.gameObject);
                        if (path is "Assets/Prefabs/Battlefield/TreeCluster.prefab" or "Assets/Prefabs/Battlefield/RockCluster.prefab")
                            Add(child.gameObject);
                    }
                }
                else if (sceneRoot.name.StartsWith("Settlement_Zone_", StringComparison.Ordinal))
                {
                    foreach (Transform child in sceneRoot.transform)
                    {
                        // Бочки й бетонні блоки не мають колайдерів. На відміну від
                        // рослинності вони залишаються на карті за обох режимів генерації.
                        if (child.gameObject.activeInHierarchy &&
                            (child.name.StartsWith(sceneRoot.name + "_SettlementConcrete_", StringComparison.Ordinal) ||
                             child.name.StartsWith(sceneRoot.name + "_SettlementBarrels_", StringComparison.Ordinal)) &&
                            TryBounds(child.gameObject, out var bounds))
                            _blocked.Add(ToRect(bounds));
                        if (!child.name.StartsWith(sceneRoot.name + "_SettlementTree_", StringComparison.Ordinal)) continue;
                        string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(child.gameObject);
                        if (path == "Assets/Prefabs/Battlefield/Settlement/SettlementTree.prefab" ||
                            path == "Assets/Prefabs/Battlefield/SettlementConfigured/SettlementTree.prefab")
                            Add(child.gameObject);
                    }
                }
                else if (sceneRoot.name == "MilitaryMicroDetails_Generated")
                {
                    foreach (Transform child in sceneRoot.transform)
                        if (child.name.StartsWith("Rock_", StringComparison.Ordinal) ||
                            child.name.StartsWith("Bush_", StringComparison.Ordinal) ||
                            child.name.StartsWith("Tree_", StringComparison.Ordinal)) Add(child.gameObject);
                }
                else if (sceneRoot.TryGetComponent<RoadNetworkNavigation>(out var network) &&
                    sceneRoot.name == RoadNetworkNavigation.RootName)
                {
                    foreach (var old in network.ClearedClutter)
                        if (old && old.scene == Scene) Add(old);
                }
            }

            void Add(GameObject go)
            {
                if (!go || (!go.activeInHierarchy && !previouslyCleared.Contains(go)) ||
                    go.GetComponentInChildren<BattlefieldInterior>(true) || go.GetComponentInChildren<PlayerStartPoint>(true) ||
                    go.GetComponentInChildren<Outpost>(true)) return;
                if (unique.Add(go)) RemovableClutter.Add(go);
            }
        }

        internal static bool TryBounds(GameObject go, out Bounds bounds)
        {
            bounds = new Bounds(go.transform.position, Vector3.zero);
            bool found = false;
            foreach (var renderer in go.GetComponentsInChildren<Renderer>(true))
            {
                // Прихований попередньою дорогою корінь може мати MeshRenderer
                // без дочірніх об'єктів. Натомість вимкнені гілки (наприклад руїни) не враховуємо.
                if (!renderer.enabled || !ActiveBelowRoot(renderer.transform, go.transform)) continue;
                Bounds footprint = renderer.bounds;
                if (!renderer.gameObject.activeInHierarchy || footprint.size.sqrMagnitude < .00001f)
                {
                    Bounds local = renderer.localBounds;
                    if (renderer.TryGetComponent<MeshFilter>(out var mesh) && mesh.sharedMesh)
                        local = mesh.sharedMesh.bounds;
                    footprint = TransformBounds(renderer.transform, local);
                }
                if (footprint.size.sqrMagnitude < .00001f) continue;
                if (!found) { bounds = footprint; found = true; }
                else bounds.Encapsulate(footprint);
            }
            foreach (var collider in go.GetComponentsInChildren<Collider>(true))
            {
                if (!collider.enabled || collider.isTrigger || !ActiveBelowRoot(collider.transform, go.transform)) continue;
                Bounds footprint = collider.bounds;
                if (footprint.size.sqrMagnitude < .00001f)
                {
                    // Collider.bounds порожній для неактивного GameObject.
                    Bounds local;
                    switch (collider)
                    {
                        case BoxCollider box: local = new Bounds(box.center, box.size); break;
                        case SphereCollider sphere: local = new Bounds(sphere.center, Vector3.one * (sphere.radius * 2f)); break;
                        case CapsuleCollider capsule:
                            var size = Vector3.one * (capsule.radius * 2f);
                            size[capsule.direction] = Mathf.Max(size[capsule.direction], capsule.height);
                            local = new Bounds(capsule.center, size);
                            break;
                        case MeshCollider mesh when mesh.sharedMesh: local = mesh.sharedMesh.bounds; break;
                        default: continue;
                    }
                    footprint = TransformBounds(collider.transform, local);
                }
                if (!found) { bounds = footprint; found = true; }
                else bounds.Encapsulate(footprint);
            }
            return found;
        }

        private static bool ActiveBelowRoot(Transform transform, Transform root)
        {
            for (var child = transform; child && child != root; child = child.parent)
                if (!child.gameObject.activeSelf) return false;
            return true;
        }

        private static Bounds TransformBounds(Transform transform, Bounds local)
        {
            var result = new Bounds(transform.TransformPoint(local.center), Vector3.zero);
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
                result.Encapsulate(transform.TransformPoint(local.center + Vector3.Scale(local.extents, new Vector3(x, y, z))));
            return result;
        }

        private bool Blocked(Vector2 p, float radius)
        {
            if (p.x - radius < BoundsXZ.xMin || p.x + radius > BoundsXZ.xMax ||
                p.y - radius < BoundsXZ.yMin || p.y + radius > BoundsXZ.yMax) return true;
            foreach (var rect in _blocked)
            {
                float dx = p.x - Mathf.Clamp(p.x, rect.xMin, rect.xMax);
                float dz = p.y - Mathf.Clamp(p.y, rect.yMin, rect.yMax);
                if (dx * dx + dz * dz < radius * radius + .001f) return true;
            }
            return false;
        }

        internal bool TryRaw(Vector2 p, out Vector3 result, out Vector3 normal)
        {
            result = default; normal = Vector3.up;
            if (!_groundMask.Equals(0))
            {
                var ray = new Ray(new Vector3(p.x, _rayTop, p.y), Vector3.down);
                int count = Physics.RaycastNonAlloc(ray, _hits, _rayLength, _groundMask, QueryTriggerInteraction.Ignore);
                var hits = _hits;
                if (count == hits.Length) { hits = Physics.RaycastAll(ray, _rayLength, _groundMask, QueryTriggerInteraction.Ignore); count = hits.Length; }
                float closest = float.PositiveInfinity;
                bool landed = false;
                for (int i = 0; i < count; i++)
                {
                    if (!hits[i].collider || hits[i].collider.gameObject.scene != Scene ||
                        hits[i].distance >= closest) continue;
                    closest = hits[i].distance;
                    result = hits[i].point;
                    normal = hits[i].normal;
                    landed = true;
                }
                if (landed) return true;
            }
            if (!Terrain) return false;
            Vector3 origin = Terrain.transform.position, size = Terrain.terrainData.size;
            float x = (p.x - origin.x) / size.x, z = (p.y - origin.z) / size.z;
            if (x < 0 || x > 1 || z < 0 || z > 1) return false;
            float h = Terrain.terrainData.GetInterpolatedHeight(x, z) + origin.y;
            result = new Vector3(p.x, h, p.y);
            normal = Terrain.terrainData.GetInterpolatedNormal(x, z);
            return true;
        }

        internal bool TryRoadCenter(Vector2 p, float clearance, out Vector3 result)
        {
            result = default;
            if (Blocked(p, clearance) || !TryRaw(p, out result, out var normal) || normal.y < _normalLimit) return false;
            // Перевіряємо не тільки осьову, а й обидва боки майбутнього полотна.
            float r = clearance * .85f;
            for (int i = 0; i < 4; i++)
            {
                Vector2 q = p + (i switch { 0 => Vector2.right, 1 => Vector2.left, 2 => Vector2.up, _ => Vector2.down }) * r;
                if (!TryRaw(q, out var side, out normal) || normal.y < _normalLimit ||
                    Mathf.Abs(side.y - result.y) > _grade * r + .12f) return false;
            }
            return true;
        }

        internal float OldRoadAlpha(Vector3 p)
        {
            float alpha = 1f;
            foreach (var rect in _oldRoads)
            {
                float inside = Mathf.Min(Mathf.Min(p.x - rect.xMin, rect.xMax - p.x),
                    Mathf.Min(p.z - rect.yMin, rect.yMax - p.z));
                if (inside > 0f) alpha = Mathf.Min(alpha, 1f - Mathf.SmoothStep(0f, 1f, inside / .65f));
            }
            return alpha;
        }
    }
}
