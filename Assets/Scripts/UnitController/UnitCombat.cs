using Strategy.Networking;
using Strategy.Presentation;
using System;
using System.Collections;
using Strategy.Buildings;
using Strategy.Units;
using UnityEngine;
using UnityEngine.AI;

using Strategy.Core;
using Strategy.Maps;
using Strategy.Data;
using Strategy.UI;
namespace Strategy.Units
{
    /// <summary>
    /// Базовий клас для всієї бойової поведінки юнітів. Обробляє виявлення цілей, наведення вежі/гармати,
    /// рух до дистанції атаки та стрільбу через BulletPool. Успадковується артилерією та автогарматними юнітами.
    /// </summary>
    public class UnitCombat : MonoBehaviour, IDamageable, ISimulationTickable
    {
        public static readonly System.Collections.Generic.List<UnitCombat> All = new();

        public event Action<UnitCombat> HealthChanged;
        public event Action<float> Damaged;
        public event Action<UnitData> AttackStarted;

        [Header("Data")]
        [SerializeField] protected UnitData _unitData;

        [Header("References")]
        [SerializeField] protected Transform _pointPosition;
        [SerializeField] protected TankCannonEffects _shotEffects;

        [Header("Aiming")]
        [SerializeField] protected Transform _turret;
        [SerializeField] protected Transform _gun;

        protected NavMeshAgent _agent;
        protected TeamComponent _teamComponent;

        private Coroutine _attackCoroutine;
        private Transform _manualAttackTarget;
        private SquadController _manualAttackSquad;
        private Transform _currentAttackTarget;
        private Transform _aimTarget;
        private Transform _cachedColliderTarget;
        private Collider _cachedTargetCollider;
        private UnitHealth _health;
        private InfantryLoadout _loadout;
        public SquadController Squad { get; internal set; }
        public InfantryRole Role { get; internal set; }
        internal NavMeshAgent Navigation => _agent;
        internal Vector3 SlotDestination { get; set; }
        internal InfantryLoadout Loadout => _loadout;

        internal void ClearSquadTarget()
        {
            _manualAttackTarget = _aimTarget = null;
            _manualAttackSquad = null;
            _hasPlayerMoveCommand = false;
            EventManager.RaiseUnitAttackTargetChanged(gameObject, null);
            _loadout?.CancelPickup();
            StopAttack();
        }

        private float DamageTo(UnitData weapon, Transform target)
        {
            if (Squad == null) return weapon.Damage;
            UnitCombat victim = target.GetComponentInParent<UnitCombat>();
            float modifier = victim && victim.UnitData
                ? victim.UnitData.IsInfantry ? Squad.Data.AgainstInfantry : Squad.Data.AgainstArmour
                : 1;
            return weapon.Damage * modifier * (Role != null ? Role.Skill(weapon.Weapon) : 1f) * Squad.Equipment.Multiplier(weapon);
        }
        internal Transform AimTarget => _aimTarget;

        // Ближній боєць може ігнорувати придушення під час наступу, але не самовільно
        // покидати прапор, утримання позиції, відступ або звичайний наказ руху.
        internal bool MeleeAdvanceAllowed => Squad == null
            ? !_hasPlayerMoveCommand || _manualAttackTarget != null
            : Squad.Order == SquadOrder.Attack ||
              (Squad.Stance == SquadStance.Aggressive &&
               Squad.Order is SquadOrder.Idle or SquadOrder.AttackMove);
        internal bool MeleeAdvancePosture => WeaponData != null && WeaponData.IsMelee &&
            (MeleeAdvanceAllowed || Squad == null || (Squad.Stance == SquadStance.Aggressive &&
             Squad.Order == SquadOrder.Move));
        private bool CanChargeMelee => MeleeAdvanceAllowed && WeaponData != null && WeaponData.IsMelee;
        internal bool IsChargingMelee => CanChargeMelee && _aimTarget != null;

        internal float WeaponScore(UnitData weapon, Transform target)
        {
            if (weapon == null || target == null) return 0f;
            float damage = DamageTo(weapon, target);
            var victim = target.GetComponentInParent<UnitCombat>();
            if (victim != null && victim.UnitData != null && !victim.UnitData.IsInfantry)
            {
                UnitData armour = victim.UnitData;
                damage *= weapon.IsMelee ? armour.MeleeArmourScale :
                    weapon.Weapon == InfantryArm.Launcher ? weapon.ArmourMultiplier :
                    armour.SmallArmsDamageScale * (1f - armour.SmallArmsRicochetChance);
            }
            else if (victim != null && victim.UnitData != null && !weapon.IsMelee)
            {
                damage *= 1f - victim.UnitData.PersonalArmour;
                CoverStats stats = BattlefieldCover.Stats(victim.CurrentCover);
                damage *= weapon.Weapon == InfantryArm.Launcher ? BattlefieldCover.BlastScale(victim.CurrentCover) : stats.DamageScale * (1f-stats.MissChance);
            }
            var collider = target.GetComponentInParent<Collider>();
            float distance = Vector3.Distance(transform.position, collider != null
                ? collider.ClosestPoint(transform.position) : target.position);
            float outOfRange = Mathf.Max(0f, distance - weapon.AttackRange);
            float interval = Mathf.Max(.1f, weapon.AttackDelay);
            if (weapon.MagazineCapacity > 0)
                interval += Mathf.Max(0f, weapon.ReloadDuration - interval) / weapon.MagazineCapacity;
            return damage / interval / (1f + 3f * outOfRange);
        }

