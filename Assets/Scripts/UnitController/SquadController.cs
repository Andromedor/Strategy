using System;
using Strategy.Core;
using Strategy.Maps;
using Strategy.Buildings;
using Strategy.Data;
using UnityEngine;

namespace Strategy.Units
{
    public enum SquadOrder { Idle, Move, Attack, AttackMove, Hold, Capture, Retreat, Reinforce }
    public enum SquadStance { Aggressive, HoldPosition, HoldFire }

    public sealed class SquadController
    {
        private readonly SquadFormation _formation;
        private readonly UnitPathQuery _path = new();
        private Vector3 _lastTarget;
        private float _nextCheck;
        private bool _regroup, _engaged;
        private BattlefieldInterior _assignedInterior;
        internal SquadController TargetSquad { get; private set; }
        internal Vector3 LastKnownTarget => _lastTarget;
        public string Id { get; internal set; } = Guid.NewGuid().ToString("N");
        public SquadData Data { get; }
        public TeamType Team { get; }
        public UnitCombat[] Members { get; }
        private readonly bool[] _populatedSlots;
        public UnitCombat Leader { get; private set; }
        public SquadOrder Order { get; private set; }
        public SquadStance Stance { get; private set; }
        public Vector3 Goal { get; private set; }
        public Transform Target { get; private set; }
        public int Count { get; private set; }
        public int CoveredCount
        {
            get
            {
                int result = 0;
                foreach (var member in Members) if (member && member.CurrentCover != CoverGrade.None) result++;
                return result;
            }
        }
        public int SuppressedCount
        {
            get
            {
                int result = 0;
                foreach (var member in Members) if (member && member.Suppression >= .55f) result++;
                return result;
            }
        }
        internal bool IsAi
        {
            get
            {
                var settings = MatchTeamSettings.Active;
                if (!settings) return false;
                foreach (var slot in settings.Teams)
                    if (slot.Team == Team) return slot.Controller == TeamControllerKind.AI;
                return false;
            }
        }
        public TeamResearchState Research => ResourceManager.Instance ? ResourceManager.Instance.Research(Team) : null;
        public int Capacity => Data.Capacity(Research?.Level ?? 0);
        public SquadEquipment Equipment { get; }
        public ReinforcementService Recovery { get; }
        private ConstructionCenter _home;
        private float _retreatCheck;
        private Vector3 _retreatProgress;
        public OutpostCaptureZone Zone { get; private set; }
        public UnitCombat Carrier { get; private set; }
        public bool Locked => Order == SquadOrder.Retreat;

        private SquadController(SquadData data, TeamType team)
        {
            Data = data;
            Team = team;
            Members = new UnitCombat[data.Slots.Length];
            _populatedSlots = new bool[data.Slots.Length];
            _formation = new SquadFormation(this);
            Equipment = new SquadEquipment(this);
            Recovery = new ReinforcementService(this);
        }

        public static SquadController Form(SquadData data, UnitCombat[] members)
        {
            if (members == null) return null;
            var first = Array.Find(members, m => m != null);
            if (!first || !data || !data.Valid || members.Length > data.Slots.Length) return null;
            for (int i = 0; i < members.Length; i++)
            {
                var unit = members[i];
                if (!unit) continue;
                if (unit.IsDead || !unit.Loadout || unit.Team != first.Team || unit.Squad != null ||
                    Array.IndexOf(members, unit) != i) return null;
            }
            var squad = new SquadController(data, first.Team);
            for (int i = 0; i < members.Length; i++)
                if (members[i] != null) squad.Attach(i, members[i]);
            squad.Goal = first.transform.position;
            return squad;
        }

        internal static void FromLegacy(UnitCombat unit, GameAssetRegistry registry)
        {
            var data = registry.FindSquad(unit.UnitData, out int slot);
            if (!data) return;
            var roster = new UnitCombat[data.Slots.Length];
            roster[slot] = unit;
            Form(data, roster)?.RestoreLeader(slot);
        }

        // Знижка стосується лише місця, на якому вже був боєць.
        internal bool HasPopulatedSlot(int index) =>
            index >= 0 && index < _populatedSlots.Length && _populatedSlots[index];

        internal bool[] CopyPopulatedSlots() => (bool[])_populatedSlots.Clone();

        internal void RestorePopulatedSlots(bool[] saved)
        {
            for (int i = 0; i < _populatedSlots.Length; i++)
            {
                // У старих сейвах відомі лише стартові та фактично живі бійці.
                bool previous = saved == null || saved.Length == 0 ? i < Data.Initial : i < saved.Length && saved[i];
                _populatedSlots[i] |= previous;
            }
        }

