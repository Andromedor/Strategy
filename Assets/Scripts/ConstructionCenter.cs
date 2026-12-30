using System.Collections.Generic;
using UnityEngine;

using Strategy.Core;
using Strategy.Buildings;
using Strategy.Data;
using Strategy.Maps;
using Strategy.Units;
using Strategy.UI;
namespace Strategy.Buildings
{
    /// <summary>
    /// Визначає кругову зону будівництва, де гравець може розміщувати будівлі.
    /// Реєструє себе у статичному списку, щоб BuildingPlacementManager міг опитувати всі активні центри.
    /// </summary>
    public class ConstructionCenter: MonoBehaviour
    {
        public static readonly List<ConstructionCenter> All = new();

        [Header("Build Area")]
        [SerializeField] private float _buildRadius = 25f;
        // Радіус, у межах якого дозволено будівництво.

        [SerializeField] private GameObject _buildAreaVisual;
        // Візуальний круг/диск зони будівництва.

        private Mesh _originalBuildAreaMesh;
        private Mesh _clippedBuildAreaMesh;
        private MeshFilter _buildAreaMeshFilter;

        public Vector3 Position => transform.position;
        public float BuildRadius => _buildRadius;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            All.Clear();
        }

        private void OnEnable()
        {
            if (!All.Contains(this))
                All.Add(this);

            HideBuildArea();
            EventManager.RaiseConstructionCentersChanged();
        }

        private void OnDisable()
        {
            All.Remove(this);
            EventManager.RaiseConstructionCentersChanged();
        }

        private void Awake()
        {
            UpdateBuildAreaVisualSize();
            HideBuildArea();
        }

        /// <summary>Повертає true, якщо вказана світова позиція знаходиться в межах радіуса будівництва центру.</summary>
        public bool IsInsideBuildArea(Vector3 position)
        {
            float distanceSqr = (position - transform.position).sqrMagnitude;
            return distanceSqr <= _buildRadius * _buildRadius;
        }

        /// <summary>
        /// Визначає команду, якій належить зона будівництва.
        /// Основна база має TeamComponent, а додаткова зона аванпоста бере власника з Outpost.
        /// </summary>
        public bool TryGetOwningTeam(out TeamType team)
        {
            TeamComponent teamComponent = GetComponentInParent<TeamComponent>();
            if (teamComponent != null && teamComponent.Team != TeamType.Neutral)
            {
                team = teamComponent.Team;
                return true;
            }

            Outpost outpost = GetComponentInParent<Outpost>();
            if (outpost != null &&
                outpost.Owner.HasValue &&
                outpost.Owner.Value != TeamType.Neutral)
            {
                team = outpost.Owner.Value;
                return true;
            }

            team = TeamType.Neutral;
            return false;
        }

        public bool BelongsToTeam(TeamType team)
        {
            return team != TeamType.Neutral &&
                   TryGetOwningTeam(out TeamType owner) &&
                   owner == team;
        }

        /// <summary>Масштабує візуальний диск зони будівництва відповідно до _buildRadius, щоб відображений оверлей збігався з реальною зоною.</summary>
        private void UpdateBuildAreaVisualSize()
        {
            if (_buildAreaVisual == null)
                return;

            float scale = (_buildRadius * 2f) / 10f;
            _buildAreaVisual.transform.localScale = new Vector3(scale, 1f, scale);
        }

        public void ShowBuildArea()
        {
            SetBuildAreaVisualVisible(ClipBuildAreaVisual());
        }

        private void OnDestroy()
        {
            if (_clippedBuildAreaMesh)
                Destroy(_clippedBuildAreaMesh);
        }