        public CoverGrade CurrentCover => _loadout != null ? _loadout.Cover : CoverGrade.None;

        internal void TakeRangedDamage(float damage) => TakeDamage(RangedDamageAfterArmour(damage));
        internal void TakeBlastDamage(float damage)
        {
            _loadout?.AddPressure(.35f);
            TakeRangedDamage(damage * BattlefieldCover.BlastScale(CurrentCover));
        }

        public float Suppression => _loadout != null ? _loadout.Suppression : 0f;
        internal float PressureMissChance => _loadout != null ? _loadout.PressureMissChance : 0f;
        internal void RegisterPressure(float amount) => _loadout?.AddPressure(amount);

        internal bool TakeCoverShot(float damage, float roll)
        {
            if (IsDead) return false;
            RegisterPressure(.12f);
            float applied = BattlefieldCover.ResolveShot(damage, CurrentCover, roll, out bool missed);
            if (!missed) TakeRangedDamage(applied * (_loadout && _loadout.Low ? .88f : 1f));
            return !missed;
        }

        private float RangedDamageAfterArmour(float damage) =>
            damage * (1f - (_unitData != null ? _unitData.PersonalArmour : 0f));

        internal void TakeTankImpact(float damage, Vector3 direction)
        {
            RegisterPressure(.4f);
            damage = RangedDamageAfterArmour(damage * BattlefieldCover.BlastScale(CurrentCover));
            if (_loadout == null || IsDead) { TakeDamage(damage); return; }
            Vector3 displacement = Vector3.ProjectOnPlane(direction, Vector3.up).normalized * 1.8f;
            if (damage >= CurrentHealth)
                GetComponentInChildren<Strategy.Presentation.InfantryCasualty>()?.SetImpactDisplacement(displacement);
            TakeDamage(damage);
            if (!IsDead) _loadout.Shockwave(displacement);
        }

        private UnitPathQuery _attackQuery;
        private Transform _incompleteMeleeTarget;
        private Vector3 _incompleteMeleeGoal;
        private float _nextIncompleteMeleeRetry;
        private const float IncompleteMeleeRetryDelay = .65f;
        private LayerMask _targetMask;
        private const float AttackPositionSampleRadius = 4f;
        private bool _hasPlayerMoveCommand;
        private Vector3 _playerMoveDestination;
        protected float _lastTargetTime;
        private float _nextIdleScanTime;
        private float _idleScanYaw;
        private bool _hasIdleScanYaw;

        public TeamType Team => _teamComponent != null ? _teamComponent.Team : LocalPlayerContext.LocalTeam;
        public UnitData WeaponData => _loadout == null ? _unitData : _loadout.Held != null ? _loadout.Held.Profile : null;
        public float AttackRange => WeaponData != null ? WeaponData.AttackRange : 0f;
        public UnitData UnitData => _unitData;
        public float MaxHealth => _unitData != null ? _unitData.MaxHealth : 0f;
        public float CurrentHealth => _health != null ? _health.CurrentHealth : MaxHealth;
        public float NormalizedHealth => MaxHealth <= 0f ? 0f : Mathf.Clamp01(CurrentHealth / MaxHealth);
        public bool IsDead => _health != null && _health.IsDead;
        public bool IsAiming => _aimTarget != null || _currentAttackTarget != null;
        internal Transform ManualAttackTarget => _manualAttackTarget;
        internal SquadController ManualAttackSquad => _manualAttackSquad;
        internal Transform NetworkAimTarget => _aimTarget != null ? _aimTarget : _currentAttackTarget;
        internal void ApplyNetworkAim(Transform target) => _aimTarget = target;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            All.Clear();
            _scan = new Collider[64];
        }

        protected virtual void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _loadout = GetComponent<InfantryLoadout>();
            _teamComponent = GetComponent<TeamComponent>();

            if (_unitData != null)
                _health = new UnitHealth(_unitData.MaxHealth);