        internal void RestoreLeader(int index)
        {
            if (index >= 0 && index < Members.Length && Members[index]) Leader = Members[index];
            _regroup = false;
        }

        internal void Attach(int index, UnitCombat unit)
        {
            if (Members[index] || unit.IsDead || unit.Squad != null || unit.Team != Team) return;
            Members[index] = unit;
            _populatedSlots[index] = true;
            unit.Squad = this;
            unit.Role = Data.Slots[index];
            unit.SlotDestination = unit.transform.position;
            if (!Leader) Leader = unit;
            else if (Leader.TryGetComponent(out UnitSelectionState selection) && selection.IsSelected &&
                unit.TryGetComponent(out UnitSelectionState state)) state.JoinSelection();
            Count++;
            _regroup = true;
        }

        internal void Remove(UnitCombat unit)
        {
            int index = Array.IndexOf(Members, unit);
            if (index < 0) return;
            Members[index] = null;
            Count--;
            if (Carrier == unit) Carrier = null;
            if (Count == 0 && Zone) Zone.Leave(this);
            if (Leader == unit) Leader = Array.Find(Members, m => m != null);
            _regroup = true;
        }

        public static GameObject Root(GameObject unit)
        {
            if (unit && unit.TryGetComponent(out UnitCombat combat) && combat.Squad != null)
                return combat.Squad.Leader ? combat.Squad.Leader.gameObject : null;
            return unit;
        }

        public bool Move(Vector3 position, bool attackMove)
        {
            if (Locked || !Leader || !Leader.Navigation || !Leader.Navigation.isOnNavMesh ||
                !UnitPathQuery.Sample(Leader.Navigation, position, 6, out var hit) ||
                !_path.TryResolve(Leader.Navigation, hit.position, out var goal)) return false;
            Begin(attackMove ? SquadOrder.AttackMove : SquadOrder.Move, goal);
            var item = InfantryWeapon.Nearest(Goal, 1.25f);
            UnitCombat receiver = null;
            if (item)
            {
                foreach (var member in Members)
                {
                    if (!member || member.Loadout.Staggered || !member.Loadout.CanScavenge(item)) continue;
                    if (!receiver || !member.WeaponData) receiver = member;
                    if (!member.WeaponData) break;
                }
            }
            _assignedInterior = BattlefieldInterior.FindForTeam(Goal,Team);
            _formation.Arrange(Goal, receiver);
            EventManager.RaiseUnitMoveCommand(Leader.gameObject, Goal);
            if (receiver && receiver != Leader)
            {
                Leader.Loadout.CancelPickup();
                receiver.Loadout.RequestPickup(item);
            }
            return true;
        }

        public bool Attack(Transform target)
        {
            if (Locked || !Leader || !target) return false;
            var enemy = target.GetComponentInParent<UnitCombat>();
            var enemySquad = enemy ? enemy.Squad : null;
            if (enemy && enemy.IsDead) return false;
            if (Order == SquadOrder.Attack && Target == target && TargetSquad == enemySquad) return true;
            Begin(SquadOrder.Attack, target.position);
            TargetSquad = enemySquad;
            Target = enemy ? enemy.transform : target;
            Approach();
            return true;
        }

        // Команда спрямована на загін, а не на одного бійця. Не шукаємо невидимих противників.
        internal UnitCombat FindVisibleMember(TeamType observer, Vector3 origin, Transform preferred = null)
        {
            if (!TeamRelations.AreHostile(observer, Team)) return null;
            UnitCombat nearest = null;
            float best = float.PositiveInfinity;
            foreach (var member in Members)
            {
                if (!member || member.IsDead || !member.gameObject.activeInHierarchy ||
                    !TeamRelations.AreHostile(observer, member.Team) ||
                    !FogOfWar.CanSee(observer, member.transform.position)) continue;
                if (member.transform == preferred) return member;
                float distance = (member.transform.position - origin).sqrMagnitude;
                if (distance >= best) continue;
                nearest = member;
                best = distance;
            }
            return nearest;
        }

        internal void RestoreSquadAttack(SquadController enemySquad, Transform preferred, Vector3 lastKnown)
        {
            if (Locked || !Leader || enemySquad == null || enemySquad.Count == 0 ||
                !TeamRelations.AreHostile(Team, enemySquad.Team)) return;
            var member = enemySquad.FindVisibleMember(Team, Leader.transform.position, preferred);
            if (member) { Attack(member.transform); return; }
            Begin(SquadOrder.Attack, lastKnown);
            TargetSquad = enemySquad;
            _lastTarget = lastKnown;
            _formation.Arrange(lastKnown);
        }