        // Обрізаємо існуючу плоску зону по видимій межі карти, не змінюючи радіус будівництва.
        // Сітка окремо відкидає повністю або частково зовнішні клітинки.
        private bool ClipBuildAreaVisual()
        {
            if (!_buildAreaVisual || !PlayableMapBounds.TryGetBounds(out Bounds map))
                return true;

            if (!_buildAreaMeshFilter)
            {
                _buildAreaMeshFilter = _buildAreaVisual.GetComponent<MeshFilter>();
                if (!_buildAreaMeshFilter)
                    return true;
                _originalBuildAreaMesh = _buildAreaMeshFilter.sharedMesh;
            }

            if (!_originalBuildAreaMesh)
                return true;

            Transform visual = _buildAreaMeshFilter.transform;
            Bounds source = _originalBuildAreaMesh.bounds;
            float y = source.center.y;
            var polygon = new List<Vector3>(8)
            {
                visual.TransformPoint(new Vector3(source.min.x, y, source.min.z)),
                visual.TransformPoint(new Vector3(source.min.x, y, source.max.z)),
                visual.TransformPoint(new Vector3(source.max.x, y, source.max.z)),
                visual.TransformPoint(new Vector3(source.max.x, y, source.min.z))
            };

            bool needsClipping = false;
            foreach (Vector3 corner in polygon)
            {
                if (corner.x < map.min.x || corner.x > map.max.x ||
                    corner.z < map.min.z || corner.z > map.max.z)
                {
                    needsClipping = true;
                    break;
                }
            }

            if (!needsClipping)
            {
                _buildAreaMeshFilter.sharedMesh = _originalBuildAreaMesh;
                return true;
            }

            ClipPolygon(polygon, 0, map.min.x, true);
            ClipPolygon(polygon, 0, map.max.x, false);
            ClipPolygon(polygon, 2, map.min.z, true);
            ClipPolygon(polygon, 2, map.max.z, false);
            if (polygon.Count < 3)
                return false;

            var vertices = new Vector3[polygon.Count];
            var uv = new Vector2[polygon.Count];
            var triangles = new int[(polygon.Count - 2) * 3];
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector3 local = visual.InverseTransformPoint(polygon[i]);
                vertices[i] = local;
                uv[i] = new Vector2(Mathf.InverseLerp(source.min.x, source.max.x, local.x),
                    Mathf.InverseLerp(source.min.z, source.max.z, local.z));
                if (i >= 2)
                {
                    int offset = (i - 2) * 3;
                    triangles[offset] = 0;
                    triangles[offset + 1] = i - 1;
                    triangles[offset + 2] = i;
                }
            }

            if (!_clippedBuildAreaMesh)
                _clippedBuildAreaMesh = new Mesh { name = "Playable build area" };
            _clippedBuildAreaMesh.Clear();
            _clippedBuildAreaMesh.vertices = vertices;
            _clippedBuildAreaMesh.uv = uv;
            _clippedBuildAreaMesh.triangles = triangles;
            _clippedBuildAreaMesh.RecalculateNormals();
            _clippedBuildAreaMesh.RecalculateBounds();
            _buildAreaMeshFilter.sharedMesh = _clippedBuildAreaMesh;
            return true;
        }

        private static void ClipPolygon(List<Vector3> polygon, int axis, float limit, bool keepGreater)
        {
            if (polygon.Count == 0)
                return;

            var output = new List<Vector3>(8);
            Vector3 previous = polygon[polygon.Count - 1];
            bool previousInside = keepGreater ? previous[axis] >= limit : previous[axis] <= limit;
            foreach (Vector3 current in polygon)
            {
                bool inside = keepGreater ? current[axis] >= limit : current[axis] <= limit;
                if (inside != previousInside)
                {
                    float t = (limit - previous[axis]) / (current[axis] - previous[axis]);
                    Vector3 intersection = Vector3.LerpUnclamped(previous, current, t);
                    intersection[axis] = limit;
                    output.Add(intersection);
                }
                if (inside)
                    output.Add(current);
                previous = current;
                previousInside = inside;
            }

            polygon.Clear();
            polygon.AddRange(output);
        }

        public void HideBuildArea()
        {
            SetBuildAreaVisualVisible(false);
        }

        /// <summary>Перемикає видимість візуалу зони будівництва, активуючи/деактивуючи GameObject або перемикаючи його Renderer, якщо він є коренем.</summary>
        private void SetBuildAreaVisualVisible(bool visible)
        {
            if (_buildAreaVisual == null)
                return;

            if (_buildAreaVisual == gameObject)
            {
                Renderer visualRenderer = _buildAreaVisual.GetComponent<Renderer>();

                if (visualRenderer != null)
                    visualRenderer.enabled = visible;

                return;
            }

            _buildAreaVisual.SetActive(visible);
        }
    }
}
