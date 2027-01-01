using System;
using System.Collections.Generic;
using Strategy.Buildings;
using Strategy.Core;
using Strategy.Units;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Strategy.Maps
{
    [Serializable]
    public sealed class FogExplorationSnapshot
    {
        public TeamType team;
        public int width, height;
        public float minX, minZ, sizeX, sizeZ;
        public string visited;
    }

    // Окрема видимість кожної команди; союзники діляться відкритою територією.
    public sealed class FogOfWar : MonoBehaviour, ISimulationTickable
    {
        private const int TeamCount = 9;
        private const float CellSize = 2f;
        private const float UnitVision = 24f;
        private const float BuildingVision = 28f;
        private const float PointVision = 17f;
        private readonly bool[][] _visible = new bool[TeamCount][];
        private readonly bool[][] _visited = new bool[TeamCount][];
        private readonly Dictionary<GameObject, HiddenVisuals> _hidden = new();
        private readonly HashSet<GameObject> _hiddenNow = new();
        private readonly List<GameObject> _restore = new();
        private Bounds _bounds;
        private int _width, _height;
        private Texture2D _texture;
        private Color32[] _pixels;
        private Mesh _mesh;
        private Material _material;
        public static FogOfWar Active { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            Active = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (Active) return;
            var root = GameObject.Find("MapBoundary");
            var line = root ? root.GetComponentInChildren<LineRenderer>() : null;
            if (!line || line.positionCount < 4) return;
            var bounds = new Bounds(line.GetPosition(0), Vector3.zero);
            for (int i = 1; i < line.positionCount; i++) bounds.Encapsulate(line.GetPosition(i));
            if (bounds.size.x < 2 || bounds.size.z < 2) return;
            var fog = new GameObject("FogOfWar").AddComponent<FogOfWar>();
            fog.Initialize(bounds, true);
        }

        public void Initialize(Bounds bounds, bool presentation)
        {
            if (Active && Active != this) throw new InvalidOperationException("Fog already initialized");
            Active = this;
            _bounds = bounds;
            _width = Mathf.Max(1, Mathf.CeilToInt(bounds.size.x / CellSize));
            _height = Mathf.Max(1, Mathf.CeilToInt(bounds.size.z / CellSize));
            for (int i = 0; i < TeamCount; i++)
            {
                _visible[i] = new bool[_width * _height];
                _visited[i] = new bool[_width * _height];
            }
            if (presentation) CreateOverlay();
            Refresh();
            GameTickRunner.Register(this, .25f);
        }

        private void OnDestroy()
        {
            GameTickRunner.Unregister(this);
            foreach (var entry in _hidden.Values) entry.Restore();
            if (Active == this) Active = null;
            if (_texture) Destroy(_texture);
            if (_mesh) Destroy(_mesh);
            if (_material) Destroy(_material);
        }

        public static bool CanSee(TeamType team, Vector3 position) =>
            !Active || Active.GetCell(team, position, false);

        public static bool HasExplored(TeamType team, Vector3 position) =>
            !Active || Active.GetCell(team, position, true);

        private bool GetCell(TeamType team, Vector3 position, bool explored)
        {
            int t = (int)team;
            if (t < 0 || t >= TeamCount || team == TeamType.Neutral) return true;
            int x = Mathf.FloorToInt((position.x - _bounds.min.x) / _bounds.size.x * _width);
            int z = Mathf.FloorToInt((position.z - _bounds.min.z) / _bounds.size.z * _height);
            return x >= 0 && x < _width && z >= 0 && z < _height &&
                (explored ? _visited[t] : _visible[t])[z * _width + x];
        }

        public void Tick(GameTickContext context) => Refresh();

        public void Refresh()
        {
            if (_width == 0) return;
            for (int i = 0; i < TeamCount; i++) Array.Clear(_visible[i], 0, _visible[i].Length);
            foreach (var unit in UnitCombat.All)
                if (unit && !unit.IsDead && unit.isActiveAndEnabled)
                    Reveal(unit.Team, unit.transform.position, UnitVision);
            foreach (var building in BuildingHealth.All)
                if (building && !building.IsDead && building.isActiveAndEnabled &&
                    building.TryGetComponent<TeamComponent>(out var team) &&
                    (!building.TryGetComponent<BuildingConstructionState>(out var state) || state.IsComplete))
                    Reveal(team.Team, building.transform.position, BuildingVision);
            foreach (var point in Outpost.All)
                if (point && point.Owner.HasValue) Reveal(point.Owner.Value, point.transform.position, PointVision);

            if (!_texture) return;
            var local = LocalPlayerContext.LocalTeam;
            int t = (int)local;
            for (int i = 0; i < _pixels.Length; i++)
                _pixels[i] = new Color32(5, 9, 14, _visible[t][i] ? (byte)0 : _visited[t][i] ? (byte)135 : (byte)245);
            _texture.SetPixels32(_pixels);
            _texture.Apply(false, false);

            _hiddenNow.Clear();
            foreach (var unit in UnitCombat.All)
                if (unit && TeamRelations.AreHostile(local, unit.Team))
                    HideIfUnseen(unit.gameObject, local);
            foreach (var building in BuildingHealth.All)
                if (building && building.TryGetComponent<TeamComponent>(out var team) &&
                    TeamRelations.AreHostile(local, team.Team))
                    HideIfUnseen(building.gameObject, local);
            foreach (var point in Outpost.All)
                if (point && (!point.Owner.HasValue || !TeamRelations.AreAllied(local, point.Owner.Value)))
                    HideIfUnseen(point.gameObject, local);

            _restore.Clear();
            foreach (var item in _hidden)
                if (!item.Key || !_hiddenNow.Contains(item.Key)) _restore.Add(item.Key);
            foreach (var obj in _restore)
            {
                _hidden[obj].Restore();
                _hidden.Remove(obj);
            }
        }

        private void Reveal(TeamType owner, Vector3 pos, float radius)
        {
            if (owner == TeamType.Neutral) return;
            float dx = _bounds.size.x / _width, dz = _bounds.size.z / _height;
            int x0 = Mathf.Clamp(Mathf.FloorToInt((pos.x-radius-_bounds.min.x)/dx), 0, _width-1);
            int x1 = Mathf.Clamp(Mathf.FloorToInt((pos.x+radius-_bounds.min.x)/dx), 0, _width-1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((pos.z-radius-_bounds.min.z)/dz), 0, _height-1);
            int z1 = Mathf.Clamp(Mathf.FloorToInt((pos.z+radius-_bounds.min.z)/dz), 0, _height-1);
            for (int t = 0; t < TeamCount; t++)
            {
                if (!TeamRelations.AreAllied(owner, (TeamType)t)) continue;
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float ox = _bounds.min.x + (x + .5f)*dx - pos.x;
                    float oz = _bounds.min.z + (z + .5f)*dz - pos.z;
                    if (ox*ox + oz*oz > radius*radius) continue;
                    int cell = z*_width+x;
                    _visible[t][cell] = _visited[t][cell] = true;
                }
            }
        }

        // Пошук ще не відкритої ділянки без доступу до прихованих об'єктів.
        public bool TryFindExplorationDestination(TeamType team, Vector3 origin, out Vector3 position)
        {
            position = origin;
            float best = float.PositiveInfinity;
            bool found = false;
            int step = 7;
            // Спочатку невідомі клітинки, потім повторний огляд раніше відкритих.
            for (int pass = 0; pass < 2 && !found; pass++)
            for (int z = step/2; z < _height; z += step)
            for (int x = step/2; x < _width; x += step)
            {
                int i = z*_width+x;
                if (_visible[(int)team][i] || pass == 0 && _visited[(int)team][i]) continue;
                var p = new Vector3(_bounds.min.x+(x+.5f)*_bounds.size.x/_width,
                    _bounds.center.y, _bounds.min.z+(z+.5f)*_bounds.size.z/_height);
                float distance = (p-origin).sqrMagnitude;
                if (distance >= best ||
                    !UnityEngine.AI.NavMesh.SamplePosition(p, out var hit, 4f, UnityEngine.AI.NavMesh.AllAreas) ||
                    (pass == 0 ? HasExplored(team, hit.position) : CanSee(team, hit.position))) continue;
                best = distance;
                position = hit.position;
                found = true;
            }
            return found;
        }

        public void CaptureExplored(List<FogExplorationSnapshot> result) => CaptureExploredForTeam(result, null);

        internal void CaptureExploredForTeam(List<FogExplorationSnapshot> result, TeamType? onlyTeam)
        {
            for (int t = 0; t < TeamCount; t++)
            {
                if (onlyTeam.HasValue && (int)onlyTeam.Value != t) continue;
                byte[] packed = new byte[(_width*_height+7)/8];
                for (int i = 0; i < _visited[t].Length; i++)
                    if (_visited[t][i]) packed[i/8] |= (byte)(1 << (i%8));
                result.Add(new FogExplorationSnapshot { team = (TeamType)t, width = _width, height = _height,
                    minX = _bounds.min.x, minZ = _bounds.min.z, sizeX = _bounds.size.x, sizeZ = _bounds.size.z,
                    visited = Convert.ToBase64String(packed) });
            }
        }

        public void RestoreExplored(List<FogExplorationSnapshot> entries)
        {
            foreach (var cells in _visited) Array.Clear(cells, 0, cells.Length);
            if (entries != null)
                foreach (var entry in entries)
                {
                    if (entry == null || (int)entry.team < 0 || (int)entry.team >= TeamCount ||
                        string.IsNullOrEmpty(entry.visited)) continue;
                    bool sameGrid = entry.width == _width && entry.height == _height &&
                        Mathf.Approximately(entry.minX, _bounds.min.x) && Mathf.Approximately(entry.minZ, _bounds.min.z) &&
                        Mathf.Approximately(entry.sizeX, _bounds.size.x) && Mathf.Approximately(entry.sizeZ, _bounds.size.z);
                    if (!sameGrid && !IsPreviousMapGrid(entry)) continue;
                    try
                    {
                        byte[] packed = Convert.FromBase64String(entry.visited);
                        var cells = _visited[(int)entry.team];
                        if (packed.Length != (entry.width * entry.height + 7) / 8) continue;
                        // Переносимо центри старих клітинок у світових координатах. На Frontier
                        // сітки зміщені на пів клітинки по Z, тому округлюємо в бік більшого індексу.
                        int offsetX = (_width - entry.width + 1) / 2;
                        int offsetZ = (_height - entry.height + 1) / 2;
                        for (int z = 0, i = 0; z < entry.height; z++)
                        {
                            int dest = (z + offsetZ) * _width + offsetX;
                            for (int x = 0; x < entry.width; x++, i++)
                                cells[dest + x] = (packed[i/8] & (1 << (i%8))) != 0;
                        }
                    }
                    catch (FormatException) { }
                }
            Refresh();
        }

        private bool IsPreviousMapGrid(FogExplorationSnapshot entry)
        {
            // Дозволяємо лише відомі переходи бойових карт зі збережень до розширення.
            bool expanded = (entry.width, entry.height, _width, _height) is
                (90, 73, 126, 102) or (120, 90, 168, 126) or (150, 114, 210, 160);
            return expanded && Mathf.Approximately(entry.sizeX, entry.width * CellSize) &&
                Mathf.Approximately(entry.sizeZ, entry.height * CellSize) &&
                Mathf.Approximately(entry.minX + entry.sizeX * .5f, _bounds.center.x) &&
                Mathf.Approximately(entry.minZ + entry.sizeZ * .5f, _bounds.center.z);
        }

        private void HideIfUnseen(GameObject obj, TeamType local)
        {
            if (CanSee(local, obj.transform.position)) return;
            _hiddenNow.Add(obj);
            if (_hidden.TryGetValue(obj, out var visuals)) { visuals.KeepHidden(); return; }
            _hidden.Add(obj, new HiddenVisuals(obj));
        }

        private sealed class HiddenVisuals
        {
            private readonly Renderer[] _renderers;
            private readonly bool[] _rendererStates;
            private readonly Canvas[] _canvases;
            private readonly bool[] _canvasStates;
            public HiddenVisuals(GameObject obj)
            {
                _renderers = obj.GetComponentsInChildren<Renderer>(true);
                _rendererStates = new bool[_renderers.Length];
                for (int i = 0; i < _renderers.Length; i++)
                {
                    _rendererStates[i] = _renderers[i].forceRenderingOff;
                    _renderers[i].forceRenderingOff = true;
                }
                _canvases = obj.GetComponentsInChildren<Canvas>(true);
                _canvasStates = new bool[_canvases.Length];
                for (int i = 0; i < _canvases.Length; i++)
                {
                    _canvasStates[i] = _canvases[i].enabled;
                    if (_canvases[i].renderMode == RenderMode.WorldSpace) _canvases[i].enabled = false;
                }
            }
            public void KeepHidden()
            {
                foreach (var renderer in _renderers) if (renderer) renderer.forceRenderingOff = true;
                foreach (var canvas in _canvases)
                    if (canvas && canvas.renderMode == RenderMode.WorldSpace) canvas.enabled = false;
            }
            public void Restore()
            {
                for (int i = 0; i < _renderers.Length; i++)
                    if (_renderers[i]) _renderers[i].forceRenderingOff = _rendererStates[i];
                for (int i = 0; i < _canvases.Length; i++)
                    if (_canvases[i] && _canvases[i].renderMode == RenderMode.WorldSpace) _canvases[i].enabled = _canvasStates[i];
            }
        }

        private void CreateOverlay()
        {
            var shader = Shader.Find("Strategy/FogOfWar");
            if (!shader) { Debug.LogError("FogOfWar shader not found"); return; }
            _texture = new Texture2D(_width, _height, TextureFormat.RGBA32, false) {
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _pixels = new Color32[_width*_height];
            _material = new Material(shader) { mainTexture = _texture };
            float y = _bounds.center.y + .04f;
            _mesh = new Mesh { name = "Fog overlay" };
            _mesh.vertices = new[] {
                new Vector3(_bounds.min.x,y,_bounds.min.z),new Vector3(_bounds.min.x,y,_bounds.max.z),
                new Vector3(_bounds.max.x,y,_bounds.max.z),new Vector3(_bounds.max.x,y,_bounds.min.z) };
            _mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            _mesh.triangles = new[] { 0,1,2,0,2,3 };
            _mesh.RecalculateBounds();
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }
}
