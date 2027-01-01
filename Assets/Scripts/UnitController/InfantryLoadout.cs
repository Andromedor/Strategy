using System;
using System.Collections.Generic;
using Strategy.Core;
using Strategy.Buildings;
using Strategy.Data;
using UnityEngine;

namespace Strategy.Units
{
    public enum InfantryPosture { Standing, Crouching, Prone, Crawling }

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
        private readonly List<InfantryWeapon> _ownedDrops = new();
        private InfantryWeapon _secondary, _requested;
        private float _recoverAt, _switchReadyAt, _nextCoverCheck;
        public CoverGrade Cover { get; private set; }
        private float _pressure, _pressureAt, _pressureUpdated;
        public float Suppression => Mathf.Clamp01(_pressure - Mathf.Max(0f, Time.time - Mathf.Max(_pressureUpdated, _pressureAt + 1.5f)) * .25f);
        public float SuppressionRecoveryDelay => Mathf.Max(0f, _pressureAt + 1.5f - Time.time);
        public InfantryPosture Posture { get; private set; }
        internal bool Low => Posture is InfantryPosture.Prone or InfantryPosture.Crawling;
        private float _nextShelter;
        private UnitPathQuery _shelterPath;
        public bool Suppressed => Suppression >= .55f;
        public float PressureMissChance => .25f * Suppression;
        internal void AddPressure(float amount)
        {
            if (_combat.IsDead || amount <= 0f) return;
            _pressure = Mathf.Clamp01(Suppression + amount * (Cover == CoverGrade.None ? 1f : .65f));
            _pressureAt = _pressureUpdated = Time.time;
            RefreshMobility(_combat);
        }

        internal void ApplyNetworkPose(CoverGrade cover, InfantryPosture posture)
        { Cover = cover; Posture = posture; }

        internal void RestorePressure(float amount, float delay)
        {
            _pressure = Mathf.Clamp01(amount);
            _pressureUpdated = Time.time;
            _pressureAt = Time.time + Mathf.Clamp(delay, 0f, 1.5f) - 1.5f;
            RefreshMobility(_combat);
        }
        internal Transform Pivot => _pivot;
        public InfantryWeapon Held => _held;
        public InfantryWeapon Secondary => _secondary;
        internal UnitCombat OwnerCombat => _combat;
        public bool Wounded => _combat.NormalizedHealth <= _woundThreshold;
        public bool Staggered => Time.time < _recoverAt;
        internal bool Switching => Time.time < _switchReadyAt;
        internal float MaximumRange => Mathf.Max(_held != null ? _held.Profile.AttackRange : 0f,
            _secondary != null ? _secondary.Profile.AttackRange : 0f);
        public float RecoveryRemaining => Mathf.Max(0f, _recoverAt - Time.time);
        public float ImmobilizationRemaining => Mathf.Max(0f, _motor.ImmobilizedUntil - Time.time);
        public event Action Changed;
        public event Action PickedUp;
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

        private void OnDestroy() => ClearOwnedDrops();
        private void RefreshMobility(UnitCombat unit)
        {
            var squad = unit.Squad;
            bool moving = _motor.CurrentVelocity.sqrMagnitude > .12f;
            bool fearless = !Staggered && !unit.IsDead && unit.MeleeAdvancePosture;
            bool canLie = !fearless && !Staggered && !unit.IsDead && !_requested &&
                (squad == null || (!squad.Locked && squad.Carrier != unit)) &&
                !(unit.IsAiming && unit.WeaponData && unit.WeaponData.IsMelee) &&
                Cover != CoverGrade.Interior;
            float pressure = Suppression;
            Posture = fearless ? InfantryPosture.Standing : canLie && pressure >= .55f
                ? moving ? InfantryPosture.Crawling : InfantryPosture.Prone
                : !moving && (pressure > .2f || Cover != CoverGrade.None)
                    ? InfantryPosture.Crouching : InfantryPosture.Standing;
            // Придушення для наступаючого ближника все ще враховується, але не змушує повзти.
            _motor.Mobility = (Wounded ? .62f : 1f) *
                (fearless ? Mathf.Lerp(1f, .9f, pressure) : Low ? .24f : Mathf.Lerp(1f, .65f, pressure));
        }

