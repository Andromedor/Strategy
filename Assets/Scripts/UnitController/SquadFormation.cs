using UnityEngine;
using Strategy.Buildings;

namespace Strategy.Units
{
    internal sealed class SquadFormation
    {
        private readonly SquadController _squad;
        private readonly Vector3[] _positions;
        private readonly UnitPathQuery _query = new();
        private Quaternion _rotation = Quaternion.identity;
        private int _occupied;

        public SquadFormation(SquadController squad)
        {
            _squad = squad;
            _positions = new Vector3[squad.Members.Length];
        }

        public void Face(Vector3 goal)
        {
            Vector3 direction = goal - _squad.Leader.transform.position;
            direction.y = 0;
            if (direction.sqrMagnitude > .01f) _rotation = Quaternion.LookRotation(direction);
        }

        public void Arrange(Vector3 anchor, UnitCombat pickup = null)
        {
            _occupied = 0;
            var interior = BattlefieldInterior.FindForTeam(anchor,_squad.Team);
            if (interior != null && interior.Capacity > 0)
            {
                int slot = 0;
                foreach (var unit in _squad.Members)
                {
                    if (!unit) continue;
                    while(slot<interior.Capacity && !interior.IsSlotFree(slot,_squad))slot++;
                    int index = slot++;
                    Vector3 position = index < interior.Capacity ? interior.Slot(index) : interior.Exterior(index-interior.Capacity);
                    if (!Assign(unit, position, position, true))
                    {
                        var fallback=interior.IsOwnedStructure?interior.Exterior(index):position;
                        Assign(unit,fallback,fallback);
                    }
                }
                return;
            }
            if (pickup) Assign(pickup, anchor, anchor);
            // Заповнюємо стрій після втрат, зберігаючи постійні номери вакансій.
            int front = 0, middle = 0, rear = 0;
            foreach (var unit in _squad.Members)
            {
                if (unit == null || unit == pickup) continue;
                int row = unit.Role.Row;
                int column = row < 0 ? rear++ : row > 0 ? front++ : middle++;
                if (pickup && row == 0) column++;
                float x = column == 0 ? 0 : ((column + 1) / 2) * (column % 2 == 1 ? -1 : 1);
                Vector3 offset = _rotation * new Vector3(x, 0, row) * _squad.Data.Spacing;
                Vector3 preferred = anchor + offset;
                if (_squad.IsAi && _squad.Order == SquadOrder.Attack && _squad.Target &&
                    unit.WeaponData && !unit.WeaponData.IsMelee && TryAssignCover(unit, preferred)) continue;
                Assign(unit, preferred, anchor);
            }
        }

        // Ігровий рейтинг позицій: локальна сітка навігації, без глобального пошуку.
        private bool TryAssignCover(UnitCombat unit, Vector3 preferred)
        {
            var agent = unit.Navigation;
            if (!agent || !agent.isOnNavMesh || !BattlefieldCover.HasCover) return false;
            Vector3 target = _squad.Target.position;
            int obstacleMask = LayerMask.GetMask("Obstacle");
            Vector3 best = default;
            CoverGrade bestGrade = CoverGrade.None;
            for (int i = 0; i < 9; i++)
            {
                Vector3 candidate = preferred + (i == 0 ? Vector3.zero :
                    Quaternion.Euler(0, (i-1)*45f, 0) * Vector3.right * 2.5f);
                if (!UnitPathQuery.Sample(agent, candidate, .8f, out var hit) || Occupied(hit.position) ||
                    (hit.position-target).sqrMagnitude > unit.AttackRange * unit.AttackRange ||
                    Physics.Linecast(hit.position + Vector3.up, target, obstacleMask, QueryTriggerInteraction.Ignore)) continue;
                var grade = BattlefieldCover.At(hit.position,_squad.Team);
                if ((int)grade <= (int)bestGrade || !_query.TryResolve(agent, hit.position, out var goal, true)) continue;
                bestGrade = grade;
                best = goal;
            }
            if (bestGrade == CoverGrade.None || !agent.SetDestination(best)) return false;
            _positions[_occupied++] = best;
            unit.SlotDestination = best;
            return true;
        }

