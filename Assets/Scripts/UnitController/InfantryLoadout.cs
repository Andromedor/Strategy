using System;
using Strategy.Core;
using Strategy.Data;
using UnityEngine;

namespace Strategy.Units
{
    [DisallowMultipleComponent]
    public sealed class InfantryLoadout : MonoBehaviour
    {
        [SerializeField] private UnitCombat _combat;
        [SerializeField] private NavMeshVehicleMotor _motor;
        [SerializeField] private InfantryWeapon _held;
        [SerializeField] private Transform _pivot, _muzzle;
        [SerializeField, Range(0,1)] private float _woundThreshold = .45f;
        [SerializeField, Range(0,1)] private float _staggerThreshold = .35f;
        [SerializeField, Min(.1f)] private float _reach = 1.8f;
        private InfantryWeapon _requested;
        private float _recoverAt;
        public InfantryWeapon Held => _held;
        public bool Wounded => _combat.NormalizedHealth <= _woundThreshold;
        public bool Staggered => Time.time < _recoverAt;
        public float RecoveryRemaining => Mathf.Max(0f, _recoverAt - Time.time);
        public float ImmobilizationRemaining => Mathf.Max(0f, _motor.ImmobilizedUntil - Time.time);
        public event Action Changed;
        public event Action<bool> Hit;

        private void OnEnable()
        {
            _combat.Damaged += OnHit;
            _combat.HealthChanged += RefreshMobility;
            EventManager.OnUnitMoveCommand += OnMove;
            RefreshMobility(_combat);
        }

        private void OnDisable()
        {
            _combat.Damaged -= OnHit;
            _combat.HealthChanged -= RefreshMobility;
            EventManager.OnUnitMoveCommand -= OnMove;
        }

        private void RefreshMobility(UnitCombat unit) => _motor.Mobility = Wounded ? .62f : 1;

        private void OnHit(float amount)
        {
            float fraction = amount / _combat.MaxHealth;
            bool fell = fraction >= _staggerThreshold;
            bool newWound = Wounded && _combat.NormalizedHealth + fraction > _woundThreshold;
            if (fell || newWound || _combat.IsDead)
            {
                _recoverAt = Time.time + (fell ? 1.35f : .65f);
                if (fell) _motor.ImmobilizedUntil = _recoverAt;
                Drop();
            }
            Hit?.Invoke(fell);
        }

        public void Drop()
        {
            _requested = null;
            if (_held == null) return;
            var previous = _held;
            _held = null;
            previous.Place(transform.position + transform.right * .84f,
                transform.rotation * Quaternion.Euler(0, 38, 90), true);
            Changed?.Invoke();
        }

        private void OnMove(GameObject unit, Vector3 destination)
        {
            if (unit == gameObject) _requested = InfantryWeapon.Nearest(destination, 1.25f);
        }

        internal void RequestPickup(InfantryWeapon item) => _requested = item;

        public void CancelPickup() => _requested = null;

        public void RestoreRecovery(float recoverySeconds, float immobilizationSeconds)
        {
            _recoverAt = Time.time + Mathf.Max(0f, recoverySeconds);
            _motor.ImmobilizedUntil = Time.time + Mathf.Max(0f, immobilizationSeconds);
        }

        internal void CheckPickup()
        {
            if (_combat.IsDead || Staggered) return;
            if (_requested != null && !_requested.IsDropped) _requested = null;
            var item = _requested;
            if (item == null && _held == null) item = InfantryWeapon.Nearest(transform.position, _reach);
            TryPickup(item);
        }

        public bool TryPickup(InfantryWeapon item)
        {
            if (_combat.IsDead || Staggered || item == null || !item.IsDropped ||
                (_combat.Squad != null && !_combat.Squad.Equipment.Compatible(_combat, item.Profile)) ||
                (item.LandingPoint - transform.position).sqrMagnitude > _reach * _reach) return false;
            // Спершу вилучаємо предмет із доступних. Заміна не створює другу копію зброї.
            item.MountOn(_pivot);
            Drop();
            Equip(item);
            return true;
        }

        private void Equip(InfantryWeapon weapon)
        {
            _held = weapon;
            if (_held != null) _muzzle.localPosition = _held.Muzzle;
            Changed?.Invoke();
        }

        public static InfantryWeapon CreateWeapon(UnitData profile)
        {
            if (profile == null || profile.Prefab == null ||
                !profile.Prefab.TryGetComponent(out InfantryLoadout source)) return null;
            return Instantiate(source.Held);
        }

        public void Restore(UnitData profile)
        {
            if (_held != null && _held.Profile == profile) return;
            if (_held != null)
            {
                _held.gameObject.SetActive(false);
                Destroy(_held.gameObject);
            }
            var replacement = CreateWeapon(profile);
            if (replacement != null) replacement.MountOn(_pivot);
            Equip(replacement);
        }
    }
}