            if (_shotEffects == null)
                _shotEffects = GetComponent<TankCannonEffects>();

            if (_shotEffects != null)
                _shotEffects.Configure(_gun, _pointPosition);

            _lastTargetTime = Time.time;
            _nextIdleScanTime = Time.time;
            SetupTargetMask();
        }

        protected virtual void Update()
        {
            if (IsTargetValid(_aimTarget))
            {
                _hasIdleScanYaw = false;
                AimAtTarget(_aimTarget);
            }
            else
            {
                HandleIdleTurret();
            }
        }

        protected virtual void OnEnable()
        {
            if (!All.Contains(this))
                All.Add(this);

            if (_teamComponent != null)
                _teamComponent.TeamChanged += OnTeamChanged;
            if (_loadout != null) _loadout.Changed += StopAttack;

            EventManager.OnUnitMoveCommand += OnMoveCommand;
            GameTickRunner.Register(this, 0.25f, _loadout ? All.Count % 3 * .08f : 0);
            SetupTargetMask();
        }

        protected virtual void OnDisable()
        {
            All.Remove(this);

            if (_teamComponent != null)
                _teamComponent.TeamChanged -= OnTeamChanged;
            if (_loadout != null) _loadout.Changed -= StopAttack;

            EventManager.OnUnitMoveCommand -= OnMoveCommand;
            GameTickRunner.Unregister(this);
            StopAttack();
        }

        public void Tick(GameTickContext context)
        {
            if (IsDead) return;
            if (Squad?.Leader == this) Squad.Tick(context.SimulationTime);
            if (_loadout != null) _loadout.CheckPickup();
            if ((_loadout != null && _loadout.Staggered) || (Squad != null && !Squad.CanFire(this)))
            {
                StopAttack();
                _aimTarget = null;
                return;
            }
            CheckEnemies();
        }

        /// <summary>
        /// Призначає вручну обрану ціль атаки та сповіщає інші системи через EventManager.
        /// </summary>
        public void SetManualAttackTarget(Transform target)
        {
            if (_loadout != null) _loadout.CancelPickup();
            var victim = target ? target.GetComponentInParent<UnitCombat>() : null;
            if (victim) target = victim.transform;
            _manualAttackSquad = Squad == null && victim ? victim.Squad : null;
            _manualAttackTarget = target;
            _hasPlayerMoveCommand = false;

            if (IsTargetValid(target))
            {
                _aimTarget = target;
                _lastTargetTime = Time.time;
                _hasIdleScanYaw = false;
            }

            EventManager.RaiseUnitAttackTargetChanged(gameObject, target);
        }

        internal void RestoreManualSquadTarget(SquadController enemy, int preferredSlot)
        {
            if (Squad != null || enemy == null || !TeamRelations.AreHostile(Team, enemy.Team)) return;
            var preferred = preferredSlot >= 0 && preferredSlot < enemy.Members.Length
                ? enemy.Members[preferredSlot] : null;
            var visible = enemy.FindVisibleMember(Team, transform.position, preferred ? preferred.transform : null);
            if (visible) SetManualAttackTarget(visible.transform);
            else _manualAttackSquad = enemy;
        }

        private void RefreshManualSquadTarget()
        {
            if (_manualAttackSquad == null || Squad != null) return;
            if (_manualAttackSquad.Count == 0 || !TeamRelations.AreHostile(Team, _manualAttackSquad.Team))
            {
                SetManualAttackTarget(null);
                return;
            }
            var next = _manualAttackSquad.FindVisibleMember(Team, transform.position, _manualAttackTarget);
            Transform newTarget = next ? next.transform : null;
            if (ReferenceEquals(newTarget, _manualAttackTarget)) return;
            _manualAttackTarget = newTarget;
            EventManager.RaiseUnitAttackTargetChanged(gameObject, newTarget);
        }

        /// <summary>
        /// Отримує вхідну шкоду через інтерфейс IDamageable; знищує юніт, коли здоров'я досягає нуля.
        /// </summary>
        public void TakeDamage(float damage)
        {
            if (NetworkSessionService.IsReplica) return;
            if (_health == null || _health.IsDead || damage <= 0f)
                return;

            float previousHealth = _health.CurrentHealth;
            _health.TakeDamage(damage);
            Damaged?.Invoke(damage);

            if (!Mathf.Approximately(previousHealth, _health.CurrentHealth))
                HealthChanged?.Invoke(this);

            if (_health.IsDead)
                Die();
        }

        internal void Heal(float hp)
        {
            if (IsDead || hp <= 0 || CurrentHealth >= MaxHealth) return;
            _health.SetCurrentHealth(CurrentHealth + hp, MaxHealth);
            HealthChanged?.Invoke(this);
        }

        public void SetCurrentHealthForLoad(float currentHealth)
        {
            if (_unitData == null)
                return;

            _health ??= new UnitHealth(_unitData.MaxHealth);
            _health.SetCurrentHealth(currentHealth, _unitData.MaxHealth);
            HealthChanged?.Invoke(this);

            if (_health.IsDead)
                Die();
        }

        /// <summary>
        /// Викидає подію скасування вибору та знищує цей GameObject, коли здоров'я вичерпано.
        /// </summary>
        private void Die()
        {
            BattleAudio.Emit(_unitData && _unitData.IsInfantry ? AudioCue.Death : AudioCue.Explosion, transform.position);
            _loadout?.DisposeCarried();
            Squad?.Remove(this);
            EventManager.RaiseUnitDestroyed(gameObject);
            EventManager.RaiseUnitDeselected(gameObject);
            Destroy(gameObject);
        }

        /// <summary>
        /// Обробляє трансляцію команди переміщення: очищає стан атаки та записує пункт призначення,
        /// щоб CheckEnemies міг все одно атакувати цілі, що трапляються на шляху.
        /// </summary>
        private void OnMoveCommand(GameObject unit, Vector3 destination)
        {
            if (unit != gameObject)
                return;

            _manualAttackTarget = null;
            _manualAttackSquad = null;
            _aimTarget = null;
            StopAttack();

            _hasPlayerMoveCommand = true;
            _playerMoveDestination = destination;
        }

        /// <summary>
        /// Виконується кожні 0.25 с. Обирає найкращу ціль (ручну або автоматичну), веде NavMeshAgent
        /// до дистанції атаки за потреби, та запускає або зупиняє корутину атаки відповідно.
        /// </summary>
        private void CheckEnemies()
        {
            if (WeaponData == null)
            {
                StopAttack();
                _aimTarget = null;
                return;
            }

            if (_hasPlayerMoveCommand && HasReachedPlayerMoveDestination())
                _hasPlayerMoveCommand = false;

            RefreshManualSquadTarget();
            bool hasManualTarget = IsTargetValid(_manualAttackTarget);
            Transform target = hasManualTarget ? _manualAttackTarget : FindAutoTarget();

            if (!IsTargetValid(target))
            {
                StopAttack();
                _aimTarget = null;
                _manualAttackTarget = null;
                return;
            }

            _loadout?.SelectForTarget(target);
            if (_loadout != null && _loadout.Switching)
            {
                _aimTarget = target;
                _lastTargetTime = Time.time;
                StopAttack();
                return;
            }
            float distance = Vector3.Distance(transform.position, ContactPoint(target));

            if (CanChargeMelee)
            {
                _aimTarget = target;
                _lastTargetTime = Time.time;
                if (distance > AttackRange)
                {
                    StopAttack();
                    MoveToAttackRange(target);
                    return;
                }

                // Бійці дотримуються дистанції удару, а не продовжують іти до слота загону.
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh && (_agent.hasPath || _agent.pathPending))
                    _agent.ResetPath();
                if (AimAtTarget(target)) StartAttackIfNeeded(target);
                else StopAttack();
                return;
            }

            if (hasManualTarget && distance > AttackRange)
            {
                if (Squad == null) MoveToAttackRange(target);

                Transform opportunisticTarget = Squad?.Stance != SquadStance.HoldFire && _unitData.OpportunisticTargeting
                    ? FindAutoTarget()
                    : null;

                if (IsTargetValid(opportunisticTarget))
                {
                    _aimTarget = opportunisticTarget;
                    _lastTargetTime = Time.time;

                    _loadout?.SelectForTarget(opportunisticTarget);
                    if ((_loadout == null || !_loadout.Switching) && AimAtTarget(opportunisticTarget))
                        StartAttackIfNeeded(opportunisticTarget);
                    else
                        StopAttack();

                    return;
                }

                StopAttack();
                _aimTarget = target;
                _lastTargetTime = Time.time;
                return;
            }

            _aimTarget = target;
            _lastTargetTime = Time.time;

            if (_hasPlayerMoveCommand)
            {
                if (distance <= AttackRange && AimAtTarget(target))
                    StartAttackIfNeeded(target);
                else
                {
                    StopAttack();

                    if (distance > AttackRange)
                        _aimTarget = null;
                }

                return;
            }

            if (distance > AttackRange)
            {
                StopAttack();
                _aimTarget = null;

                return;
            }

            if (Squad == null && _agent != null && _agent.enabled && _agent.isOnNavMesh)
                _agent.ResetPath();

            if (!AimAtTarget(target))
            {
                StopAttack();
                return;
            }

            StartAttackIfNeeded(target);
        }

        /// <summary>
        /// Розпочинає корутину Attack для заданої цілі, спочатку зупиняючи попередню.
        /// Нічого не робить, якщо та сама ціль вже атакується.
        /// </summary>
        private void StartAttackIfNeeded(Transform target)
        {
            EventManager.RaiseUnitAttackTargetChanged(gameObject, target);

            if (_attackCoroutine != null && _currentAttackTarget == target)
                return;

            StopAttack();

            _currentAttackTarget = target;
            _attackCoroutine = StartCoroutine(Attack(target));
        }

        /// <summary>
        /// Повертає true, коли юніт знаходиться в межах дистанції зупинки від заданого гравцем пункту призначення.
        /// </summary>
        private bool HasReachedPlayerMoveDestination()
        {
            if (_agent == null || !_agent.enabled)
                return true;

            Vector3 destinationOffset = _playerMoveDestination - transform.position;
            destinationOffset.y = 0f;

            if (destinationOffset.magnitude <= _agent.stoppingDistance + 0.35f)
                return true;

            if (!_agent.hasPath && !_agent.pathPending)
                return false;

            return !_agent.pathPending &&
                   _agent.remainingDistance <= _agent.stoppingDistance + 0.2f;
        }

        private static Collider[] _scan = new Collider[64];
