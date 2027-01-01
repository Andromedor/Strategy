using UnityEngine;
using UnityEngine.AI;

namespace Strategy.Presentation
{
    /// <summary>Кільце вибору створюється і оновлюється тільки для виділеного юніта.</summary>
    internal sealed class TerrainSelectionRing : MonoBehaviour
    {
        private const int Segments = 32;

        private static readonly Color MarkerColor = new(0.18f, 0.95f, 0.72f, 0.95f);
        private readonly Vector3[] _points = new Vector3[Segments];
        private Transform _owner;
        private LineRenderer _line;
        private UnityEngine.Camera _camera;
        private float _radius, _offset, _nextProjection;
        private Vector3 _lastProjection;
        private bool _hasProjection;

        internal static TerrainSelectionRing Create(Transform owner)
        {
            if (!TacticalMarkerProjection.Material) return null;
            var marker = new GameObject("Tactical Selection Ring") { layer = LayerMask.NameToLayer("Ignore Raycast") };
            marker.transform.SetParent(owner, false);
            var ring = marker.AddComponent<TerrainSelectionRing>();
            ring.Initialize(owner);
            return ring;
        }

        private void Initialize(Transform owner)
        {
            _owner = owner;
            var agent = owner.GetComponent<NavMeshAgent>();
            _radius = agent ? Mathf.Max(.4f, agent.radius * 1.15f) : .6f;
            _offset = Mathf.Clamp(_radius * .045f, .035f, .12f);
            _line = gameObject.AddComponent<LineRenderer>();
            _line.useWorldSpace = false;
            _line.loop = true;
            _line.positionCount = Segments;
            _line.widthMultiplier = Mathf.Clamp(_radius * .11f, .055f, .16f);
            _line.numCornerVertices = 2;
            TacticalMarkerProjection.Configure(_line, MarkerColor, false);
            // Напрям лінії паралельний рельєфу, а не нахиленій моделі юніта.
            transform.SetPositionAndRotation(_owner.position, Quaternion.Euler(90f, 0f, 0f));
            if (!Reproject(true)) SetPoints(false);
        }

        private void OnEnable()
        {
            _hasProjection = false;
            if (_line) _line.enabled = true;
        }

        private void OnDisable()
        {
            if (_line) _line.enabled = false;
        }

        private void LateUpdate()
        {
            if (!_owner || !_line) return;
            transform.SetPositionAndRotation(_owner.position, Quaternion.Euler(90f, 0f, 0f));
            if (!_camera) _camera = UnityEngine.Camera.main;
            if (_camera)
            {
                Vector3 viewport = _camera.WorldToViewportPoint(_owner.position);
                bool inView = viewport.z > 0 && viewport.x >= -.1f && viewport.x <= 1.1f &&
                    viewport.y >= -.1f && viewport.y <= 1.1f;
                _line.enabled = inView;
                if (!inView) { _hasProjection = false; return; }
            }
            Reproject(false);
        }

        private bool Reproject(bool force)
        {
            Vector3 center = _owner.position;
            // Плавне переміщення дає Transform, висоти уточнюються до 10 разів/с.
            if (!force && _hasProjection && Time.unscaledTime < _nextProjection) return true;
            if (!force && _hasProjection && (center - _lastProjection).sqrMagnitude < .01f &&
                Time.unscaledTime < _nextProjection + .25f) return true;
            if (!TacticalMarkerProjection.TryReserveSamples(Segments, true)) return false;
            _nextProjection = Time.unscaledTime + .1f;
            _lastProjection = center;
            _hasProjection = true;
            SetPoints(true);
            return true;
        }

        private void SetPoints(bool project)
        {
            Vector3 center = _owner.position;
            for (int i = 0; i < Segments; i++)
            {
                float angle = i * Mathf.PI * 2f / Segments;
                var world = center + new Vector3(Mathf.Cos(angle) * _radius, 0, Mathf.Sin(angle) * _radius);
                _points[i] = transform.InverseTransformPoint(project ? TacticalMarkerProjection.Project(world, _offset) :
                    world + Vector3.up * _offset);
            }
            _line.SetPositions(_points);
        }
    }
}
