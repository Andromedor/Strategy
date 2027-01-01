using Strategy.Core;
using Strategy.Data;
using Strategy.Networking;
using Strategy.Presentation;
using Strategy.Units;
using UnityEngine;

namespace Strategy.Buildings
{
    // Ресурс цілий: одна одиниця оплачує визначену частку HP. Остання неповна частка округлюється до 1.
    [DisallowMultipleComponent]
    public sealed class PaidRepair : MonoBehaviour, ISimulationTickable
    {
        private const float Interval = .5f;
        private static GameAssetRegistry _registry;
        private TeamType _owner;
        private BuildingHealth _building;
        private UnitCombat _vehicle;
        private float _hpPerResource;
        private int _budgetPerTick;
        private bool _active, _replicaActive;
        public bool IsRepairing => _active || _replicaActive;

        public static bool IsRepairingActor(GameObject actor) =>
            actor && actor.TryGetComponent(out PaidRepair repair) && repair.IsRepairing;

        public static bool TryQuote(GameObject actor, TeamType team, out int remainingCost, out bool atBase)
        {
            remainingCost = 0;
            atBase = false;
            if (!TryResolve(actor, team, out var building, out var vehicle, out var hpPerResource, out _)) return false;
            float missing = building ? building.MaxHealth - building.CurrentHealth : vehicle.MaxHealth - vehicle.CurrentHealth;
            if (missing <= .001f) return false;
            remainingCost = PriceForMissing(missing, hpPerResource);
            atBase = building || InFriendlyBase(actor.transform.position, team);
            return true;
        }

        private static bool TryResolve(GameObject actor, TeamType team, out BuildingHealth building,
            out UnitCombat vehicle, out float hpPerResource, out int budget)
        {
            building = null; vehicle = null; hpPerResource = 0; budget = 0;
            if (!actor || !actor.activeInHierarchy || team == TeamType.Neutral ||
                !actor.TryGetComponent(out TeamComponent owner) || owner.Team != team) return false;
            float maxHp, seconds;
            int replacementCost;
            if (actor.TryGetComponent(out building))
            {
                if (building.IsDead || !building.isActiveAndEnabled || actor.GetComponentInParent<Outpost>() ||
                    BuildingConstructionState.IsConstructing(building) ||
                    !actor.TryGetComponent(out BuildingGridOccupancy occupancy) || !occupancy.BuildingData) return false;
                var data = occupancy.BuildingData;
                maxHp = building.MaxHealth;
                // Стартова безкоштовна база не означає безкоштовний ремонт.
                replacementCost = data.EconomyCost > 0 ? data.EconomyCost : Mathf.Max(100, Mathf.CeilToInt(maxHp * .3f));
                seconds = data.BuildTime;
            }
            else
            {
                if (!actor.TryGetComponent(out vehicle) || vehicle.IsDead || !vehicle.isActiveAndEnabled ||
                    !vehicle.UnitData || vehicle.UnitData.IsInfantry) return false;
                if (!_registry) _registry = Resources.Load<GameAssetRegistry>("GameAssetRegistry");
                var production = _registry ? _registry.FindVehicleProduction(vehicle.UnitData) : null;
                if (!production || production.Cost <= 0) return false;
                replacementCost = production.Cost;
                seconds = production.ProductionTime;
                maxHp = vehicle.MaxHealth;
            }
            if (maxHp <= 0f) return false;
            int fullCost = Mathf.Max(1, Mathf.CeilToInt(replacementCost * .5f));
            hpPerResource = maxHp / fullCost;
            float duration = Mathf.Clamp(seconds * 1.5f, 12f, 30f);
            budget = Mathf.Max(1, Mathf.CeilToInt(fullCost * Interval / duration));
            return true;
        }

        private static int PriceForMissing(float missing, float hpPerResource) =>
            Mathf.Max(1, Mathf.CeilToInt(missing / hpPerResource - .0001f));

        private static bool InFriendlyBase(Vector3 position, TeamType team)
        {
            foreach (var center in ConstructionCenter.All)
                if (center && center.TryGetOwningTeam(out var owner) && TeamRelations.AreAllied(team, owner) &&
                    SupportCenter.IsBase(center, owner) && center.IsInsideBuildArea(position)) return true;
            return false;
        }

        public static bool SetOrder(GameObject actor, TeamType team, bool start)
        {
            if (!NetworkSessionService.SimulationAllowed || !actor ||
                !actor.TryGetComponent(out TeamComponent owner) || owner.Team != team || team == TeamType.Neutral)
                return false;
            if (!start)
            {
                if (!actor.TryGetComponent(out PaidRepair existing) || !existing._active) return false;
                existing.Stop();
                return true;
            }
            if (!TryResolve(actor, team, out var building, out var vehicle, out float hpPerResource, out int budget) ||
                !ResourceManager.Instance || ResourceManager.Instance.GetResource(team) <= 0 ||
                (!building && !InFriendlyBase(actor.transform.position, team))) return false;
            float missing = building ? building.MaxHealth - building.CurrentHealth : vehicle.MaxHealth - vehicle.CurrentHealth;
            if (missing <= .001f) return false;

            var repair = actor.GetComponent<PaidRepair>() ?? actor.AddComponent<PaidRepair>();
            repair._owner = team;
            repair._building = building;
            repair._vehicle = vehicle;
            repair._hpPerResource = hpPerResource;
            repair._budgetPerTick = budget;
            if (!repair._active)
            {
                repair._active = true;
                GameTickRunner.Register(repair, Interval, Interval);
                if (building) RepairDroneVisual.Activate(actor, repair);
            }
            return true;
        }

        public static void ApplyReplicated(GameObject actor, bool active)
        {
            if (!actor) return;
            var repair = actor.GetComponent<PaidRepair>();
            if (active && !repair) repair = actor.AddComponent<PaidRepair>();
            if (repair)
            {
                bool began = active && !repair._replicaActive;
                repair._replicaActive = active;
                if (began) RepairDroneVisual.Activate(actor, repair);
            }
        }

        public void Tick(GameTickContext context)
        {
            if (!_active) return;
            if (!NetworkSessionService.SimulationAllowed) return;
            if (!TryGetComponent(out TeamComponent owner) || owner.Team != _owner ||
                (_building && (_building.IsDead || !_building.isActiveAndEnabled || BuildingConstructionState.IsConstructing(_building))) ||
                (!_building && (!_vehicle || _vehicle.IsDead || !_vehicle.isActiveAndEnabled ||
                    !InFriendlyBase(transform.position, _owner))) || !ResourceManager.Instance)
            { Stop(); return; }

            float missing = _building ? _building.MaxHealth - _building.CurrentHealth : _vehicle.MaxHealth - _vehicle.CurrentHealth;
            int available = ResourceManager.Instance.GetResource(_owner);
            if (missing <= .001f || available <= 0) { Stop(); return; }

            int price = Mathf.Min(Mathf.Min(_budgetPerTick, available), PriceForMissing(missing, _hpPerResource));
            float healed = Mathf.Min(missing, price * _hpPerResource);
            if (price <= 0 || healed <= 0f || !ResourceManager.Instance.Spend(_owner, price))
            { Stop(); return; }

            if (_building) _building.Heal(healed);
            else _vehicle.Heal(healed);
            if (healed >= missing - .001f || ResourceManager.Instance.GetResource(_owner) <= 0) Stop();
        }

        private void Stop()
        {
            if (!_active) return;
            _active = false;
            GameTickRunner.Unregister(this);
        }

        private void OnDisable() { Stop(); _replicaActive = false; }
    }
}