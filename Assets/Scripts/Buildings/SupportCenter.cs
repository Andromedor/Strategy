using Strategy.Data;
using Strategy.Units;
using UnityEngine;

namespace Strategy.Buildings
{
    [RequireComponent(typeof(BuildingHealth), typeof(TeamComponent), typeof(BuildingConstructionState))]
    public sealed class SupportCenter : MonoBehaviour
    {
        public bool Medical;
        public ResearchData Rules;
        private BuildingHealth _health;
        private TeamComponent _team;
        private BuildingConstructionState _construction;

        private void Awake()
        {
            _health = GetComponent<BuildingHealth>();
            _team = GetComponent<TeamComponent>();
            _construction = GetComponent<BuildingConstructionState>();
        }

        public bool Ready(TeamType team) => isActiveAndEnabled && Rules && _team && _team.Team == team &&
            _health.isActiveAndEnabled && !_health.IsDead && _construction.IsComplete;

        public static SupportCenter Find(TeamType team, bool medical)
        {
            foreach (var health in BuildingHealth.All)
                if (health && health.TryGetComponent(out SupportCenter center) &&
                    center.Medical == medical && center.Ready(team)) return center;
            return null;
        }

        public static bool IsBase(ConstructionCenter center, TeamType team) =>
            center && center.isActiveAndEnabled && !center.GetComponentInParent<Outpost>() &&
            center.TryGetOwningTeam(out var owner) && owner == team && !BuildingConstructionState.IsConstructing(center) &&
            center.TryGetComponent(out BuildingHealth health) && health.isActiveAndEnabled && !health.IsDead;

        public static ConstructionCenter Home(SquadController squad)
        {
            if (squad.Count == 0) return null;
            foreach (var center in ConstructionCenter.All)
            {
                if (!IsBase(center, squad.Team)) continue;
                bool inside = true;
                foreach (var unit in squad.Members)
                    if (unit && (!unit.isActiveAndEnabled || !center.IsInsideBuildArea(unit.transform.position)))
                    {
                        inside = false;
                        break;
                    }
                if (inside) return center;
            }
            return null;
        }
    }
}
