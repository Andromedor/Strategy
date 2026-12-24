using UnityEngine;

namespace Strategy.Data
{
    [CreateAssetMenu(menuName = "Strategy/Vehicles/Cargo aircraft")]
    public sealed class AirframeProfile : ScriptableObject
    {
        [Min(100)] public float EmptyMass = 6600;
        [Min(0)] public float Payload = 2600;
        [Min(0)] public float AirDensity = 1.225f;
        [Min(0)] public float WingArea = 48;
        [Min(0)] public float DragArea = 22;
        [Range(0, 2)] public float DragCoefficient = .64f;
        [Range(0, 2)] public float LiftCoefficient = .81f;
        [Range(1, 12)] public float TrackingFrequency = 4f;
        public Vector3 Wind;

        public Vector3 AirForce(Vector3 velocity, Vector3 forward)
        {
            Vector3 airspeed = velocity - Wind;
            float pressure = .5f * AirDensity * airspeed.sqrMagnitude;
            Vector3 drag = -airspeed.normalized * (pressure * DragCoefficient * DragArea);
            // Поперечний потік дає опір. Для підйому крила важлива поздовжня складова.
            float speed = Mathf.Max(0, Vector3.Dot(airspeed, forward));
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, airspeed).normalized;
            return drag + up * (.5f * AirDensity * speed * speed * LiftCoefficient * WingArea);
        }
    }
}
