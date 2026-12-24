using Strategy.Data;
using UnityEngine;

namespace Strategy.Presentation
{
    // Інтегруємо відхилення від маршруту автопілота. Однакові кроки від початку рейсу
    // дозволяють відновити політ із самого лише прогресу будівництва.
    internal sealed class CargoDynamics
    {
        private const int Steps = 1200;
        private int _step;
        private float _duration;
        private Vector3 _offset, _velocity;
        public Vector3 AirForce { get; private set; }
        public Vector3 Control { get; private set; }

        internal Vector3 Evaluate(AirframeProfile profile, float progress, float duration,
            float inbound, float outbound, float travel, float turnOffset)
        {
            float time = progress * Steps;
            int end = Mathf.FloorToInt(time);
            if (_step > end || _duration != duration)
            {
                _step = 0;
                _duration = duration;
                _velocity = _offset = AirForce = Control = Vector3.zero;
            }
            float dt = duration / Steps;
            float omega = profile.TrackingFrequency;
            for (; _step < end; _step++)
            {
                float p = (_step + .5f) / Steps;
                float t = p < inbound ? p / inbound - 1 : Mathf.InverseLerp(outbound, 1, p);
                float u = Mathf.Abs(t);
                float path = t * u * u * (2 - u);
                float rate = 2 * u * u * (3 - 2 * u) / (duration * (p < inbound ? inbound : 1 - outbound));
                Vector3 tangent = new Vector3(2 * turnOffset * path, 0, travel);
                Vector3 planned = (tangent + Vector3.up * (11 * Mathf.Sign(t))) * rate;
                float cargo = 1 - Mathf.InverseLerp(inbound, outbound, p);
                float mass = profile.EmptyMass + profile.Payload * cargo;
                AirForce = profile.AirForce(planned + _velocity, tangent.normalized);
                // Програмна тяга вже компенсує вагу й прискорення заданого маршруту.
                // Решту тяги регулятор витрачає на гасіння зносу та коливань.
                Control = -omega * omega * _offset - (1.72f * omega) * _velocity;
                _velocity += (AirForce / mass + Control) * dt;
                _offset += _velocity * dt;
            }
            return _offset + _velocity * ((time - end) * dt);
        }
    }
}