        private bool RefreshSquadAttack()
        {
            if (TargetSquad.Count == 0 || !TeamRelations.AreHostile(Team, TargetSquad.Team))
            {
                Begin(SquadOrder.Idle, Leader.transform.position);
                return false;
            }
            var next = TargetSquad.FindVisibleMember(Team, Leader.transform.position, Target);
            if (!next)
            {
                // Пам'ятаємо наказ та останню видиму позицію, але не стежимо за рухом у тумані.
                if (!ReferenceEquals(Target, null) || _regroup)
                {
                    Target = null;
                    Goal = _lastTarget;
                    _assignedInterior = BattlefieldInterior.FindForTeam(Goal, Team);
                    foreach (var member in Members) if (member) member.ClearSquadTarget();
                    _formation.Face(Goal);
                    _formation.Arrange(Goal);
                }
                return false;
            }
            if (Target != next.transform)
            {
                Target = next.transform;
                _formation.Face(Target.position);
                Approach();
                return false;
            }
            return true;
        }

        private void Approach()
        {
            _lastTarget = Target.position;
            Vector3 point = _lastTarget;
            var collider = Target.GetComponentInParent<Collider>();
            if (collider) point = collider.ClosestPoint(Leader.transform.position);
            float range = float.MaxValue;
            foreach (var m in Members)
                if (m && m.WeaponData)
                {
                    m.Loadout?.SelectForTarget(Target);
                    range = Mathf.Min(range, m.AttackRange);
                }
            if (range == float.MaxValue) range = 1;
            Vector3 direction = Leader.transform.position - point;
            direction.y = 0;
            Goal = point + direction.normalized * Mathf.Min(direction.magnitude, range * .72f);
            _assignedInterior = BattlefieldInterior.FindForTeam(Goal,Team);
            _formation.Arrange(Goal);
            foreach (var m in Members) if (m) m.SetManualAttackTarget(Target);
        }

        internal void YieldFlag()
        {
            Carrier = null;
            _regroup = true;
        }

        public bool Capture(OutpostCaptureZone zone, UnitCombat preferred = null)
        {
            if (Locked || !Leader || !zone || !zone.CanTake(Team) ||
                !Leader.Navigation || !Leader.Navigation.isOnNavMesh) return false;
            if (zone == Zone) return true;
            Begin(SquadOrder.Capture, zone.Flag);
            Zone = zone;
            zone.Join(this);
            Carrier = _formation.Defend(zone, preferred);
            if (zone.IsPrimary(this) && !Carrier)
            {
                Hold();
                return false;
            }
            return true;
        }

        // Репліка ніколи не виконує маршрут, захоплення або поповнення сама.
        internal void ApplyNetworkRoster(UnitCombat[] roster, int leader, int carrier, SquadOrder order,
            SquadStance stance, Vector3 goal, Transform target, OutpostCaptureZone zone)
        {
            for (int i = 0; i < Members.Length; i++)
            {
                if (Members[i] == roster[i]) continue;
                if (Members[i] && Members[i].Squad == this) Members[i].Squad = null;
                Members[i] = roster[i];
                if (Members[i]) { Members[i].Squad = this; Members[i].Role = Data.Slots[i]; }
            }
            Count = 0;
            foreach (var member in Members) if (member) Count++;
            Leader = leader >= 0 && leader < Members.Length && Members[leader] ?
                Members[leader] : Array.Find(Members, m => m);
            Carrier = carrier >= 0 && carrier < Members.Length ? Members[carrier] : null;
            Order = order;
            Stance = stance;
            Goal = goal;
            Target = target;
            Zone = zone;
        }

        internal void RestoreOrder(SquadOrder order, Vector3 goal)
        {
            Order = order;
            Goal = goal;
        }

        public bool Retreat()
        {
            if (!Leader || SupportCenter.Home(this)) return false;
            _home = Recovery.Destination(out var goal);
            if (!_home) return false;
            Begin(SquadOrder.Retreat, goal);
            _retreatCheck = 0;
            _formation.Arrange(goal);
            return true;
        }

        private void CheckRetreat(float now)
        {
            if (SupportCenter.Home(this))
            {
                Begin(SquadOrder.Idle, Leader.transform.position);
                return;
            }
            if (!SupportCenter.IsBase(_home, Team))
            {
                if (!Retreat()) Begin(SquadOrder.Idle, Leader.transform.position);
                return;
            }
            if (_retreatCheck > now) return;
            var farthest = Leader;
            foreach (var m in Members)
                if (m && (m.transform.position - Goal).sqrMagnitude > (farthest.transform.position - Goal).sqrMagnitude)
                    farthest = m;
            if (_retreatCheck > 0 && (farthest.transform.position - _retreatProgress).sqrMagnitude < .25f)
                Begin(SquadOrder.Idle, Leader.transform.position);
            _retreatCheck = now + 5;
            _retreatProgress = farthest.transform.position;
        }

