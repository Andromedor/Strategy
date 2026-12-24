using UnityEngine;

namespace Strategy.Data
{
    [CreateAssetMenu(menuName = "Strategy/Vehicles/Suspension")]
    public sealed class SuspensionProfile : ScriptableObject
    {
        [Range(.05f, .5f)] public float Travel = .21f;
        [Range(1, 5)] public float Frequency = 2.2f;
        [Range(.1f, 1)] public float Damping = .73f;
        [Range(0, .02f)] public float LoadTransfer = .008f;
        [Min(.01f)] public float ReferenceFriction = .6f;
        [Min(.01f)] public float SlipResponse = 8f;
        [Min(0)] public float MaxSlipSpeed = 3.2f;
        [Range(0, .4f)] public float PivotSlip = .12f;
    }
}
