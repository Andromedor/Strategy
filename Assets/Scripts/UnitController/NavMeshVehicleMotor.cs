using UnityEngine;
using UnityEngine.AI;

namespace Strategy.Units
{
    /// <summary>
    /// NavMeshAgent веде юніта маршрутом, а мотор керує поворотом корпусу,
    /// швидкістю та зупинкою для вирівнювання перед крутим поворотом.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class NavMeshVehicleMotor : MonoBehaviour
    {
        [SerializeField] protected NavMeshAgent _agent;
        [SerializeField] protected bool _applyAgentTuning = true;
        [SerializeField] protected float _cruiseSpeed = 5.2f;
        [SerializeField] protected float _acceleration = 5.2f;
        [SerializeField] protected float _stoppingDistance = 1.45f;
        [SerializeField] protected float _maxSteerAngle = 28f;
        [SerializeField] protected float _steerResponsiveness = 7f;
        [SerializeField] protected float _maxSteerSpeed = 125f;
        [SerializeField] protected float _bodyTurnSpeed = 150f;
        [SerializeField] protected float _sharpTurnSlowdownAngle = 95f;
        [SerializeField] protected float _minimumForwardSpeed = 0f;
        [SerializeField] protected float _alignmentStopAngle = 105f;
        [SerializeField] protected float _alignmentResumeAngle = 68f;
        [Tooltip("Нуль вимикає автоматичний задній хід. Інші значення задають частку крейсерської швидкості.")]
        [SerializeField, Range(0, 1)] private float _reverseSpeedRatio;
        private bool _reversing;
        private Vector3 _displacementVelocity;
        private float _displacementUntil;

        protected Vector3 _lastPosition;
        protected Vector3 _currentVelocity;
        protected float _currentSpeed;
        protected float _currentSteerAngle;
        protected bool _waitingForAlignment;
        private UnitTrafficCoordinator _trafficCoordinator;
        protected VehicleSuspension Suspension { get; private set; }
        protected bool Reversing => _reversing;
        private float Traction => Suspension != null ? Suspension.Traction : 1f;

        public float CurrentSpeed => _currentSpeed;
        public float Mobility { get; set; } = 1f;
        public float ImmobilizedUntil { get; set; }
        public float CurrentSteerAngle => _currentSteerAngle;

        internal void ApplyDisplacement(Vector3 displacement)
        {
            const float duration = .28f;
            _displacementVelocity = displacement / duration;
            _displacementUntil = Time.time + duration;
        }
        public Vector3 CurrentVelocity => _currentVelocity;

        protected NavMeshAgent Agent => _agent;
        protected float CruiseSpeed => _cruiseSpeed;
        protected float AlignmentResumeAngle => _alignmentResumeAngle;
        protected bool WaitingForAlignment => _waitingForAlignment;

        protected virtual void Awake()
        {
            if (_agent == null)
                _agent = GetComponent<NavMeshAgent>();

            if (TryGetComponent<UnitCombat>(out var combat) && combat.UnitData && !combat.UnitData.IsInfantry)
            {
                int interior = NavMesh.GetAreaFromName(Maps.BattlefieldTerrain.InteriorArea);
                if (interior >= 0) _agent.areaMask &= ~(1 << interior);
                Maps.RoadNetworkNavigation.ApplyToVehicle(_agent, gameObject.scene);
            }
            _trafficCoordinator = UnitTrafficCoordinator.Ensure(gameObject);
            Suspension = GetComponent<VehicleSuspension>();
            ApplyAgentTuning();
        }

        protected virtual void OnEnable()
        {
            if (_agent == null)
                _agent = GetComponent<NavMeshAgent>();

            if (_trafficCoordinator == null)
                _trafficCoordinator = UnitTrafficCoordinator.Ensure(gameObject);

            _lastPosition = transform.position;
            _currentVelocity = Vector3.zero;
            _currentSpeed = 0f;
            _reversing = false;
            _displacementUntil = 0f;
            _currentSteerAngle = 0f;
            _waitingForAlignment = false;

            ApplyAgentTuning();
        }

        protected virtual void OnDisable()
        {
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
                _agent.isStopped = false;
        }

        protected virtual void OnValidate()
        {
            if (_agent == null)
                _agent = GetComponent<NavMeshAgent>();

            ApplyAgentTuning();
        }

        protected virtual void Update()
        {
            float deltaTime = Time.deltaTime;

            if (deltaTime <= 0f)
                return;

            UpdateMeasuredVelocity(deltaTime);
            if (Suspension != null) Suspension.Simulate(_currentVelocity, deltaTime);

            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
            {
                UpdateSteering(Vector3.zero, deltaTime);
                OnMotorUpdated(Vector3.zero, false, 0f, deltaTime);
                return;
            }

            if (Suspension != null && _applyAgentTuning)
                _agent.acceleration = Mathf.Min(_acceleration, 9.81f * Suspension.Profile.ReferenceFriction * Traction);

            if (Time.time - deltaTime < _displacementUntil && _displacementVelocity.sqrMagnitude > .001f)
            {
                float step = Mathf.Clamp(_displacementUntil - (Time.time - deltaTime), 0f, deltaTime);
                _agent.isStopped = true;
                _agent.Move(_displacementVelocity * step);
                if (Time.time >= _displacementUntil) _displacementVelocity = Vector3.zero;
                OnMotorUpdated(Vector3.zero, false, 0f, deltaTime);
                return;
            }

            if (Time.time < ImmobilizedUntil)
            {
                _agent.isStopped = true;
                OnMotorUpdated(Vector3.zero, false, 0f, deltaTime);
                return;
            }
            Vector3 headingDirection = GetHeadingDirection();
            bool hasHeading = headingDirection.sqrMagnitude > 0.001f;
            if (_reverseSpeedRatio > 0f)
            {
                // Різні пороги для входу й виходу запобігають тремтінню на поперечному курсі.
                float dot = Vector3.Dot(transform.forward, headingDirection);
                _reversing = hasHeading && dot < (_reversing ? .12f : -.12f);
                if (_reversing) headingDirection = -headingDirection;
            }
            float signedHeadingAngle = hasHeading
                ? Vector3.SignedAngle(transform.forward, headingDirection, Vector3.up)
                : 0f;
            float headingAngle = Mathf.Abs(signedHeadingAngle);

            UpdateAgentSpeed(headingAngle, hasHeading);
            if (_reversing) _agent.speed = Mathf.Min(_agent.speed, _cruiseSpeed * _reverseSpeedRatio);
            UpdateBodyRotation(headingDirection, deltaTime);
            UpdateSteering(hasHeading ? headingDirection : Vector3.zero, deltaTime);
            OnMotorUpdated(
                hasHeading ? headingDirection : Vector3.zero,
                hasHeading,
                signedHeadingAngle,
                deltaTime);
        }

        /// <summary>
        /// Записує параметри мотора (швидкість, прискорення, обертання) до NavMeshAgent, щоб він
        /// відповідав налаштуванням транспортного засобу. Пропускає, якщо _applyAgentTuning вимкнено.
        /// </summary>
        protected virtual void ApplyAgentTuning()
        {
            if (!_applyAgentTuning || _agent == null)
                return;

            _agent.updatePosition = true;
            _agent.updateRotation = false;
            _agent.speed = _cruiseSpeed;
            _agent.acceleration = _acceleration;
            _agent.angularSpeed = 360f;
            _agent.stoppingDistance = _stoppingDistance;
            _agent.autoBraking = true;
        }

        /// <summary>
        /// Обчислює фактичну швидкість із дельти позиції між кадрами; повертається до
        /// agent.velocity, коли переміщення незначне (наприклад, перший кадр або стоїть).
        /// </summary>
        protected virtual void UpdateMeasuredVelocity(float deltaTime)
        {
            Vector3 positionDelta = transform.position - _lastPosition;
            _lastPosition = transform.position;
            positionDelta.y = 0f;

            _currentVelocity = positionDelta / Mathf.Max(0.0001f, deltaTime);

            if (_currentVelocity.sqrMagnitude <= 0.0001f &&
                _agent != null &&
                _agent.enabled &&
                _agent.isOnNavMesh)
            {
                _currentVelocity = _agent.velocity;
                _currentVelocity.y = 0f;
            }

            _currentSpeed = Vector3.Dot(_currentVelocity, transform.forward);
        }

        /// <summary>
        /// Отримує нормалізований напрямок руху з desiredVelocity агента, потім steeringTarget,
        /// потім destination як послідовні запасні варіанти.
        /// </summary>
        protected virtual Vector3 GetHeadingDirection()
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh || _agent.pathPending || !_agent.hasPath)
                return Vector3.zero;

