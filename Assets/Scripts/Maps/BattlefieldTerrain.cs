using System.Collections.Generic;
using Strategy.Buildings;
using Strategy.Core;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace Strategy.Maps
{
    // Сітка з BattlefieldRelief має крок один метр у світі, але різний масштаб площини на кожній карті.
    public sealed class BattlefieldTerrain : MonoBehaviour
    {
        internal event System.Action<Vector4> SoilChanged;
        public static BattlefieldTerrain Active { get; private set; }
        // Діаметр найбільшого танка на спільній із піхотою навігаційній сітці.
        internal const float VehicleWidth = 2f * 2.66f;
        internal const string InteriorArea = "InfantryInterior";
        readonly List<Bounds> _protected = new();
        readonly Dictionary<Vector2Int, Vector4> _craters = new();
        Mesh _mesh;
        MeshCollider _collider;
        Vector3[] _original, _vertices;
        int _width, _depth;
        NavMeshSurface _surface;
        NavMeshData _navigation;
        AsyncOperation _pending;
        bool _dirty, _routesDirty;
        float _nextMesh, _nextRoutes;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            Active = null;
            SceneManager.sceneLoaded -= Install;
            SceneManager.sceneLoaded += Install;
        }

        static void Install(Scene scene, LoadSceneMode mode)
        {
            if (Active) return;
            Transform root = null;
            MeshCollider ground = null;
            foreach (var obj in scene.GetRootGameObjects())
            {
                if (obj.name == "BattlefieldGenerated") root = obj.transform;
                if (obj.name == "Plane") ground = obj.GetComponent<MeshCollider>();
            }
            if (!root || !ground || !ground.sharedMesh || !ground.sharedMesh.isReadable) return;
            var size = ground.bounds.size;
            int width = Mathf.RoundToInt(size.x), depth = Mathf.RoundToInt(size.z);
            if ((width + 1) * (depth + 1) != ground.sharedMesh.vertexCount) return;
            var terrain = ground.gameObject.AddComponent<BattlefieldTerrain>();
            terrain.Initialize(root, ground, width, depth);
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                ground.gameObject.AddComponent<Presentation.CraterSoil>().Bind(terrain);
                Presentation.CraterPoolManager.Bind(terrain, root);
            }
        }

        void Initialize(Transform root, MeshCollider ground, int width, int depth)
        {
            Active = this;
            _width = width;
            _depth = depth;
            _collider = ground;
            _mesh = Instantiate(ground.sharedMesh);
            _mesh.MarkDynamic();
            _original = _mesh.vertices;
            _vertices = (Vector3[])_original.Clone();
            GetComponent<MeshFilter>().sharedMesh = ground.sharedMesh = _mesh;
            int area = NavMesh.GetAreaFromName(InteriorArea);
            var clearanceRoot = new GameObject("Vehicle navigation").transform;
            clearanceRoot.SetParent(root, false);
            foreach (Transform part in root)
            {
                if (part.name.StartsWith("Road"))
                    _protected.Add(new Bounds(part.position, new Vector3(12, 1, 12)));
                else if (part.GetComponent<PlayerStartPoint>())
                    _protected.Add(new Bounds(part.position, new Vector3(18, 1, 18)));
                else if (part.GetComponent<Outpost>())
                    _protected.Add(new Bounds(part.position, new Vector3(10, 1, 10)));
                else
                {
                    bool solid = area >= 0 && !part.GetComponent<BattlefieldInterior>();
                    Bounds footprint = default;
                    foreach (var c in part.GetComponentsInChildren<Collider>())
                    {
                        if (!c.enabled) continue;
                        _protected.Add(c.bounds);
                        if (!solid || c.isTrigger || c is not BoxCollider ||
                            c.gameObject.layer != LayerMask.NameToLayer("Obstacle")) continue;
                        if (footprint.size == Vector3.zero) footprint = c.bounds;
                        else footprint.Encapsulate(c.bounds);
                    }
                    // Радіус рухомого агента не розширює кути запеченої для піхоти сітки.
                    // Для габаритних статичних перешкод залишаємо місце на поворот корпусу.
                    if (footprint.size.x >= 2 && footprint.size.z >= 2)
                    {
                        var zone = new GameObject("Vehicle clearance") { layer = gameObject.layer };
                        zone.transform.SetParent(clearanceRoot, false);
                        zone.transform.position = footprint.center;
                        var volume = zone.AddComponent<NavMeshModifierVolume>();
                        volume.area = area;
                        volume.size = footprint.size + new Vector3(VehicleWidth, 2, VehicleWidth);
                    }
                }
            }
            foreach (var surface in NavMeshSurface.activeSurfaces)
                if (surface.gameObject.scene == gameObject.scene) { _surface = surface; break; }
            if (!_surface) return;
            // Власні дані матчу не змінюють запечений ресурс. Піхота використовує двері,
            // транспорт обходить увесь інтер'єр, включно з отворами між стінами.
            if (area >= 0)
                foreach (var building in BattlefieldInterior.All)
                    if (building && !building.IsOwnedStructure) building.MarkInterior(area);
            var original = _surface.navMeshData;
            _surface.BuildNavMesh();
            if (_surface.navMeshData != original) _navigation = _surface.navMeshData;
        }

        public bool Strike(Vector3 point, bool artillery)
        {
            float radius = artillery ? 3.25f : 2.35f;
            if (!CanStrike(point, artillery))
            {
                // На захищеній дорозі — лише слід вибуху, без деформації, укриття чи оновлення NavMesh.
                // Звичайна воронка нижче вже створює власну декаль через SoilChanged.
                if (RoadNetworkNavigation.IsProtected(point, radius + .75f, gameObject.scene) ||
                    Presentation.FieldEffects.IsPaved(point))
                    Presentation.CraterPoolManager.SpawnCrater(point, radius);
                return false;
            }
            Apply(new Vector4(Mathf.Round(point.x), 0, Mathf.Round(point.z), radius));
            return true;
        }

        public bool CanStrike(Vector3 point, bool artillery)
        {
            var key = new Vector2Int(Mathf.RoundToInt(point.x), Mathf.RoundToInt(point.z));
            float radius = artillery ? 3.25f : 2.35f;
            if (_craters.TryGetValue(key, out var old) && old.w >= radius) return false;
            var center = new Vector3(key.x, 0, key.y);
            if (RoadNetworkNavigation.IsProtected(center, radius + .75f, gameObject.scene)) return false;
            if (Mathf.Abs(key.x) + radius + 1 >= _width * .5f || Mathf.Abs(key.y) + radius + 1 >= _depth * .5f)
                return false;
            float limit = (radius + .75f) * (radius + .75f);
            foreach (var box in _protected)
            {
                center.y = box.center.y;
                if (box.SqrDistance(center) < limit) return false;
            }
            center.y = 1f;
            if (Physics.CheckSphere(center, radius + .65f, LayerMask.GetMask("Building","Obstacle"), QueryTriggerInteraction.Ignore)) return false;
            int x = key.x + _width / 2, z = key.y + _depth / 2;
            for (int j = -4; j <= 4; j++)
            for (int i = -4; i <= 4; i++)
                if (_original[(z + j) * (_width + 1) + x + i].y < -.05f) return false;
            return true;
        }

        void Apply(Vector4 site)
        {
            int x = Mathf.RoundToInt(site.x) + _width / 2, z = Mathf.RoundToInt(site.z) + _depth / 2;
            if (x < 4 || z < 4 || x > _width - 4 || z > _depth - 4 || !(site.w >= 2 && site.w <= 3.3f)) return;
            _craters[new Vector2Int(x - _width / 2, z - _depth / 2)] = site;
            // Не додаємо глибину повторно в місцях перекриття вибухів.
            for (int j = -3; j <= 3; j++)
            for (int i = -3; i <= 3; i++)
            {
                float t = Mathf.Sqrt(i*i + j*j) / site.w;
                if (t >= 1) continue;
                int k = (z + j) * (_width + 1) + x + i;
                float depth = site.w * .17f * (1 - Mathf.SmoothStep(0, 1, t));
                _vertices[k].y = Mathf.Min(_vertices[k].y, _original[k].y - depth);
            }
            _dirty = true;
            SoilChanged?.Invoke(site);
        }

        internal bool ProvidesCover(Vector3 point)
        {
            if (_craters.Count == 0) return false;
            int x = Mathf.RoundToInt(point.x), z = Mathf.RoundToInt(point.z);
            for (int j = -2; j <= 2; j++)
            for (int i = -2; i <= 2; i++)
                if (_craters.TryGetValue(new Vector2Int(x + i, z + j), out var c) &&
                    (point.x-c.x)*(point.x-c.x) + (point.z-c.z)*(point.z-c.z) <= .42f*c.w*c.w) return true;
            return false;
        }

        public void Capture(List<Vector4> sites) => sites.AddRange(_craters.Values);
        internal void ApplyNetworkCraters(List<Vector4> sites)
        {
            if (sites == null) return;
            foreach (var site in sites)
            {
                var key = new Vector2Int(Mathf.RoundToInt(site.x), Mathf.RoundToInt(site.z));
                if (!_craters.TryGetValue(key, out var existing) || existing != site) Apply(site);
            }
        }

        public void Restore(List<Vector4> sites)
        {
            if (_craters.Count == 0 && (sites == null || sites.Count == 0)) return;
            _craters.Clear();
            SoilChanged?.Invoke(default);
            _original.CopyTo(_vertices, 0);
            if (sites != null) foreach (var site in sites) Apply(site);
            _dirty = true;
            _nextMesh = _nextRoutes = 0;
            Update();
        }

        internal void RefreshRoutes() => _routesDirty = true;

        void Update()
        {
            if (_pending != null && !_pending.isDone) return;
            if (_dirty && Time.time >= _nextMesh)
            {
                _dirty = false;
                _nextMesh = Time.time + .45f;
                _mesh.vertices = _vertices;
                _mesh.RecalculateNormals();
                _mesh.RecalculateTangents();
                _collider.sharedMesh = _mesh;
                RefreshRoutes();
            }
            if (!_routesDirty || !_navigation || Time.time < _nextRoutes) return;
            _routesDirty = false;
            _nextRoutes = Time.time + 2f;
            _pending = _surface.UpdateNavMesh(_navigation);
        }

        void OnDestroy()
        {
            if (Active == this) Active = null;
            if (_navigation)
            {
                if (_pending != null && !_pending.isDone) NavMeshBuilder.Cancel(_navigation);
                Destroy(_navigation);
            }
            if (_mesh) Destroy(_mesh);
        }
    }
}