        public bool Hold()
        {
            if (Locked || !Leader) return false;
            Begin(SquadOrder.Hold, Leader.transform.position);
            return true;
        }

        public void SetStance(SquadStance stance)
        {
            Stance = stance;
            if (stance == SquadStance.HoldPosition && !Zone) Hold();
            if (stance == SquadStance.HoldFire && Order != SquadOrder.Attack)
                foreach (var m in Members) if (m) m.ClearSquadTarget();
        }

        private void Begin(SquadOrder order, Vector3 goal)
        {
            if (Zone) Zone.Leave(this);
            Zone = null;
            Carrier = null;
            Order = order;
            Goal = goal;
            Target = null;
            TargetSquad = null;
            _assignedInterior = null;
            _regroup = _engaged = false;
            _formation.Face(goal);
            foreach (var unit in Members)
            {
                if (!unit) continue;
                unit.ClearSquadTarget();
                unit.SlotDestination = unit.transform.position;
                if (unit.Navigation && unit.Navigation.isOnNavMesh) unit.Navigation.ResetPath();
            }
        }

        internal bool CanFire(UnitCombat member) => !Locked && member != Carrier &&
            (Stance != SquadStance.HoldFire || Order == SquadOrder.Attack);

        internal void Tick(float now)
        {
            if (now < _nextCheck && !_regroup) return;
            _nextCheck = now + .5f;
            if (_assignedInterior != null && _assignedInterior.IsDestroyed)
            {
                var lostInterior = _assignedInterior;
                _assignedInterior = null;
                // Ігровий бот залишає знищений об'єкт, не скасовуючи захоплення чи відступ.
                if (IsAi && Order is (SquadOrder.Idle or SquadOrder.Hold or SquadOrder.Move or SquadOrder.AttackMove) &&
                    Move(lostInterior.Exterior(0), false)) return;
                _regroup = true;
                if (Order == SquadOrder.Idle || Order == SquadOrder.Hold) Goal = Leader.transform.position;
            }
            if (Locked) CheckRetreat(now);
            if (Recovery.Tick(now)) Order = SquadOrder.Reinforce;
            else if (Order == SquadOrder.Reinforce) Order = SquadOrder.Idle;
            if (Order == SquadOrder.Capture)
            {
                if (!Zone || !Zone.CanTake(Team)) { Hold(); return; }
                if (_regroup || (!Carrier && Zone.IsPrimary(this)))
                    Carrier = _formation.Defend(Zone, Carrier);
                _regroup = false;
                _formation.Maintain();
                return;
            }
            if (Order == SquadOrder.Attack)
            {
                if (TargetSquad != null)
                {
                    if (RefreshSquadAttack() && (_regroup || (Target.position - _lastTarget).sqrMagnitude > 2.25f))
                        Approach();
                }
                else if (!Target || !Target.gameObject.activeInHierarchy)
                    Begin(SquadOrder.Idle, Leader.transform.position);
                else if (!FogOfWar.CanSee(Team, Target.position))
                    Move(_lastTarget, true);
                else if (!PlayerCommandExecutor.CanAttackTarget(Team, Target))
                    Begin(SquadOrder.Idle, Leader.transform.position);
                else if (_regroup || (Target.position - _lastTarget).sqrMagnitude > 2.25f) Approach();
            }
            else if (Order == SquadOrder.AttackMove)
            {
                bool stop = Stance == SquadStance.Aggressive && Array.Exists(Members, m => m && m.IsAiming);
                if (stop && !_engaged)
                {
                    foreach (var m in Members)
                        if (m && m.Navigation && m.Navigation.isOnNavMesh) m.Navigation.ResetPath();
                }
                if (!stop && _engaged) _regroup = true;
                _engaged = stop;
                if (stop) return;
            }
            if (_regroup && Order != SquadOrder.Attack)
            {
                if (Order == SquadOrder.Idle || Order == SquadOrder.Hold || Order == SquadOrder.Reinforce)
                    Goal = Leader.transform.position;
                _formation.Arrange(Goal);
            }
            _regroup = false;
            _formation.Maintain();
            if (Order == SquadOrder.Move || Order == SquadOrder.AttackMove)
            {
                foreach (var m in Members)
                    if (m && (m.transform.position - m.SlotDestination).sqrMagnitude > 1.2f) return;
                Order = SquadOrder.Idle;
            }
        }
    }
}
