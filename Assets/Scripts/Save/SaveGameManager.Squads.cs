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
                if (squad == null || squad.Leader != member) continue;
                var saved = new SquadSnapshot
                {
                    id = squad.Id, type = squad.Data.Id, team = squad.Team,
                    goal = new SerializableVector3(squad.Goal), order = squad.Order, stance = squad.Stance,
                    leader = Array.IndexOf(squad.Members, member),
                    carrier = squad.Carrier ? Array.IndexOf(squad.Members, squad.Carrier) : -1,
                    paid = squad.Recovery.PaidSlots, remaining = squad.Recovery.Remaining,
                    populatedSlots = squad.CopyPopulatedSlots()
                };
                if (squad.Zone) saved.outpost = new SerializableVector3(squad.Zone.Point.transform.position);
                if (squad.Target)
                {
                    var unit = squad.Target.GetComponentInParent<UnitCombat>();
                    var building = squad.Target.GetComponentInParent<BuildingHealth>();
                    if (unit && _unitIndices.TryGetValue(unit, out int index)) saved.targetUnit = index;
                    if (building && _buildingIndices.TryGetValue(building, out int b)) saved.targetBuilding = b;
                }
                snapshot.squads.Add(saved);
            }
            _unitIndices.Clear();
            _buildingIndices.Clear();
        }

        private void RestoreSquads(SaveGameSnapshot snapshot, UnitCombat[] units)
        {
            var rosters = new Dictionary<string, UnitCombat[]>();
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
                    Resume(saved, squad, units);
                }
            }
            _restoredBuildings = Array.Empty<Transform>();
            // Для v1/v2 зберігаємо об'єкт, HP, зброю і позицію. Решта слотів залишаються вакансіями.
            foreach (var unit in units)
            {
                if (!unit || unit.IsDead || unit.Squad != null || !unit.UnitData.IsInfantry) continue;
                SquadController.FromLegacy(unit, _registry);
            }
        }

        private void Resume(SquadSnapshot saved, SquadController squad, UnitCombat[] units)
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
                    if (target && target.GetComponentInParent<ITeam>() is { } owner &&
                        TeamRelations.AreHostile(squad.Team, owner.Team)) squad.Attack(target);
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
