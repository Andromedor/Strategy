using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Strategy.Units
{
    /// <summary>
    /// Кути керованих коліс і довжини дуг розраховуються від спільного центра повороту на задній осі.
    /// Аніматор читає фактичне зміщення, не втручаючись у планування маршруту.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class WheeledVehicleAnimator : MonoBehaviour
    {
        [SerializeField] private NavMeshAgent _agent;
        [SerializeField] private NavMeshVehicleMotor _vehicleMotor;
        [SerializeField] private Transform[] _driveWheels;
        [SerializeField] private Transform[] _steeringWheels;
        [SerializeField] private float _wheelRadius = 0.42f;
        [SerializeField] private float _maxSteerAngle = 24f;
        [SerializeField] private float _steerResponsiveness = 5.2f;
        [SerializeField] private float _maxSteerSpeed = 85f;
        [SerializeField] private float _spinMultiplier = 1f;
        [SerializeField] private float _spinDirection = 1f;
        [SerializeField] private float _steerDirection = 1f;
        [SerializeField] private float _moveThreshold = 0.05f;

        private readonly List<WheelVisual> _wheels = new(4);
        private Vector3 _lastPosition;
        private Vector3 _lastForward;
        private float _currentSteerAngle;
        private float _wheelbase;
        private float _rearHalfWidth, _rearOffset;

        private void Awake()
        {
            if (_agent == null) _agent = GetComponent<NavMeshAgent>();
            if (_vehicleMotor == null) _vehicleMotor = GetComponent<NavMeshVehicleMotor>();
            BuildWheelVisuals();
        }

        internal bool TryGetMarkGeometry(out float halfWidth, out float rearOffset, out float width)
        {
            var scale = transform.lossyScale;
            halfWidth = _rearHalfWidth * Mathf.Abs(scale.x);
            rearOffset = _rearOffset * Mathf.Abs(scale.z);
            width = Mathf.Max(.2f, _wheelRadius * .65f * Mathf.Abs(scale.x));
            return halfWidth > .05f;
        }

        private void OnEnable()
        {
            _lastPosition = transform.position;
            _lastForward = transform.forward;
        }

        private void BuildWheelVisuals()
        {
            _wheels.Clear();
            _rearHalfWidth = _rearOffset = 0f;
            var seen = new HashSet<Transform>();
            Vector3 rear = Vector3.zero;
            Vector3 front = Vector3.zero;
            int rearCount = 0;
            int frontCount = 0;

            void AddAxle(Transform[] axle, bool steer)
            {
                if (axle == null) return;
                foreach (var wheel in axle)
                {
                    if (wheel == null || !seen.Add(wheel)) continue;
                    var point = transform.InverseTransformPoint(wheel.position);
                    if (steer) { front += point; frontCount++; }
                    else
                    {
                        rear += point;
                        _rearHalfWidth += Mathf.Abs(point.x);
                        rearCount++;
                    }
                    _wheels.Add(new WheelVisual(wheel, point, steer));
                }
            }

            // Кермовані колеса можуть одночасно бути ведучими.
            AddAxle(_steeringWheels, true);
            AddAxle(_driveWheels, false);
            if (rearCount == 0) return;
            rear /= rearCount;
            _rearHalfWidth /= rearCount;
            _rearOffset = -rear.z;
            if (frontCount == 0) return;
            front /= frontCount;
            _wheelbase = front.z - rear.z;
            foreach (var wheel in _wheels) wheel.Offset -= rear;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0 || _wheels.Count == 0) return;
            var forward = transform.forward;
            var displacement = transform.position - _lastPosition;
            _lastPosition = transform.position;
            displacement.y = 0;
            var longitudinal = Vector3.Dot(displacement, (_lastForward + forward).normalized);
            float yaw = Vector3.SignedAngle(_lastForward, forward, Vector3.up) * Mathf.Deg2Rad;
            _lastForward = forward;

            // Після телепортації не докручуємо колеса на всю відстань стрибка.
            if (displacement.sqrMagnitude > Mathf.Pow(Mathf.Max(1f, dt * 40f), 2f)) return;
            if (Mathf.Abs(longitudinal) < _moveThreshold * dt) longitudinal = 0;
            float target = TargetSteering(displacement, longitudinal, yaw);
            float blend = 1f - Mathf.Exp(-_steerResponsiveness * dt);
            _currentSteerAngle = Mathf.MoveTowards(_currentSteerAngle,
                Mathf.Lerp(_currentSteerAngle, target, blend), Mathf.Max(1f, _maxSteerSpeed) * dt);
            if (longitudinal == 0 && Mathf.Abs(_currentSteerAngle) < .001f && target == 0) return;

            float tangent = Mathf.Tan(_currentSteerAngle * Mathf.Deg2Rad);
            float degrees = longitudinal * Mathf.Rad2Deg * _spinMultiplier * _spinDirection /
                            Mathf.Max(.01f, _wheelRadius * Mathf.Abs(transform.lossyScale.y));
            foreach (WheelVisual wheel in _wheels)
            {
                var motion = WheelMotion(_wheelbase, wheel.Offset, wheel.CanSteer, tangent);
                wheel.Spin = Mathf.Repeat(wheel.Spin + degrees * motion.distanceRatio, 360f);
                wheel.Mesh.localRotation = Quaternion.Euler(0, motion.yaw, 0) *
                                           wheel.Rest * Quaternion.Euler(wheel.Spin, 0, 0);
            }
        }

        private float TargetSteering(Vector3 delta, float distance, float yaw)
        {
            float target = 0;
            if (_vehicleMotor != null && _vehicleMotor.isActiveAndEnabled)
                target = _vehicleMotor.CurrentSteerAngle;
            else
            {
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh && _agent.hasPath && !_agent.pathPending)
                    delta = _agent.steeringTarget - transform.position;
                if (delta.sqrMagnitude > .000001f)
                {
                    var local = transform.InverseTransformDirection(delta);
                    target = Mathf.Atan2(local.x * Mathf.Sign(local.z), Mathf.Abs(local.z)) * Mathf.Rad2Deg;
                }
            }

            // На дузі фактичний поворот корпусу точніший за напрямок до наступної точки NavMesh.
            // Знак дистанції коригує напрям керма заднім ходом.
            if (distance != 0 && Mathf.Abs(yaw) > .00001f && _wheelbase > .001f)
                target = Mathf.Atan(_wheelbase * transform.lossyScale.z * yaw / distance) * Mathf.Rad2Deg;
            return Mathf.Clamp(target * _steerDirection, -_maxSteerAngle, _maxSteerAngle);
        }

        internal static (float yaw, float distanceRatio) WheelMotion(float wheelbase, Vector3 point,
            bool steered, float tangent)
        {
            if (wheelbase <= .001f)
                return (steered ? Mathf.Atan(tangent) * Mathf.Rad2Deg : 0, 1f);

            // Нормалізація на радіус повороту дає скінченне значення навіть на прямій.
            float curvature = tangent / wheelbase;
            float forward = 1 - point.x * curvature;
            float lateral = steered ? point.z * curvature : 0f;
            float angle = steered ? Mathf.Atan2(lateral, forward) * Mathf.Rad2Deg : 0;
            return (angle, Mathf.Sqrt(forward * forward + lateral * lateral));
        }

        private sealed class WheelVisual
        {
            public readonly Transform Mesh;
            public readonly Quaternion Rest;
            public readonly bool CanSteer;
            public Vector3 Offset;
            public float Spin;

            public WheelVisual(Transform wheel, Vector3 offset, bool steer)
            {
                Mesh = wheel;
                Rest = wheel.localRotation;
                Offset = offset;
                CanSteer = steer;
            }
        }
    }
}