        private void SeekShelter()
        {
            var squad = _combat.Squad;
            if (!Low || Cover != CoverGrade.None || Time.time < _nextShelter || squad == null ||
                squad.Stance != SquadStance.Aggressive ||
                (squad.Order != SquadOrder.Idle && squad.Order != SquadOrder.AttackMove && squad.Order != SquadOrder.Attack)) return;
            var agent = _combat.Navigation;
            if (!agent || !agent.isOnNavMesh || agent.pathPending || agent.hasPath) return;
            _nextShelter = Time.time + 1.6f;
            // Шукаємо лише коротке зміщення від свого місця, без зміни наказу загону.
            var origin = transform.position;
            for (int i = 0; i < 8; i++)
            {
                var candidate = origin + Quaternion.Euler(0, 45 * i, 0) * Vector3.forward * 2.45f;
                if (!UnitPathQuery.Sample(agent, candidate, .65f, out var hit) ||
                    BattlefieldCover.At(hit.position, _combat.Team) is not (CoverGrade.Light or CoverGrade.Heavy) ||
                    agent.Raycast(hit.position, out _)) continue;
                bool occupied = false;
                foreach (var member in squad.Members)
                    if (member && member != _combat && (member.SlotDestination - hit.position).sqrMagnitude < 1f)
                    { occupied = true; break; }
                if (occupied) continue;
                _shelterPath ??= new UnitPathQuery();
                if (!_shelterPath.TrySetPath(agent, hit.position, out var goal)) continue;
                _combat.SlotDestination = goal;
                return;
            }
        }

        private void OnHit(float amount)
        {
            float fraction = amount / _combat.MaxHealth;
            bool fell = fraction >= _staggerThreshold;
            bool newWound = Wounded && _combat.NormalizedHealth + fraction > _woundThreshold;
            if (_combat.IsDead)
            {
                DisposeCarried();
            }
            else if (fell || newWound)
            {
                _recoverAt = Time.time + (fell ? 1.35f : .65f);
                if (fell) _motor.ImmobilizedUntil = _recoverAt;
                Drop();
            }
            Hit?.Invoke(fell);
        }

        internal void Shockwave(Vector3 displacement)
        {
            if (_combat.IsDead) return;
            _recoverAt = Mathf.Max(_recoverAt, Time.time + .9f);
            _motor.ImmobilizedUntil = Mathf.Max(_motor.ImmobilizedUntil, _recoverAt);
            _motor.ApplyDisplacement(displacement);
            Hit?.Invoke(true);
        }

        public void Drop()
        {
            _requested = null;
            if (_held == null) return;
            var previous = _held;
            _held = null;
            previous.SetDropOwner(this);
            previous.Place(transform.position + transform.right * .84f,
                transform.rotation * Quaternion.Euler(0, 38, 90), true);
            var reserve = _secondary;
            _secondary = null;
            Equip(reserve);
        }

        internal void TrackDrop(InfantryWeapon item) => _ownedDrops.Add(item);
        internal void ForgetDrop(InfantryWeapon item) => _ownedDrops.Remove(item);
        private void ClearOwnedDrops()
        {
            while (_ownedDrops.Count > 0)
            {
                var item = _ownedDrops[^1];
                _ownedDrops.RemoveAt(_ownedDrops.Count - 1);
                if (item != null) item.DestroyDropped();
            }
        }

        internal void DisposeCarried()
        {
            if (_held == null && _secondary == null && _ownedDrops.Count == 0) return;
            ClearOwnedDrops();
            // Короткочасна ігрова здобич: лише одна наявна вогнепальна зброя, без дублювання.
            InfantryWeapon loot = _combat.IsDead ? (IsFirearm(_held) ? _held : IsFirearm(_secondary) ? _secondary : null) : null;
            if (_held != loot) DestroyWeapon(_held);
            if (_secondary != loot) DestroyWeapon(_secondary);
            _held = _secondary = _requested = null;
            if (loot != null)
            {
                loot.gameObject.SetActive(true);
                loot.Place(transform.position + transform.right * .55f, transform.rotation * Quaternion.Euler(0,38,90),true);
                loot.BeginTemporaryLoot(9f);
            }
            Changed?.Invoke();
        }

        private static bool IsFirearm(InfantryWeapon weapon) => weapon != null && weapon.Profile != null &&
            weapon.Profile.IsInfantry && !weapon.Profile.IsMelee;
        public bool HasFirearm => IsFirearm(_held) || IsFirearm(_secondary);

        private static void DestroyWeapon(InfantryWeapon item)
        {
            if (item == null) return;
            item.gameObject.SetActive(false);
            Destroy(item.gameObject);
        }

        public bool ContainsArm(InfantryArm arm) =>
            (_held != null && _held.Profile.Weapon == arm) ||
            (_secondary != null && _secondary.Profile.Weapon == arm);

        internal bool CanScavenge(UnitData profile) =>
            profile != null && profile.IsInfantry && _secondary == null && !ContainsArm(profile.Weapon) &&
            (_combat.Role == null || _combat.Role.Skill(profile.Weapon) > 0f);

