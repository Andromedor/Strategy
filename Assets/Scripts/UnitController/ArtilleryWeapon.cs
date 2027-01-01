using System.Collections;
using Strategy.Presentation;
using UnityEngine;

using Strategy.Core;
using Strategy.Buildings;
using Strategy.Data;
using Strategy.Units;
using Strategy.UI;
namespace Strategy.Units
{
    /// <summary>
    /// Підклас UnitCombat для артилерії. Перевизначає підйом гармати для використання кривої на основі
    /// дистанції, та перевизначає стрільбу для створення ArtilleryProjectile з параболічним польотом,
    /// перевіркою точності та площинною шкодою замість пулі з пулу.
    /// </summary>
    public class ArtilleryWeapon : UnitCombat
    {
        [Header("Artillery Aiming")]
        [SerializeField] private float _minElevationAngle = 10f;
        [SerializeField] private float _maxElevationAngle = 52f;
        [SerializeField, Range(0f, 1f)] private float _minElevationDistanceRatio = 0.08f;
        [SerializeField, Min(0.1f)] private float _elevationCurvePower = 2.1f;

        [Header("Artillery Accuracy")]
        [SerializeField] private float _closeStationaryHitChance = 0.95f;
        [SerializeField] private float _maxRangeStationaryHitChance = 0.5f;
        [SerializeField] private float _closeMovingHitChance = 0.55f;
        [SerializeField] private float _maxRangeMovingHitChance = 0.1f;
        [SerializeField] private float _movingSpeedThreshold = 0.2f;
        [SerializeField] private float _maxMissRadius = 8f;

        [Header("Artillery Explosion")]
        [SerializeField] private float _splashRadius = 4.2f;
        [SerializeField] private float _directDamageMinMultiplier = 0.8f;
        [SerializeField] private float _directDamageMaxMultiplier = 1f;
        [SerializeField] private float _splashDamageMinMultiplier = 0.2f;
        [SerializeField] private float _splashDamageMaxMultiplier = 0.5f;

        [Header("Artillery Projectile")]
        [SerializeField] private float _minFlightTime = 0.85f;
        [SerializeField] private float _maxFlightTime = 2.25f;
        [SerializeField] private float _minArcHeight = 5f;
        [SerializeField] private float _maxArcHeight = 24f;

        protected override void Awake()
        {
            if (_turret != null)
                _turret.localRotation = Quaternion.identity;

            base.Awake();
        }

        /// <summary>
        /// Перевизначає базову логіку прямого кута. Відображає співвідношення дистанції через степеневу криву
        /// для отримання кута підйому, потім викликає MoveGunPitch для наближення до нього.
        /// </summary>
        protected override bool RotateGunToTarget(Transform target)
        {
            Vector3 targetPoint = GetTargetPoint(target);
            float distanceRatio = GetDistanceRatio(targetPoint);
            float elevationRatio = Mathf.InverseLerp(_minElevationDistanceRatio, 1f, distanceRatio);
            elevationRatio = Mathf.Pow(elevationRatio, _elevationCurvePower);
            float targetElevation = Mathf.Lerp(_minElevationAngle, _maxElevationAngle, elevationRatio);
            float targetPitch = Mathf.Clamp(-targetElevation, _unitData.MinGunPitch, _unitData.MaxGunPitch);

            return MoveGunPitch(targetPitch);
        }

        /// <summary>
        /// Виконує перевірку влучання або промаху, за потреби зміщує точку удару, прив'язує її до землі,
        /// потім створює ArtilleryProjectile з усіма необхідними параметрами шкоди та польоту.
        /// </summary>
        protected override IEnumerator FireAtTarget(Transform target)
        {
            if (_unitData == null || _pointPosition == null || target == null)
                yield break;

            Vector3 start = _pointPosition.position;
            Vector3 targetPoint = GetTargetPoint(target);
            float distanceRatio = GetDistanceRatio(targetPoint);
            bool isMoving = IsMoving(_movingSpeedThreshold);
            float hitChance = GetHitChance(distanceRatio, isMoving);
            bool isDirectHit = Random.value <= hitChance;
            Vector3 impactPoint = isDirectHit
                ? targetPoint
                : GetMissPoint(targetPoint, distanceRatio, isMoving);

            impactPoint = SnapToGround(impactPoint);

            if (_shotEffects) _shotEffects.PlayShotEffect();
            else BattleAudio.Emit(AudioCue.Artillery, _pointPosition.position);

            float flightTime = Mathf.Lerp(_minFlightTime, _maxFlightTime, distanceRatio);
            float arcHeight = Mathf.Lerp(_minArcHeight, _maxArcHeight, distanceRatio);

            ArtilleryProjectile projectile = ArtilleryProjectile.Create(start);
            projectile.Initialize(
                start,
                impactPoint,
                arcHeight,
                flightTime,
                gameObject,
                _teamComponent,
                target,
                isDirectHit,
                _unitData.Damage,
                _splashRadius,
                _directDamageMinMultiplier,
                _directDamageMaxMultiplier,
                _splashDamageMinMultiplier,
                _splashDamageMaxMultiplier);
        }

        /// <summary>
        /// Інтерполює між крайніми значеннями ймовірності влучання для нерухомої та рухомої цілі
        /// залежно від співвідношення дистанції та стану руху.
        /// </summary>
        private float GetHitChance(float distanceRatio, bool isMoving)
        {
            if (isMoving)
                return Mathf.Lerp(_closeMovingHitChance, _maxRangeMovingHitChance, distanceRatio);

            return Mathf.Lerp(_closeStationaryHitChance, _maxRangeStationaryHitChance, distanceRatio);
        }

        /// <summary>
        /// Генерує випадкову зміщену точку навколо цілі в межах радіусу промаху, масштабованого за дистанцією та рухом.
        /// </summary>
        private Vector3 GetMissPoint(Vector3 targetPoint, float distanceRatio, bool isMoving)
        {
            float missRadius = Mathf.Lerp(_splashRadius * 0.65f, _maxMissRadius, distanceRatio);

            if (isMoving)
                missRadius *= 1.35f;

            Vector2 randomDirection = Random.insideUnitCircle;

            if (randomDirection.sqrMagnitude < 0.01f)
                randomDirection = Vector2.right;

            randomDirection.Normalize();

            float randomDistance = Random.Range(_splashRadius * 0.55f, missRadius);

            return targetPoint + new Vector3(
                randomDirection.x * randomDistance,
                0f,
                randomDirection.y * randomDistance);
        }
    }
}
