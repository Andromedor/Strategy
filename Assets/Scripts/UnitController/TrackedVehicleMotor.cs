using UnityEngine;

using Strategy.Core;
using Strategy.Buildings;
using Strategy.Data;
using Strategy.Units;
using Strategy.UI;
namespace Strategy.Units
{
    /// <summary>
    /// Вимірює фактичний хід обох гусениць після повороту корпуса. Для старих моделей
    /// без заданої колії зберігає оцінку диференціала за напрямком руху агента.
    /// </summary>
    public class TrackedVehicleMotor : NavMeshVehicleMotor
    {
        [SerializeField] private float _pivotTrackSpeed = 2.4f;
        [SerializeField] private float _minimumPivotTrackSpeed = 1.1f;
        [SerializeField] private float _curveDifferentialMultiplier = 0.7f;
        [SerializeField] private float _minimumCurveDifferentialSpeed = 0.35f;
        [SerializeField] private float _fullDifferentialAngle = 75f;
        [SerializeField] private float _trackResponse = 12f;

        private float _leftTrackSpeed;
        private float _rightTrackSpeed;
        private float _turnAmount;
        private bool _isPivoting;
        private TankTrackAnimator _tracks;
        private Vector3 _previousPosition;
        private Vector3 _previousForward;
        private Vector2 _slip;
        public Vector2 SlipSpeed => _slip;

        public float LeftTrackSpeed => _leftTrackSpeed;
        public float RightTrackSpeed => _rightTrackSpeed;
        public float TurnAmount => _turnAmount;
        public bool IsPivoting => _isPivoting;

        protected override void OnEnable()
        {
            base.OnEnable();
            _tracks = GetComponent<TankTrackAnimator>();
            _slip = Vector2.zero;
            _previousPosition = transform.position;
            _previousForward = transform.forward;
            _leftTrackSpeed = 0f;
            _rightTrackSpeed = 0f;
            _turnAmount = 0f;
            _isPivoting = false;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            _leftTrackSpeed = 0f;
            _rightTrackSpeed = 0f;
            _turnAmount = 0f;
            _isPivoting = false;
        }

        /// <summary>
        /// Довжини дуг ліворуч і праворуч дорівнюють шляху центра плюс або мінус
        /// половина колії, помножена на кут у радіанах. У Unity додатний кут повертає вправо.
        /// </summary>
        internal static Vector2 MeasureTravel(Vector3 delta, Vector3 before, Vector3 after, float halfWidth)
        {
            before.y = after.y = 0f;
            float yaw = Mathf.Atan2(Vector3.Cross(before, after).y, Vector3.Dot(before, after));
            float halfYaw = yaw * .5f;
            float centre = Vector3.Dot(delta, (before + after).normalized);
            // Перехід від хорди до дуги зменшує залежність від частоти кадрів.
            if (Mathf.Abs(halfYaw) > .001f) centre *= halfYaw / Mathf.Sin(halfYaw);
            return new Vector2(centre + yaw * halfWidth, centre - yaw * halfWidth);
        }

