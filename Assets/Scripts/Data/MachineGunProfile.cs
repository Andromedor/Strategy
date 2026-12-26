using UnityEngine;

namespace Strategy.Data
{
    [CreateAssetMenu(menuName = "Strategy/Weapons/Cupola")]
    public sealed class MachineGunProfile : ScriptableObject
    {
        [Min(1)] public float Range = 18f;
        [Min(0)] public float Damage = 3f;
        [Min(1)] public int BurstSize = 5;
        [Min(.04f)] public float ShotInterval = .11f;
        [Min(.05f)] public float BurstPause = 1.05f;
        [Min(1)] public int HeatLimit = 20;
        [Min(.1f)] public float CoolingDuration = 2.4f;
        [Min(0f)] public float IdleCoolingRate = .8f;
        [Min(1)] public float TraverseSpeed = 220f;
        [Min(1)] public float ElevationSpeed = 105f;
        [Range(1, 80)] public float Depression = 42f;
        [Range(1, 80)] public float Elevation = 35f;
    }
}