        public UnitCombat Defend(Strategy.Buildings.OutpostCaptureZone zone, UnitCombat preferred)
        {
            _occupied = 0;
            UnitCombat carrier = null;
            if (zone.IsPrimary(_squad))
            {
                if (preferred && !preferred.IsDead && Assign(preferred, zone.Flag, zone.Flag, true))
                    carrier = preferred;
                else foreach (var unit in _squad.Members)
                    if (unit && unit.isActiveAndEnabled && unit.UnitData.IsInfantry &&
                        Assign(unit, zone.Flag, zone.Flag, true))
                    {
                        carrier = unit;
                        break;
                    }
            }
            int index = 0;
            foreach (var unit in _squad.Members)
            {
                if (!unit || unit == carrier) continue;
                var point = zone.GuardPoint(index++, _squad.Count - (carrier ? 1 : 0));
                Assign(unit, point, point);
            }
            return carrier;
        }

        public bool Assign(UnitCombat unit, Vector3 preferred, Vector3 fallback, bool strict = false)
        {
            var agent = unit.Navigation;
            if (!agent || !agent.isOnNavMesh) return false;
            for (int i = 0; i < (strict ? 1 : 10); i++)
            {
                Vector3 candidate = i == 0 ? preferred :
                    fallback + Quaternion.Euler(0, i * 137.5f, 0) * Vector3.right *
                    (_squad.Data.Spacing * Mathf.Sqrt(i));
                if (!UnitPathQuery.Sample(agent, candidate, strict ? .8f : 2.5f, out var hit) ||
                    (_squad.Zone && !_squad.Zone.Contains(hit.position)) ||
                    Occupied(hit.position) || !_query.TrySetPath(agent, hit.position, out var goal)) continue;
                _positions[_occupied++] = goal;
                unit.SlotDestination = goal;
                return true;
            }
            unit.SlotDestination = unit.transform.position;
            agent.ResetPath();
            return false;
        }

        private bool Occupied(Vector3 candidate)
        {
            for (int i = 0; i < _occupied; i++)
                if ((_positions[i] - candidate).sqrMagnitude < 1f) return true;
            return false;
        }

        public void Maintain()
        {
            var center = _squad.Leader.transform.position;
            float limit = _squad.Data.Cohesion;
            // Після захоплення бійці можуть утримувати позиції далі за радіус згуртування.
            // Підтягування до командира в цьому стані змушувало їх без кінця повертатись назад.
            bool stationary = _squad.Order is SquadOrder.Idle or SquadOrder.Hold or SquadOrder.Reinforce;
            bool regroup = !stationary && _squad.Order != SquadOrder.Capture &&
                           BattlefieldInterior.FindForTeam(_squad.Goal, _squad.Team) == null;
            foreach (var unit in _squad.Members)
            {
                if (unit == null || unit.IsChargingMelee) continue;
                var agent = unit.Navigation;
                if (!agent || !agent.isOnNavMesh || agent.pathPending) continue;
                var offset = unit.transform.position - center;
                Vector3 goal = regroup && offset.sqrMagnitude > limit * limit ? center : unit.SlotDestination;
                if ((goal - unit.transform.position).sqrMagnitude < 1.2f) continue;
                if (agent.hasPath && (agent.destination - goal).sqrMagnitude <= 4f) continue;
                // Зберігаємо короткий маневр звільнення проїзду, поки загін не отримав наказ рухатись.
                if (stationary && unit.TryGetComponent<UnitTrafficCoordinator>(out var traffic) &&
                    traffic.IsClearingCorridor) continue;
                agent.SetDestination(goal);
            }
        }
    }
}
