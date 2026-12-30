using Strategy.Networking;
using System.Collections.Generic;
using Strategy.Core;
using Strategy.Buildings;
using Strategy.Units;
using UnityEngine;

using Strategy.Data;
using Strategy.UI;
namespace Strategy.Buildings
{
    /// <summary>
    /// Обгортка-тригер навколо Outpost, що відстежує, які юніти якої команди (та блокуючі будівлі)
    /// знаходяться всередині зони захоплення. Щокадру передає лічильники окупації до Outpost.TickCapture.
    /// </summary>
    public class OutpostCaptureZone : MonoBehaviour
    {
        private const float DefaultPlaneSize = 10f;

        [SerializeField] private Outpost _outpost;

        [Header("Editable Zone")]
        [SerializeField] private BoxCollider _captureCollider;
        [SerializeField] private Transform _captureZoneVisual;
        [SerializeField] private Vector3 _zoneSize = new Vector3(24f, 5f, 24f);
        [SerializeField] private Vector3 _zoneCenter = new Vector3(0f, 2.5f, -12f);
        [SerializeField] private bool _syncVisualWithZone = true;

        private readonly Dictionary<UnitCombat, int> _unitsInside = new();
        [SerializeField] private Vector3 _flagPosition = new(6.6f, 0, -12);
        [SerializeField, Min(.2f)] private float _reach = 1.15f;
        [SerializeField, Min(1)] private float _defenceRadius = 8f;
        private readonly List<SquadController> _orders = new();
        public Outpost Point => _outpost;
        public Vector3 Flag => transform.TransformPoint(_flagPosition);
        public UnitCombat Raising { get; private set; }

        internal bool Contains(Vector3 point)
        {
            Vector3 offset = transform.InverseTransformPoint(point) - _zoneCenter;
            return Mathf.Abs(offset.x) <= _zoneSize.x * .5f - .45f &&
                   Mathf.Abs(offset.z) <= _zoneSize.z * .5f - .45f;
        }

        public Vector3 GuardPoint(int index, int count)
        {
            Vector3 center = new(_zoneCenter.x, 0, _zoneCenter.z);
            float radius = Mathf.Min(_defenceRadius, Mathf.Min(_zoneSize.x, _zoneSize.z) * .45f);
            float angle = 360f * (index + .5f) / Mathf.Max(1, count);
            return transform.TransformPoint(center + Quaternion.Euler(0, angle, 0) * Vector3.right * radius);
        }

        internal bool CanTake(TeamType team) => isActiveAndEnabled && _outpost &&
            (!_outpost.Owner.HasValue || TeamRelations.AreHostile(team, _outpost.Owner.Value));

        internal void Join(SquadController squad)
        {
            if (!_orders.Contains(squad)) _orders.Add(squad);
        }

        internal bool HasAlliedOrder(TeamType team)
        {
            foreach (var squad in _orders)
                if (squad.Leader && !squad.Leader.IsDead && squad.Zone == this && squad.Order == SquadOrder.Capture &&
                    TeamRelations.AreAllied(team, squad.Team)) return true;
            return false;
        }

        internal void Leave(SquadController squad)
        {
            _orders.Remove(squad);
            if (Raising && Raising.Squad == squad) Raising = null;
            if (_outpost && _outpost.CapturingTeam == squad.Team &&
                (_orders.Count == 0 || _orders[0].Team != squad.Team)) _outpost.CancelCapture();
        }

        internal bool IsPrimary(SquadController squad) => _orders.Count > 0 && _orders[0] == squad;
        private readonly Dictionary<GameObject, int> _blockingBuildingsInside = new();
        private readonly List<UnitCombat> _staleUnits = new();
        private readonly List<GameObject> _staleBuildings = new();

        private int _playerUnitLayer = -1;
        private int _enemyUnitLayer = -1;
        private int _buildingLayer = -1;

        private void Awake()
        {
            ApplyZoneSettings();
            _playerUnitLayer = LayerMask.NameToLayer("PlayerUnit");
            _enemyUnitLayer = LayerMask.NameToLayer("EnemyUnit");
            _buildingLayer = LayerMask.NameToLayer("Building");
        }

