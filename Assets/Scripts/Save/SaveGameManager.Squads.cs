using System;
using System.Collections.Generic;
using Strategy.Buildings;
using Strategy.Core;
using Strategy.Units;
using UnityEngine;

namespace Strategy.Save
{
    public sealed partial class SaveGameManager
    {
        private readonly Dictionary<UnitCombat, int> _unitIndices = new();
        private readonly Dictionary<BuildingHealth, int> _buildingIndices = new();
        private Transform[] _restoredBuildings = Array.Empty<Transform>();

        private static void CaptureResearch(SaveGameSnapshot snapshot)
        {
            if (!ResourceManager.Instance) return;
            foreach (var pair in ResourceManager.Instance.ResearchStates)
                snapshot.research.Add(new ResearchSnapshot
                {
                    team = pair.Key, completed = pair.Value.Completed,
                    pending = pair.Value.Pending, remaining = pair.Value.Remaining
                });
        }

        private static void RestoreResearch(SaveGameSnapshot snapshot)
        {
            var resources = ResourceManager.Instance;
            if (!resources) return;
            resources.ClearResearch();
            if (snapshot.research == null) return;
            foreach (var saved in snapshot.research)
                resources.Research(saved.team).Restore(saved.completed, saved.pending, saved.remaining);
        }

        private void CaptureSquads(SaveGameSnapshot snapshot)
        {
            foreach (var member in _unitIndices.Keys)
            {
                var squad = member.Squad;
                if (!_networkViewer.HasValue && squad == null && member.ManualAttackSquad is { } enemy)
                {
                    // Записуємо лише активні накази техніки, без посилань на ворогів у мережевому кадрі.
                    var preferred = member.ManualAttackTarget;
                    snapshot.vehicleSquadAttacks ??= new List<VehicleSquadAttackSnapshot>();
                    snapshot.vehicleSquadAttacks.Add(new VehicleSquadAttackSnapshot
                    {
                        vehicleIndex = _unitIndices[member],
                        targetSquadId = enemy.Id,
                        preferredSlot = preferred ? Array.IndexOf(enemy.Members, preferred.GetComponent<UnitCombat>()) : -1
                    });
                }
                if (squad == null || squad.Leader != member) continue;
                var saved = new SquadSnapshot
                {
                    id = squad.Id, type = squad.Data.Id, team = squad.Team,
                    goal = new SerializableVector3(squad.Goal), order = squad.Order, stance = squad.Stance,
                    leader = Array.IndexOf(squad.Members, member),
                    carrier = squad.Carrier ? Array.IndexOf(squad.Members, squad.Carrier) : -1,
                    paid = squad.Recovery.PaidSlots, remaining = squad.Recovery.Remaining,
                    populatedSlots = squad.CopyPopulatedSlots(),
                    targetSquadId = squad.TargetSquad?.Id,
                    lastKnownTarget = new SerializableVector3(squad.LastKnownTarget)
                };
                if (squad.Zone) saved.outpost = new SerializableVector3(squad.Zone.Point.transform.position);
                if (squad.Target)
                {
                    var unit = squad.Target.GetComponentInParent<UnitCombat>();
                    var building = squad.Target.GetComponentInParent<BuildingHealth>();
                    if (unit && _unitIndices.TryGetValue(unit, out int index)) saved.targetUnit = index;
                    if (building && _buildingIndices.TryGetValue(building, out int b)) saved.targetBuilding = b;
                    else if (!_networkViewer.HasValue && squad.Target.GetComponentInParent<BattlefieldInterior>()
                             is { IsOwnedStructure: false } interior) saved.targetInteriorId = interior.name;
                }
                snapshot.squads.Add(saved);
            }
            _unitIndices.Clear();
            _buildingIndices.Clear();
        }

