using Strategy.Data;
using UnityEngine;

namespace Strategy.Units
{
    [DisallowMultipleComponent]
    public sealed class VehicleSuspension : MonoBehaviour
    {
        [SerializeField] private SuspensionProfile _profile;
        [SerializeField] private LayerMask _ground;
        [SerializeField] private Transform _frame;
        [SerializeField] private Transform[] _wheels;
        private Contact[] _contacts;
        private Vector3 _previousVelocity;
        private Vector3 _body, _rate;
        private float _sampleAt;
        private float _lastSampleTime;
        private Vector3 _samplePosition;
        private Quaternion _sampleRotation;
        private float _xx, _zz;
        private bool _hasSurface;
        private bool _uniform;
        private int _nextGroup;
        private const float SampleStep = .05f;
        private const float MaxInterleavedStep = .1f;

        public Vector2 Grip { get; private set; } = Vector2.one;
        public float Traction => Mathf.Max(.12f, .5f * (Grip.x + Grip.y));
        public Transform Frame => _frame;
        public int Revision { get; private set; }
        public SuspensionProfile Profile => _profile;

        private struct Contact
        {
            public Vector3 Anchor;
            public float RestY, Surface, Friction, Stroke, Crown;
            public bool Touching, Edge;
        }

        private void Awake()
        {
            _contacts = new Contact[_wheels.Length];
            for (int i = 0; i < _contacts.Length; i++)
            {
                Vector3 p = _frame.InverseTransformPoint(_wheels[i].position);
                _contacts[i] = new Contact { Anchor = p, RestY = _wheels[i].localPosition.y };
                _xx += p.x * p.x;
                _zz += p.z * p.z;
            }
        }

        private void OnEnable()
        {
            _previousVelocity = Vector3.zero;
            _sampleAt = 0f;
            _uniform = false;
            _nextGroup = 0;
        }

        private bool UpdateContacts()
        {
            float travel = (transform.position - _samplePosition).sqrMagnitude;
            bool rotated = Quaternion.Angle(_sampleRotation, transform.rotation) > .5f;
            bool expired = Time.time >= _sampleAt;
            float step = _uniform ? SampleStep : .02f;
            if (!expired && !rotated && travel <= step * step) return false;

            _samplePosition = transform.position;
            _sampleRotation = transform.rotation;
            // На однорідній опорі чергуємо групи коліс. Зміна матеріалу, висоти чи контакту
            // вимагає перевірки решти опор у тому ж кадрі, до обчислення зчеплення.
            bool recent = Time.time - _lastSampleTime < .1f;
            _lastSampleTime = Time.time;
            if (_uniform && recent && !rotated && travel <= MaxInterleavedStep * MaxInterleavedStep)
            {
                Contact reference = _contacts[0];
                SampleWheels(_nextGroup, 2);
                _nextGroup ^= 1;
                if (IsUniform(reference))
                {
                    _sampleAt = Time.time + .1f;
                    return true;
                }
                SampleWheels(_nextGroup, 2);
            }
            else
            {
                SampleWheels(0, 1);
            }

            _sampleAt = Time.time + .2f;
            _hasSurface = false;
            foreach (var wheel in _contacts) _hasSurface |= wheel.Touching;
            _uniform = IsUniform(_contacts[0]);
            if (_contacts.Length > 4) SampleBelt();
            return true;
        }

        private bool IsUniform(Contact reference)
        {
            foreach (var wheel in _contacts)
            {
                if (wheel.Touching != reference.Touching) return false;
                if (!wheel.Touching) continue;
                if (wheel.Edge || Mathf.Abs(wheel.Surface - reference.Surface) > .001f ||
                    Mathf.Abs(wheel.Friction - reference.Friction) > .001f) return false;
            }
            return true;
        }

        private void SampleWheels(int start, int stride)
        {
            for (int i = start; i < _contacts.Length; i += stride)
            {
                ref Contact wheel = ref _contacts[i];
                // Кругла опора підіймається на ребро ще до проходження осі над перешкодою.
                float radius = wheel.Anchor.y;
                Vector3 origin = transform.TransformPoint(wheel.Anchor + Vector3.up * 1.15f);
                wheel.Touching = Physics.SphereCast(origin, radius, -transform.up, out var hit, 2.4f, _ground,
                    QueryTriggerInteraction.Ignore);
                if (!wheel.Touching) continue;
                wheel.Surface = Mathf.Clamp(1.15f - hit.distance, -.9f, .9f);
                var material = hit.collider.sharedMaterial;
                float mu = material == null ? _profile.ReferenceFriction : material.dynamicFriction;
                float support = Mathf.Clamp01(Vector3.Dot(hit.normal, transform.up));
                wheel.Edge = support < .97f;
                wheel.Friction = Mathf.Clamp01(mu / _profile.ReferenceFriction) * support;
            }
        }

