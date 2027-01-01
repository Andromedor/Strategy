using System.Collections.Generic;
using Strategy.Core;
using Strategy.Maps;
using Strategy.Units;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Strategy.Presentation
{
    // Лише оформлення поверхні: механічні воронки, укриття й навігація лишаються у BattlefieldTerrain.
    public sealed class CraterPoolManager : MonoBehaviour
    {
        public const int CraterCapacity = 150;
        public const uint ReceiverMask = 1u << 7;
        private const float DrawDistance = 70f;
        private const float TrackLife = 18f, CraterLife = 45f;
        private const string ResourcePath = "FieldMarks/";
        private static CraterPoolManager _active;
        private BattlefieldTerrain _terrain;
        private MarkPool _craters, _tracks;
        private readonly Dictionary<UnitCombat, VehicleTrail> _vehicles = new();
        private readonly List<UnitCombat> _stale = new();
        private int _cursor, _groundMask;
        private float _nextScan, _nextCleanup, _nextFade;
#if UNITY_EDITOR
        public int ActiveCraters => _craters?.Count ?? 0;
        public int ActiveTracks => _tracks?.Count ?? 0;
        public int AllocatedCraters => _craters?.Allocated ?? 0;
#endif
        private sealed class VehicleTrail
        {
            public UnitCombat Unit;
            public Vector3 Left, Right;
            public float LeftRemainder, RightRemainder, Last;
            public float HalfWidth, HalfLength, MarkWidth;
            public bool Wheels;
        }

        internal static void Bind(BattlefieldTerrain terrain, Transform battlefield)
        {
            if (_active || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var crater = Resources.Load<Material>(ResourcePath + "Crater");
            var track = Resources.Load<Material>(ResourcePath + "Track");
            var wheel = Resources.Load<Material>(ResourcePath + "Wheel");
            if (!crater || !track || !wheel) return;
            var root = new GameObject("Surface mark pool");
            if (root.scene != terrain.gameObject.scene)
                SceneManager.MoveGameObjectToScene(root, terrain.gameObject.scene);
            var manager = root.AddComponent<CraterPoolManager>();
            _active = manager;
            manager._terrain = terrain;
            manager._groundMask = LayerMask.GetMask("Ground");
            // GLES3 не підтримує потрібний маскований DBuffer; використовуємо невеликий наземний mesh.
            var graphics = SystemInfo.graphicsDeviceType;
            bool meshFallback = graphics == GraphicsDeviceType.OpenGLES3 || graphics == GraphicsDeviceType.OpenGLCore ||
                !crater.shader.isSupported || SystemInfo.supportedRenderTargetCount < (Application.isMobilePlatform ? 2 : 4);
            manager._craters = new MarkPool(root.transform, CraterCapacity, crater, meshFallback);
            manager._tracks = new MarkPool(root.transform, Application.isMobilePlatform ? 192 : 480, track,
                meshFallback, wheel);
            manager.MarkReceivers(terrain, battlefield);
            terrain.SoilChanged += manager.OnSoilChanged;
        }

        private static void Receive(Renderer renderer)
        {
            if (renderer) renderer.renderingLayerMask |= ReceiverMask;
        }

        private void MarkReceivers(BattlefieldTerrain terrain, Transform generated)
        {
            Receive(terrain.GetComponent<Renderer>());
            // Дорога — окрема візуальна сітка без колайдера. Не позначаємо її лампи й декор.
            foreach (Transform item in generated)
            {
                if (item.name.StartsWith("Road"))
                {
                    Receive(item.GetComponent<Renderer>());
                    foreach (Transform child in item)
                        if (child.name != "Lamp") Receive(child.GetComponent<Renderer>());
                }
                else
                {
                    foreach (var renderer in item.GetComponentsInChildren<MeshRenderer>())
                        if (renderer.gameObject.layer == LayerMask.NameToLayer("Ground"))
                            Receive(renderer);
                }
            }
        }

        // Доступне й для руйнування декорацій, без впливу на геометрію чи укриття.
        public static void SpawnCrater(Vector3 point, float radius)
        {
            if (_active) _active.Spawn(point, radius);
        }

        private void OnSoilChanged(Vector4 site)
        {
            if (site.w <= 0f)
            {
                _craters.Clear();
                return;
            }
            Spawn(new Vector3(site.x, 0, site.z), site.w);
        }

        private static bool Visible(Vector3 p)
        {
            return FogOfWar.CanSee(LocalPlayerContext.LocalTeam, p);
        }

        private void Spawn(Vector3 point, float radius)
        {
            if (radius <= 0 || !Visible(point) || !TrySurface(point, out var hit)) return;
            float diameter = 2f * Mathf.Clamp(radius, .3f, 5f);
            _craters.Place(hit.point + hit.normal * .035f, hit.normal,
                Vector3.ProjectOnPlane(Vector3.forward, hit.normal), diameter, diameter,
                Mathf.Max(.65f, radius * .65f), CraterLife, false, 1f);
        }

        private bool TrySurface(Vector3 point, out RaycastHit hit)
        {
            return Physics.Raycast(point + Vector3.up * 7f, Vector3.down, out hit, 15f,
                _groundMask, QueryTriggerInteraction.Ignore) && hit.normal.y > .35f;
        }

        private void SampleVehicles(float now)
        {
            var all = UnitCombat.All;
            int count = Mathf.Min(all.Count, Application.isMobilePlatform ? 48 : 96);
            var camera = UnityEngine.Camera.main;
            if (!camera) return;
            Vector3 eye = camera.transform.position;
            for (int i = 0; i < count; i++)
            {
                if (_cursor >= all.Count) _cursor = 0;
                UnitCombat unit = all[_cursor++];
                if (!unit || unit.IsDead || !unit.isActiveAndEnabled || !unit.UnitData || unit.UnitData.IsInfantry)
                    continue;
                Transform tr = unit.transform;
                if ((tr.position - eye).sqrMagnitude > DrawDistance * DrawDistance || !Visible(tr.position))
                {
                    if (_vehicles.TryGetValue(unit, out var previous)) previous.Last = 0;
                    continue;
                }
                Vector3 screen = camera.WorldToViewportPoint(tr.position);
                if (screen.z <= 0 || screen.x < -.12f || screen.x > 1.12f || screen.y < -.12f || screen.y > 1.12f)
                {
                    if (_vehicles.TryGetValue(unit, out var offscreen)) offscreen.Last = 0;
                    continue;
                }
                if (!_vehicles.TryGetValue(unit, out var state))
                {
                    if (unit.TryGetComponent<TankTrackAnimator>(out var tracks))
                    {
                        state = new VehicleTrail { Unit = unit, HalfWidth = tracks.TrackHalfWidth,
                            HalfLength = tracks.MarkRearOffset, MarkWidth = tracks.MarkWidth };
                    }
                    else if (unit.TryGetComponent<WheeledVehicleAnimator>(out var wheels) &&
                             wheels.TryGetMarkGeometry(out float halfWidth, out float rear, out float width))
                    {
                        state = new VehicleTrail { Unit = unit, HalfWidth = halfWidth, HalfLength = rear,
                            MarkWidth = width, Wheels = true };
                    }
                    else continue;
                    _vehicles[unit] = state;
                }

                Vector3 back = tr.position - tr.forward * state.HalfLength;
                Vector3 left = back - tr.right * state.HalfWidth;
                Vector3 right = back + tr.right * state.HalfWidth;
                if (state.Last > 0 && now - state.Last < 1.2f &&
                    (left - state.Left).sqrMagnitude < 64f && (right - state.Right).sqrMagnitude < 64f)
                {
                    TraceLane(state.Left, left, ref state.LeftRemainder, state);
                    TraceLane(state.Right, right, ref state.RightRemainder, state);
                }
                else state.LeftRemainder = state.RightRemainder = 0;
                state.Left = left; state.Right = right; state.Last = now;
            }
        }

        // Створення за фактичною відстанню кожної колії, включно з розворотом на місці.
        // При стрибку позиції чи появі з туману довга лінія слідів не створюється.
        private void TraceLane(Vector3 from, Vector3 to, ref float remainder, VehicleTrail state)
        {
            Vector3 delta = to - from;
            delta.y = 0;
            float length = delta.magnitude;
            if (length < .0001f) return;
            const float interval = .82f;
            float start = interval - remainder;
            int samples = 0;
            Vector3 tangent = delta / length;
            for (float d = start; d <= length && samples < 6; d += interval, samples++)
            {
                Vector3 p = Vector3.Lerp(from, to, d / length);
                if (!Visible(p) || !TrySurface(p, out var hit)) continue;
                bool paved = FieldEffects.IsPaved(p);
                // На асфальті — слабкий слід шини, на землі — темніший рельєфний відбиток.
                float lift = paved ? .065f : .025f;
                _tracks.Place(hit.point + hit.normal * lift, hit.normal, tangent,
                    state.MarkWidth, interval * 1.16f, .35f, TrackLife,
                    state.Wheels, paved ? .42f : .85f);
            }
            remainder = (remainder + length) % interval;
        }

        private void LateUpdate()
        {
            if (_craters == null) return;
            float now = Time.time;
            if (now >= _nextScan)
            {
                _nextScan = now + (Application.isMobilePlatform ? .14f : .085f);
                SampleVehicles(now);
            }
            if (now >= _nextFade)
            {
                _nextFade = now + .2f;
                var view = UnityEngine.Camera.main;
                _craters.Fade(now, view);
                _tracks.Fade(now, view);
            }
            if (now >= _nextCleanup)
            {
                _nextCleanup = now + 3f; _stale.Clear();
                foreach (var pair in _vehicles)
                    if (!pair.Value.Unit || pair.Value.Unit.IsDead || now - pair.Value.Last > 5f) _stale.Add(pair.Key);
                foreach (UnitCombat id in _stale) _vehicles.Remove(id);
            }
        }

        private void OnDestroy()
        {
            if (_terrain) _terrain.SoilChanged -= OnSoilChanged;
            _craters?.Dispose(); _tracks?.Dispose();
            if (_active == this) _active = null;
        }

        private sealed class MarkPool
        {
            private readonly Transform _parent;
            private readonly Mark[] _marks;
            private readonly Material _material, _wheel, _fallbackMaterial, _fallbackWheel;
            private readonly bool _fallback;
            private readonly int _groundMask;
            private readonly MaterialPropertyBlock _properties = new();
            private int _write;
            public int Count { get; private set; }
            public int Allocated { get; private set; }

            private sealed class Mark
            {
                public GameObject Root;
                public DecalProjector Projector;
                public MeshRenderer Renderer;
                public float Born, Life, Strength, Alpha = -1f;
                public bool Used, NeedsSurfaceRefresh;
                public Mesh Mesh;
                public Vector3[] Vertices, Normals;
                public float Width, Length;
            }

            public MarkPool(Transform parent, int capacity, Material material, bool fallback, Material wheel = null)
            {
                _parent = parent; _marks = new Mark[capacity]; _material = material; _wheel = wheel;
                _fallback = fallback;
                if (fallback)
                {
                    _groundMask = LayerMask.GetMask("Ground");
                    _fallbackMaterial = Resources.Load<Material>(ResourcePath + material.name + "Fallback");
                    if (wheel) _fallbackWheel = Resources.Load<Material>(ResourcePath + wheel.name + "Fallback");
                }
            }

            private Mark Create()
            {
                var root = new GameObject("Pooled surface mark") { hideFlags = HideFlags.DontSave };
                root.transform.SetParent(_parent, false);
                root.SetActive(false);
                var mark = new Mark { Root = root };
                if (!_fallback)
                {
                    mark.Projector = root.AddComponent<DecalProjector>();
                    mark.Projector.material = _material;
                    mark.Projector.drawDistance = DrawDistance;
                    mark.Projector.fadeScale = .8f;
                    mark.Projector.startAngleFade = 22f;
                    mark.Projector.endAngleFade = 65f;
                    mark.Projector.renderingLayerMask = ReceiverMask;
                    mark.Projector.pivot = Vector3.zero;
                }
                else
                {
                    // Mesh-альтернатива для старих мобільних графічних API, без додаткового render pass.
                    // Воронка повторює деформовану сітку: 5×5 вузлів, слід — чотири кути.
                    int side = _material.name == "Crater" ? 5 : 2;
                    mark.Vertices = new Vector3[side*side];
                    mark.Normals = new Vector3[side*side];
                    var uv = new Vector2[side*side];
                    var indices = new int[(side-1)*(side-1)*6];
                    for (int y=0;y<side;y++) for(int x=0;x<side;x++)
                    {
                        int a=y*side+x;
                        uv[a]=new Vector2((float)x/(side-1),(float)y/(side-1));
                        if(x==side-1||y==side-1)continue;
                        int i=(y*(side-1)+x)*6;
                        indices[i]=a;indices[i+1]=a+side;indices[i+2]=a+1;
                        indices[i+3]=a+1;indices[i+4]=a+side;indices[i+5]=a+side+1;
                    }
                    mark.Mesh=new Mesh { name="Conforming surface decal" };
                    mark.Mesh.MarkDynamic();
                    mark.Mesh.vertices=mark.Vertices;
                    mark.Mesh.uv=uv;mark.Mesh.triangles=indices;
                    root.AddComponent<MeshFilter>().sharedMesh=mark.Mesh;
                    mark.Renderer=root.AddComponent<MeshRenderer>();
                    mark.Renderer.shadowCastingMode=ShadowCastingMode.Off;
                    mark.Renderer.receiveShadows=false;
                }
                Allocated++;
                return mark;
            }

            public void Place(Vector3 point, Vector3 normal, Vector3 tangent, float width, float length,
                float depth, float life, bool wheel, float strength)
            {
                if (_fallback && !_fallbackMaterial) return;
                int slot = _write;
                _write = (_write + 1) % _marks.Length;
                Mark mark = _marks[slot] ??= Create();
                if (!mark.Used) Count++;
                mark.Used = true; mark.Born = Time.time; mark.Life = life; mark.Strength = strength;
                tangent = Vector3.ProjectOnPlane(tangent, normal);
                if (tangent.sqrMagnitude < .001f) tangent = Vector3.ProjectOnPlane(Vector3.forward, normal);
                mark.Root.transform.SetPositionAndRotation(point, Quaternion.LookRotation(-normal, tangent));
                if (mark.Projector)
                {
                    var material = wheel && _wheel ? _wheel : _material;
                    if (mark.Projector.material != material) mark.Projector.material = material;
                    var size = new Vector3(width, length, depth);
                    if (mark.Projector.size != size) mark.Projector.size = size;
                }
                else
                {
                    mark.Renderer.sharedMaterial = wheel && _fallbackWheel ? _fallbackWheel : _fallbackMaterial;
                    mark.Width=width;mark.Length=length;
                    Conform(mark);
                    mark.NeedsSurfaceRefresh=mark.Vertices.Length>4;
                }
                SetAlpha(mark, strength);
                mark.Root.SetActive(true);
            }

            private void Conform(Mark mark)
            {
                var tr=mark.Root.transform;
                int side=Mathf.RoundToInt(Mathf.Sqrt(mark.Vertices.Length));
                for(int y=0;y<side;y++) for(int x=0;x<side;x++)
                {
                    int a=y*side+x;
                    Vector3 local=new Vector3(((float)x/(side-1)-.5f)*mark.Width,
                        ((float)y/(side-1)-.5f)*mark.Length,0);
                    Vector3 world=tr.TransformPoint(local);
                    if(Physics.Raycast(world+Vector3.up*7f,Vector3.down,out var hit,15f,_groundMask,QueryTriggerInteraction.Ignore))
                    {
                        float lift=FieldEffects.IsPaved(hit.point)?.065f:.025f;
                        mark.Vertices[a]=tr.InverseTransformPoint(hit.point+hit.normal*lift);
                        mark.Normals[a]=tr.InverseTransformDirection(hit.normal);
                    }
                    else {mark.Vertices[a]=local;mark.Normals[a]=Vector3.back;}
                }
                mark.Mesh.vertices=mark.Vertices;mark.Mesh.normals=mark.Normals;
                mark.Mesh.RecalculateTangents();mark.Mesh.RecalculateBounds();
            }

            private void SetAlpha(Mark mark, float alpha)
            {
                // Навіть незмінений fadeFactor викликає OnValidate проєктора в URP.
                if (Mathf.Approximately(mark.Alpha, alpha)) return;
                mark.Alpha = alpha;
                if (mark.Projector) mark.Projector.fadeFactor = alpha;
                else
                {
                    _properties.SetColor("_BaseColor", new Color(1, 1, 1, alpha));
                    mark.Renderer.SetPropertyBlock(_properties);
                }
            }

            public void Fade(float now, UnityEngine.Camera view)
            {
                foreach (Mark mark in _marks)
                {
                    if (mark == null || !mark.Used) continue;
                    float t = (now - mark.Born) / mark.Life;
                    if (t >= 1f)
                    {
                        mark.Used = false; Count--; mark.Root.SetActive(false); continue;
                    }
                    Vector3 point = mark.Root.transform.position;
                    bool visible = Visible(point) && (!_fallback || !view ||
                        (point - view.transform.position).sqrMagnitude < DrawDistance * DrawDistance);
                    if (mark.Root.activeSelf != visible) mark.Root.SetActive(visible);
                    if (!visible) continue;
                    if (mark.NeedsSurfaceRefresh && now-mark.Born>=.65f)
                    { Conform(mark); mark.NeedsSurfaceRefresh=false; }
                    float alpha = (1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.68f, 1, t))) * mark.Strength;
                    if (_fallback && view)
                    {
                        float dist = Vector3.Distance(point, view.transform.position);
                        alpha *= 1f - Mathf.InverseLerp(DrawDistance * .8f, DrawDistance, dist);
                    }
                    SetAlpha(mark, alpha);
                }
            }

            public void Dispose()
            {
                foreach (Mark mark in _marks)
                    if (mark != null && mark.Mesh) Object.Destroy(mark.Mesh);
            }

            public void Clear()
            {
                foreach (Mark mark in _marks)
                    if (mark != null && mark.Used) { mark.Used = false; mark.Root.SetActive(false); }
                Count = 0; _write = 0;
            }
        }
    }
}
