using System.Collections.Generic;
using Strategy.Buildings;
using Strategy.Presentation;
using Strategy.Core;
using UnityEngine;

namespace Strategy.Units
{
    /// <summary>
    /// Артилерійський снаряд, що летить параболічною дугою до точки удару, після чого вибухає
    /// з прямою та площинною шкодою. Створюється під час виконання через ArtilleryWeapon; не пулується.
    /// </summary>
    public class ArtilleryProjectile : MonoBehaviour
    {
        private Vector3 _start;
        private Vector3 _impactPoint;
        private float _arcHeight;
        private float _flightTime;
        private float _elapsed;
        private GameObject _owner;
        private TeamType _sourceTeam;
        private bool _hasSourceTeam;
        private Transform _directTarget;
        private bool _isDirectHit;
        private float _damage;
        private float _splashRadius;
        private float _directDamageMinMultiplier;
        private float _directDamageMaxMultiplier;
        private float _splashDamageMinMultiplier;
        private float _splashDamageMaxMultiplier;
        private Vector3 _lastPosition;
        private MeshRenderer _shell;
        private TrailRenderer _trail;
        private bool _visible;

        /// <summary>
        /// Створює GameObject снаряду (сфера-примітив без колайдера) у заданій позиції
        /// та прикріплює компонент ArtilleryProjectile. Одразу після цього викликайте Initialize.
        /// </summary>
        public static ArtilleryProjectile Create(Vector3 position)
        {
            GameObject projectileObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            projectileObject.name = "Artillery Shell";
            projectileObject.transform.position = position;
            projectileObject.transform.localScale = new Vector3(0.28f, 0.28f, 0.45f);

            Collider collider = projectileObject.GetComponent<Collider>();
            if (collider != null)
                Destroy(collider);

            var projectile = projectileObject.AddComponent<ArtilleryProjectile>();
            projectile._shell = projectileObject.GetComponent<MeshRenderer>();
            if (projectile._shell)
                projectile._trail = CombatFx.InScene().StyleShell(projectile._shell);
            return projectile;
        }

        /// <summary>
        /// Встановлює всі параметри польоту, шкоди та цілі перед тим, як снаряд почне рухатись.
        /// Потрібно викликати один раз одразу після Create().
        /// </summary>
        public void Initialize(
            Vector3 start,
            Vector3 impactPoint,
            float arcHeight,
            float flightTime,
            GameObject owner,
            TeamComponent ownerTeam,
            Transform directTarget,
            bool isDirectHit,
            float damage,
            float splashRadius,
            float directDamageMinMultiplier,
            float directDamageMaxMultiplier,
            float splashDamageMinMultiplier,
            float splashDamageMaxMultiplier)
        {
            _start = start;
            _impactPoint = impactPoint;
            _arcHeight = arcHeight;
            _flightTime = Mathf.Max(0.05f, flightTime);
            _owner = owner;
            _hasSourceTeam = ownerTeam != null;
            _sourceTeam = _hasSourceTeam ? ownerTeam.Team : TeamType.Neutral;
            _directTarget = directTarget;
            _isDirectHit = isDirectHit;
            _damage = damage;
            _splashRadius = splashRadius;
            _directDamageMinMultiplier = directDamageMinMultiplier;
            _directDamageMaxMultiplier = directDamageMaxMultiplier;
            _splashDamageMinMultiplier = splashDamageMinMultiplier;
            _splashDamageMaxMultiplier = splashDamageMaxMultiplier;
            _lastPosition = start;
            SetVisible(CombatFx.CanShowProjectile(start, owner));
        }

        private void SetVisible(bool visible)
        {
            _visible = visible;
            if (_shell) _shell.forceRenderingOff = !visible;
            if (_trail) CombatFx.SetTrailVisible(_trail, visible);
        }

