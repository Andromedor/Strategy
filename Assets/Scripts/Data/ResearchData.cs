using System;
using UnityEngine;

namespace Strategy.Data
{
    public enum Technology { OrganizationI, OrganizationII, Infantry, Heavy, Melee, CrossTraining }

    [Serializable]
    public struct ResearchProject
    {
        public string Title;
        [Min(1)] public int Cost;
        [Min(.1f)] public float Seconds;
        [Min(1)] public float Multiplier;

        public ResearchProject(string title, int cost, float seconds, float multiplier = 1)
        {
            Title = title;
            Cost = cost;
            Seconds = seconds;
            Multiplier = multiplier;
        }
    }

    [CreateAssetMenu(menuName = "RTS/Research")]
    public sealed class ResearchData : ScriptableObject
    {
        public ResearchProject OrganizationI = new("Організація I", 130, 15);
        public ResearchProject OrganizationII = new("Організація II", 220, 24);
        public ResearchProject Infantry = new("Стрілецька зброя", 110, 12, 1.12f);
        public ResearchProject Heavy = new("Важка зброя", 140, 15, 1.15f);
        public ResearchProject Melee = new("Ближній бій", 95, 10, 1.15f);
        public ResearchProject CrossTraining = new("Перехресна підготовка", 150, 18);
        public UnitData[] Arsenal;
        [Min(1)] public int RearmCost = 35;
        [Min(.1f)] public float HealingPerSecond = 4;
        [Range(0.1f, 1f)] public float ReplacementCostMultiplier = 0.75f;

        public ResearchProject Project(Technology tech) => tech switch
        {
            Technology.OrganizationI => OrganizationI,
            Technology.OrganizationII => OrganizationII,
            Technology.Infantry => Infantry,
            Technology.Heavy => Heavy,
            Technology.Melee => Melee,
            Technology.CrossTraining => CrossTraining,
            _ => throw new ArgumentOutOfRangeException(nameof(tech))
        };
    }
}
