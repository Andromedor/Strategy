using Strategy.Buildings;
using Strategy.Core;
using Strategy.Data;
using UnityEngine;

namespace Strategy.Units
{
    public sealed class SquadEquipment
    {
        private readonly SquadController _squad;
        public SquadEquipment(SquadController squad) => _squad = squad;

        private static bool Special(UnitCombat unit, UnitData weapon) =>
            weapon && weapon.Weapon != unit.UnitData.Weapon;

        public int Used
        {
            get
            {
                int count = 0;
                foreach (var unit in _squad.Members)
                    if (unit && HasSpecialWeapon(unit)) count++;
                return count;
            }
        }

        private static bool HasSpecialWeapon(UnitCombat unit) =>
            Special(unit, unit.WeaponData) || (unit.Loadout != null && unit.Loadout.Secondary != null &&
                Special(unit, unit.Loadout.Secondary.Profile));

        public bool Compatible(UnitCombat unit, UnitData profile)
        {
            if (!unit || !profile || !profile.IsInfantry || unit.Role.Skill(profile.Weapon) <= 0) return false;
            if (!Special(unit, profile)) return true;
            return _squad.Research?.Has(Technology.CrossTraining) == true &&
                (HasSpecialWeapon(unit) || Used < _squad.Data.SpecialSlots);
        }

        public bool Rearm(int option)
        {
            var rules = _squad.Data.Rules;
            if (!rules || option < 0 || rules.Arsenal == null || rules.Arsenal.Length == 0 ||
                _squad.Locked || _squad.Research?.Has(Technology.CrossTraining) != true ||
                !SupportCenter.Home(_squad)) return false;
            int index = option / rules.Arsenal.Length;
            if (index >= _squad.Members.Length) return false;
            var member = _squad.Members[index];
            var profile = rules.Arsenal[option % rules.Arsenal.Length];
            if (!member || member.IsDead || !member.Loadout || member.Loadout.Staggered ||
                !profile || member.Loadout.ContainsArm(profile.Weapon) || !Compatible(member, profile) || !profile.Prefab ||
                !profile.Prefab.TryGetComponent(out InfantryLoadout source) || !source.Held ||
                !ResourceManager.Instance.Spend(_squad.Team, rules.RearmCost)) return false;
            member.Loadout.CancelPickup();
            if (member.Loadout.Held != null && member.Loadout.Secondary == null)
                member.Loadout.RestoreSecondary(profile);
            else member.Loadout.Restore(profile);
            return true;
        }

        internal float Multiplier(UnitData weapon)
        {
            Technology branch = weapon.IsMelee ? Technology.Melee :
                weapon.Weapon == InfantryArm.Launcher ? Technology.Heavy : Technology.Infantry;
            return _squad.Data.Rules && _squad.Research?.Has(branch) == true
                ? _squad.Data.Rules.Project(branch).Multiplier : 1;
        }
    }
}
