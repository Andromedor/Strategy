using System.Collections.Generic;
using Strategy.Data;
using UnityEngine;

namespace Strategy.Units
{
    public sealed class InfantryWeapon : MonoBehaviour
    {
        [SerializeField] private UnitData _profile;
        [SerializeField] private Transform _leftGrip, _rightGrip, _tip;
        [SerializeField] private Vector3 _mount;
        [SerializeField] private MeshRenderer _model;
        [SerializeField] private Transform _marker;
        private const float CellSize = 4f;
        private static readonly List<InfantryWeapon> Ground = new();
        private static readonly Dictionary<Vector2Int, InfantryWeapon> CellHeads = new();
        private static long _lastDrop;
        private long _dropOrder;
        private int _groundIndex;
        private InfantryWeapon _previous, _next;
        public static IReadOnlyList<InfantryWeapon> Dropped => Ground;
        public UnitData Profile => _profile;
        public Transform LeftGrip => _leftGrip;
        public Transform RightGrip => _rightGrip;
        public Vector3 Muzzle => _mount + _tip.localPosition;
        public Vector3 Mount => _mount;
        public bool IsDropped { get; private set; }
        public Vector3 LandingPoint { get; private set; }
        private Vector3 _start;
        private Quaternion _rotation;
        private float _fall;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Clear()
        {
            Ground.Clear();
            CellHeads.Clear();
            _lastDrop = 0;
        }

        private static Vector2Int Cell(Vector3 point) =>
            new(Mathf.FloorToInt(point.x / CellSize), Mathf.FloorToInt(point.z / CellSize));

        public static InfantryWeapon Nearest(Vector3 point, float radius)
        {
            if (Ground.Count == 0) return null;
            InfantryWeapon best = null;
            float distance = radius * radius;
            Vector3 extent = Vector3.one * Mathf.Abs(radius);
            var min = Cell(point - extent);
            var max = Cell(point + extent);
            // Для малої кількості предметів або великого радіуса дешевше перевірити самі предмети.
            if ((max.x - min.x + 1L) * (max.y - min.y + 1L) >= Ground.Count)
            {
                foreach (var item in Ground) Consider(item);
                return best;
            }
            for (int x = min.x; x <= max.x; x++)
            for (int z = min.y; z <= max.y; z++)
            {
                if (!CellHeads.TryGetValue(new Vector2Int(x, z), out var item)) continue;
                for (; item != null; item = item._next) Consider(item);
            }
            return best;

            void Consider(InfantryWeapon item)
            {
                float sqr = (item.LandingPoint - point).sqrMagnitude;
                if (sqr > distance || (sqr == distance && best != null && item._dropOrder < best._dropOrder)) return;
                best = item;
                distance = sqr;
            }
        }

        private void RegisterDrop()
        {
            IsDropped = true;
            _dropOrder = ++_lastDrop;
            _groundIndex = Ground.Count;
            Ground.Add(this);
            // Посилання в самих предметах дозволяють прибрати порожню клітинку без окремих списків.
            var cell = Cell(LandingPoint);
            if (CellHeads.TryGetValue(cell, out _next)) _next._previous = this;
            CellHeads[cell] = this;
        }

        private void UnregisterDrop()
        {
            if (!IsDropped) return;
            IsDropped = false;
            if (_previous != null) _previous._next = _next;
            else if (_next != null) CellHeads[Cell(LandingPoint)] = _next;
            else CellHeads.Remove(Cell(LandingPoint));
            if (_next != null) _next._previous = _previous;
            _previous = _next = null;

            var last = Ground[^1];
            Ground[_groundIndex] = last;
            last._groundIndex = _groundIndex;
            Ground.RemoveAt(Ground.Count - 1);
        }

        internal static void ClearDroppedForLoad()
        {
            while (Ground.Count > 0)
            {
                var item = Ground[^1];
                item.UnregisterDrop();
                item.gameObject.SetActive(false);
                Destroy(item.gameObject);
            }
        }

        public void Place(Vector3 point, Quaternion rotation, bool falling)
        {
            if (IsDropped) return;
            transform.SetParent(null, true);
            _rotation = rotation;
            _start = transform.position;
            // Опорна точка розташована в центрі моделі навіть у довгої глефи.
            LandingPoint = point;
            if (falling && UnityEngine.AI.NavMesh.SamplePosition(point, out var ground, .95f,
                    UnityEngine.AI.NavMesh.AllAreas))
                LandingPoint = ground.position;
            RegisterDrop();
            _fall = falling ? 0 : 1;
            enabled = falling;
            if (!falling) Settle();
        }

        private void Update()
        {
            if (!IsDropped) return;
            _fall = Mathf.Min(1, _fall + Time.deltaTime * 2);
            if (_fall >= 1) { Settle(); return; }
            transform.rotation = _rotation * Quaternion.Euler(360 * _fall, 0, 0);
            transform.position = Vector3.Lerp(_start, LandingPoint, _fall * _fall)
                                  + Vector3.up * (.32f * Mathf.Sin(_fall * Mathf.PI));
        }

        private void Settle()
        {
            enabled = false;
            transform.SetPositionAndRotation(LandingPoint, _rotation);
            var bounds = _model.bounds;
            transform.position += LandingPoint + Vector3.up * (bounds.extents.y + .035f) - bounds.center;
            _marker.SetPositionAndRotation(LandingPoint + Vector3.up * .04f, Quaternion.identity);
            _marker.gameObject.SetActive(true);
        }

        public Quaternion RestRotation => _rotation;

        internal void MountOn(Transform pivot)
        {
            UnregisterDrop();
            _marker.gameObject.SetActive(false);
            enabled = false;
            transform.SetParent(pivot, false);
            transform.SetLocalPositionAndRotation(_mount, Quaternion.identity);
            gameObject.layer = pivot.gameObject.layer;
        }

        private void OnDestroy() => UnregisterDrop();
    }
}