        /// <summary>
        /// Просуває снаряд вздовж параболічної дуги щокадру; викликає Detonate, коли t досягає 1.
        /// </summary>
        private void Update()
        {
            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / _flightTime);
            Vector3 nextPosition = GetArcPosition(t);
            Vector3 direction = nextPosition - _lastPosition;

            transform.position = nextPosition;
            bool visible = CombatFx.CanShowProjectile(nextPosition);
            if (visible != _visible) SetVisible(visible);

            if (direction.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(direction.normalized);

            _lastPosition = nextPosition;

            if (t >= 1f)
                Detonate();
        }

        /// <summary>
        /// Обчислює світову позицію на дузі при нормалізованому часі t, додаючи вертикальне зміщення
        /// на основі синуса для створення параболічної траєкторії.
        /// </summary>
        private Vector3 GetArcPosition(float t)
        {
            Vector3 position = Vector3.Lerp(_start, _impactPoint, t);
            position.y += Mathf.Sin(t * Mathf.PI) * _arcHeight;
            return position;
        }

        /// <summary>
        /// Вимикає компонент, породжує візуальний ефект вибуху, застосовує шкоду та знищує снаряд.
        /// </summary>
        private void Detonate()
        {
            enabled = false;
            if (Maps.BattlefieldTerrain.Active) Maps.BattlefieldTerrain.Active.Strike(_impactPoint, true);
            CombatFx.InScene().Impact(_impactPoint, Vector3.up, ShotKind.Artillery);
            ApplyDamage();
            Destroy(gameObject);
        }

        /// <summary>
        /// Завдає пряму шкоду _directTarget (якщо це було пряме влучання), потім площинну шкоду всім
        /// колайдерам IDamageable в межах _splashRadius, пропускаючи власника та союзні юніти.
        /// </summary>
        private void ApplyDamage()
        {
            HashSet<IDamageable> damaged = new HashSet<IDamageable>();

            if (_isDirectHit && _directTarget != null)
            {
                IDamageable directDamageable = _directTarget.GetComponentInParent<IDamageable>();

                if (directDamageable != null && CanDamage(_directTarget))
                {
                    float directMultiplier = Random.Range(_directDamageMinMultiplier, _directDamageMaxMultiplier);
                    if (directDamageable is UnitCombat unit) unit.TakeBlastDamage(_damage * directMultiplier);
                    else directDamageable.TakeDamage(_damage * directMultiplier);
                    damaged.Add(directDamageable);
                }
            }

            Collider[] hits = Physics.OverlapSphere(_impactPoint, _splashRadius, ~0, QueryTriggerInteraction.Ignore);

            foreach (Collider hit in hits)
            {
                if (_owner != null && hit.transform.IsChildOf(_owner.transform))
                    continue;

                IDamageable damageable = hit.GetComponentInParent<IDamageable>();

                if (damageable == null || damaged.Contains(damageable))
                    continue;

                ITeam targetTeam = hit.GetComponentInParent<ITeam>();

                if (_hasSourceTeam &&
                    targetTeam != null &&
                    !TeamRelations.AreHostile(_sourceTeam, targetTeam.Team))
                {
                    continue;
                }

                float splashMultiplier = Random.Range(_splashDamageMinMultiplier, _splashDamageMaxMultiplier);
                if (damageable is UnitCombat unit) unit.TakeBlastDamage(_damage * splashMultiplier);
                else damageable.TakeDamage(_damage * splashMultiplier);
                damaged.Add(damageable);
            }
        }

        /// <summary>
        /// Повертає false, якщо ціль є власником або належить до тієї самої команди; інакше повертає true.
        /// </summary>
        private bool CanDamage(Transform target)
        {
            if (_owner != null && target.IsChildOf(_owner.transform))
                return false;

            ITeam targetTeam = target.GetComponentInParent<ITeam>();

            if (_hasSourceTeam &&
                targetTeam != null &&
                !TeamRelations.AreHostile(_sourceTeam, targetTeam.Team))
            {
                return false;
            }

            return true;
        }
    }
}
