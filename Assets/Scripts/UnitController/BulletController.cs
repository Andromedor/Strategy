using Strategy.Buildings;
using Strategy.Core;
using Strategy.Presentation;
using UnityEngine;

namespace Strategy.Units
{
    /// <summary>
    /// Керує однією пулею з пулу: переміщує її до цілі щокадру та завдає шкоду при контакті з тригером,
    /// потім повертає себе до BulletPool. Очищається та повторно ініціалізується BulletPool при кожному повторному використанні.
    /// </summary>
    public class BulletController : MonoBehaviour
    {
        private const float ImpactDistance = 0.25f;
        private const float MaxLifetime = 8f;

        private float _speed;
        private float _damage;
        private float _armourMultiplier;
        private Transform _target;
        private GameObject _owner;
        private TrailRenderer[] _trails;
        private InfantryTracer _tracer;
        private ShotKind _shot;
        private Vector3 _launch;
        private float _spawnTime;

        private void Awake()
        {
            _trails = GetComponentsInChildren<TrailRenderer>(true);
            if (_trails.Length > 0 && TryGetComponent<MeshRenderer>(out var shell))
                _tracer = new InfantryTracer(shell, _trails[0]);
        }

        private void Update()
        {
            FlyBullet();
        }

        private void OnDisable()
        {
            _target = null;
            _owner = null;
            SetTrailEmission(false);
            ClearTrails();
        }

        /// <summary>
        /// Встановлює шкоду, швидкість, ціль самонаведення та власника перед активацією кулі з пулу.
        /// </summary>
        public void Initialize(float damage, float speed, Transform target, GameObject owner, float armourMultiplier = 1f)
        {
            _armourMultiplier = armourMultiplier;
            _damage = damage;
            _speed = speed;
            _target = target;
            _owner = owner;
            _spawnTime = Time.time;
            ClearTrails();
            var unit = owner == null ? null : owner.GetComponent<UnitCombat>();
            // Зброю можна змінити, поки куля в польоті.
            _shot = CombatFxProfile.Classify(unit);
            _launch = transform.position;
            _tracer?.Apply(unit != null ? unit.WeaponData : null);
            SetTrailEmission(true);
        }

        /// <summary>
        /// Переміщує кулю до _target за допомогою MoveTowards; повертає до пулу, якщо ціль стає
        /// недійсною (null або неактивна).
        /// </summary>
        private void FlyBullet()
        {
            if (_target == null || !_target.gameObject.activeInHierarchy)
            {
                ReturnToPool();
                return;
            }

            if (Time.time - _spawnTime >= MaxLifetime)
            {
                ReturnToPool();
                return;
            }

            float step = Time.deltaTime * _speed;
            transform.position = Vector3.MoveTowards(transform.position, _target.position, step);

            if ((transform.position - _target.position).sqrMagnitude <= ImpactDistance * ImpactDistance)
                TryApplyDamageToTarget(_target);
        }

        /// <summary>
        /// При контакті з тригером: пропускає власні колайдери та союзні цілі, завдає шкоду
        /// першому IDamageable при влученні, потім повертає кулю до BulletPool.
        /// </summary>
        private void OnTriggerEnter(Collider other)
        {
            // Кілька колайдерів можуть повідомити про той самий контакт за один фізичний крок.
            if (!gameObject.activeInHierarchy)
                return;

            if (_owner == null)
            {
                ReturnToPool();
                return;
            }

            if (other.transform.IsChildOf(_owner.transform))
                return;

            ITeam ownerTeam = _owner.GetComponentInParent<ITeam>();
            ITeam targetTeam = other.GetComponentInParent<ITeam>();

            if (ownerTeam != null &&
                targetTeam != null &&
                !TeamRelations.AreHostile(ownerTeam.Team, targetTeam.Team))
            {
                return;
            }

            IDamageable damageable = other.GetComponentInParent<IDamageable>();

            if (damageable == null)
                return;

            ShowHit(other);
            ApplyImpact(damageable);
            ReturnToPool();
        }

        private void TryApplyDamageToTarget(Transform target)
        {
            if (target == null || _owner == null)
            {
                ReturnToPool();
                return;
            }

            ITeam ownerTeam = _owner.GetComponentInParent<ITeam>();
            ITeam targetTeam = target.GetComponentInParent<ITeam>();

            if (ownerTeam != null &&
                targetTeam != null &&
                !TeamRelations.AreHostile(ownerTeam.Team, targetTeam.Team))
            {
                ReturnToPool();
                return;
            }

            IDamageable damageable = target.GetComponentInParent<IDamageable>();
            if (damageable != null)
            {
                ShowHit(target.GetComponentInChildren<Collider>());
                ApplyImpact(damageable);
            }

            ReturnToPool();
        }

        private void ShowHit(Collider surface)
        {
            // Швидкий снаряд може вже опинитись усередині моделі. Відновлюємо точку входу
            // тільки на підтвердженій цілі, не змінюючи вибір цілі фізикою.
            Vector3 point = transform.position;
            Vector3 path = point - _launch;
            Vector3 normal = Vector3.up;
            if (surface != null && path.sqrMagnitude > .0001f &&
                surface.Raycast(new Ray(_launch, path), out var hit, path.magnitude + ImpactDistance))
            {
                point = hit.point;
                normal = hit.normal;
            }
            CombatFx.InScene().Impact(point, normal, _shot);
        }

        private void ApplyImpact(IDamageable target)
        {
            // Множник визначає фактично уражена ціль, навіть якщо вона перехопила чужий постріл.
            bool vehicle = target is UnitCombat unit && unit.UnitData != null && !unit.UnitData.IsInfantry;
            target.TakeDamage(vehicle ? _damage * _armourMultiplier : _damage);
        }

        /// <summary>
        /// Повертає цю кулю до BulletPool.Instance, або деактивує GameObject, якщо пул
        /// недоступний.
        /// </summary>
        private void ReturnToPool()
        {
            SetTrailEmission(false);
            ClearTrails();

            if (BulletPool.Instance != null)
                BulletPool.Instance.ReturnBullet(gameObject);
            else
                gameObject.SetActive(false);
        }

        private void SetTrailEmission(bool emitting)
        {
            if (_trails == null)
                return;

            for (int i = 0; i < _trails.Length; i++)
            {
                if (_trails[i] != null)
                    _trails[i].emitting = emitting;
            }
        }

        private void ClearTrails()
        {
            if (_trails == null)
                return;

            for (int i = 0; i < _trails.Length; i++)
            {
                if (_trails[i] != null)
                    _trails[i].Clear();
            }
        }
    }
}
