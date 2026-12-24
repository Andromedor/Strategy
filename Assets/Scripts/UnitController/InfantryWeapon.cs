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
        private static readonly List<InfantryWeapon> Ground = new();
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
        private static void Clear() => Ground.Clear();

        public static InfantryWeapon Nearest(Vector3 point, float radius)
        {
            InfantryWeapon best = null;
            float distance = radius * radius;
            foreach (var item in Ground)
            {
                float sqr = (item.LandingPoint - point).sqrMagnitude;
                if (sqr > distance) continue;
                best = item;
                distance = sqr;
            }
            return best;
        }

        public void Place(Vector3 point, Quaternion rotation, bool falling)
        {
            if (IsDropped) return;
            IsDropped = true;
            Ground.Add(this);
            transform.SetParent(null, true);
            _rotation = rotation;
            _start = transform.position;
            // Опорна точка розташована в центрі моделі навіть у довгої глефи.
            LandingPoint = point;
            if (falling && UnityEngine.AI.NavMesh.SamplePosition(point, out var ground, .95f,
                    UnityEngine.AI.NavMesh.AllAreas))
                LandingPoint = ground.position;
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
            if (IsDropped) Ground.Remove(this);
            IsDropped = false;
            _marker.gameObject.SetActive(false);
            enabled = false;
            transform.SetParent(pivot, false);
            transform.SetLocalPositionAndRotation(_mount, Quaternion.identity);
            gameObject.layer = pivot.gameObject.layer;
        }

        private void OnDestroy()
        {
            if (IsDropped) Ground.Remove(this);
        }
    }
}
