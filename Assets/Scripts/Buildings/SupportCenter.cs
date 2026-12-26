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
    }
}