        private void SampleBelt()
        {
            int count = _contacts.Length / 2;
            for (int i = 0; i < _contacts.Length; i++)
            {
                if (i % count == count - 1) continue;
                ref Contact a = ref _contacts[i];
                ref Contact b = ref _contacts[i + 1];
                float crown = 0;
                // На рівній дорозі не витрачаємо запити на проміжки між котками.
                if (_hasSurface && (Mathf.Abs(Surface(a) - Surface(b)) > .015f ||
                    a.Edge || b.Edge))
                {
                    Vector3 mid = (a.Anchor + b.Anchor) * .5f;
                    mid.y = 1.29f;
                    if (Physics.SphereCast(transform.TransformPoint(mid), .14f, -transform.up,
                        out var hit, 2.4f, _ground, QueryTriggerInteraction.Ignore))
                    {
                        float chord = .5f * (Surface(a) + Surface(b));
                        crown = Mathf.Clamp(1.15f - hit.distance - chord, 0, .5f * Mathf.Abs(Surface(a) - Surface(b)) + .065f);
                    }
                }
                if (Mathf.Abs(crown - a.Crown) > .0001f) Revision++;
                a.Crown = crown;
            }
        }

        internal void Simulate(Vector3 velocity, float elapsed)
        {
            if (_frame == null || _frame.parent != transform || elapsed <= 0) return;
            bool sample = UpdateContacts();
            Vector3 acceleration = transform.InverseTransformDirection(
                Vector3.ClampMagnitude((velocity - _previousVelocity) / elapsed, 12f));
            _previousVelocity = velocity;
            if (!sample && acceleration.sqrMagnitude < .0001f && _rate.sqrMagnitude < 1e-7f) return;

            // Оцінка площини під симетричним шасі за висотами всіх опор.
            // За відсутності будь-якого колайдера за опору приймаємо саму поверхню NavMesh.
            Vector3 plane = Vector3.zero;
            foreach (var wheel in _contacts)
            {
                float y = Surface(wheel);
                plane += new Vector3(y, wheel.Anchor.z * y, wheel.Anchor.x * y);
            }
            plane.x /= _contacts.Length;
            plane.y = plane.y / _zz + acceleration.z * _profile.LoadTransfer;
            plane.z = plane.z / _xx + acceleration.x * _profile.LoadTransfer;
            Vector3 before = _body;
            Integrate(plane, Mathf.Min(elapsed, .2f));
            _frame.SetLocalPositionAndRotation(Vector3.up * _body.x,
                Quaternion.Euler(-Mathf.Atan(_body.y) * Mathf.Rad2Deg, 0, Mathf.Atan(_body.z) * Mathf.Rad2Deg));
            bool moved = (before - _body).sqrMagnitude > 1e-12f;
            Vector2 grip = Vector2.zero;
            for (int i = 0; i < _contacts.Length; i++)
            {
                ref Contact wheel = ref _contacts[i];
                float height = _body.x + wheel.Anchor.z * _body.y + wheel.Anchor.x * _body.z;
                float compression = Surface(wheel) - height;
                float stroke = Mathf.Clamp(compression, -_profile.Travel, _profile.Travel);
                if (Mathf.Abs(stroke - wheel.Stroke) > .00001f)
                {
                    Vector3 position = _wheels[i].localPosition;
                    position.y = wheel.RestY + stroke;
                    _wheels[i].localPosition = position;
                    wheel.Stroke = stroke;
                    moved = true;
                }
                float load = Mathf.Clamp(1f + compression / _profile.Travel, 0f, 1.6f);
                float force = !_hasSurface ? 1 : wheel.Touching ? wheel.Friction * load : 0;
                if (wheel.Anchor.x < 0) grip.x += force;
                else grip.y += force;
            }
            Grip = Vector2.Min(Vector2.one, grip * (2f / _contacts.Length));
            if (moved) Revision++;
        }

        private float Surface(Contact wheel) => !_hasSurface ? 0 : wheel.Touching ? wheel.Surface : -_profile.Travel;

        private void Integrate(Vector3 target, float elapsed)
        {
            float omega = 2f * Mathf.PI * _profile.Frequency;
            int steps = Mathf.Max(1, Mathf.CeilToInt(elapsed * 120));
            float dt = elapsed / steps;
            for (int i = 0; i < steps; i++)
            {
                _rate += ((target - _body) * (omega * omega) - _rate * (2f * _profile.Damping * omega)) * dt;
                _body += _rate * dt;
            }
        }

        // На нижній гілці ланки огинають сусідні котки, верхня спирається на крайні колеса.
        internal Vector2 Belt(float side, float normalizedZ, bool upper)
        {
            int count = _contacts.Length / 2;
            int start = side < 0 ? 0 : count;
            float u = Mathf.Clamp01(normalizedZ) * (count - 1);
            int lo = upper ? 0 : Mathf.Min(count - 2, (int)u);
            int hi = upper ? count - 1 : lo + 1;
            ref Contact a = ref _contacts[start + lo];
            ref Contact b = ref _contacts[start + hi];
            float t = (u - lo) / (hi - lo);
            float crown = upper ? 0 : a.Crown;
            float slope = a.Stroke - b.Stroke + (t < .5f ? -2 : 2) * crown;
            float pitch = Mathf.Atan2(slope, b.Anchor.z - a.Anchor.z) * Mathf.Rad2Deg;
            float height = Mathf.Lerp(a.Stroke, b.Stroke, t) + crown * (1 - Mathf.Abs(2 * t - 1));
            return new Vector2(height,
                normalizedZ <= 0 || normalizedZ >= 1 ? 0 : pitch);
        }
    }
}