        private void Reset()
        {
            ResolveZoneReferences();
            ApplyZoneSettings();
        }

        private void OnValidate()
        {
            ApplyZoneSettings();
        }

        private void Update()
        {
            if (!NetworkSessionService.SimulationAllowed) return;
            CleanupDestroyedEntries();

            Raising = null;
            if (_orders.Count == 0 || !_outpost) return;
            var first = _orders[0];
            if (_orders.Count > 1)
            {
                // Далекий наказ не повинен резервувати точку, якщо інший загін уже прибув.
                SquadController arrived = null;
                foreach (var combat in _unitsInside.Keys)
                {
                    if (!combat.isActiveAndEnabled || combat.IsDead || combat.Squad?.Zone != this) continue;
                    if (combat.Squad == first) { arrived = first; break; }
                    arrived ??= combat.Squad;
                }
                if (arrived != null && arrived != first)
                {
                    _orders.Remove(arrived);
                    _orders.Insert(0, arrived);
                    first.YieldFlag();
                    first = arrived;
                }
            }
            var carrier = first.Carrier;
            if (!carrier || carrier.IsDead || !carrier.isActiveAndEnabled || !CanTake(first.Team) ||
                !carrier.UnitData.IsInfantry || carrier.Loadout && carrier.Loadout.Staggered ||
                _blockingBuildingsInside.Count > 0 ||
                (carrier.transform.position - Flag).sqrMagnitude > _reach * _reach) return;

            bool present = false;
            foreach (var entry in _unitsInside)
            {
                var combat = entry.Key;
                if (!combat.isActiveAndEnabled || combat.IsDead) continue;
                if (TeamRelations.AreHostile(first.Team, combat.Team)) return;
                if (combat == carrier) present = true;
            }
            if (!present) return;
            Raising = carrier;
            _outpost.AdvanceCapture(first.Team, Time.deltaTime);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!NetworkSessionService.SimulationAllowed) return;
            if (TryGetUnit(other, out UnitCombat unit))
                AddTouch(_unitsInside, unit);

            GameObject blockingBuilding = GetBlockingBuilding(other);

            if (blockingBuilding != null)
                AddTouch(_blockingBuildingsInside, blockingBuilding);
        }

        private void OnTriggerExit(Collider other)
        {
            if (!NetworkSessionService.SimulationAllowed) return;
            if (TryGetUnit(other, out UnitCombat unit))
                RemoveTouch(_unitsInside, unit);

            GameObject blockingBuilding = GetBlockingBuilding(other);

            if (blockingBuilding != null)
                RemoveTouch(_blockingBuildingsInside, blockingBuilding);
        }

        /// <summary>Отримує UnitCombat із колайдера, якщо він належить шару юніта (PlayerUnit або EnemyUnit).</summary>
        private bool TryGetUnit(Collider other, out UnitCombat unit)
        {
            unit = other.GetComponentInParent<UnitCombat>();

            if (unit == null)
                return false;

            return IsUnitLayer(unit.gameObject.layer) || IsUnitLayer(other.gameObject.layer);
        }

        /// <summary>
        /// Повертає кореневий GameObject будівлі, що блокує захоплення (BuildingProduction,
        /// ConstructionCenter або будь-який об'єкт на шарі Building), або null, якщо колайдер не є блокером.
        /// </summary>
        private GameObject GetBlockingBuilding(Collider other)
        {
            if (_outpost != null && other.GetComponentInParent<Outpost>() == _outpost)
                return null;

            BuildingProduction production = other.GetComponentInParent<BuildingProduction>();

            if (production != null)
                return production.gameObject;

            ConstructionCenter constructionCenter = other.GetComponentInParent<ConstructionCenter>();

            if (constructionCenter != null)
                return constructionCenter.gameObject;

            return GetParentOnLayer(other.transform, _buildingLayer);
        }

        private bool IsUnitLayer(int layer)
        {
            return layer == _playerUnitLayer || layer == _enemyUnitLayer;
        }

