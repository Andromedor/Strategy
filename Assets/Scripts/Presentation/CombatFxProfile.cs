using Strategy.Data;
using Strategy.Units;
using UnityEngine;
using UnityEngine.VFX;

namespace Strategy.Presentation
{
    internal enum ShotKind { Rifle, Autocannon, Launcher, Tank, Artillery }

    [System.Serializable]
    internal struct ShotStyle
    {
        [Min(.01f)] public float muzzleScale;
        [Min(.01f)] public float impactScale;
        [Min(0)] public int flames;
        [Min(1)] public int smoke;
        [Min(.05f)] public float smokeDuration;

        public ShotStyle(float muzzleScale, float impactScale, int flames, int smoke, float smokeDuration)
        {
            this.muzzleScale = muzzleScale;
            this.impactScale = impactScale;
            this.flames = flames;
            this.smoke = smoke;
            this.smokeDuration = smokeDuration;
        }
    }

    public sealed class CombatFxProfile : ScriptableObject
    {
        [SerializeField] internal VisualEffectAsset muzzleJets, hotFragments;
        [SerializeField] internal Material flash, smoke, fire, streak, shell;
        [SerializeField] private ShotStyle rifle = new(.38f, .2f, 0, 3, .48f);
        [SerializeField] private ShotStyle autocannon = new(.58f, .36f, 2, 4, .68f);
        [SerializeField] private ShotStyle launcher = new(.78f, .82f, 7, 9, 1.45f);
        [SerializeField] private ShotStyle tank = new(1.22f, 1.12f, 10, 13, 1.85f);
        [SerializeField] private ShotStyle artillery = new(1.85f, 1.9f, 16, 21, 2.8f);

        internal ShotStyle Style(ShotKind kind) => kind switch
        {
            ShotKind.Artillery => artillery,
            ShotKind.Tank => tank,
            ShotKind.Launcher => launcher,
            ShotKind.Autocannon => autocannon,
            _ => rifle
        };

        internal static ShotKind Classify(UnitCombat shooter)
        {
            if (shooter is ArtilleryWeapon) return ShotKind.Artillery;
            if (shooter is QuadAutocannonCombat) return ShotKind.Autocannon;
            UnitData weapon = shooter != null ? shooter.WeaponData : null;
            if (weapon == null || !weapon.IsInfantry) return ShotKind.Tank;
            return weapon.Weapon == InfantryArm.Launcher ? ShotKind.Launcher : ShotKind.Rifle;
        }
    }
}
