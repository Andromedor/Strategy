using Strategy.Buildings;
using Strategy.Data;
using Strategy.Units;
using UnityEngine;

namespace Strategy.Core
{
    public sealed class TeamResearchState
    {
        private readonly TeamType _team;
        public int Completed { get; private set; }
        public int Pending { get; private set; } = -1;
        public float Remaining { get; private set; }
        public int Level => Has(Technology.OrganizationII) ? 2 : Has(Technology.OrganizationI) ? 1 : 0;

        internal TeamResearchState(TeamType team) => _team = team;
        public bool Has(Technology tech) => (Completed & (1 << (int)tech)) != 0;

        public bool Available(int option) => option >= 0 && option <= (int)Technology.CrossTraining &&
            Pending < 0 && !Has((Technology)option) &&
            (option != (int)Technology.OrganizationII || Has(Technology.OrganizationI));

        internal bool Start(SupportCenter center, int option, ResourceManager economy)
        {
            if (!Available(option) || !center || center.Medical || !center.Ready(_team)) return false;
            var project = center.Rules.Project((Technology)option);
            Pending = option;
            Remaining = project.Seconds;
            if (economy.Spend(_team, project.Cost)) return true;
            Pending = -1;
            Remaining = 0;
            return false;
        }

        internal void Tick(float seconds)
        {
            if (Pending < 0 || !SupportCenter.Find(_team, false)) return;
            Remaining = Mathf.Max(0, Remaining - seconds);
            if (Remaining > 0) return;
            Completed |= 1 << Pending;
            Pending = -1;
        }

        internal void Restore(int completed, int pending, float remaining)
        {
            Completed = completed;
            Pending = -1;
            if (Available(pending)) Pending = pending;
            Remaining = Pending < 0 ? 0 : Mathf.Max(0, remaining);
        }
    }
}
