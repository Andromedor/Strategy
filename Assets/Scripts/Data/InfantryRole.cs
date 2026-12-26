using UnityEngine;

namespace Strategy.Data
{
    [CreateAssetMenu(menuName = "RTS/Infantry Role")]
    public sealed class InfantryRole : ScriptableObject
    {
        public ProductionItemData Recruit;
        public UnitData Model => Recruit != null ? Recruit.UnitData : null;
        [Range(-1, 1)] public int Row;
        [Min(.1f)] public float InfantryPriority = 1;
        [Min(.1f)] public float ArmourPriority = 1;
        [Min(0)] public float Rifle = 1, Marksman = .65f, Launcher = .7f, Melee = .75f;

        public float Skill(InfantryArm arm) => arm switch
        {
            InfantryArm.Rifle => Rifle,
            InfantryArm.Marksman => Marksman,
            InfantryArm.Launcher => Launcher,
            _ => Melee
        };
    }
}
