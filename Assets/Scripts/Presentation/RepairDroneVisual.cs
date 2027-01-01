using Strategy.Buildings;
using Strategy.Core;
using Strategy.Maps;
using UnityEngine;
using UnityEngine.Rendering;

namespace Strategy.Presentation
{
    // Purely visual repair helper. The paid repair simulation remains authoritative.
    [DisallowMultipleComponent]
    public sealed class RepairDroneVisual : MonoBehaviour
    {
        private PaidRepair _repair;
        private BuildingHealth _health;
        private Transform _drone;
        private LineRenderer _weld;
        private ParticleSystem _sparks;
        private Bounds _bounds;
        private float _flight, _orbit;
        private static Material _body, _pods, _glow;
        public bool IsDeployed => _drone && _drone.gameObject.activeSelf;

        public static void Activate(GameObject building, PaidRepair repair)
        {
            if (!building || !building.TryGetComponent(out BuildingHealth health)) return;
            var visual = building.GetComponent<RepairDroneVisual>() ?? building.AddComponent<RepairDroneVisual>();
            visual._repair = repair;
            visual._health = health;
            visual.enabled = true;
        }

        private void CreateModel()
        {
            _bounds = new Bounds(transform.position + Vector3.up, Vector3.one * 2f);
            bool found = false;
            foreach (var mesh in GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!mesh.enabled || mesh.bounds.size.sqrMagnitude < .01f) continue;
                if (!found) { _bounds = mesh.bounds; found = true; }
                else _bounds.Encapsulate(mesh.bounds);
            }
            _bounds.center -= transform.position;
            var root = new GameObject("Repair Drone (visual only)");
            _drone = root.transform;
            _drone.SetParent(transform, true);
            _drone.position = transform.position;
            root.layer = 2;
            EnsureMaterials();
            Part(PrimitiveType.Cube, "Hull", Vector3.zero, new Vector3(.77f, .23f, .56f), _body);
            Part(PrimitiveType.Cube, "Roof module", new Vector3(0,.17f,-.04f), new Vector3(.46f,.14f,.41f), _pods);
            Part(PrimitiveType.Cube, "Wing", Vector3.zero, new Vector3(1.30f,.11f,.25f), _body);
            for (int side = -1; side <= 1; side += 2)
            {
                Part(PrimitiveType.Cylinder, "Hover pod", new Vector3(side*.56f,0,0), new Vector3(.41f,.095f,.54f), _pods);
                Part(PrimitiveType.Cylinder, "Hover light", new Vector3(side*.56f,-.11f,0), new Vector3(.29f,.024f,.36f), _glow);
            }
            Part(PrimitiveType.Cube, "Weld tool", new Vector3(0,-.19f,.29f), new Vector3(.12f,.21f,.20f), _pods);
            Part(PrimitiveType.Cube, "Status light", new Vector3(0,.11f,.29f), new Vector3(.24f,.065f,.075f), _glow);
            _weld = root.AddComponent<LineRenderer>();
            _weld.sharedMaterial = _glow; _weld.useWorldSpace = true; _weld.positionCount = 2;
            _weld.startWidth = .035f; _weld.endWidth = .014f;
            _weld.shadowCastingMode = ShadowCastingMode.Off; _weld.receiveShadows = false;
            var sparkRoot = new GameObject("Welding sparks");
            sparkRoot.transform.SetParent(_drone, false); sparkRoot.layer = 2;
            _sparks = sparkRoot.AddComponent<ParticleSystem>();
            _sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _sparks.main; main.loop = true; main.playOnAwake = false;
            main.maxParticles = 12; main.startLifetime = new ParticleSystem.MinMaxCurve(.12f,.33f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.5f,2f); main.startSize = new ParticleSystem.MinMaxCurve(.035f,.075f);
            main.startColor = new Color(1f,.68f,.20f); main.gravityModifier = .4f; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = _sparks.emission; emission.rateOverTime = 23f;
            var shape = _sparks.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = .04f;
            var sr = _sparks.GetComponent<ParticleSystemRenderer>(); sr.sharedMaterial = _glow; sr.shadowCastingMode = ShadowCastingMode.Off;
            _weld.enabled = false;
        }