        internal bool CanScavenge(InfantryWeapon item) => item != null && CanScavenge(item.Profile) &&
            (!item.IsTemporaryLoot || (item.LootRemaining > 0f && !HasFirearm));

        private void OnMove(GameObject unit, Vector3 destination)
        {
            if (unit == gameObject) _requested = InfantryWeapon.NearestEligible(destination, 1.25f, this);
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
            RefreshCover();
            RefreshMobility(_combat);
            SeekShelter();
            if (_combat.IsDead || Staggered || _secondary != null) return;
            if (_requested != null && (!_requested.IsDropped || !CanScavenge(_requested))) _requested = null;
            var item = _requested;
            if (item == null) item = InfantryWeapon.NearestEligible(transform.position, _reach, this);
            TryPickup(item);
        }

        public bool TryPickup(InfantryWeapon item)
        {
            if (_combat.IsDead || Staggered || item == null || !item.IsDropped || !CanScavenge(item) ||
                (item.LandingPoint - transform.position).sqrMagnitude > _reach * _reach) return false;
            // Підбір атомарно прибирає предмет із землі. Друга зброя лишається в запасі.
            item.MountOn(_pivot);
            _requested = null;
            if (_held == null) Equip(item);
            else
            {
                _secondary = item;
                _secondary.PauseMagazine();
                _secondary.gameObject.SetActive(false);
                Changed?.Invoke();
            }
            PickedUp?.Invoke();
            return true;
        }

        internal void RefreshCover()
        {
            if (_combat.IsDead || _motor == null || _motor.CurrentVelocity.sqrMagnitude > .65f * .65f)
            {
                Cover = CoverGrade.None;
                _nextCoverCheck = Time.time;
                return;
            }
            if (Time.time < _nextCoverCheck) return;
            _nextCoverCheck = Time.time + .5f;
            Cover = BattlefieldCover.At(transform.position,_combat.Team);
        }

        internal void SelectForTarget(Transform target)
        {
            if (_held == null || _secondary == null || target == null || Switching) return;
            float active = _combat.WeaponScore(_held.Profile, target);
            float reserve = _combat.WeaponScore(_secondary.Profile, target);
            // Профільний ближник проти піхоти використовує клинок, якщо наказ дозволяє
            // зблизитися; проти броні чи під час оборони діє звичайна оцінка спорядження.
            bool preferBlade = _combat.UnitData && _combat.UnitData.IsMelee &&
                _combat.MeleeAdvanceAllowed && target.GetComponentInParent<UnitCombat>() is { } victim &&
                victim.UnitData && victim.UnitData.IsInfantry && _held.Profile.IsMelee != _secondary.Profile.IsMelee;
            if (preferBlade ? _held.Profile.IsMelee : reserve <= active * 1.08f) return;
            var next = _secondary;
            _secondary = _held;
            _secondary.PauseMagazine();
            _secondary.gameObject.SetActive(false);
            _switchReadyAt = Time.time + .3f;
            Equip(next);
            RefreshMobility(_combat);
        }

        private void Equip(InfantryWeapon weapon)
        {
            _held = weapon;
            if (_held != null)
            {
                _held.gameObject.SetActive(true);
                _held.ResumeMagazine();
                _muzzle.localPosition = _held.Muzzle;
            }
            Changed?.Invoke();
        }

        public static InfantryWeapon CreateWeapon(UnitData profile)
        {
            if (profile == null || profile.Prefab == null ||
                !profile.Prefab.TryGetComponent(out InfantryLoadout source) || source.Held == null) return null;
            return Instantiate(source.Held);
        }

        public void Restore(UnitData profile)
        {
            if (_held != null && _held.Profile == profile) return;
            if (_secondary != null && profile != null && _secondary.Profile.Weapon == profile.Weapon)
            {
                DestroyWeapon(_secondary);
                _secondary = null;
            }
            DestroyWeapon(_held);
            var replacement = CreateWeapon(profile);
            if (replacement != null) replacement.MountOn(_pivot);
            Equip(replacement);
        }

        public void RestoreSecondary(UnitData profile)
        {
            DestroyWeapon(_secondary);
            _secondary = null;
            if (profile == null || ContainsArm(profile.Weapon)) return;
            var replacement = CreateWeapon(profile);
            if (replacement == null) return;
            replacement.MountOn(_pivot);
            if (_held == null) Equip(replacement);
            else
            {
                _secondary = replacement;
                _secondary.PauseMagazine();
                _secondary.gameObject.SetActive(false);
                Changed?.Invoke();
            }
        }
    }
}
