using Strategy.Data;
using UnityEngine;

namespace Strategy.Presentation
{
    public sealed class CargoFlight : MonoBehaviour
    {
        [SerializeField] private AirframeProfile _airframe;
        private readonly CargoDynamics _dynamics = new();
        public Vector3 AirForce => _dynamics.AirForce;
        public float Duration { get; set; } = 10f;
        [SerializeField] private Transform[] _clamps;
        [SerializeField] private Transform[] _fans;
        [SerializeField] private Transform[] _flaps;
        [SerializeField] private float _altitude = 13;
        [SerializeField, Min(1)] private float _travel = 34;
        [SerializeField, Range(.1f,.35f)] private float _inbound = .19f;
        [SerializeField, Range(.65f,.9f)] private float _outbound = .82f;
        [SerializeField] private float _turnOffset = 10;
        [SerializeField, Range(0,75)] private float _cruiseTilt = 54;

        public void Hide() => gameObject.SetActive(false);

        public float Evaluate(float progress)
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            progress = Mathf.Clamp01(progress);
            float approach = 1 - Mathf.InverseLerp(0, _inbound, progress);
            float departure = Mathf.InverseLerp(_outbound, 1, progress);
            float phase = departure - approach;
            float t = Mathf.Abs(phase);

            // Похідні цього профілю обнуляють і швидкість, і прискорення в точці зависання.
            float path = phase * t * t * (2 - t);
            float speed = t * t * (3 - 2 * t);
            float acceleration = 4 * phase * (1 - t);
            float yaw = Mathf.Atan2(2 * _turnOffset * path, _travel) * Mathf.Rad2Deg;
            float bank = -Mathf.Clamp(_turnOffset * 2, -27, 27) * speed * speed;
            float pitch = 10 * acceleration - 6 * path;
            float lift = Mathf.Abs(path) * 11 + .11f * Mathf.Sin(progress * 31);
            Vector3 correction = Vector3.zero;
            if (_airframe != null)
            {
                correction = _dynamics.Evaluate(_airframe, progress, Mathf.Clamp(Duration, 1, 60),
                    _inbound, _outbound, _travel, _turnOffset);
                // Над майданчиком працює точне утримання позиції для стикування вантажу.
                float freeFlight = Mathf.SmoothStep(0, 1, t * 3);
                correction *= freeFlight;
                Vector3 thrust = Quaternion.Euler(0,-yaw,0) * _dynamics.Control;
                bank -= Mathf.Clamp(Mathf.Atan2(thrust.x, 9.81f) * Mathf.Rad2Deg, -18, 18) * freeFlight;
                pitch += Mathf.Clamp(thrust.z * 1.6f, -9, 9) * freeFlight;
                speed = Mathf.Clamp01(speed + thrust.z * .013f * freeFlight);
            }
            transform.SetLocalPositionAndRotation(
                new Vector3(_turnOffset * path * path, _altitude + lift, path * _travel) + correction,
                Quaternion.Euler(pitch, yaw, bank));

            float spread = 1 - Mathf.SmoothStep(0, 1, t * 2.4f);
            for (int i = 0; i < _clamps.Length; i++)
                _clamps[i].localRotation = Quaternion.Euler(0, 0, (i == 0 ? -1 : 1) * 68 * spread);
            for (int i = 0; i < _flaps.Length; i++)
            {
                float deflection = 24 * acceleration + (i == 0 ? -1 : 1) * bank * .55f;
                _flaps[i].localRotation = Quaternion.Euler(deflection, 0, 0);
            }
            DriveRotors(progress, approach, departure, speed, acceleration);
            return Mathf.InverseLerp(_inbound, _outbound, progress);
        }

        private void DriveRotors(float progress, float approach, float departure, float speed, float acceleration)
        {
            float tilt = Mathf.Clamp(_cruiseTilt * speed + 18 * acceleration, -7, 80);
            // Інтеграл обертів від прогресу дає однаковий кут при завантаженні й безперервному польоті.
            float cruiseTime = (_inbound * (1 - approach * approach * approach)
                               + (1 - _outbound) * departure * departure * departure) / 3;
            float spin = 4820 * (progress - .19f * cruiseTime);
            for (int i = 0; i < _fans.Length; i++)
            {
                Transform duct = _fans[i].parent;
                duct.localRotation = Quaternion.Euler(tilt, 0, 0);
                float direction = Mathf.Sign(duct.localPosition.x * duct.localPosition.z);
                _fans[i].localRotation = Quaternion.Euler(0, direction * spin, 0);
            }
        }

        public Vector3 ReleaseOffset(Vector3 destination) =>
            transform.localPosition - transform.localRotation * (Vector3.up * 1.35f) - destination;
    }
}
