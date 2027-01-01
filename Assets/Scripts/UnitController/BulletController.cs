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
        private float _pressureMissChance;
        private Transform _target;
        private GameObject _owner;
        private TrailRenderer[] _trails;
        private MeshRenderer _shell;
        private bool _visible;
        private InfantryTracer _tracer;
        private ShotKind _shot;
        private Vector3 _launch;
        private float _spawnTime;

        private void Awake()
        {
            _trails = GetComponentsInChildren<TrailRenderer>(true);
            _shell = GetComponent<MeshRenderer>();
            if (_trails.Length > 0 && _shell)
                _tracer = new InfantryTracer(_shell, _trails[0]);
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
            var unit = owner == null ? null : owner.GetComponent<UnitCombat>();
            // Зброю можна змінити, поки куля в польоті.
            _shot = CombatFxProfile.Classify(unit);
            _pressureMissChance = unit != null ? unit.PressureMissChance : 0f;
            _launch = transform.position;
            _tracer?.Apply(unit != null ? unit.WeaponData : null);
            SetVisible(CombatFx.CanShowProjectile(_launch, owner));
        }

        private void SetVisible(bool visible)
        {
            _visible = visible;
            // Профіль піхотного трасера окремо керує enabled на сітці кулі.
            if (_shell) _shell.forceRenderingOff = !visible;
            if (_trails == null) return;
            foreach (var trail in _trails)
                if (trail) CombatFx.SetTrailVisible(trail, visible);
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
            Vector3 point = Vector3.MoveTowards(transform.position, _target.position, step);
            transform.position = point;
            bool visible = CombatFx.CanShowProjectile(point);
            if (visible != _visible) SetVisible(visible);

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
            if (damageable is BattlefieldInterior interior && other.isTrigger &&
                (_target == null || _target.GetComponentInParent<BattlefieldInterior>() != interior)) return;
            if (damageable == null)
            {
                if ((_shot == ShotKind.Tank || _shot == ShotKind.Launcher) && Maps.BattlefieldTerrain.Active &&
                    other.gameObject == Maps.BattlefieldTerrain.Active.gameObject)
                {
                    Maps.BattlefieldTerrain.Active.Strike(transform.position, false);
                    ShowHit(other, false);
                    ReturnToPool();
                    return;
                }
                if (other.gameObject.layer == LayerMask.NameToLayer("Obstacle"))
                {
                    ShowHit(other, false);
                    ReturnToPool();
                }
                return;
            }

            ApplyImpact(damageable, other);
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
                ApplyImpact(damageable, target.GetComponentInChildren<Collider>() ?? target.GetComponentInParent<Collider>());
            }

            ReturnToPool();
        }

        private void ShowHit(Collider surface, bool ricochet)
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
            if (ricochet)
                CombatFx.InScene().Ricochet(point, Vector3.Reflect(path.normalized, normal));
            else
                CombatFx.InScene().Impact(point, normal, _shot);
        }

        internal static float ResolveSmallArmsDamage(float damage, Strategy.Data.UnitData armour, float roll, out bool ricochet)
        {
            ricochet = roll < armour.SmallArmsRicochetChance;
            return ricochet ? 0f : damage * armour.SmallArmsDamageScale;
        }

        private void ApplyImpact(IDamageable target, Collider surface)
        {
            // Множник визначає фактично уражена ціль, навіть якщо вона перехопила чужий постріл.
            if (_pressureMissChance > 0f && Random.value < _pressureMissChance)
            {
                if (target is UnitCombat near) near.RegisterPressure(.12f);
                CombatFx.InScene().Impact(transform.position + Vector3.right * .75f, Vector3.up, _shot);
                return;
            }
            bool vehicle = target is UnitCombat unit && unit.UnitData != null && !unit.UnitData.IsInfantry;
            if (vehicle && _shot == ShotKind.Rifle)
            {
                var armour = ((UnitCombat)target).UnitData;
                float damage = ResolveSmallArmsDamage(_damage, armour, Random.value, out bool ricochet);
                ShowHit(surface, ricochet);
                if (damage > 0f) target.TakeDamage(damage);
                return;
            }

            if (target is UnitCombat covered && covered.UnitData != null && covered.UnitData.IsInfantry &&
                (_shot == ShotKind.Rifle || _shot == ShotKind.Autocannon))
            {
                if (covered.TakeCoverShot(_damage, Random.value)) ShowHit(surface, false);
                else
                {
                    Vector3 miss = transform.position + Vector3.right * (Random.value < .5f ? -.75f : .75f);
                    CombatFx.InScene().Impact(miss, Vector3.up, _shot);
                }
                return;
            }
            ShowHit(surface, false);
            if (_shot == ShotKind.Tank && target is UnitCombat infantry && infantry.UnitData != null &&
                infantry.UnitData.IsInfantry)
            {
                infantry.TakeTankImpact(_damage, transform.position - _launch);
                return;
            }
            float impactDamage = vehicle ? _damage * _armourMultiplier : _damage;
            if (target is UnitCombat victim)
            {
                if (_shot == ShotKind.Launcher || _shot == ShotKind.Artillery) victim.TakeBlastDamage(impactDamage);
                else victim.TakeRangedDamage(impactDamage);
            }
            else target.TakeDamage(impactDamage);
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
