using System;
using System.Collections.Generic;
using System.IO;
using Strategy.Buildings;
using Strategy.Core;
using Strategy.Data;
using Strategy.Maps;
using Strategy.Save;
using Strategy.Units;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace Strategy.Networking
{
    // Мережевий ID стабільний протягом існування об'єкта. Кадр описує актуальні
    // репліки, але клієнт створює/прибирає тільки об'єкти, які змінилися.
    internal sealed class OnlineWorldReplication
    {
        private readonly Dictionary<GameObject, int> _serverIds = new();
        private readonly Dictionary<int, GameObject> _serverObjects = new();
        private readonly Dictionary<int, GameObject> _clientObjects = new();
        private readonly Dictionary<GameObject, int> _clientIds = new();
        private readonly HashSet<int> _dynamic = new();
        private readonly HashSet<int> _seen = new();
        private readonly HashSet<int> _visibleTargets = new();
        private readonly HashSet<int> _previousInteriors = new();
        private readonly List<int> _remove = new();
        private readonly Dictionary<int, Pose> _positions = new();
        private readonly Dictionary<string, SquadController> _squads = new();
        private readonly Dictionary<string, UnitCombat[]> _rosters = new();
        private readonly List<string> _oldSquads = new();
        private readonly List<ProductionItemData> _queue = new();
        private SaveGameManager _save;
        private GameAssetRegistry _registry;
        private int _nextId;
        private bool _cameraFocused;
        public int ReplicaCount => _dynamic.Count;

        internal static GameObject Canonical(GameObject actor)
        {
            if (!actor) return null;
            if (actor.GetComponentInParent<UnitCombat>() is { } unit) return unit.gameObject;
            if (actor.GetComponentInParent<Outpost>() is { } point) return point.gameObject;
            if (actor.GetComponentInParent<BuildingHealth>() is { } building) return building.gameObject;
            if (actor.GetComponentInParent<BattlefieldInterior>() is { } interior) return interior.gameObject;
            if (actor.GetComponentInParent<InfantryWeapon>() is { } weapon) return weapon.gameObject;
            return null;
        }

        public int ServerId(GameObject actor)
        {
            actor = Canonical(actor);
            if (!actor) return 0;
            if (!_serverIds.TryGetValue(actor, out int id))
            {
                id = ++_nextId;
                _serverIds.Add(actor, id);
                _serverObjects.Add(id, actor);
            }
            return id;
        }

        public GameObject ServerResolve(int id)
        {
            if (id <= 0 || !_serverObjects.TryGetValue(id, out var actor) || !actor || !actor.activeInHierarchy)
                return null;
            if (actor.TryGetComponent(out UnitCombat unit) && unit.IsDead ||
                actor.TryGetComponent(out BuildingHealth building) && building.IsDead) return null;
            return actor;
        }

        public int ClientId(GameObject actor)
        {
            actor = Canonical(actor);
            return actor && _clientIds.TryGetValue(actor, out int id) ? id : 0;
        }

        private GameObject ClientResolve(int id) => _clientObjects.TryGetValue(id, out var actor) ? actor : null;
        private GameAssetRegistry Registry => _registry ? _registry : _registry = Resources.Load<GameAssetRegistry>("GameAssetRegistry");
        private SaveGameManager Save => _save ? _save : _save = Object.FindAnyObjectByType<SaveGameManager>();

        public SaveGameSnapshot Capture(TeamType viewer)
        {
            if (!Save) return null;
            // Вилучення посилань на вже знищені об'єкти не дозволяє словникам рости безмежно.
            _remove.Clear();
            foreach (var pair in _serverObjects)
                if (!pair.Value) _remove.Add(pair.Key);
            foreach (int id in _remove)
            {
                _serverIds.Remove(_serverObjects[id]);
                _serverObjects.Remove(id);
            }
            var state = Save.CaptureForNetwork(viewer);
            Filter(state, viewer);
            return state;
        }

        private static bool Visible(TeamType viewer, TeamType team, Vector3 position) =>
            TeamRelations.AreAllied(viewer, team) || FogOfWar.CanSee(viewer, position);

        private void Filter(SaveGameSnapshot state, TeamType viewer)
        {
            _visibleTargets.Clear();
            var units = new List<UnitSnapshot>();
            var buildings = new List<BuildingSnapshot>();
            int[] unitMap = new int[state.units.Count];
            int[] buildingMap = new int[state.buildings.Count];
            Array.Fill(unitMap, -1);
            Array.Fill(buildingMap, -1);
            for (int i = 0; i < state.units.Count; i++)
            {
                var unit = state.units[i];
                if (unit.networkId <= 0 || !Visible(viewer, unit.team, unit.position.ToVector3())) continue;
                unitMap[i] = units.Count;
                // Ворожий загін не розкриває прихований склад/спорядження.
                if (!TeamRelations.AreAllied(viewer, unit.team))
                {
                    unit.squadId = null;
                    unit.slot = -1;
                }
                _visibleTargets.Add(unit.networkId);
                units.Add(unit);
            }
            for (int i = 0; i < state.buildings.Count; i++)
            {
                var building = state.buildings[i];
                if (building.networkId <= 0 || !Visible(viewer, building.team, building.position.ToVector3())) continue;
                buildingMap[i] = buildings.Count;
                _visibleTargets.Add(building.networkId);
                if (!TeamRelations.AreAllied(viewer, building.team)) building.factory = null;
                buildings.Add(building);
            }
            state.units = units;
            state.buildings = buildings;
            state.squads.RemoveAll(s => !TeamRelations.AreAllied(viewer, s.team));
            foreach (var squad in state.squads)
            {
                // Повна ідентичність ворожого загону зберігається тільки на хості та в локальному сейві.
                squad.targetSquadId = null;
                squad.lastKnownTarget = default;
                squad.targetUnit = squad.targetUnit >= 0 && squad.targetUnit < unitMap.Length ? unitMap[squad.targetUnit] : -1;
                squad.targetBuilding = squad.targetBuilding >= 0 && squad.targetBuilding < buildingMap.Length ?
                    buildingMap[squad.targetBuilding] : -1;
            }
            state.weapons.RemoveAll(w => w.networkId <= 0 || !FogOfWar.CanSee(viewer, w.position.ToVector3()));
            state.outposts.RemoveAll(p => p.networkId <= 0 ||
                !(p.hasOwner && TeamRelations.AreAllied(viewer, p.owner)) && !FogOfWar.CanSee(viewer, p.position.ToVector3()));
            state.interiors.RemoveAll(p => !FogOfWar.CanSee(viewer, p.networkPosition.ToVector3()));
            foreach (var interior in state.interiors) _visibleTargets.Add(interior.networkId);
            // Між оновленнями бою юніт може ще цілитися у вже приховану репліку.
            for (int i = 0; i < units.Count; i++)
            {
                var unit = units[i];
                if (unit.aimTargetId == 0 || _visibleTargets.Contains(unit.aimTargetId)) continue;
                unit.aimTargetId = 0;
                units[i] = unit;
            }
            state.craters.RemoveAll(c => !FogOfWar.CanSee(viewer, new Vector3(c.x, c.y, c.z)));
            state.resources.RemoveAll(r => !TeamRelations.AreAllied(viewer, r.team));
            state.research.RemoveAll(r => !TeamRelations.AreAllied(viewer, r.team));
            state.fog.RemoveAll(f => f.team != viewer);
            state.teams.Clear();
            state.camera = default;
        }

        public void Apply(SaveGameSnapshot frame)
        {
            if (!Registry) throw new InvalidOperationException("GameAssetRegistry unavailable.");
            _seen.Clear();
            if (ResourceManager.Instance)
            {
                foreach (var r in frame.resources)
                    if (ResourceManager.Instance.GetResource(r.team) != r.amount)
                        ResourceManager.Instance.SetResource(r.team, r.amount);
                foreach (var r in frame.research)
                    ResourceManager.Instance.Research(r.team).Restore(r.completed, r.pending, r.remaining);
            }

            foreach (var b in frame.buildings) ApplyBuilding(b);
            foreach (var u in frame.units) ApplyUnit(u);
            foreach (var w in frame.weapons) ApplyWeapon(w);
            _remove.Clear();
            foreach (int id in _dynamic) if (!_seen.Contains(id)) _remove.Add(id);
            foreach (int id in _remove) RemoveReplica(id);

            foreach (var point in frame.outposts)
            {
                Outpost found = null;
                foreach (var candidate in Outpost.All)
                    if (candidate && (candidate.transform.position - point.position.ToVector3()).sqrMagnitude < .5f)
                    { found = candidate; break; }
                if (!found) continue;
                Bind(point.networkId, found.gameObject, false);
                found.RestoreState(new OutpostSaveState(point.hasOwner, point.owner, point.hasCapturingTeam,
                    point.capturingTeam, point.captureProgressSeconds, point.isUpgraded, point.resourceTimer));
            }

            foreach (var entry in frame.interiors)
                foreach (var interior in BattlefieldInterior.All)
                {
                    if (!interior || interior.IsOwnedStructure ||
                        (interior.transform.position - entry.networkPosition.ToVector3()).sqrMagnitude > .5f) continue;
                    // Після повернення видимості відразу показуємо руїни без повторного обвалу.
                    bool knownInterior = _previousInteriors.Contains(entry.networkId);
                    Bind(entry.networkId, interior.gameObject, false);
                    if (!Mathf.Approximately(interior.CurrentHealth, entry.health))
                        interior.ApplyReplicatedHealth(entry.health, knownInterior);
                    break;
                }
            _previousInteriors.Clear();
            foreach (var entry in frame.interiors) _previousInteriors.Add(entry.networkId);
            if (BattlefieldTerrain.Active) BattlefieldTerrain.Active.ApplyNetworkCraters(frame.craters);

            ApplySquads(frame);
            foreach (var u in frame.units)
            {
                var actor = ClientResolve(u.networkId);
                var target = ClientResolve(u.aimTargetId);
                if (actor && actor.TryGetComponent(out UnitCombat unit)) unit.ApplyNetworkAim(target ? target.transform : null);
            }
            FogOfWar.Active?.RestoreExplored(frame.fog);
            if (!_cameraFocused && Save && frame.buildings.Exists(b => b.team == LocalPlayerContext.LocalTeam))
            {
                _cameraFocused = true;
                Save.FocusReplicaCamera();
            }
        }

        private void Bind(int id, GameObject actor, bool dynamic)
        {
            if (id <= 0 || !actor) return;
            _clientObjects[id] = actor;
            _clientIds[actor] = id;
            if (dynamic) _dynamic.Add(id);
        }

        private void ApplyBuilding(BuildingSnapshot saved)
        {
            if (saved.networkId <= 0) return;
            var data = Registry.GetBuilding(saved.buildingId);
            if (!data || !data.Prefab) throw new InvalidDataException("Unknown building: " + saved.buildingId);
            var actor = ClientResolve(saved.networkId);
            bool created = !actor;
            if (created)
            {
                actor = Object.Instantiate(data.Prefab, saved.position.ToVector3(), saved.rotation.ToQuaternion(),
                    RuntimeObjectContainer.Get("Buildings"));
                TeamObjectSetup.AssignTeam(actor, saved.team);
                var occupancy = actor.GetComponent<BuildingGridOccupancy>();
                if (!occupancy) occupancy = actor.AddComponent<BuildingGridOccupancy>();
                occupancy.Initialize(data, Save && Save.NetworkGridConfig ? Save.NetworkGridConfig : occupancy.GridConfig, saved.originCell.ToVector2Int(), saved.rotationSteps);
                actor.transform.SetPositionAndRotation(saved.position.ToVector3(), saved.rotation.ToQuaternion());
                Bind(saved.networkId, actor, true);
            }
            _seen.Add(saved.networkId);
            var health = actor.GetComponent<BuildingHealth>();
            var construction = actor.GetComponent<BuildingConstructionState>();
            if (!construction && saved.isUnderConstruction) construction = actor.AddComponent<BuildingConstructionState>();
            if (construction && (created || construction.IsUnderConstruction != saved.isUnderConstruction ||
                saved.isUnderConstruction && !Mathf.Approximately(construction.ElapsedSeconds, saved.constructionElapsedSeconds) ||
                health && !Mathf.Approximately(health.CurrentHealth, saved.currentHealth)))
                construction.RestoreForLoad(data, saved.isUnderConstruction, saved.constructionElapsedSeconds,
                    saved.constructionDurationSeconds, saved.currentHealth);
            else if (health && !Mathf.Approximately(health.CurrentHealth, saved.currentHealth))
                health.SetCurrentHealthForLoad(saved.currentHealth);

            PaidRepair.ApplyReplicated(actor, saved.repairActive);
            if (actor.TryGetComponent(out DefenseEmplacement defense))
                defense.ApplyNetworkManualOrder(saved.defenseNetworkHasManualTarget, saved.defenseHasManualPoint,
                    saved.defenseManualPoint.ToVector3());

            if (actor.TryGetComponent(out BuildingProduction factory))
            {
                _queue.Clear();
                if (saved.factory != null)
                    foreach (var id in saved.factory.queuedItemIds)
                    {
                        var item = Registry.GetProductionItem(id);
                        if (item) _queue.Add(item);
                    }
                factory.ApplyNetworkProduction(saved.factory == null ? null : Registry.GetProductionItem(saved.factory.currentItemId),
                    saved.factory?.remainingSeconds ?? 0, _queue);
            }
        }

        private void ApplyUnit(UnitSnapshot saved)
        {
            if (saved.networkId <= 0) return;
            var data = Registry.GetUnit(saved.unitId);
            if (!data || !data.Prefab) throw new InvalidDataException("Unknown unit: " + saved.unitId);
            var actor = ClientResolve(saved.networkId);
            if (!actor)
            {
                actor = Object.Instantiate(data.Prefab, saved.position.ToVector3(), saved.rotation.ToQuaternion(),
                    RuntimeObjectContainer.Get("Units"));
                TeamObjectSetup.AssignTeam(actor, saved.team);
                TeamObjectSetup.AssignUnitLayer(actor, saved.team);
                foreach (var agent in actor.GetComponentsInChildren<NavMeshAgent>()) agent.enabled = false;
                foreach (var body in actor.GetComponentsInChildren<Rigidbody>()) { body.isKinematic = true; body.useGravity = false; }
                Bind(saved.networkId, actor, true);
            }
            _seen.Add(saved.networkId);
            _positions[saved.networkId] = new Pose(saved.position.ToVector3(), saved.rotation.ToQuaternion());
            if (actor.TryGetComponent(out UnitCombat combat) && !Mathf.Approximately(combat.CurrentHealth, saved.currentHealth))
                combat.SetCurrentHealthForLoad(saved.currentHealth);
            PaidRepair.ApplyReplicated(actor, saved.repairActive);
            if (actor.TryGetComponent(out InfantryLoadout loadout))
            {
                var held = saved.unarmed ? null : string.IsNullOrEmpty(saved.weaponId) ? data : Registry.GetUnit(saved.weaponId);
                if ((loadout.Held ? loadout.Held.Profile : null) != held) loadout.Restore(held);
                var secondary = string.IsNullOrEmpty(saved.secondaryWeaponId) ? null : Registry.GetUnit(saved.secondaryWeaponId);
                if ((loadout.Secondary ? loadout.Secondary.Profile : null) != secondary) loadout.RestoreSecondary(secondary);
                loadout.RestoreRecovery(saved.recoveryRemaining, saved.immobilizationRemaining);
                loadout.RestorePressure(saved.suppression, saved.suppressionRecoveryDelay);
                loadout.ApplyNetworkPose(saved.networkCover, saved.networkPosture);
                loadout.Held?.RestoreMagazine(saved.activeMagazine.roundsPlusOne, saved.activeMagazine.reloadRemaining);
                loadout.Secondary?.RestoreMagazine(saved.secondaryMagazine.roundsPlusOne, saved.secondaryMagazine.reloadRemaining);
            }
            if (actor.TryGetComponent(out TankMachineGun gun))
                gun.RestoreThermalState(saved.machineGunHeat, saved.machineGunCoolingRemaining);
        }

        private void ApplyWeapon(GroundWeaponSnapshot saved)
        {
            var actor = ClientResolve(saved.networkId);
            if (!actor)
            {
                var weapon = InfantryLoadout.CreateWeapon(Registry.GetUnit(saved.weaponId));
                if (!weapon) return;
                weapon.Place(saved.position.ToVector3(), saved.rotation.ToQuaternion(), false);
                Bind(saved.networkId, weapon.gameObject, true);
                actor = weapon.gameObject;
            }
            _seen.Add(saved.networkId);
            if (actor.TryGetComponent(out InfantryWeapon item))
                item.RestoreMagazine(saved.magazine.roundsPlusOne, saved.magazine.reloadRemaining);
        }

        private void ApplySquads(SaveGameSnapshot frame)
        {
            _rosters.Clear();
            foreach (var saved in frame.squads)
            {
                var item = Registry.GetProductionItem(saved.type);
                if (item && item.Squad && !string.IsNullOrEmpty(saved.id))
                    _rosters[saved.id] = new UnitCombat[item.Squad.Slots.Length];
            }
            foreach (var saved in frame.units)
                if (!string.IsNullOrEmpty(saved.squadId) && _rosters.TryGetValue(saved.squadId, out var roster) &&
                    saved.slot >= 0 && saved.slot < roster.Length && ClientResolve(saved.networkId) is { } actor)
                    roster[saved.slot] = actor.GetComponent<UnitCombat>();
            _oldSquads.Clear();
            foreach (var id in _squads.Keys) if (!_rosters.ContainsKey(id)) _oldSquads.Add(id);
            foreach (var id in _oldSquads) _squads.Remove(id);

            foreach (var saved in frame.squads)
            {
                if (!_rosters.TryGetValue(saved.id, out var roster)) continue;
                if (!_squads.TryGetValue(saved.id, out var squad))
                {
                    squad = SquadController.Form(Registry.GetProductionItem(saved.type).Squad, roster);
                    if (squad == null) continue;
                    squad.Id = saved.id;
                    _squads.Add(saved.id, squad);
                }
                Transform target = null;
                if (saved.targetUnit >= 0 && saved.targetUnit < frame.units.Count)
                    target = ClientResolve(frame.units[saved.targetUnit].networkId)?.transform;
                else if (saved.targetBuilding >= 0 && saved.targetBuilding < frame.buildings.Count)
                    target = ClientResolve(frame.buildings[saved.targetBuilding].networkId)?.transform;
                OutpostCaptureZone zone = null;
                if (saved.order == SquadOrder.Capture)
                    foreach (var point in Outpost.All)
                        if (point && (point.transform.position - saved.outpost.ToVector3()).sqrMagnitude < .5f)
                        { zone = point.GetComponent<OutpostCaptureZone>(); break; }
                squad.ApplyNetworkRoster(roster, saved.leader, saved.carrier, saved.order, saved.stance,
                    saved.goal.ToVector3(), target, zone);
                squad.RestorePopulatedSlots(saved.populatedSlots);
                squad.Recovery.Restore(saved.paid, saved.remaining);
            }
        }

        private void RemoveReplica(int id)
        {
            if (_clientObjects.TryGetValue(id, out var actor) && actor)
            {
                if (actor.TryGetComponent(out UnitCombat unit))
                {
                    if (unit.Squad != null) unit.Squad = null;
                    EventManager.RaiseUnitDeselected(actor);
                    EventManager.RaiseUnitDestroyed(actor);
                }
                if (actor.TryGetComponent(out BuildingHealth _)) EventManager.RaiseBuildingDestroyed(actor);
                _clientIds.Remove(actor);
                actor.SetActive(false);
                Object.Destroy(actor);
            }
            _clientObjects.Remove(id);
            _positions.Remove(id);
            _dynamic.Remove(id);
        }

        public void Interpolate(float delta)
        {
            float factor = 1f - Mathf.Exp(-12f * delta);
            foreach (var entry in _positions)
            {
                var actor = ClientResolve(entry.Key);
                if (!actor) continue;
                var target = entry.Value;
                float t = (actor.transform.position - target.position).sqrMagnitude > 144f ? 1f : factor;
                actor.transform.SetPositionAndRotation(Vector3.Lerp(actor.transform.position, target.position, t),
                    Quaternion.Slerp(actor.transform.rotation, target.rotation, t));
            }
        }

        public void Clear()
        {
            _remove.Clear();
            _remove.AddRange(_dynamic);
            foreach (int id in _remove) RemoveReplica(id);
            _clientObjects.Clear(); _clientIds.Clear(); _squads.Clear(); _rosters.Clear();
            _serverIds.Clear(); _serverObjects.Clear(); _positions.Clear();
            _previousInteriors.Clear(); _visibleTargets.Clear();
            _nextId = 0; _save = null; _registry = null; _cameraFocused = false;
        }
    }
}
