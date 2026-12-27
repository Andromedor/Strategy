using System.Collections.Generic;
using Strategy.Buildings;
using Strategy.Core;
using Strategy.Data;
using Strategy.Units;
using UnityEngine;
using UnityEngine.AI;

namespace Strategy.Maps
{
    /// <summary>Тільки для полігону: готові ігрові зразки для ручної перевірки механік.</summary>
    public sealed class BattlefieldTestRange : MonoBehaviour
    {
        [SerializeField] private BuildingPlacementGridConfig _grid;
        [SerializeField] private BuildingData[] _facilities;
        [SerializeField] private SquadData[] _squads;
        [SerializeField] private UnitData[] _vehicles;
        private bool _spawned;

        private void OnEnable() => MatchStartSpawner.StartingBasesSpawnCompleted += Prepare;
        private void OnDisable() => MatchStartSpawner.StartingBasesSpawnCompleted -= Prepare;

        private void Prepare(IReadOnlyList<GameObject> bases)
        {
            if (_spawned || MatchLaunchContext.HasPendingSaveLoad) return;
            _spawned = true;
            TeamType team = LocalPlayerContext.LocalTeam;
            GameObject home = null;
            foreach (var candidate in bases)
                if (candidate != null && candidate.GetComponent<TeamComponent>() is { } owner && owner.Team == team)
                { home = candidate; break; }
            if (home == null) return;

            Vector3 start = home.transform.position;
            for (int i = 0; _facilities != null && i < _facilities.Length; i++)
            {
                var data = _facilities[i];
                if (!data || !data.Prefab) continue;
                Vector3 preferred = start + new Vector3(23f, 0f, (i - 1.5f) * 25f);
                var cell = BuildingGridPlacementService.WorldToPlacementOriginCell(data, preferred, 0, _grid);
                Vector3 position = BuildingGridPlacementService.GetPlacementPosition(data, cell, 0, _grid);
                GameObject building = Instantiate(data.Prefab, position, Quaternion.identity, RuntimeObjectContainer.Get("Buildings"));
                TeamObjectSetup.AssignTeam(building, team);
                var occupancy = building.GetComponent<BuildingGridOccupancy>();
                if (!occupancy) occupancy = building.AddComponent<BuildingGridOccupancy>();
                occupancy.Initialize(data, _grid, cell, 0);
                building.GetComponent<BuildingConstructionState>()?.CompleteImmediately();
            }

            for (int i = 0; _squads != null && i < _squads.Length; i++)
            {
                SquadData data = _squads[i];
                if (!data || !data.Valid) continue;
                var members = new UnitCombat[data.Capacity(0)];
                Vector3 center = start + new Vector3(47f, 0f, (i - 1.5f) * 15f);
                for (int j = 0; j < members.Length; j++)
                {
                    Vector3 position = center + new Vector3((j % 3 - 1) * 2.2f, 0, (j / 3) * 2.2f);
                    members[j] = Spawn(data.Slots[j].Model, position, team);
                }
                SquadController.Form(data, members);
            }

            for (int i = 0; _vehicles != null && i < _vehicles.Length; i++)
                Spawn(_vehicles[i], start + new Vector3(42f + i * 9f, 0f, -48f), team);
        }

        private static UnitCombat Spawn(UnitData data, Vector3 position, TeamType team)
        {
            if (!data || !data.Prefab) return null;
            if (NavMesh.SamplePosition(position, out var hit, 5f, NavMesh.AllAreas)) position = hit.position;
            GameObject unit = Instantiate(data.Prefab, position, Quaternion.identity, RuntimeObjectContainer.Get("Units"));
            TeamObjectSetup.AssignTeam(unit, team);
            TeamObjectSetup.AssignUnitLayer(unit, team);
            return unit.GetComponent<UnitCombat>();
        }
    }
}
