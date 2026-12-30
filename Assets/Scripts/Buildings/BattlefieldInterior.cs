using Strategy.Networking;
using System.Collections.Generic;
using Strategy.Units;
using Strategy.Core;
using UnityEngine;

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
        private bool _destroyed;
        private bool[] _originalChildren;
        private BuildingHealth _ownedHealth;
        private TeamComponent _owner;
        private BuildingConstructionState _construction;
        public bool IsOwnedStructure=>_ownedHealth!=null;
        public bool Available=>!IsDestroyed && (!_construction || !_construction.IsUnderConstruction);
        public bool CanOccupy(TeamType team)=>Available && (!_owner || TeamRelations.AreAllied(team,_owner.Team));
        public bool CanAttack(TeamType team)=>!IsDestroyed && (!_owner || TeamRelations.AreHostile(team,_owner.Team));
        public bool IsDestroyed => _destroyed || (_ownedHealth && _ownedHealth.IsDead);
        public float CurrentHealth => _ownedHealth ? _ownedHealth.CurrentHealth : _health;
        public float MaxHealth => _ownedHealth ? _ownedHealth.MaxHealth : _maxHealth;
        public Vector3 Center => transform.TransformPoint(_volumeCenter - Vector3.up * _volumeCenter.y);
        public int Capacity => _slots != null ? _slots.childCount : 0;

        private void Awake()
        {
            _health = _maxHealth;
            _ownedHealth = GetComponent<BuildingHealth>();
            _owner = GetComponent<TeamComponent>();
            _construction = GetComponent<BuildingConstructionState>();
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
            if (!Available) return false;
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
            if(!IsOwnedStructure)return true;
            Vector3 point=Slot(index);
            foreach(var unit in UnitCombat.All)
                if(unit && unit.Squad!=null && unit.Squad!=squad && !unit.IsDead &&
                    ((unit.SlotDestination-point).sqrMagnitude<.8f ||
                     (unit.transform.position-point).sqrMagnitude<.8f)) return false;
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
                Occupants, transform.rotation, LayerMask.GetMask("PlayerUnit", "EnemyUnit"), QueryTriggerInteraction.Ignore);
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
            RestoreHealth(_health - damage);
        }

        public void RestoreHealth(float health)
        {
            if (_ownedHealth){_ownedHealth.SetCurrentHealthForLoad(health);return;}
            _health = Mathf.Clamp(health, 0f, _maxHealth);
            if (_health > 0f)
            {
                if (!_destroyed) return;
                _destroyed = false;
                if (Maps.BattlefieldTerrain.Active) Maps.BattlefieldTerrain.Active.RefreshRoutes();
                for (int i=0; i<transform.childCount && i<_originalChildren.Length; i++)
                    transform.GetChild(i).gameObject.SetActive(_originalChildren[i]);
                foreach (var collider in GetComponents<Collider>()) collider.enabled = true;
                return;
            }
            if (_destroyed) return;
            _destroyed = true;
            if (Maps.BattlefieldTerrain.Active) Maps.BattlefieldTerrain.Active.RefreshRoutes();
            // Залишки декору не блокують ігровий прохід.
            foreach (Transform child in transform)
                if (_destroyedVisual == null || child.gameObject != _destroyedVisual)
                    child.gameObject.SetActive(false);
            foreach (var collider in GetComponents<Collider>()) collider.enabled = false;
            if (_destroyedVisual != null) _destroyedVisual.SetActive(true);
        }
    }
}