        /// <summary>Обходить ієрархію трансформів угору і повертає перший GameObject, шар якого збігається, або null.</summary>
        private static GameObject GetParentOnLayer(Transform start, int layer)
        {
            if (layer < 0)
                return null;

            Transform current = start;

            while (current != null)
            {
                if (current.gameObject.layer == layer)
                    return current.gameObject;

                current = current.parent;
            }

            return null;
        }

        /// <summary>Збільшує лічильник дотиків/перекриттів для елемента, додаючи новий запис при необхідності.</summary>
        private static void AddTouch<T>(Dictionary<T, int> touches, T item)
        {
            if (touches.TryGetValue(item, out int count))
                touches[item] = count + 1;
            else
                touches.Add(item, 1);
        }

        /// <summary>Зменшує лічильник дотиків для елемента та видаляє його зі словника, коли він досягає нуля.</summary>
        private static void RemoveTouch<T>(Dictionary<T, int> touches, T item)
        {
            if (!touches.TryGetValue(item, out int count))
                return;

            count--;

            if (count <= 0)
                touches.Remove(item);
            else
                touches[item] = count;
        }

        /// <summary>Видаляє записи словника для юнітів або будівель, які були знищені з моменту останнього кадру.</summary>
        private void CleanupDestroyedEntries()
        {
            _staleUnits.Clear();
            _staleBuildings.Clear();

            foreach (UnitCombat unit in _unitsInside.Keys)
            {
                if (unit == null)
                    _staleUnits.Add(unit);
            }

            foreach (GameObject building in _blockingBuildingsInside.Keys)
            {
                if (building == null)
                    _staleBuildings.Add(building);
            }

            foreach (UnitCombat unit in _staleUnits)
                _unitsInside.Remove(unit);

            foreach (GameObject building in _staleBuildings)
                _blockingBuildingsInside.Remove(building);
        }

        /// <summary>Синхронізує розмір/центр BoxCollider та необов'язковий масштаб візуальної площини із серіалізованими полями зони.</summary>
        private void ApplyZoneSettings()
        {
            ResolveZoneReferences();
            ClampZoneSize();

            if (_captureCollider != null)
            {
                _captureCollider.isTrigger = true;
                _captureCollider.size = _zoneSize;
                _captureCollider.center = _zoneCenter;
            }

            if (_captureZoneVisual == null || !_syncVisualWithZone)
                return;

            Vector3 visualPosition = _captureZoneVisual.localPosition;
            visualPosition.x = _zoneCenter.x;
            visualPosition.z = _zoneCenter.z;
            _captureZoneVisual.localPosition = visualPosition;

            Vector3 visualScale = _captureZoneVisual.localScale;
            visualScale.x = _zoneSize.x / DefaultPlaneSize;
            visualScale.z = _zoneSize.z / DefaultPlaneSize;
            _captureZoneVisual.localScale = visualScale;
        }

        /// <summary>Автоматично заповнює посилання на Outpost, BoxCollider та візуальний трансформ, якщо вони не призначені в Inspector.</summary>
        private void ResolveZoneReferences()
        {
            if (_outpost == null)
                _outpost = GetComponent<Outpost>();

            if (_captureCollider == null)
                _captureCollider = GetComponent<BoxCollider>();

            if (_captureZoneVisual == null)
            {
                Transform captureZone = transform.Find("CaptureZone");

                if (captureZone != null)
                    _captureZoneVisual = captureZone;
            }
        }

        private void ClampZoneSize()
        {
            _zoneSize.x = Mathf.Max(0.1f, Mathf.Abs(_zoneSize.x));
            _zoneSize.y = Mathf.Max(0.1f, Mathf.Abs(_zoneSize.y));
            _zoneSize.z = Mathf.Max(0.1f, Mathf.Abs(_zoneSize.z));
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.85f, 1f, 0.9f);

            Matrix4x4 previousMatrix = Gizmos.matrix;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(_zoneCenter, _zoneSize);
            Gizmos.matrix = previousMatrix;
        }
    }
}