        protected override void OnMotorUpdated(
            Vector3 headingDirection,
            bool hasHeading,
            float signedHeadingAngle,
            float deltaTime)
        {
            if (_tracks != null && _tracks.TrackHalfWidth > 0f)
            {
                Vector2 travel = MeasureTravel(transform.position - _previousPosition, _previousForward,
                    transform.forward, _tracks.TrackHalfWidth);
                _previousPosition = transform.position;
                _previousForward = transform.forward;
                Vector2 velocity = travel / Mathf.Max(.00001f, deltaTime);
                _slip = ComputeSlip(velocity, hasHeading, signedHeadingAngle, deltaTime);
                _leftTrackSpeed = velocity.x + _slip.x;
                _rightTrackSpeed = velocity.y + _slip.y;
                _isPivoting = velocity.x * velocity.y < 0 && Mathf.Abs(velocity.x + velocity.y) < .05f;
                float fullSpeed = Mathf.Max(.01f, _bodyTurnSpeed * Mathf.Deg2Rad * _tracks.TrackHalfWidth);
                _turnAmount = Mathf.Clamp((velocity.x - velocity.y) * .5f / fullSpeed, -1f, 1f);
                return;
            }

            float targetLeft = 0f;
            float targetRight = 0f;
            float targetTurn = 0f;
            bool targetPivoting = false;

            if (Agent != null && Agent.enabled && Agent.isOnNavMesh)
            {
                float forwardSpeed = Mathf.Max(0f, CurrentSpeed);
                bool isMovingToPath =
                    hasHeading &&
                    (Agent.hasPath || Agent.pathPending) &&
                    Agent.remainingDistance > Agent.stoppingDistance + 0.05f;

                if (isMovingToPath)
                {
                    float fullTurnAngle = Mathf.Max(1f, _fullDifferentialAngle);
                    targetTurn = Mathf.Clamp(signedHeadingAngle / fullTurnAngle, -1f, 1f);

                    if (WaitingForAlignment)
                    {
                        // Розворот на місці: одна гусениця вперед, інша назад пропорційно до похибки курсу.
                        float turnSign = Mathf.Sign(signedHeadingAngle);
                        if (Mathf.Approximately(turnSign, 0f))
                            turnSign = 1f;

                        float pivotMagnitude = Mathf.Lerp(
                            Mathf.Max(0f, _minimumPivotTrackSpeed),
                            Mathf.Max(_minimumPivotTrackSpeed, _pivotTrackSpeed),
                            Mathf.InverseLerp(AlignmentResumeAngle, 180f, Mathf.Abs(signedHeadingAngle)));

                        targetLeft = turnSign * pivotMagnitude;
                        targetRight = -turnSign * pivotMagnitude;
                        targetPivoting = true;
                    }
                    else
                    {
                        // Диференціал кривої: додавання/віднімання частки швидкості для керування під час руху.
                        float curveMagnitude = Mathf.Max(
                            _minimumCurveDifferentialSpeed,
                            Mathf.Max(forwardSpeed, CruiseSpeed * 0.25f) * _curveDifferentialMultiplier);
                        float differential = targetTurn * curveMagnitude;

                        targetLeft = forwardSpeed + differential;
                        targetRight = forwardSpeed - differential;
                    }
                }
                else if (Mathf.Abs(CurrentSpeed) > 0.03f)
                {
                    targetLeft = CurrentSpeed;
                    targetRight = CurrentSpeed;
                }
            }

            float blend = 1f - Mathf.Exp(-Mathf.Max(1f, _trackResponse) * deltaTime);
            _leftTrackSpeed = SnapSmall(Mathf.Lerp(_leftTrackSpeed, targetLeft, blend));
            _rightTrackSpeed = SnapSmall(Mathf.Lerp(_rightTrackSpeed, targetRight, blend));
            _turnAmount = Mathf.Lerp(_turnAmount, targetTurn, blend);
            _isPivoting = targetPivoting;
        }

        private Vector2 ComputeSlip(Vector2 measured, bool driving, float heading, float dt)
        {
            if (Suspension == null) return Vector2.zero;
            var profile = Suspension.Profile;
            float throttle = driving && !WaitingForAlignment ? Agent.speed * (Reversing ? -1f : 1f) : 0;
            float yawRate = driving ? Mathf.Clamp(heading / dt, -_bodyTurnSpeed, _bodyTurnSpeed) : 0;
            float turn = yawRate * Mathf.Deg2Rad * _tracks.TrackHalfWidth;
            Vector2 demand = new Vector2(throttle + turn, throttle - turn);
            Vector2 traction = Suspension.Grip * (profile.ReferenceFriction * 9.81f);
            // Коли тяга перевищує межу зчеплення, надлишок обертів накопичується окремо на кожному борту.
            float Excess(float error, float limit)
            {
                float effort = Mathf.Min(_acceleration, Mathf.Abs(error) * profile.SlipResponse);
                float excess = Mathf.Max(0, effort - limit);
                return Mathf.Sign(error) * Mathf.Min(Mathf.Abs(error), profile.MaxSlipSpeed)
                       * excess / Mathf.Max(.01f, _acceleration);
            }
            Vector2 slip = new Vector2(Excess(demand.x - measured.x, traction.x),
                Excess(demand.y - measured.y, traction.y));
            // Під час розвороту довгі плями контакту ковзають поперек руху навіть на сухій дорозі.
            float scrub = (measured.x - measured.y) * .5f * profile.PivotSlip;
            slip.x = Mathf.Clamp(slip.x + scrub, -profile.MaxSlipSpeed, profile.MaxSlipSpeed);
            slip.y = Mathf.Clamp(slip.y - scrub, -profile.MaxSlipSpeed, profile.MaxSlipSpeed);
            return Vector2.Lerp(_slip, slip, 1f - Mathf.Exp(-profile.SlipResponse * dt));
        }

        private static float SnapSmall(float value)
        {
            return Mathf.Abs(value) < 0.01f ? 0f : value;
        }
    }
}