        private void RestoreSquads(SaveGameSnapshot snapshot, UnitCombat[] units)
        {
            var rosters = new Dictionary<string, UnitCombat[]>();
            var formed = new Dictionary<string, SquadController>();
            if (snapshot.squads != null)
            {
                foreach (var saved in snapshot.squads)
                {
                    var item = _registry.GetProductionItem(saved.type);
                    if (!item || !item.Squad || string.IsNullOrEmpty(saved.id)) continue;
                    rosters[saved.id] = new UnitCombat[item.Squad.Slots.Length];
                }
                for (int i = 0; i < units.Length; i++)
                {
                    var entry = snapshot.units[i];
                    if (!string.IsNullOrEmpty(entry.squadId) && rosters.TryGetValue(entry.squadId, out var roster) &&
                        entry.slot >= 0 && entry.slot < roster.Length) roster[entry.slot] = units[i];
                }
                // Першим реєструємо загін прапороносця, щоб інший союзний загін не забрав його чергу.
                for (int pass = 0; pass < 2; pass++)
                foreach (var saved in snapshot.squads)
                {
                    if ((saved.carrier >= 0) != (pass == 0) || string.IsNullOrEmpty(saved.id) ||
                        !rosters.Remove(saved.id, out var roster)) continue;
                    var squad = SquadController.Form(_registry.GetProductionItem(saved.type).Squad, roster);
                    if (squad == null) continue;
                    squad.Id = saved.id;
                    squad.RestoreLeader(saved.leader);
                    squad.RestorePopulatedSlots(saved.populatedSlots);
                    squad.Recovery.Restore(saved.paid, saved.remaining);
                    squad.SetStance(saved.stance);
                    formed[saved.id] = squad;
                }
                // Усі загони вже створені, тож наказ може посилатися на повний склад ворожого загону.
                for (int pass = 0; pass < 2; pass++)
                foreach (var saved in snapshot.squads)
                {
                    if ((saved.carrier >= 0) != (pass == 0) || string.IsNullOrEmpty(saved.id) ||
                        !formed.TryGetValue(saved.id, out var squad)) continue;
                    Resume(saved, squad, units, formed);
                }
            }
            if (snapshot.vehicleSquadAttacks != null)
                foreach (var order in snapshot.vehicleSquadAttacks)
                    if (order.vehicleIndex >= 0 && order.vehicleIndex < units.Length && units[order.vehicleIndex] &&
                        !string.IsNullOrEmpty(order.targetSquadId) && formed.TryGetValue(order.targetSquadId, out var enemy))
                        units[order.vehicleIndex].RestoreManualSquadTarget(enemy, order.preferredSlot);
            _restoredBuildings = Array.Empty<Transform>();
            // Для v1/v2 зберігаємо об'єкт, HP, зброю і позицію. Решта слотів залишаються вакансіями.
            foreach (var unit in units)
            {
                if (!unit || unit.IsDead || unit.Squad != null || !unit.UnitData.IsInfantry) continue;
                SquadController.FromLegacy(unit, _registry);
            }
        }

        private void Resume(SquadSnapshot saved, SquadController squad, UnitCombat[] units,
            Dictionary<string, SquadController> formed)
        {
            switch (saved.order)
            {
                case SquadOrder.Move:
                case SquadOrder.AttackMove:
                    squad.Move(saved.goal.ToVector3(), saved.order == SquadOrder.AttackMove);
                    break;
                case SquadOrder.Attack:
                    Transform target = null;
                    if (saved.targetUnit >= 0 && saved.targetUnit < units.Length && units[saved.targetUnit])
                        target = units[saved.targetUnit].transform;
                    else if (saved.targetBuilding >= 0 && saved.targetBuilding < _restoredBuildings.Length)
                        target = _restoredBuildings[saved.targetBuilding];
                    else if (!string.IsNullOrEmpty(saved.targetInteriorId))
                        foreach (var interior in BattlefieldInterior.All)
                            if (interior && !interior.IsOwnedStructure && interior.name == saved.targetInteriorId)
                            { target = interior.transform; break; }
                    if (!string.IsNullOrEmpty(saved.targetSquadId) && formed.TryGetValue(saved.targetSquadId, out var enemy))
                        squad.RestoreSquadAttack(enemy, target, saved.lastKnownTarget.ToVector3());
                    else if (target)
                    {
                        var oldEnemy = target.GetComponentInParent<UnitCombat>()?.Squad;
                        if (oldEnemy != null) squad.RestoreSquadAttack(oldEnemy, target, saved.goal.ToVector3());
                        else if (PlayerCommandExecutor.CanAttackTarget(squad.Team, target)) squad.Attack(target);
                    }
                    break;
                case SquadOrder.Idle:
                case SquadOrder.Reinforce:
                case SquadOrder.Hold:
                    squad.RestoreOrder(saved.order, saved.goal.ToVector3());
                    break;
                case SquadOrder.Retreat: squad.Retreat(); break;
                case SquadOrder.Capture:
                    var point = FindOutpost(new OutpostSnapshot { position = saved.outpost });
                    if (point) squad.Capture(point.GetComponent<OutpostCaptureZone>(),
                        saved.carrier >= 0 && saved.carrier < squad.Members.Length ? squad.Members[saved.carrier] : null);
                    break;
            }
        }
    }
}
