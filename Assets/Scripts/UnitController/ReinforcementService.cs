using System.Collections.Generic;
using Strategy.Buildings;
using Strategy.Core;
using UnityEngine;

namespace Strategy.Units
{
    public sealed class ReinforcementService
    {
        private readonly SquadController _squad;
        private readonly Queue<int> _paid = new();
        private readonly UnitPathQuery _query = new();
        private float _lastTick = -1;
        public int Pending => _paid.Count;
        public float Remaining { get; private set; }
        public int[] PaidSlots => _paid.ToArray();

        public ReinforcementService(SquadController squad) => _squad = squad;

        public int Vacancy
        {
            get
            {
                for (int i = 0; i < _squad.Capacity; i++)
                    if (!_squad.Members[i] && !_paid.Contains(i)) return i;
                return -1;
            }
        }

        public int CostForSlot(int slot)
        {
            if (slot < 0 || slot >= _squad.Capacity)
                return 0;
            int fullCost = _squad.Data.Slots[slot].Recruit.Cost;
            if (!_squad.HasPopulatedSlot(slot))
                return fullCost;
            float multiplier = _squad.Data.Rules ? _squad.Data.Rules.ReplacementCostMultiplier : 1f;
            return Mathf.Max(1, Mathf.CeilToInt(fullCost * Mathf.Clamp(multiplier, 0.1f, 1f)));
        }

        public bool Enqueue()
        {
            int slot = Vacancy;
            if (slot < 0 || !_squad.Leader || _squad.Locked || !ResourceManager.Instance ||
                !SupportCenter.Find(_squad.Team, true) || !SupportCenter.Home(_squad)) return false;
            var recruit = _squad.Data.Slots[slot].Recruit;
            if (!ResourceManager.Instance.Spend(_squad.Team, CostForSlot(slot))) return false;
            _paid.Enqueue(slot);
            if (Pending == 1) Remaining = recruit.ProductionTime;
            return true;
        }

        internal void Restore(int[] slots, float remaining)
        {
            _paid.Clear();
            if (slots == null) return;
            foreach (int slot in slots)
                if (slot >= 0 && slot < _squad.Capacity && !_squad.Members[slot] && !_paid.Contains(slot))
                    _paid.Enqueue(slot);
            Remaining = Mathf.Max(0, remaining);
        }

        internal bool Tick(float now)
        {
            float dt = _lastTick < 0 ? 0 : Mathf.Clamp(now - _lastTick, 0, 1);
            _lastTick = now;
            if (_squad.Locked || !ResourceManager.Instance || !_squad.Data.Rules) return false;
            bool injured = false;
            foreach (var member in _squad.Members)
                if (member && member.CurrentHealth < member.MaxHealth) { injured = true; break; }
            if (!injured && Pending == 0) return false;
            var home = SupportCenter.Home(_squad);
            if (!home || !SupportCenter.Find(_squad.Team, true)) return false;
            if (injured)
                foreach (var member in _squad.Members)
                    if (member) member.Heal(_squad.Data.Rules.HealingPerSecond * dt);
            if (Pending == 0 || _squad.Order is not (SquadOrder.Idle or SquadOrder.Hold or SquadOrder.Reinforce))
                return false;

            // Списання при замовленні резервує повну вартість навіть під час паузи.
            int slot = _paid.Peek();
            if (slot >= _squad.Capacity || _squad.Members[slot]) return false;
            Remaining = Mathf.Max(0, Remaining - dt);
            if (Remaining > 0) return true;
            var leader = _squad.Leader;
            if (!leader.Navigation || !leader.Navigation.isOnNavMesh) return true;
            var point = leader.transform.position + leader.transform.right * _squad.Data.Spacing;
            if (!UnitPathQuery.Sample(leader.Navigation, point, 3, out var hit) ||
                !home.IsInsideBuildArea(hit.position) ||
                !_query.TryResolve(leader.Navigation, hit.position, out var spawn, true)) return true;
            var unit = Object.Instantiate(_squad.Data.Slots[slot].Model.Prefab, spawn,
                leader.transform.rotation, leader.transform.parent);
            TeamObjectSetup.AssignTeam(unit, _squad.Team);
            TeamObjectSetup.AssignUnitLayer(unit, _squad.Team);
            _squad.Attach(slot, unit.GetComponent<UnitCombat>());
            _paid.Dequeue();
            Remaining = Pending == 0 ? 0 : _squad.Data.Slots[_paid.Peek()].Recruit.ProductionTime;
            return Pending > 0;
        }

        internal ConstructionCenter Destination(out Vector3 point)
        {
            point = default;
            ConstructionCenter best = null;
            if (!_squad.Leader || !_squad.Leader.Navigation || !_squad.Leader.Navigation.isOnNavMesh) return null;
            var agent = _squad.Leader.Navigation;
            float nearest = float.PositiveInfinity;
            foreach (var home in ConstructionCenter.All)
            {
                if (!SupportCenter.IsBase(home, _squad.Team)) continue;
                Vector3 direction = agent.transform.position - home.Position;
                direction.y = 0;
                if (direction.sqrMagnitude >= nearest) continue;
                if (direction.sqrMagnitude < .01f) direction = Vector3.forward;
                for (int i = 0; i < 8; i++)
                {
                    var candidate = home.Position + Quaternion.Euler(0, i * 45, 0) * direction.normalized * (home.BuildRadius * .62f);
                    if (!UnitPathQuery.Sample(agent, candidate, 3, out var hit) || !home.IsInsideBuildArea(hit.position) ||
                        !_query.TryResolve(agent, hit.position, out var goal, true)) continue;
                    nearest = direction.sqrMagnitude;
                    point = goal;
                    best = home;
                    break;
                }
            }
            return best;
        }
    }
}
