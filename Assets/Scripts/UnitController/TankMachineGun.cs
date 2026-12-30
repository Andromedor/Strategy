using Strategy.Networking;
using System;
using Strategy.Core;
using Strategy.Data;
using UnityEngine;

namespace Strategy.Units
{
    [DisallowMultipleComponent]
    public sealed class TankMachineGun : MonoBehaviour
    {
        [SerializeField] private MachineGunProfile _profile;
        [SerializeField] private UnitCombat _owner;
        [SerializeField] private Transform _ring;
        [SerializeField] private Transform _barrel;
        [SerializeField] private Transform _muzzle;
        [SerializeField] private LayerMask _cover;
        private float _scanAt;
        private float _fireAt;
        private int _burst;
        private float _heat, _coolUntil, _lastShotAt;
        public float Heat => _heat;
        public float CoolingRemaining => Mathf.Max(0f, _coolUntil - Time.time);
        public bool IsOverheated => CoolingRemaining > 0f;
        private Vector3 _bearing;

        public event Action<Vector3> Fired;
        public UnitCombat Target { get; private set; }

        private void OnEnable()
        {
            _bearing = _ring.forward;
            _scanAt = Time.time;
            _fireAt = Time.time;
            _burst = 0;
            _heat = _coolUntil = 0f;
            _lastShotAt = Time.time;
        }

        internal void RestoreThermalState(float heat, float coolingRemaining)
        {
            _heat = Mathf.Clamp(heat, 0f, _profile.HeatLimit);
            _coolUntil = coolingRemaining > 0f ? Time.time + coolingRemaining : 0f;
            _fireAt = Mathf.Max(Time.time, _coolUntil);
            _lastShotAt = Time.time;
        }

        private void UpdateHeat(float deltaTime)
        {
            if (_coolUntil > 0f)
            {
                if (IsOverheated) return;
                _coolUntil = 0f;
                _heat = 0f;
            }
            if (Time.time - _lastShotAt > .3f)
                _heat = Mathf.Max(0f, _heat - _profile.IdleCoolingRate * deltaTime);
        }

        private void RegisterShot()
        {
            _lastShotAt = Time.time;
            _heat = Mathf.Min(_profile.HeatLimit, _heat + 1f);
            if (_heat >= _profile.HeatLimit)
            {
                _coolUntil = Time.time + _profile.CoolingDuration;
                _fireAt = _coolUntil;
                _burst = 0;
                return;
            }
            if (++_burst >= _profile.BurstSize)
            {
                _burst = 0;
                _fireAt = Time.time + _profile.BurstPause;
            }
            else _fireAt = Time.time + _profile.ShotInterval;
        }

        private void OnDisable() => Target = null;

        private void LateUpdate()
        {
            if (!NetworkSessionService.SimulationAllowed) return;
            if (Time.deltaTime <= 0f) return;
            if (_owner == null || !_owner.isActiveAndEnabled || _owner.IsDead)
            {
                Target = null;
                return;
            }

            UpdateHeat(Time.deltaTime);
            if (Time.time >= _scanAt)
            {
                _scanAt = Time.time + .2f;
                UnitCombat primary = _owner.AimTarget != null
                    ? _owner.AimTarget.GetComponentInParent<UnitCombat>() : null;
                if (Eligible(primary) && Visible(primary)) Target = primary;
                else if (!Eligible(Target) || !Visible(Target)) Target = Acquire();
            }
            if (!Eligible(Target))
            {
                Target = null;
                Park();
                return;
            }
            Vector3 point = AimPoint(Target);
            if (!Track(point) || IsOverheated || Time.time < _fireAt) return;
            if (!Visible(Target))
            {
                Target = null;
                return;
            }
            bool landed = Target.TakeCoverShot(_profile.Damage, UnityEngine.Random.value);
            Fired?.Invoke(landed ? point : point + Vector3.right * .75f);
            RegisterShot();
        }

        private bool Eligible(UnitCombat other) => other != null && other.isActiveAndEnabled &&
            other.UnitData != null && other.UnitData.IsInfantry && !other.IsDead &&
            TeamRelations.AreHostile(_owner.Team, other.Team) &&
            (other.transform.position - transform.position).sqrMagnitude <= _profile.Range * _profile.Range;

        private static Vector3 AimPoint(UnitCombat target) =>
            target.transform.TransformPoint(new Vector3(0, 1.15f, 0));

        private bool Visible(UnitCombat other)
        {
            Vector3 point = AimPoint(other);
            Vector3 local = _ring.parent.InverseTransformDirection(point - _barrel.position);
            float pitch = Vector3.Angle(Vector3.up, local) - 90f;
            return pitch >= -_profile.Elevation && pitch <= _profile.Depression &&
                !Physics.Linecast(_barrel.position, point, _cover, QueryTriggerInteraction.Ignore);
        }

        private UnitCombat Acquire()
        {
            float best = float.PositiveInfinity;
            UnitCombat nearest = null;
            foreach (var unit in UnitCombat.All)
            {
                if (!Eligible(unit)) continue;
                float distance = (unit.transform.position - transform.position).sqrMagnitude;
                if (distance >= best || !Visible(unit)) continue;
                nearest = unit;
                best = distance;
            }
            return nearest;
        }

        private bool Track(Vector3 point)
        {
            // Зберігаємо напрям у світових координатах, щоб рух башти не збивав приціл.
            Vector3 up = _ring.parent.up;
            Vector3 delta = point - _barrel.position;
            Vector3 goal = Vector3.ProjectOnPlane(delta, up);
            if (goal.sqrMagnitude < .001f) return false;
            Vector3 current = Vector3.ProjectOnPlane(_bearing, up);
            float arc = Vector3.SignedAngle(current, goal, up);
            float step = _profile.TraverseSpeed * Time.deltaTime;
            _bearing = Quaternion.AngleAxis(Mathf.Clamp(arc, -step, step), up) * current.normalized;
            _ring.rotation = Quaternion.LookRotation(_bearing, up);
            float pitch = Mathf.Clamp(Vector3.Angle(up, delta) - 90f, -_profile.Elevation, _profile.Depression);
            _barrel.localRotation = Quaternion.RotateTowards(_barrel.localRotation,
                Quaternion.Euler(pitch, 0, 0), _profile.ElevationSpeed * Time.deltaTime);
            return Vector3.Angle(_muzzle.forward, delta) <= 2.5f;
        }

        private void Park()
        {
            _ring.localRotation = Quaternion.RotateTowards(_ring.localRotation, Quaternion.identity,
                _profile.TraverseSpeed * Time.deltaTime);
            _barrel.localRotation = Quaternion.RotateTowards(_barrel.localRotation, Quaternion.identity,
                _profile.ElevationSpeed * Time.deltaTime);
            _bearing = _ring.forward;
        }
    }
}