#if UNITY_EDITOR
        internal static long TargetQueries;
#endif
        private Transform FindAutoTarget()
        {
            int count;
            float scanRange = _loadout != null ? _loadout.MaximumRange : AttackRange;
            if (CanChargeMelee) scanRange = Mathf.Max(scanRange, 12f);
            // Спільний буфер використовується послідовно в основному потоці. При переповненні
            // повторюємо запит, щоб порядок колайдерів не приховав пріоритетну ціль.
            while (true)
            {
#if UNITY_EDITOR
                TargetQueries++;
#endif
                count = Physics.OverlapSphereNonAlloc(transform.position, scanRange, _scan, _targetMask,
                    QueryTriggerInteraction.Collide);
                if (count < _scan.Length) break;
                Array.Resize(ref _scan, _scan.Length * 2);
            }

            Transform closestTarget = null;
            float closestDistanceSqr = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                Collider hit = _scan[i];
                _scan[i] = null;
                Transform target = hit.transform;

                if (!IsTargetValid(target))
                    continue;

                float distanceSqr = (ContactPoint(target) - transform.position).sqrMagnitude;

                if (Role && distanceSqr > scanRange * scanRange) continue;
                if (Role && target.GetComponentInParent<UnitCombat>() is { } candidate && candidate.UnitData)
                    distanceSqr /= Mathf.Max(.1f, candidate.UnitData.IsInfantry ? Role.InfantryPriority : Role.ArmourPriority);
                if (distanceSqr >= closestDistanceSqr)
                    continue;
                if (_loadout != null && BattlefieldInterior.All.Count > 0 && WeaponData != null &&
                    !WeaponData.IsMelee && IsSightBlocked(target)) continue;

                closestDistanceSqr = distanceSqr;
                closestTarget = target;
            }

            // При атаці з рухом стрільці можуть першими побачити ворога й зупинити стрій.
            // Ближник підхоплює видиму ціль загону замість того, щоб стояти поза радіусом удару.
            if (!closestTarget && CanChargeMelee && Squad != null && Squad.Order == SquadOrder.AttackMove)
                foreach (var member in Squad.Members)
                {
                    if (!member || member == this || !IsTargetValid(member.AimTarget)) continue;
                    float distanceSqr = (member.AimTarget.position - transform.position).sqrMagnitude;
                    if (distanceSqr >= closestDistanceSqr) continue;
                    closestDistanceSqr = distanceSqr;
                    closestTarget = member.AimTarget;
                }
            return closestTarget;
        }

        private bool IsSightBlocked(Transform target)
        {
            if (target.GetComponentInParent<BattlefieldInterior>() != null) return false;
            Vector3 from = _pointPosition != null ? _pointPosition.position : transform.position + Vector3.up;
            return Physics.Linecast(from, GetTargetPoint(target), LayerMask.GetMask("Obstacle"), QueryTriggerInteraction.Ignore);
        }

        private Vector3 ContactPoint(Transform target)
        {
            if (WeaponData == null || !WeaponData.IsMelee) return target.position;
            // Центр будівлі недосяжний для піхоти. Вимірюємо до ближньої грані її колайдера.
            GetTargetPoint(target);
            return _cachedTargetCollider != null ? _cachedTargetCollider.ClosestPoint(transform.position) : target.position;
        }

        /// <summary>
        /// Дає команду NavMeshAgent переміститися до дійсної позиції на NavMesh трохи в межах дистанції атаки від цілі.
        /// </summary>
        private void MoveToAttackRange(Transform target)
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
                return;

            Vector3 point = ContactPoint(target);
            Vector3 directionFromTarget = (transform.position - point).normalized;

            if (directionFromTarget.sqrMagnitude < 0.01f)
                directionFromTarget = -transform.forward;

            Vector3 attackPosition =
                point + directionFromTarget * (AttackRange * (WeaponData.IsMelee ? .5f : .85f));

            bool melee = WeaponData.IsMelee;
            Vector3 requestedGoal = attackPosition;
            if (melee && _incompleteMeleeTarget == target && Time.time < _nextIncompleteMeleeRetry &&
                (_incompleteMeleeGoal - requestedGoal).sqrMagnitude < .25f)
                return;

            if (UnitPathQuery.Sample(_agent, attackPosition, AttackPositionSampleRadius, out NavMeshHit hit))
                attackPosition = hit.position;

            if (_agent.hasPath && !_agent.isPathStale && _agent.pathStatus == NavMeshPathStatus.PathComplete &&
                (_agent.destination - attackPosition).sqrMagnitude < .0625f)
                return;

            _attackQuery ??= new UnitPathQuery();
            bool accepted = _attackQuery.TrySetPath(_agent, attackPosition, out Vector3 resolved, requireComplete: false);
            if (melee && (!accepted || (resolved - attackPosition).sqrMagnitude > .0625f ||
                          (attackPosition - requestedGoal).sqrMagnitude > .25f))
            {
                _incompleteMeleeTarget = target;
                _incompleteMeleeGoal = requestedGoal;
                _nextIncompleteMeleeRetry = Time.time + IncompleteMeleeRetryDelay;
            }
            else
            {
                _incompleteMeleeTarget = null;
            }
        }

        /// <summary>
        /// Корутина, що повторно викликає FireAtTarget з паузами AttackDelay до тих пір, поки ціль дійсна.
        /// </summary>
        private IEnumerator Attack(Transform target)
        {
            while (IsTargetValid(target) && WeaponData != null)
            {
                var held = _loadout != null ? _loadout.Held : null;
                if (held != null && held.IsReloading)
                {
                    yield return new WaitForSeconds(held.ReloadRemaining);
                    continue;
                }
                float delay = WeaponData.AttackDelay;
                yield return FireAtTarget(target);
                yield return new WaitForSeconds(delay);
            }

            if (_manualAttackTarget == target)
                _manualAttackTarget = null;

            if (_currentAttackTarget == target)
                _currentAttackTarget = null;

            _attackCoroutine = null;
        }

        /// <summary>
        /// Зупиняє запущену корутину атаки та очищає посилання на поточну ціль.
        /// </summary>
        private void StopAttack()
        {
            if (_attackCoroutine != null)
            {
                StopCoroutine(_attackCoroutine);
                _attackCoroutine = null;
            }

            _currentAttackTarget = null;
        }

        /// <summary>
        /// Будує маску шару, що використовується FindAutoTarget, на основі поточної команди юніта.
        /// </summary>
        private void SetupTargetMask()
        {
            _targetMask = LayerMask.GetMask("PlayerUnit", "EnemyUnit", "Building");
        }

        /// <summary>
        /// Перебудовує маску цілей та очищає поточні цілі щоразу, коли змінюється команда юніта.
        /// </summary>
        private void OnTeamChanged(TeamType team)
        {
            SetupTargetMask();
            _manualAttackTarget = null;
            _manualAttackSquad = null;
            _aimTarget = null;
            StopAttack();
        }

        /// <summary>
        /// Отримує кулю з BulletPool, розміщує її на дульному зрізі та ініціалізує її
        /// BulletController. Перевизначається в підкласах для іншої поведінки стрільби (наприклад, автогармата).
        /// </summary>
        protected virtual IEnumerator FireAtTarget(Transform target)
        {
            UnitData weapon = WeaponData;
            if (weapon == null || _pointPosition == null || target == null)
                yield break;

            if (weapon.IsMelee)
            {
                AttackStarted?.Invoke(weapon);
                yield return new WaitForSeconds(weapon.ImpactDelay);
                if (WeaponData == weapon && !IsDead && IsTargetValid(target) &&
                    (ContactPoint(target) - transform.position).sqrMagnitude <= AttackRange * AttackRange)
                {
                    float damage = DamageTo(weapon, target);
                    var victim = target.GetComponentInParent<UnitCombat>();
                    if (victim != null && victim.UnitData != null && !victim.UnitData.IsInfantry)
                        damage *= victim.UnitData.MeleeArmourScale;
                    BattleAudio.Emit(AudioCue.Melee, ContactPoint(target));
                    target.GetComponentInParent<IDamageable>().TakeDamage(damage);
                }
                yield break;
            }

            var firearm = _loadout != null ? _loadout.Held : null;
            if (firearm != null && (!firearm.CanFire || (BattlefieldInterior.All.Count > 0 && IsSightBlocked(target)))) yield break;
            if (BulletPool.Instance == null || !BulletPool.Instance.TryGetBullet(out GameObject bullet))
                yield break;

            bullet.transform.position = _pointPosition.position;
            bullet.transform.rotation = _pointPosition.rotation;

            BulletController bulletController = bullet.GetComponent<BulletController>();

            if (bulletController == null)
            {
                BulletPool.Instance.ReturnBullet(bullet);
                yield break;
            }

            if (firearm != null && !firearm.TrySpendRound())
            {
                BulletPool.Instance.ReturnBullet(bullet);
                yield break;
            }
            bulletController.Initialize(DamageTo(weapon, target), weapon.Speed, target, gameObject, weapon.ArmourMultiplier);
            AttackStarted?.Invoke(weapon);
            if (_shotEffects) _shotEffects.PlayShotEffect();
            else BattleAudio.Emit(BattleAudio.Shot(CombatFxProfile.Classify(this)), _pointPosition.position);
            if (firearm != null && firearm.IsReloading) BattleAudio.Emit(AudioCue.Reload, transform.position);
        }

        /// <summary>
        /// Повертає вежу (по осі Y) та гармату (кут підйому по X) до цілі щокадру.
        /// Повертає true лише тоді, коли обидві осі знаходяться в межах AimAngleTolerance.
        /// </summary>
        protected virtual bool AimAtTarget(Transform target)
        {
            if (target == null || _turret == null || _gun == null || _unitData == null)
                return false;

            bool turretReady = RotateTurretToTarget(target);
            bool gunReady = WeaponData != null && WeaponData.IsMelee ? MoveGunPitch(0) : RotateGunToTarget(target);

            return turretReady && gunReady;
        }

        /// <summary>
        /// Поступово обертає трансформ вежі локально по осі Y до цілі зі швидкістю TurretRotationSpeed.
        /// Повертає true, коли відхилення по горизонту знаходиться в межах AimAngleTolerance.
        /// </summary>
        protected virtual bool RotateTurretToTarget(Transform target)
        {
            Vector3 worldDirection = ContactPoint(target) - _turret.position;
            Vector3 localDirection = _turret.parent != null
                ? _turret.parent.InverseTransformDirection(worldDirection)
                : transform.InverseTransformDirection(worldDirection);
            localDirection.y = 0f;

            if (localDirection.sqrMagnitude < 0.01f)
                return true;

            float targetYaw = Mathf.Atan2(localDirection.x, localDirection.z) * Mathf.Rad2Deg;
            float currentYaw = _turret.localEulerAngles.y;
            float newYaw = Mathf.MoveTowardsAngle(
                currentYaw,
                targetYaw,
                _unitData.TurretRotationSpeed * Time.deltaTime);

            _turret.localRotation = Quaternion.Euler(0f, newYaw, 0f);

            return Mathf.Abs(Mathf.DeltaAngle(newYaw, targetYaw)) <= _unitData.AimAngleTolerance;
        }

        /// <summary>
        /// Обчислює необхідний кут підйому гармати для наведення на ціль і делегує виконання до MoveGunPitch.
        /// Перевизначається в ArtilleryWeapon для використання кривої підйому замість прямого кута.
        /// </summary>
        protected virtual bool RotateGunToTarget(Transform target)
        {
            Vector3 worldDirection = (_loadout != null ? GetTargetPoint(target) : target.position) - _gun.position;
            Vector3 localDirection = _turret.InverseTransformDirection(worldDirection);
            float horizontalDistance = new Vector2(localDirection.x, localDirection.z).magnitude;
            float targetPitch = -Mathf.Atan2(localDirection.y, horizontalDistance) * Mathf.Rad2Deg;
            targetPitch = Mathf.Clamp(targetPitch, _unitData.MinGunPitch, _unitData.MaxGunPitch);

            return MoveGunPitch(targetPitch);
        }

        /// <summary>
        /// Покроково обертає локальний кут X гармати до targetPitch зі швидкістю GunPitchSpeed.
        /// Повертає true, коли відхилення знаходиться в межах AimAngleTolerance.
        /// </summary>
        protected bool MoveGunPitch(float targetPitch)
        {
            float currentPitch = _gun.localEulerAngles.x;
            float newPitch = Mathf.MoveTowardsAngle(
                currentPitch,
                targetPitch,
                _unitData.GunPitchSpeed * Time.deltaTime);

            _gun.localRotation = Quaternion.Euler(newPitch, 0f, 0f);

            return Mathf.Abs(Mathf.DeltaAngle(newPitch, targetPitch)) <= _unitData.AimAngleTolerance;
        }

        /// <summary>
        /// Поступово повертає вежу вперед (0 по горизонту) та гармату в горизонтальне положення через ReturnTurretDelay
        /// секунд після втрати цілі.
        /// </summary>
        protected virtual void HandleIdleTurret()
        {
            if (_unitData == null || _turret == null || _gun == null)
                return;

            if (Time.time < _lastTargetTime + _unitData.ReturnTurretDelay)
                return;

            if (Time.time >= _lastTargetTime + _unitData.IdleScanDelay)
            {
                if (!_hasIdleScanYaw || Time.time >= _nextIdleScanTime)
                {
                    _idleScanYaw = UnityEngine.Random.Range(-_unitData.IdleScanYawRange, _unitData.IdleScanYawRange);
                    _nextIdleScanTime = Time.time + UnityEngine.Random.Range(
                        _unitData.IdleScanIntervalMin,
                        _unitData.IdleScanIntervalMax);
                    _hasIdleScanYaw = true;
                }

                float scanYaw = Mathf.MoveTowardsAngle(
                    _turret.localEulerAngles.y,
                    _idleScanYaw,
                    _unitData.IdleTurretRotationSpeed * Time.deltaTime);

                _turret.localRotation = Quaternion.Euler(0f, scanYaw, 0f);
                MoveGunPitch(0f);
                return;
            }

            _hasIdleScanYaw = false;

            float currentYaw = _turret.localEulerAngles.y;
            float newYaw = Mathf.MoveTowardsAngle(
                currentYaw,
                0f,
                _unitData.IdleTurretRotationSpeed * Time.deltaTime);

            _turret.localRotation = Quaternion.Euler(0f, newYaw, 0f);

            MoveGunPitch(0f);
        }

        /// <summary>
        /// Повертає true, коли ціль не є null і її GameObject активний в ієрархії.
        /// </summary>
        protected bool IsTargetValid(Transform target)
        {
            if (target == null || !target.gameObject.activeInHierarchy ||
                target.GetComponentInParent<UnitCombat>() is { IsDead: true } ||
                target.GetComponentInParent<BuildingHealth>() is { IsDead: true })
                return false;

            if (target.GetComponentInParent<IDamageable>() is not Component damageable ||
                !FogOfWar.CanSee(Team, damageable.transform.position))
                return false;

            if (target.GetComponentInParent<BattlefieldInterior>() is { } interior)
                return interior.CanAttack(Team) && (interior.IsOwnedStructure || _manualAttackTarget == target);
            ITeam targetTeam = target.GetComponentInParent<ITeam>();
            return targetTeam != null && TeamRelations.AreHostile(Team, targetTeam.Team);
        }

        /// <summary>
        /// Повертає центр меж колайдера цілі (кешований для кожної цілі) або позицію її трансформу
        /// як запасний варіант, для точного наведення на тіло юніта.
        /// </summary>
        protected Vector3 GetTargetPoint(Transform target)
        {
            if (target != _cachedColliderTarget)
            {
                _cachedColliderTarget = target;
                _cachedTargetCollider = target.GetComponentInParent<Collider>();
            }

            if (_cachedTargetCollider != null)
                return _cachedTargetCollider.bounds.center;

            return target.position;
        }

        /// <summary>
        /// Повертає відстань XZ до targetPoint як частку [0, 1] від AttackRange.
        /// Використовується артилерією для змішування кута підйому та ймовірності влучання залежно від дистанції.
        /// </summary>
        protected float GetDistanceRatio(Vector3 targetPoint)
        {
            Vector2 from = new Vector2(transform.position.x, transform.position.z);
            Vector2 to = new Vector2(targetPoint.x, targetPoint.z);
            float distance = Vector2.Distance(from, to);

            if (_unitData == null || _unitData.AttackRange <= 0f)
                return 1f;

            return Mathf.Clamp01(distance / _unitData.AttackRange);
        }

        /// <summary>
        /// Повертає true, коли поточна швидкість NavMeshAgent досягає або перевищує speedThreshold.
        /// Використовується артилерією для застосування штрафу точності при стрільбі по рухомій цілі.
        /// </summary>
        protected bool IsMoving(float speedThreshold)
        {
            if (_agent == null || !_agent.enabled)
                return false;

            return _agent.velocity.magnitude >= speedThreshold;
        }

        /// <summary>
        /// Пускає промінь вниз з 30 одиниць над заданою точкою для прив'язки до геометрії терену/землі.
        /// </summary>
        protected Vector3 SnapToGround(Vector3 point)
        {
            Vector3 origin = point + Vector3.up * 30f;

            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 80f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point;

            return point;
        }
    }
}
