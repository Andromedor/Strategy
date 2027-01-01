using Strategy.Networking;
using System.Collections.Generic;
using Strategy.Units;
using Strategy.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Strategy.Buildings
{
    /// <summary>Ігровий інтер'єр із доступними місцями для загону та руйнуванням декорації.</summary>
    [DisallowMultipleComponent]
    public sealed class BattlefieldInterior : MonoBehaviour, IDamageable
    {
        public static readonly List<BattlefieldInterior> All = new();
        private static readonly Collider[] Occupants = new Collider[48];
        [SerializeField] private Transform _roof;
        [SerializeField] private Transform _slots;
        [SerializeField] private GameObject _destroyedVisual;
        [SerializeField] private Vector3 _volumeCenter = new Vector3(0f, 1f, 0f);
        [SerializeField] private Vector3 _volumeSize = new Vector3(8f, 3f, 8f);
        [SerializeField, Min(1f)] private float _maxHealth = 300f;
        private float _health, _nextCheck;
        private int _occupantMask;
        private bool _destroyed;
        private bool[] _originalChildren;
        private Collider[] _rootColliders;
        private Renderer[] _rootRenderers;
        private NavMeshObstacle[] _rootObstacles;
        private bool[] _colliderEnabled,_rendererEnabled,_obstacleEnabled;
        private BuildingHealth _ownedHealth;
        private TeamComponent _owner;
        private BuildingConstructionState _construction;
        private DestructibleBuilding _destruction;
        public bool IsOwnedStructure=>_ownedHealth!=null;
        public bool Available=>!IsDestroyed && (!_construction || !_construction.IsUnderConstruction);
        public bool CanOccupy(TeamType team)=>Capacity > 0 && Available && (!_owner || TeamRelations.AreAllied(team,_owner.Team));
        public bool CanAttack(TeamType team)=>!IsDestroyed && (!_owner || TeamRelations.AreHostile(team,_owner.Team));
        public bool IsDestroyed => _destroyed || (_ownedHealth && _ownedHealth.IsDead);
        public float CurrentHealth => _ownedHealth ? _ownedHealth.CurrentHealth : _health;
        public float MaxHealth => _ownedHealth ? _ownedHealth.MaxHealth : _maxHealth;
        public Vector3 Center => transform.TransformPoint(_volumeCenter - Vector3.up * _volumeCenter.y);
        public int Capacity => _slots != null ? _slots.childCount : 0;

        private void Awake()
        {
            _health = _maxHealth;
            if (_roof) _occupantMask = LayerMask.GetMask("PlayerUnit", "EnemyUnit");
            _ownedHealth = GetComponent<BuildingHealth>();
            _owner = GetComponent<TeamComponent>();
            _construction = GetComponent<BuildingConstructionState>();
            _destruction = GetComponent<DestructibleBuilding>();
            if (!_ownedHealth && _destruction) _destruction.Bind(this, _destroyedVisual);
            _rootColliders = GetComponents<Collider>();
            _rootRenderers = GetComponents<Renderer>();
            _rootObstacles = GetComponents<NavMeshObstacle>();
            _colliderEnabled = new bool[_rootColliders.Length];
            _rendererEnabled = new bool[_rootRenderers.Length];
            _obstacleEnabled = new bool[_rootObstacles.Length];
            for (int i=0;i<_rootColliders.Length;i++) _colliderEnabled[i]=_rootColliders[i].enabled;
            for (int i=0;i<_rootRenderers.Length;i++) _rendererEnabled[i]=_rootRenderers[i].enabled;
            for (int i=0;i<_rootObstacles.Length;i++) _obstacleEnabled[i]=_rootObstacles[i].enabled;
            _originalChildren = new bool[transform.childCount];
            for(int i=0;i<_originalChildren.Length;i++) _originalChildren[i]=transform.GetChild(i).gameObject.activeSelf;
        }
        private void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
            _nextCheck = Time.time + Mathf.Abs(GetEntityId().GetHashCode() % 11) * .025f;
        }
        private void OnDisable() => All.Remove(this);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry() => All.Clear();

        internal void MarkInterior(int area)
        {
            if (Capacity == 0 || IsDestroyed) return;
            var zone = new GameObject("Infantry navigation") { layer = LayerMask.NameToLayer("Ground") };
            zone.transform.SetParent(transform, false);
            var volume = zone.AddComponent<Unity.AI.Navigation.NavMeshModifierVolume>();
            float width = Maps.BattlefieldTerrain.VehicleWidth;
            volume.center = _volumeCenter - Vector3.up * .5f;
            volume.size = _volumeSize + new Vector3(width, 1f, width);
            volume.area = area;
            System.Array.Resize(ref _originalChildren, transform.childCount);
            _originalChildren[^1] = true;
        }

        public bool Contains(Vector3 worldPoint)
        {
            if (Capacity == 0 || !Available) return false;
            Vector3 local = transform.InverseTransformPoint(worldPoint) - _volumeCenter;
            return Mathf.Abs(local.x) <= _volumeSize.x * .5f && Mathf.Abs(local.z) <= _volumeSize.z * .5f;
        }

        public static BattlefieldInterior FindAt(Vector3 point)
        {
            foreach (var building in All)
                if (building != null && building.Contains(point)) return building;
            return null;
        }

        public static BattlefieldInterior FindForTeam(Vector3 point,TeamType team)
        {
            var interior=FindAt(point);
            return interior && interior.CanOccupy(team)?interior:null;
        }

        public Vector3 Slot(int index) => _slots != null && index >= 0 && index < Capacity
            ? _slots.GetChild(index).position : Center;

        internal bool IsSlotFree(int index,SquadController squad)
        {
            Vector3 point = Slot(index);
            foreach (var unit in UnitCombat.All)
            {
                if (!unit || unit.IsDead || unit.Squad == null || unit.Squad == squad) continue;
                // Враховуємо зайняті місця і резерви союзників, не розкриваючи майбутню позицію ворога.
                if ((unit.transform.position - point).sqrMagnitude < .8f ||
                    ((unit.SlotDestination - point).sqrMagnitude < .8f && TeamRelations.AreAllied(squad.Team, unit.Team)))
                    return false;
            }
            return true;
        }

        public Vector3 Exterior(int index)
        {
            var entries = transform.Find("EntryPoints");
            Vector3 point = entries != null && entries.childCount > 0 ? entries.GetChild(index % entries.childCount).position : Center;
            Vector3 direction = point - Center; direction.y = 0;
            return point + (direction.sqrMagnitude > .01f ? direction.normalized : transform.forward) * (2f + index / 2 * 1.5f);
        }

        private void Update()
        {
            if (_roof == null || !Available || Time.time < _nextCheck) return;
            _nextCheck = Time.time + .25f;
            int count = Physics.OverlapBoxNonAlloc(transform.TransformPoint(_volumeCenter), _volumeSize * .5f,
                Occupants, transform.rotation, _occupantMask, QueryTriggerInteraction.Ignore);
            bool localInside = false;
            for (int i = 0; i < count; i++)
            {
                Collider hit = Occupants[i];
                Occupants[i] = null;
                UnitCombat unit = hit != null ? hit.GetComponentInParent<UnitCombat>() : null;
                if (unit != null && !unit.IsDead && unit.UnitData != null && unit.UnitData.IsInfantry &&
                    LocalPlayerContext.IsLocalTeam(unit.Team) && Contains(unit.transform.position))
                    localInside = true;
            }
            if (_roof.gameObject.activeSelf == localInside)
                _roof.gameObject.SetActive(!localInside);
        }

        public void TakeDamage(float damage)
        {
            if (NetworkSessionService.IsReplica) return;
            if (IsDestroyed || damage <= 0f) return;
            if (_ownedHealth){_ownedHealth.TakeDamage(damage);return;}
            ApplyHealth(_health - damage, true);
        }

        // Відновлення збереження не повторює одноразовий ефект обвалу.
        public void RestoreHealth(float health) => ApplyHealth(health, false);

        internal void ApplyReplicatedHealth(float health, bool animate) => ApplyHealth(health, animate);

        private void ApplyHealth(float health, bool animate)
        {
            if (_ownedHealth) { _ownedHealth.SetCurrentHealthForLoad(health); return; }
            _health = Mathf.Clamp(health, 0f, _maxHealth);
            if (_health > 0f)
            {
                if (_destroyed)
                {
                    _destroyed = false;
                    for (int i = 0; i < transform.childCount && i < _originalChildren.Length; i++)
                        transform.GetChild(i).gameObject.SetActive(_originalChildren[i]);
                    for (int i=0;i<_rootColliders.Length;i++) if(_rootColliders[i]) _rootColliders[i].enabled=_colliderEnabled[i];
                    for (int i=0;i<_rootRenderers.Length;i++) if(_rootRenderers[i]) _rootRenderers[i].enabled=_rendererEnabled[i];
                    for (int i=0;i<_rootObstacles.Length;i++) if(_rootObstacles[i]) _rootObstacles[i].enabled=_obstacleEnabled[i];
                    if (Maps.BattlefieldTerrain.Active) Maps.BattlefieldTerrain.Active.RefreshRoutes();
                }
                if (_destruction)
                {
                    if (animate) _destruction.OnHealthChanged(_health, _maxHealth);
                    else _destruction.RestoreVisual(_health, _maxHealth);
                }
                return;
            }
            if (_destroyed)
            {
                if (!animate && _destruction) _destruction.RestoreVisual(0, _maxHealth);
                return;
            }
            if (_destruction) _destruction.PrepareCollapse(animate);
            _destroyed = true;
            // Авторитетна смерть миттєва: немає зайняття, цілей або старих NavMeshObstacle.
            foreach (Transform child in transform)
                if (_destroyedVisual == null || child.gameObject != _destroyedVisual)
                    child.gameObject.SetActive(false);
            foreach (var collider in _rootColliders) if(collider) collider.enabled = false;
            foreach (var renderer in _rootRenderers) if(renderer) renderer.enabled = false;
            foreach (var obstacle in _rootObstacles) if(obstacle) obstacle.enabled = false;
            if (_destroyedVisual != null) _destroyedVisual.SetActive(true);
            if (_destruction) _destruction.GameplayDestroyed(animate);
            if (Maps.BattlefieldTerrain.Active) Maps.BattlefieldTerrain.Active.RefreshRoutes();
        }
    }
}