            // Під час розвороту вектор уникнення може вказувати на попередній курс.
            // Зупинений агент має вирівнюватися за наступним кутом актуального шляху.
            if (!_agent.isStopped)
            {
                Vector3 desired = _agent.desiredVelocity;
                desired.y = 0f;
                if (desired.sqrMagnitude > 0.01f)
                    return desired.normalized;
            }

            Vector3 heading = _agent.steeringTarget - transform.position;
            heading.y = 0f;
            if (heading.sqrMagnitude > 0.01f)
                return heading.normalized;

            heading = _agent.destination - transform.position;
            heading.y = 0f;
            return heading.sqrMagnitude > 0.01f ? heading.normalized : Vector3.zero;
        }

        /// <summary>
        /// Регулює agent.speed залежно від кута курсу; зупиняє рух (_waitingForAlignment = true),
        /// коли необхідний поворот перевищує _alignmentStopAngle, та відновлює нижче _alignmentResumeAngle.
        /// </summary>
        protected virtual void UpdateAgentSpeed(float headingAngle, bool hasHeading)
        {
            // Повторний наказ не повинен на кадр знімати блокування під час пошуку шляху.
            if (_agent.pathPending)
            {
                _agent.isStopped = _waitingForAlignment;
                return;
            }

            if (!hasHeading || !_agent.hasPath || _agent.remainingDistance <= _agent.stoppingDistance + 0.05f)
            {
                _waitingForAlignment = false;
                _agent.isStopped = false;
                _agent.speed = _cruiseSpeed * Mobility;
                return;
            }

            float stopAngle = Mathf.Clamp(_alignmentStopAngle, 1f, 90f);
            float resumeAngle = Mathf.Clamp(_alignmentResumeAngle, 0f, stopAngle - 1f);
            if (_waitingForAlignment)
                _waitingForAlignment = headingAngle > resumeAngle;
            else if (headingAngle >= stopAngle)
                _waitingForAlignment = true;

            if (_waitingForAlignment)
            {
                _agent.isStopped = true;
                return;
            }

            float turnT = Mathf.InverseLerp(0f, Mathf.Max(1f, _sharpTurnSlowdownAngle), headingAngle);
            _agent.isStopped = false;
            _agent.speed = Mathf.Lerp(_cruiseSpeed, _minimumForwardSpeed, turnT) * Mobility;
        }

        /// <summary>
        /// Обертає корпус транспортного засобу до headingDirection зі швидкістю _bodyTurnSpeed градусів на секунду.
        /// </summary>
        protected virtual void UpdateBodyRotation(Vector3 headingDirection, float deltaTime)
        {
            if (headingDirection.sqrMagnitude <= 0.001f)
                return;

            Quaternion targetRotation = Quaternion.LookRotation(headingDirection.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation,
                targetRotation,
                Mathf.Max(1f, _bodyTurnSpeed) * Mathf.Sqrt(Traction) * deltaTime);
        }

        /// <summary>
        /// Плавно переміщує _currentSteerAngle до знакового кута курсу, обмеженого _maxSteerAngle,
        /// використовуючи експоненційне змішування разом з обмеженням максимальної швидкості.
        /// </summary>
        protected virtual void UpdateSteering(Vector3 headingDirection, float deltaTime)
        {
            float targetSteerAngle = 0f;

            if (headingDirection.sqrMagnitude > 0.001f)
            {
                float signedHeadingAngle =
                    Vector3.SignedAngle(transform.forward, headingDirection.normalized, Vector3.up);
                targetSteerAngle = Mathf.Clamp(signedHeadingAngle, -_maxSteerAngle, _maxSteerAngle);
                if (_reversing) targetSteerAngle *= -1f;
            }

            float blend = 1f - Mathf.Exp(-_steerResponsiveness * deltaTime);
            float blendedTarget = Mathf.LerpAngle(_currentSteerAngle, targetSteerAngle, blend);
            _currentSteerAngle = Mathf.MoveTowardsAngle(
                _currentSteerAngle,
                blendedTarget,
                Mathf.Max(1f, _maxSteerSpeed) * deltaTime);
        }

        /// <summary>
        /// Точка розширення, що викликається щокадру після оновлення всіх станів мотора.
        /// Перевизначається в підкласах (наприклад, TrackedVehicleMotor) для обчислення швидкостей
        /// кожної гусениці або інших похідних даних без дублювання базової логіки Update.
        /// </summary>
        protected virtual void OnMotorUpdated(
            Vector3 headingDirection,
            bool hasHeading,
            float signedHeadingAngle,
            float deltaTime)
        {
        }
    }
}