        private static void EnsureMaterials()
        {
            if (_body && _pods && _glow) return;
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            _body = new Material(lit) { color = new Color(.19f,.31f,.34f), enableInstancing = true, hideFlags = HideFlags.HideAndDontSave };
            _pods = new Material(lit) { color = new Color(.13f,.15f,.17f), enableInstancing = true, hideFlags = HideFlags.HideAndDontSave };
            _glow = new Material(unlit) { color = new Color(.28f,1f,.82f), enableInstancing = true, hideFlags = HideFlags.HideAndDontSave };
            _body.SetFloat("_Metallic", .5f); _body.SetFloat("_Smoothness", .48f);
            _pods.SetFloat("_Metallic", .5f); _pods.SetFloat("_Smoothness", .42f);
        }

        private void Part(PrimitiveType primitive, string label, Vector3 position, Vector3 scale, Material material)
        {
            var part = GameObject.CreatePrimitive(primitive);
            part.name = label; part.layer = 2;
            part.transform.SetParent(_drone, false); part.transform.localPosition = position;
            part.transform.localScale = scale;
            if (part.TryGetComponent(out Collider collider)) { collider.enabled = false; Destroy(collider); }
            var mr = part.GetComponent<MeshRenderer>(); mr.sharedMaterial = material; mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void LateUpdate()
        {
            bool repairing = _repair && _repair.IsRepairing && _health && !_health.IsDead;
            if (!_health || _health.IsDead) { enabled = false; return; }
            if (!_drone && repairing) CreateModel();
            if (!_drone) { enabled = false; return; }
            if (!repairing && _flight <= 0f) { enabled = false; return; }
            _flight = Mathf.MoveTowards(_flight, repairing ? 1f : 0f, Time.deltaTime * 1.8f);
            _orbit += (repairing ? .85f : 0f) * Time.deltaTime;
            Vector3 center = transform.position + _bounds.center;
            float x = Mathf.Clamp(_bounds.extents.x,.5f,7f), z = Mathf.Clamp(_bounds.extents.z,.5f,7f);
            float roof = center.y + _bounds.extents.y;
            Vector3 launch = new Vector3(center.x, roof-.1f, center.z);
            Vector3 point = new Vector3(center.x + Mathf.Cos(_orbit)*x*.82f, roof-.18f, center.z + Mathf.Sin(_orbit)*z*.82f);
            Vector3 hover = point + new Vector3(Mathf.Cos(_orbit)*.5f, .85f+Mathf.Sin(Time.time*5f)*.08f, Mathf.Sin(_orbit)*.5f);
            _drone.position = Vector3.Lerp(launch, hover, Mathf.SmoothStep(0f,1f,_flight));
            Vector3 look = point - _drone.position; look.y = 0f;
            if (look.sqrMagnitude > .0001f) _drone.rotation = Quaternion.LookRotation(look);
            bool visible = _flight > 0f && FogOfWar.CanSee(LocalPlayerContext.LocalTeam, center) &&
                FogOfWar.CanSee(LocalPlayerContext.LocalTeam, _drone.position);
            _drone.gameObject.SetActive(visible);
            bool welding = visible && repairing && _flight >= .94f;
            _weld.enabled = welding && Mathf.Repeat(Time.time * 9f, 1f) > .15f;
            if (welding)
            {
                _weld.SetPosition(0, _drone.TransformPoint(new Vector3(0,-.22f,.29f)));
                _weld.SetPosition(1, point); _sparks.transform.position = point;
                if (!_sparks.isPlaying) _sparks.Play();
            }
            else if (_sparks.isPlaying) _sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (!repairing && _flight <= 0f) enabled = false;
        }

        private void OnDisable()
        {
            _flight = 0f;
            if (_drone) _drone.gameObject.SetActive(false);
        }
    }
}
