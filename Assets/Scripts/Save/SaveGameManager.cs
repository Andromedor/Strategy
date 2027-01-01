using System;
using System.Collections;
using System.Collections.Generic;
using Strategy.Buildings;
using Strategy.Core;
using Strategy.Data;
using Strategy.Maps;
using Strategy.Units;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Strategy.Save
{
    [DefaultExecutionOrder(-500)]
    [DisallowMultipleComponent]
    public sealed partial class SaveGameManager : MonoBehaviour
    {
        public static event Action<string> SaveStatusMessage;
        public static event Action MatchStateRestored;

        [SerializeField] private GameAssetRegistry _registry;
        [SerializeField] private MapCatalog _mapCatalog;
        [SerializeField] private BuildingPlacementGridConfig _gridConfig;
        [SerializeField, Min(0f)] private float _autoSaveIntervalSeconds = 180f;
        private float _nextAutoSaveTime;
        private bool _loadFailed;
        private bool _matchEnded;

        private readonly List<TeamResourceAmount> _resourceBuffer = new();
        private readonly List<ProductionItemData> _queuedItemsBuffer = new();
        private readonly List<ProductionItemData> _restoreQueueBuffer = new();

        private void Awake()
        {
            ResolveDependencies();
        }

        private void OnEnable() => MatchVictorySystem.MatchEnded += OnMatchEnded;
        private void OnDisable() => MatchVictorySystem.MatchEnded -= OnMatchEnded;
        private void OnMatchEnded(MatchResult _) => _matchEnded = true;

        private void Start()
        {
            ResolveDependencies();
            _nextAutoSaveTime = Time.time + _autoSaveIntervalSeconds;
            if (MatchLaunchContext.HasPendingSaveLoad)
                StartCoroutine(RestorePendingSave());
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.f5Key.wasPressedThisFrame)
                SaveQuick();

            var config = MatchLaunchContext.CurrentConfig;
            if (_autoSaveIntervalSeconds <= 0 || _matchEnded || _loadFailed || !Application.isPlaying ||
                MatchLaunchContext.HasPendingSaveLoad || config == null || !config.AllowsSaving ||
                Time.timeScale <= 0 || Time.time < _nextAutoSaveTime)
                return;

            _nextAutoSaveTime = Time.time + _autoSaveIntervalSeconds;
            SaveTo(SaveGameFileIO.NextAutoSavePath, "Автозбереження виконано");
        }

        public void SaveQuick() => SaveTo(() => SaveGameFileIO.QuickSavePath, "Швидке збереження виконано");
        public void SaveManual() => SaveTo(SaveGameFileIO.NewManualSavePath, "Гру збережено");

        private void SaveTo(Func<string> getPath, string successMessage)
        {
            ResolveDependencies();
            MatchLaunchConfig config = MatchLaunchContext.CurrentConfig;
            if (config != null && !config.AllowsSaving)
            {
                Publish("Збереження недоступне в мережевій грі");
                return;
            }
            if (_loadFailed || MatchLaunchContext.HasPendingSaveLoad)
            {
                Publish("Збереження недоступне: матч не завантажено");
                return;
            }
            if (_registry == null)
            {
                Publish("Немає GameAssetRegistry для збереження");
                return;
            }

            try
            {
                var snapshot = CaptureSnapshot();
                if (!SaveGameFileIO.TryWrite(getPath(), snapshot, out string error))
                {
                    Publish("Не вдалося зберегти гру");
                    Debug.LogWarning("SaveGameManager: " + error);
                    return;
                }
                Publish(successMessage);
            }
            catch (Exception exception)
            {
                Publish("Не вдалося зберегти гру");
                Debug.LogWarning("SaveGameManager: " + exception.Message);
            }
        }

        private IEnumerator RestorePendingSave()
        {
            yield return null;
            ResolveDependencies();

            string savePath = MatchLaunchContext.PendingSavePath;
            if (!SaveGameFileIO.TryRead(savePath, out SaveGameSnapshot snapshot, out bool usedBackup) ||
                !TryRestoreSnapshot(snapshot))
            {
                _loadFailed = true;
                MatchLaunchContext.ClearPendingSaveLoad();
                Publish("Не вдалося завантажити гру");
                yield break;
            }

            MatchLaunchContext.ClearPendingSaveLoad();
            // У відновленому матчі деякі команди вже могли програти.
            // Передаємо сигнал лише після закінчення відновлення світу.
            MatchStateRestored?.Invoke();
            Publish(usedBackup ? "Гру завантажено з резервної копії" : "Гру завантажено");
        }

        private bool TryRestoreSnapshot(SaveGameSnapshot snapshot)
        {
            if (_registry == null || snapshot == null ||
                (MatchLaunchContext.CurrentConfig != null && snapshot.mapId != MatchLaunchContext.CurrentConfig.MapId))
                return false;
            try
            {
                RestoreSnapshot(snapshot);
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("SaveGameManager: " + exception.Message);
                return false;
            }
        }

        private TeamType? _networkViewer;
        internal SaveGameSnapshot CaptureForNetwork(TeamType viewer)
        {
            _networkViewer = viewer;
            try { return CaptureSnapshot(); }
            finally { _networkViewer = null; }
        }
        private int OnlineId(GameObject actor) => _networkViewer.HasValue ?
            Strategy.Networking.NetworkCommandBridge.CaptureEntityId(actor) : 0;
        internal BuildingPlacementGridConfig NetworkGridConfig => _gridConfig;
        internal void FocusReplicaCamera() => FocusCameraOnLocalBuilding(FindGameplayCamera());

        private SaveGameSnapshot CaptureSnapshot()
        {
            ResolveDependencies();

            MatchLaunchConfig config = MatchLaunchContext.CurrentConfig ?? BuildSceneConfig();
            SaveGameSnapshot snapshot = new()
            {
                savedAtUtc = DateTime.UtcNow.ToString("u"),
                mapId = config.MapId,
                mode = config.Mode,
                teamMode = config.TeamMode,
                localTeam = config.LocalTeam,
                localPlayerId = config.LocalPlayerId
            };

            CaptureTeams(config, snapshot);
            if (!_networkViewer.HasValue) CaptureCamera(snapshot);
            CaptureResources(snapshot);
            CaptureBuildings(snapshot);
            CaptureUnits(snapshot);
            CaptureResearch(snapshot);
            CaptureOutposts(snapshot);
            if (BattlefieldTerrain.Active) BattlefieldTerrain.Active.Capture(snapshot.craters);
            foreach (var interior in BattlefieldInterior.All)
                if (interior != null && !interior.IsOwnedStructure) snapshot.interiors.Add(new BattlefieldInteriorSnapshot { id = interior.name, health = interior.CurrentHealth, networkId = OnlineId(interior.gameObject), networkPosition = new SerializableVector3(interior.transform.position) });
            FogOfWar.Active?.CaptureExploredForTeam(snapshot.fog, _networkViewer);
            return snapshot;
        }

        private MatchLaunchConfig BuildSceneConfig()
        {
            MatchTeamSettings settings = MatchTeamSettings.Active;
            List<TeamLaunchSlot> slots = new();

            if (settings != null)
            {
                for (int i = 0; i < settings.Teams.Count; i++)
                {
                    TeamSlot team = settings.Teams[i];
                    slots.Add(new TeamLaunchSlot(
                        team.Team,
                        team.AllianceId,
                        team.Controller,
                        team.PlayerId,
                        i,
                        team.Team.ToString(),
                        Strategy.AI.AiDifficultyLevel.Medium,
                        ResourceManager.Instance != null ? ResourceManager.Instance.GetResource(team.Team) : 0));
                }
            }

            MapDefinition map = null;
            if (_mapCatalog != null)
            {
                string scenePath = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
                foreach (var candidate in _mapCatalog.Maps)
                    if (candidate != null && candidate.ScenePath == scenePath) { map = candidate; break; }
            }
            SkirmishTeamMode teamMode = slots.Count switch
            {
                >= 7 => SkirmishTeamMode.FourVsFour,
                >= 5 => SkirmishTeamMode.ThreeVsThree,
                >= 4 => SkirmishTeamMode.TwoVsTwo,
                3 => SkirmishTeamMode.ThreePlayer,
                _ => SkirmishTeamMode.OneVsOne
            };
            return new MatchLaunchConfig(MatchLaunchMode.OfflineBots, teamMode, map, LocalPlayerContext.LocalTeam, LocalPlayerContext.LocalPlayerId, slots);
        }

        private void CaptureTeams(MatchLaunchConfig config, SaveGameSnapshot snapshot)
        {
            for (int i = 0; i < config.Teams.Count; i++)
            {
                TeamLaunchSlot slot = config.Teams[i];
                if (slot == null)
                    continue;

                snapshot.teams.Add(new TeamSlotSnapshot
                {
                    team = slot.Team,
                    allianceId = slot.AllianceId,
                    controller = slot.Controller,
                    playerId = slot.PlayerId,
                    spawnSlotIndex = slot.SpawnSlotIndex,
                    playerName = slot.PlayerName,
                    aiDifficulty = slot.AiDifficulty,
                    startingResources = slot.StartingResources
                });
            }
        }

        private void CaptureResources(SaveGameSnapshot snapshot)
        {
            if (ResourceManager.Instance == null)
                return;

            snapshot.baseIncomeElapsed = ResourceManager.Instance.BaseIncomeElapsed;
            ResourceManager.Instance.CopyResources(_resourceBuffer);
            for (int i = 0; i < _resourceBuffer.Count; i++)
            {
                TeamResourceAmount resource = _resourceBuffer[i];
                snapshot.resources.Add(new ResourceSnapshot
                {
                    team = resource.Team,
                    amount = resource.Amount
                });
            }
        }

        // Камеру зберігаємо окремо від match config: це runtime-позиція гравця, а не правило старту матчу.
        private void CaptureCamera(SaveGameSnapshot snapshot)
        {
            UnityEngine.Camera camera = FindGameplayCamera();
            if (camera == null)
                return;

            snapshot.camera = new CameraSnapshot
            {
                hasCamera = true,
                position = new SerializableVector3(camera.transform.position),
                rotation = new SerializableQuaternion(camera.transform.rotation),
                orthographic = camera.orthographic,
                orthographicSize = camera.orthographicSize,
                fieldOfView = camera.fieldOfView
            };
        }

        private static MagazineSnapshot CaptureMagazine(InfantryWeapon weapon) => weapon != null
            ? new MagazineSnapshot { roundsPlusOne = weapon.RoundsRemaining + 1, reloadRemaining = weapon.ReloadRemaining }
            : default;

        private void CaptureUnits(SaveGameSnapshot snapshot)
        {
            _unitIndices.Clear();
            for (int i = 0; i < UnitCombat.All.Count; i++)
            {
                UnitCombat unit = UnitCombat.All[i];
                if (unit == null || unit.IsDead || unit.UnitData == null)
                    continue;

                if (!_registry.TryGetId(unit.UnitData, out string unitId))
                    continue;

                unit.TryGetComponent(out InfantryLoadout loadout);
                unit.TryGetComponent(out TankMachineGun machineGun);
                _unitIndices[unit] = snapshot.units.Count;
                snapshot.units.Add(new UnitSnapshot
                {
                    networkId = OnlineId(unit.gameObject),
                    aimTargetId = unit.NetworkAimTarget ? OnlineId(unit.NetworkAimTarget.gameObject) : 0,
                    networkCover = loadout != null ? loadout.Cover : default,
                    networkPosture = loadout != null ? loadout.Posture : default,
                    squadId = unit.Squad?.Id,
                    slot = unit.Squad != null ? Array.IndexOf(unit.Squad.Members, unit) : -1,
                    unitId = unitId,
                    recoveryRemaining = loadout != null ? loadout.RecoveryRemaining : 0f,
                    suppression = loadout != null ? loadout.Suppression : 0f,
                    suppressionRecoveryDelay = loadout != null ? loadout.SuppressionRecoveryDelay : 0f,
                    immobilizationRemaining = loadout != null ? loadout.ImmobilizationRemaining : 0f,
                    unarmed = unit.WeaponData == null,
                    weaponId = unit.WeaponData != null && unit.WeaponData != unit.UnitData &&
                               _registry.TryGetId(unit.WeaponData, out string id) ? id : null,
                    secondaryWeaponId = loadout != null && loadout.Secondary != null &&
                        _registry.TryGetId(loadout.Secondary.Profile, out string secondaryId) ? secondaryId : null,
                    activeMagazine = CaptureMagazine(loadout != null ? loadout.Held : null),
                    secondaryMagazine = CaptureMagazine(loadout != null ? loadout.Secondary : null),
                    machineGunHeat = machineGun != null ? machineGun.Heat : 0f,
                    machineGunCoolingRemaining = machineGun != null ? machineGun.CoolingRemaining : 0f,
                    team = unit.Team,
                    position = new SerializableVector3(unit.transform.position),
                    rotation = new SerializableQuaternion(unit.transform.rotation),
                    repairActive = (!_networkViewer.HasValue || _networkViewer.Value == unit.Team) && PaidRepair.IsRepairingActor(unit.gameObject),
                    currentHealth = unit.CurrentHealth
                });
            }

            // CaptureSquads звільняє обидва індекси, потрібні для цілей турелей.
            CaptureDefenseOrders(snapshot);
            CaptureSquads(snapshot);
            foreach (var weapon in InfantryWeapon.Dropped)
            {
                if ((weapon.IsTemporaryLoot && weapon.LootRemaining <= 0f) || !_registry.TryGetId(weapon.Profile, out string id)) continue;
                snapshot.weapons.Add(new GroundWeaponSnapshot
                {
                    networkId = OnlineId(weapon.gameObject),
                    weaponId = id,
                    ownerUnitIndexPlusOne = weapon.DropOwner != null && _unitIndices.TryGetValue(weapon.DropOwner.OwnerCombat, out int ownerIndex) ? ownerIndex + 1 : 0,
                    magazine = CaptureMagazine(weapon),
                    lootRemaining = weapon.LootRemaining,
                    position = new SerializableVector3(weapon.LandingPoint),
                    rotation = new SerializableQuaternion(weapon.RestRotation)
                });
            }
        }

        private void CaptureBuildings(SaveGameSnapshot snapshot)
        {
            _buildingIndices.Clear();
            for (int i = 0; i < BuildingHealth.All.Count; i++)
            {
                BuildingHealth health = BuildingHealth.All[i];
                if (health == null || health.IsDead || health.GetComponentInParent<Outpost>() != null)
                    continue;

                BuildingGridOccupancy occupancy = health.GetComponent<BuildingGridOccupancy>();
                BuildingData buildingData = occupancy != null ? occupancy.BuildingData : null;
                if (buildingData == null || !_registry.TryGetId(buildingData, out string buildingId))
                    continue;

                TeamComponent team = health.GetComponentInParent<TeamComponent>();
                BuildingConstructionState construction = health.GetComponent<BuildingConstructionState>();
                BuildingSnapshot building = new()
                {
                    networkId = OnlineId(health.gameObject),
                    buildingId = buildingId,
                    team = team != null ? team.Team : TeamType.Neutral,
                    position = new SerializableVector3(health.transform.position),
                    rotation = new SerializableQuaternion(health.transform.rotation),
                    currentHealth = health.CurrentHealth,
                    repairActive = (!_networkViewer.HasValue || team && _networkViewer.Value == team.Team) &&
                        PaidRepair.IsRepairingActor(health.gameObject),
                    defenseCooldownRemaining = health.TryGetComponent(out DefenseEmplacement defense) ? defense.CooldownRemaining : 0f,
                    isUnderConstruction = construction != null && construction.IsUnderConstruction,
                    constructionElapsedSeconds = construction != null ? construction.ElapsedSeconds : 0f,
                    constructionDurationSeconds = construction != null ? construction.Duration : 0f,
                    originCell = new SerializableVector2Int(occupancy != null ? occupancy.OriginCell : Vector2Int.zero),
                    rotationSteps = occupancy != null ? occupancy.RotationSteps : 0
                };

                CaptureFactory(health.GetComponent<BuildingProduction>(), building);
                _buildingIndices[health] = snapshot.buildings.Count;
                snapshot.buildings.Add(building);
            }
        }

        private void CaptureDefenseOrders(SaveGameSnapshot snapshot)
        {
            foreach (var pair in _buildingIndices)
            {
                if (!pair.Key || !pair.Key.TryGetComponent(out DefenseEmplacement defense)) continue;
                var saved = snapshot.buildings[pair.Value];
                if (_networkViewer.HasValue)
                {
                    // Для HUD достатньо стану власної турелі, без ID прихованої цілі.
                    if (defense.Team != _networkViewer.Value) continue;
                    saved.defenseNetworkHasManualTarget = defense.HasManualTarget;
                }
                else if (defense.ManualTarget)
                {
                    var unit = defense.ManualTarget.GetComponent<UnitCombat>();
                    var building = defense.ManualTarget.GetComponent<BuildingHealth>();
                    if (unit && _unitIndices.TryGetValue(unit, out int u)) saved.defenseTargetUnitPlusOne = u + 1;
                    if (building && _buildingIndices.TryGetValue(building, out int b)) saved.defenseTargetBuildingPlusOne = b + 1;
                }
                saved.defenseHasManualPoint = defense.HasManualPoint;
                if (defense.HasManualPoint) saved.defenseManualPoint = new SerializableVector3(defense.ManualPoint);
            }
        }

        private void RestoreDefenseOrders(SaveGameSnapshot snapshot, UnitCombat[] units)
        {
            for (int i = 0; i < snapshot.buildings.Count; i++)
            {
                var root = _restoredBuildings[i];
                if (!root || !root.TryGetComponent(out DefenseEmplacement defense)) continue;
                var saved = snapshot.buildings[i];
                int u = saved.defenseTargetUnitPlusOne - 1, b = saved.defenseTargetBuildingPlusOne - 1;
                if (saved.defenseHasManualPoint) defense.OrderPoint(saved.defenseManualPoint.ToVector3());
                else if (u >= 0 && u < units.Length && units[u]) defense.OrderTarget(units[u].transform);
                else if (b >= 0 && b < _restoredBuildings.Length && _restoredBuildings[b]) defense.OrderTarget(_restoredBuildings[b]);
            }
        }

        private void CaptureFactory(BuildingProduction factory, BuildingSnapshot building)
        {
            if (factory == null)
                return;

            FactorySnapshot factorySnapshot = new();
            if (factory.TryGetCurrentProduction(out FactoryProductionRuntimeState state) &&
                _registry.TryGetId(state.Item, out string currentId))
            {
                factorySnapshot.currentItemId = currentId;
                factorySnapshot.remainingSeconds = state.RemainingSeconds;
            }

            factory.CopyQueuedItems(_queuedItemsBuffer);
            for (int i = 0; i < _queuedItemsBuffer.Count; i++)
            {
                if (_registry.TryGetId(_queuedItemsBuffer[i], out string queuedId))
                    factorySnapshot.queuedItemIds.Add(queuedId);
            }

            building.factory = factorySnapshot;
        }

        private void CaptureOutposts(SaveGameSnapshot snapshot)
        {
            for (int i = 0; i < Outpost.All.Count; i++)
            {
                Outpost outpost = Outpost.All[i];
                if (outpost == null)
                    continue;

                OutpostSaveState state = outpost.CaptureState();
                snapshot.outposts.Add(new OutpostSnapshot
                {
                    networkId = OnlineId(outpost.gameObject),
                    sceneName = outpost.name,
                    position = new SerializableVector3(outpost.transform.position),
                    hasOwner = state.HasOwner,
                    owner = state.Owner,
                    hasCapturingTeam = state.HasCapturingTeam,
                    capturingTeam = state.CapturingTeam,
                    captureProgressSeconds = state.CaptureProgressSeconds,
                    isUpgraded = state.IsUpgraded,
                    resourceTimer = state.ResourceTimer
                });
            }
        }

        private void RestoreSnapshot(SaveGameSnapshot snapshot)
        {
            ResolveDependencies();

            if (_registry == null || snapshot == null)
                return;

            ClearRuntimeObjects();
            RestoreResources(snapshot);
            RestoreBuildings(snapshot);
            RestoreResearch(snapshot);
            RestoreOutposts(snapshot);
            if (BattlefieldTerrain.Active) BattlefieldTerrain.Active.Restore(snapshot.craters);
            if (snapshot.interiors != null)
                foreach (var saved in snapshot.interiors)
                    foreach (var interior in BattlefieldInterior.All)
                        if (interior != null && interior.name == saved.id) { interior.RestoreHealth(saved.health); break; }
            RestoreUnits(snapshot);
            RestoreCamera(snapshot);
        }

        private void ClearRuntimeObjects()
        {
            InfantryWeapon.ClearDroppedForLoad();
            for (int i = UnitCombat.All.Count - 1; i >= 0; i--)
            {
                var unit = UnitCombat.All[i];
                if (unit == null) continue;
                // Destroy відкладено до кінця кадру. Старий юніт не повинен підібрати відновлений предмет.
                if (unit.Squad?.Leader == unit && unit.Squad.Zone) unit.Squad.Zone.Leave(unit.Squad);
                unit.gameObject.SetActive(false);
                Destroy(unit.gameObject);
            }

            for (int i = BuildingHealth.All.Count - 1; i >= 0; i--)
            {
                BuildingHealth building = BuildingHealth.All[i];
                if (building != null && building.GetComponentInParent<Outpost>() == null)
                {
                    building.gameObject.SetActive(false);
                    Destroy(building.gameObject);
                }
            }
        }

        private void RestoreResources(SaveGameSnapshot snapshot)
        {
            if (ResourceManager.Instance == null)
                return;

            _resourceBuffer.Clear();
            for (int i = 0; i < snapshot.resources.Count; i++)
            {
                ResourceSnapshot resource = snapshot.resources[i];
                _resourceBuffer.Add(new TeamResourceAmount(resource.team, resource.amount));
            }

            ResourceManager.Instance.RestoreResources(_resourceBuffer);
            ResourceManager.Instance.RestoreBaseIncomeElapsed(snapshot.baseIncomeElapsed);
        }

        private void RestoreBuildings(SaveGameSnapshot snapshot)
        {
            _restoredBuildings = new Transform[snapshot.buildings.Count];
            Transform root = RuntimeObjectContainer.Get("Buildings");
            for (int i = 0; i < snapshot.buildings.Count; i++)
            {
                BuildingSnapshot saved = snapshot.buildings[i];
                BuildingData data = _registry.GetBuilding(saved.buildingId);
                if (data == null || data.Prefab == null)
                    continue;

                GameObject building = Instantiate(
                    data.Prefab,
                    saved.position.ToVector3(),
                    saved.rotation.ToQuaternion(),
                    root);
                _restoredBuildings[i] = building.transform;
                building.name = $"{data.BuildingName} ({saved.team})";
                TeamObjectSetup.AssignTeam(building, saved.team);

                BuildingGridOccupancy occupancy = building.GetComponent<BuildingGridOccupancy>();
                if (occupancy == null)
                    occupancy = building.AddComponent<BuildingGridOccupancy>();

                occupancy.Initialize(data, _gridConfig != null ? _gridConfig : occupancy.GridConfig, saved.originCell.ToVector2Int(), saved.rotationSteps);

                BuildingHealth health = building.GetComponent<BuildingHealth>();
                BuildingConstructionState construction = building.GetComponent<BuildingConstructionState>();
                float restoredHealth = ResolveBuildingHealthForLoad(snapshot, saved, data, health);

                if (construction != null)
                {
                    construction.RestoreForLoad(
                        data,
                        saved.isUnderConstruction,
                        saved.constructionElapsedSeconds,
                        saved.constructionDurationSeconds,
                        restoredHealth);
                }
                else if (health != null)
                {
                    health.SetCurrentHealthForLoad(restoredHealth);
                }

                if(building.TryGetComponent(out DefenseEmplacement defense)) defense.RestoreCooldown(saved.defenseCooldownRemaining);
                RestoreFactory(building.GetComponent<BuildingProduction>(), saved.factory);
                if (saved.repairActive) PaidRepair.SetOrder(building, saved.team, true);
            }
        }

        private void RestoreFactory(BuildingProduction factory, FactorySnapshot snapshot)
        {
            if (factory == null || snapshot == null)
                return;

            ProductionItemData current = _registry.GetProductionItem(snapshot.currentItemId);
            _restoreQueueBuffer.Clear();
            for (int i = 0; i < snapshot.queuedItemIds.Count; i++)
            {
                ProductionItemData queuedItem = _registry.GetProductionItem(snapshot.queuedItemIds[i]);
                if (queuedItem != null)
                    _restoreQueueBuffer.Add(queuedItem);
            }

            factory.RestoreProductionState(current, snapshot.remainingSeconds, _restoreQueueBuffer);
        }

        private void RestoreUnits(SaveGameSnapshot snapshot)
        {
            var restored = new UnitCombat[snapshot.units.Count];
            Transform root = RuntimeObjectContainer.Get("Units");
            for (int i = 0; i < snapshot.units.Count; i++)
            {
                UnitSnapshot saved = snapshot.units[i];
                UnitData data = _registry.GetUnit(saved.unitId);
                if (data == null || data.Prefab == null)
                    continue;

                GameObject unit = Instantiate(data.Prefab, saved.position.ToVector3(), saved.rotation.ToQuaternion(), root);
                TeamObjectSetup.AssignTeam(unit, saved.team);
                TeamObjectSetup.AssignUnitLayer(unit, saved.team);

                UnitCombat combat = unit.GetComponent<UnitCombat>();
                restored[i] = combat;
                if (combat != null)
                    combat.SetCurrentHealthForLoad(saved.currentHealth);
                if (saved.repairActive) PaidRepair.SetOrder(unit, saved.team, true);

                if (unit.TryGetComponent(out InfantryLoadout loadout))
                {
                    loadout.RestoreRecovery(saved.recoveryRemaining, saved.immobilizationRemaining);
                    loadout.RestorePressure(saved.suppression, saved.suppressionRecoveryDelay);
                    if (saved.unarmed) loadout.Restore(null);
                    else if (!string.IsNullOrEmpty(saved.weaponId))
                        loadout.Restore(_registry.GetUnit(saved.weaponId) ?? data);
                    if (!string.IsNullOrEmpty(saved.secondaryWeaponId))
                        loadout.RestoreSecondary(_registry.GetUnit(saved.secondaryWeaponId));
                    loadout.Held?.RestoreMagazine(saved.activeMagazine.roundsPlusOne, saved.activeMagazine.reloadRemaining);
                    loadout.Secondary?.RestoreMagazine(saved.secondaryMagazine.roundsPlusOne, saved.secondaryMagazine.reloadRemaining);
                }
                if (unit.TryGetComponent(out TankMachineGun machineGun))
                    machineGun.RestoreThermalState(saved.machineGunHeat, saved.machineGunCoolingRemaining);
            }

            // Поновлюємо видимість за відновленими позиціями до вибору цілей загонів.
            FogOfWar.Active?.RestoreExplored(snapshot.fog);
            RestoreDefenseOrders(snapshot, restored);
            RestoreSquads(snapshot, restored);
            if (snapshot.weapons == null) return;
            foreach (var saved in snapshot.weapons)
            {
                var weapon = InfantryLoadout.CreateWeapon(_registry.GetUnit(saved.weaponId));
                if (weapon == null) continue;
                int ownerIndex = saved.ownerUnitIndexPlusOne - 1;
                if (ownerIndex >= 0 && ownerIndex < restored.Length && restored[ownerIndex] != null)
                    weapon.SetDropOwner(restored[ownerIndex].Loadout);
                weapon.Place(saved.position.ToVector3(), saved.rotation.ToQuaternion(), false);
                weapon.RestoreMagazine(saved.magazine.roundsPlusOne, saved.magazine.reloadRemaining);
                if (saved.lootRemaining > 0f) weapon.BeginTemporaryLoot(saved.lootRemaining);
            }
        }

        private void RestoreOutposts(SaveGameSnapshot snapshot)
        {
            for (int i = 0; i < snapshot.outposts.Count; i++)
            {
                OutpostSnapshot saved = snapshot.outposts[i];
                Outpost outpost = FindOutpost(saved);
                if (outpost == null)
                    continue;

                outpost.RestoreState(new OutpostSaveState(
                    saved.hasOwner,
                    saved.owner,
                    saved.hasCapturingTeam,
                    saved.capturingTeam,
                    saved.captureProgressSeconds,
                    saved.isUpgraded,
                    saved.resourceTimer));
            }
        }

        // Якщо сейв новий, повертаємо точну позицію камери; для legacy-сейвів фокусуємося на локальній базі.
        private void RestoreCamera(SaveGameSnapshot snapshot)
        {
            UnityEngine.Camera camera = FindGameplayCamera();
            if (camera == null)
                return;

            if (snapshot.camera.hasCamera)
            {
                camera.transform.SetPositionAndRotation(
                    snapshot.camera.position.ToVector3(),
                    snapshot.camera.rotation.ToQuaternion());
                camera.orthographic = snapshot.camera.orthographic;

                if (snapshot.camera.orthographic)
                    camera.orthographicSize = Mathf.Max(0.01f, snapshot.camera.orthographicSize);
                else if (snapshot.camera.fieldOfView > 0f)
                    camera.fieldOfView = snapshot.camera.fieldOfView;

                return;
            }

            FocusCameraOnLocalBuilding(camera);
        }

        private static void FocusCameraOnLocalBuilding(UnityEngine.Camera camera)
        {
            if (camera == null)
                return;

            for (int i = 0; i < BuildingHealth.All.Count; i++)
            {
                BuildingHealth building = BuildingHealth.All[i];
                if (building == null || building.IsDead)
                    continue;

                TeamComponent team = building.GetComponentInParent<TeamComponent>();
                if (team == null || !LocalPlayerContext.IsLocalTeam(team.Team))
                    continue;

                Strategy.Camera.CameraController controller = camera.GetComponent<Strategy.Camera.CameraController>();
                if (controller != null)
                    controller.FocusOnGroundPoint(building.transform.position);
                else
                    camera.transform.position = building.transform.position + new Vector3(0f, 28f, -24f);
                return;
            }
        }

        // MinimapCamera також є Camera у сцені, тому save/load навмисно бере лише камеру без targetTexture.
        private static UnityEngine.Camera FindGameplayCamera()
        {
            UnityEngine.Camera mainCamera = UnityEngine.Camera.main;
            if (IsGameplayCamera(mainCamera))
                return mainCamera;

            UnityEngine.Camera[] cameras = SceneObjectQuery.FindAll<UnityEngine.Camera>();
            for (int i = 0; i < cameras.Length; i++)
            {
                if (IsGameplayCamera(cameras[i]))
                    return cameras[i];
            }

            return null;
        }

        private static bool IsGameplayCamera(UnityEngine.Camera camera)
        {
            return camera != null &&
                   camera.targetTexture == null &&
                   !camera.name.Contains("Minimap", StringComparison.OrdinalIgnoreCase);
        }

        // Legacy-сейви не мали construction-state, тому низький HP міг бути не уроном, а будівельним cap.
        private static float ResolveBuildingHealthForLoad(
            SaveGameSnapshot snapshot,
            BuildingSnapshot saved,
            BuildingData data,
            BuildingHealth health)
        {
            float maxHealth = health != null
                ? health.MaxHealth
                : data != null && data.MaxHealth > 0f ? data.MaxHealth : saved.currentHealth;

            float currentHealth = Mathf.Clamp(saved.currentHealth, 0f, Mathf.Max(1f, maxHealth));

            if (IsLegacySaveWithoutConstructionState(snapshot) && !saved.isUnderConstruction && currentHealth > 0f)
                return Mathf.Max(currentHealth, maxHealth);

            return currentHealth;
        }

        private static bool IsLegacySaveWithoutConstructionState(SaveGameSnapshot snapshot)
        {
            return snapshot == null ||
                   string.IsNullOrWhiteSpace(snapshot.version) ||
                   !int.TryParse(snapshot.version, out int version) || version < 2;
        }

        private static Outpost FindOutpost(OutpostSnapshot snapshot)
        {
            Outpost best = null;
            float bestDistanceSqr = float.MaxValue;
            Vector3 position = snapshot.position.ToVector3();

            for (int i = 0; i < Outpost.All.Count; i++)
            {
                Outpost outpost = Outpost.All[i];
                if (outpost == null)
                    continue;

                float distanceSqr = (outpost.transform.position - position).sqrMagnitude;
                if (distanceSqr >= bestDistanceSqr)
                    continue;

                best = outpost;
                bestDistanceSqr = distanceSqr;
            }

            return best;
        }

        private static void Publish(string message)
        {
            Debug.Log(message);
            SaveStatusMessage?.Invoke(message);
        }

        private void ResolveDependencies()
        {
            // Serialized refs лишаються основним шляхом, але Resources fallback страхує нові карти,
            // де SaveGameManager могли додати без ручного підключення registry/catalog.
            if (_registry == null)
                _registry = Resources.Load<GameAssetRegistry>("GameAssetRegistry");

            if (_mapCatalog == null)
                _mapCatalog = Resources.Load<MapCatalog>("MapCatalog");
        }
    }
}
