using UnityEngine;

namespace Strategy.Data
{
    [CreateAssetMenu(menuName = "RTS/Squad")]
    public sealed class SquadData : ScriptableObject
    {
        public string Id, Title;
        public InfantryRole[] Slots;
        public ResearchData Rules;
        [Min(1)] public int Initial = 5, Expanded = 7;
        [Min(0)] public int SpecialSlots = 2;
        [Min(1)] public float Spacing = 1.65f;
        [Min(4)] public float Cohesion = 9;
        [Min(0)] public float AgainstInfantry = 1, AgainstArmour = 1;

        public int Capacity(int level) =>
            Mathf.Clamp(level >= 2 ? Slots.Length : level == 1 ? Expanded : Initial, 1, Slots.Length);

        public bool Valid
        {
            get
            {
                if (Slots == null || Slots.Length < Initial || Initial <= 0) return false;
                foreach (var role in Slots)
                    if (!role || !role.Model || !role.Model.IsInfantry || !role.Model.Prefab) return false;
                return true;
            }
        }
    }
}
