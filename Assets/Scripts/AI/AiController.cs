using System.Collections.Generic;
using Strategy.Buildings;
using Strategy.Core;
using Strategy.Data;
using Strategy.Units;
using UnityEngine;

namespace Strategy.AI
{
    [DisallowMultipleComponent]
    public class AiController : MonoBehaviour, ISimulationTickable
    {
        [Header("Team")]
        [SerializeField] private TeamType _team = TeamType.Enemy;
        [SerializeField, Min(0)] private int _playerId = 1;

        [Header("Profile")]
        [SerializeField] private AiDifficultyProfile _profile;

        [Header("Build")]
        [SerializeField] private BuildingData _factoryData;
        private BuildingData _barracksData, _medicalData, _researchData;
        private BuildingData[] _defenseData;
        private bool _hasSquad, _needsSquad;
        [SerializeField] private BuildingPlacementGridConfig _gridConfig;
        [SerializeField] private LayerMask _buildingBlockMask;
        [SerializeField, Min(0)] private int _buildSearchRadiusCells = 8;

        private readonly List<UnitCombat> _ownUnits = new();
        private readonly List<GameObject> _squadObjects = new();
        private readonly List<BuildingProduction> _ownFactories = new();
        private readonly GameObject[] _productionTarget = new GameObject[1];
        private int _nextFactory;
        private readonly List<ConstructionCenter> _ownConstructionCenters = new();
        private readonly List<BuildingHealth> _ownBuildings = new();
        private readonly List<ProductionItemData> _availableProductionItems = new();

        private float _nextAttackTime;
        private float _nextCaptureTime;
        private float _nextBuildTime;
        private bool _registered;

        public TeamType Team => _team;
        public AiDifficultyProfile Profile => ResolveProfile();

        private void OnEnable()
        {
            RegisterTick();
        }

        private void OnDisable()
        {
            if (_registered)
            {
                GameTickRunner.Unregister(this);
                _registered = false;
            }
        }

        public void Initialize(
            TeamType team,
            int playerId,
            AiDifficultyProfile profile,
            BuildingData factoryData,
            BuildingPlacementGridConfig gridConfig,
            LayerMask buildingBlockMask,
            int buildSearchRadiusCells, BuildingData barracksData = null)
        {
            if (_registered)
                GameTickRunner.Unregister(this);

            _team = team;
            _playerId = Mathf.Max(0, playerId);
            _profile = profile;
            _factoryData = factoryData;
            var registry = Resources.Load<GameAssetRegistry>("GameAssetRegistry");
            _barracksData = barracksData ? barracksData : registry ? registry.GetBuilding("barracks") : null;
            _medicalData = registry ? registry.GetBuilding("MedicalCenter") : null;
            _researchData = registry ? registry.GetBuilding("ResearchCenter") : null;
            _defenseData=registry?new[]{registry.GetBuilding("DefenseInfantry"),registry.GetBuilding("DefenseArmour"),
                registry.GetBuilding("InfantryShelter"),registry.GetBuilding("DefenseArea")}:null;
            _nextFactory = 0;
            _gridConfig = gridConfig;
            _buildingBlockMask = buildingBlockMask;
            _buildSearchRadiusCells = Mathf.Max(0, buildSearchRadiusCells);

            _registered = false;
            RegisterTick();
        }

        public void Tick(GameTickContext context)
        {
            if (!AiRuntimeSettings.IsAiEnabled)
                return;

            if (_team == TeamType.Neutral || !IsConfiguredAiTeam())
                return;

            RefreshWorldState();

            if (_ownBuildings.Count == 0)
                return;

            ManageSquads();
            TryUpgradeOutpost();
            TryBuildFactory(context.SimulationTime);
            bool saveForFacility = _ownUnits.Count >= 3 && Outpost.GetOwnedCount(_team) > 0;
            bool researching = TryResearch(saveForFacility);
            if (_needsSquad || !saveForFacility || !researching && !NextProductionBuilding(Profile.DesiredFactoryCount))
                TryProduceUnit();

            if (TryDefend(context.SimulationTime))
                return;

            if (TryCaptureOutpost(context.SimulationTime))
                return;

            TryAttackEnemyBuildings(context.SimulationTime);
        }

        private void RegisterTick()
        {
            if (_registered || !isActiveAndEnabled)
                return;

            GameTickRunner.Register(this, ResolveProfile().DecisionInterval);
            _registered = true;
        }

        private AiDifficultyProfile ResolveProfile()
        {
            if (_profile != null)
                return _profile;

            _profile = AiDifficultyProfile.CreateRuntimeDefault(AiDifficultyLevel.Medium);
            return _profile;
        }

        private bool IsConfiguredAiTeam()
        {
            MatchTeamSettings matchSettings = MatchTeamSettings.Active;

            if (matchSettings == null)
                return true;

            IReadOnlyList<TeamSlot> teams = matchSettings.Teams;
            for (int i = 0; i < teams.Count; i++)
            {
                TeamSlot slot = teams[i];
                if (slot.Team == _team)
                    return slot.Controller == TeamControllerKind.AI;
            }

            return false;
        }

        private void RefreshWorldState()
        {
            _ownUnits.Clear();
            _hasSquad = false;
            _ownFactories.Clear();
            _ownConstructionCenters.Clear();
            _ownBuildings.Clear();

            for (int i = 0; i < UnitCombat.All.Count; i++)
            {
                UnitCombat unit = UnitCombat.All[i];
                if (unit == null || unit.IsDead || unit.Team != _team)
                    continue;

                if (unit.Squad != null)
                {
                    if (unit.Squad.Leader != unit) continue;
                    _hasSquad = true;
                    if (unit.Squad.Locked || unit.Squad.Order == SquadOrder.Reinforce) continue;
                }
                UnitSpawnActivator spawnActivator = unit.GetComponent<UnitSpawnActivator>();
                if (spawnActivator != null && spawnActivator.IsSpawning)
                    continue;

                _ownUnits.Add(unit);
            }

            _needsSquad = !_hasSquad && Outpost.GetOwnedCount(_team) < Profile.MinimumOwnedOutposts;
            for (int i = 0; i < BuildingProduction.All.Count; i++)
            {
                BuildingProduction factory = BuildingProduction.All[i];
                if (factory == null || !factory.isActiveAndEnabled || !BelongsToTeam(factory.gameObject))
                    continue;

                _ownFactories.Add(factory);
                if (factory.PendingWorkCount > 0 && factory.Items.Count > 0 && factory.Items[0] && factory.Items[0].Squad)
                    _needsSquad = false;
            }

            for (int i = 0; i < ConstructionCenter.All.Count; i++)
            {
                ConstructionCenter center = ConstructionCenter.All[i];
                if (center != null && center.isActiveAndEnabled && BelongsToTeam(center.gameObject))
                    _ownConstructionCenters.Add(center);
            }

            for (int i = 0; i < BuildingHealth.All.Count; i++)
            {
                BuildingHealth building = BuildingHealth.All[i];
                if (building != null && !building.IsDead && BelongsToTeam(building.gameObject))
                    _ownBuildings.Add(building);
            }
        }

        private bool Order(GameObject actor, PlayerCommandType type, int option = 0)
        {
            _productionTarget[0] = actor;
            return CommandDispatcher.Dispatch(PlayerCommand.Order(type, _team, _playerId, _productionTarget,
                option: option), PlayerCommandExecutor.Execute);
        }

        private void ManageSquads()
        {
            if (!_hasSquad || !SupportCenter.Find(_team, true)) return;
            for (int i = _ownUnits.Count - 1; i >= 0; i--)
            {
                var unit = _ownUnits[i];
                var squad = unit.Squad;
                if (squad == null) continue;
                bool wounded = false;
                foreach (var m in squad.Members)
                    if (m && m.NormalizedHealth < .45f) { wounded = true; break; }
                if (squad.Count == squad.Capacity && !wounded) continue;
                if (SupportCenter.Home(squad))
                {
                    if (squad.Order is not (SquadOrder.Idle or SquadOrder.Hold)) continue;
                    if (squad.Recovery.Pending > 0 || Order(unit.gameObject, PlayerCommandType.Reinforce) || wounded)
                        _ownUnits.RemoveAt(i);
                }
                else if ((squad.Count * 2 < squad.Data.Initial || wounded || squad.Recovery.Pending > 0) &&
                         Order(unit.gameObject, PlayerCommandType.Retreat)) _ownUnits.RemoveAt(i);
            }
        }

        private bool TryResearch(bool save)
        {
            var center = SupportCenter.Find(_team, false);
            if (!center || !ResourceManager.Instance) return false;
            var progress = ResourceManager.Instance.Research(_team);
            if (progress.Pending >= 0) return false;
            for (int i = 0; i <= (int)Technology.CrossTraining; i++)
            {
                if (!progress.Available(i)) continue;
                if (ResourceManager.Instance.GetResource(_team) < center.Rules.Project((Technology)i).Cost + Profile.ResourceReserve)
                    return save;
                return Order(center.gameObject, PlayerCommandType.Research, i);
            }
            return false;
        }

        private void TryUpgradeOutpost()
        {
            if (ResourceManager.Instance == null)
                return;

            AiDifficultyProfile profile = ResolveProfile();

            for (int i = 0; i < Outpost.All.Count; i++)
            {
                Outpost outpost = Outpost.All[i];
                if (outpost == null || outpost.Owner != _team || outpost.IsUpgraded)
                    continue;

                int requiredResource = Mathf.CeilToInt(outpost.UpgradeCost * profile.OutpostUpgradeResourceMultiplier);
                if (ResourceManager.Instance.GetResource(_team) < requiredResource)
                    continue;

                PlayerCommand command = PlayerCommand.UpgradeOutpost(_team, _playerId, outpost.transform);
                CommandDispatcher.Dispatch(command, PlayerCommandExecutor.Execute);
                return;
            }
        }

        private BuildingData NextProductionBuilding(int desiredFactories)
        {
            // Під час будівництва BuildingProduction вимкнено, але будівля вже має здоров'я й займає клітинки.
            int vehicles = 0;
            bool hasBarracks = false, medical = false, research = false;
            foreach (var building in _ownBuildings)
            {
                if (!building.TryGetComponent(out BuildingGridOccupancy grid) || grid.BuildingData == null) continue;
                if (grid.BuildingData == _factoryData) vehicles++;
                else if (grid.BuildingData == _barracksData) hasBarracks = true;
                else if (grid.BuildingData == _medicalData) medical = true;
                else if (grid.BuildingData == _researchData) research = true;
            }

            if (!hasBarracks && _barracksData != null) return _barracksData;
            if (vehicles > 0 && _ownUnits.Count >= 3)
            {
                if (!medical && _medicalData) return _medicalData;
                if (!research && _researchData) return _researchData;
            }
            return vehicles < desiredFactories ? _factoryData : null;
        }

        private void TryBuildFactory(float simulationTime)
        {
            if (_ownConstructionCenters.Count == 0 || simulationTime < _nextBuildTime)
                return;

            AiDifficultyProfile profile = ResolveProfile();
            BuildingData next = NextProductionBuilding(profile.DesiredFactoryCount);
            if (!next && _ownUnits.Count>=4 && _defenseData!=null)
            {
                foreach(var candidate in _defenseData)
                {
                    if(!candidate)continue;
                    bool present=false;
                    foreach(var owned in _ownBuildings)
                        if(owned && owned.TryGetComponent(out BuildingGridOccupancy occupied) && occupied.BuildingData==candidate)
                        {present=true;break;}
                    if(!present && ResourceManager.Instance && ResourceManager.Instance.GetResource(_team)>=candidate.EconomyCost+profile.ResourceReserve+120)
                    {next=candidate;break;}
                }
            }
            if (next == null || next.Prefab == null || _needsSquad && next != _barracksData)
                return;

            if (ResourceManager.Instance != null &&
                ResourceManager.Instance.GetResource(_team) < next.EconomyCost + (_needsSquad && next == _barracksData ? 0 : profile.ResourceReserve))
            {
                return;
            }

            ConstructionCenter center = _ownConstructionCenters[0];
            Vector3 direction = next == _barracksData ? center.transform.right :
                next == _medicalData ? -center.transform.right : next == _researchData ? -center.transform.forward :
                center.transform.forward;
            Vector3 targetPosition = center.Position + direction * Mathf.Min(12f, center.BuildRadius * 0.5f);
            PlayerCommand command = PlayerCommand.BuildStructure(_team, _playerId, next, targetPosition);

            if (CommandDispatcher.Dispatch(command, ExecuteBuild))
                _nextBuildTime = simulationTime + profile.BuildCooldown;
        }

        private bool ExecuteBuild(PlayerCommand command)
        {
            return BuildingCommandExecutor.TryExecuteBuildStructure(
                command, _gridConfig, _buildingBlockMask, _buildSearchRadiusCells, out _);
        }

        private void TryProduceUnit()
        {
            AiDifficultyProfile profile = ResolveProfile();
            int budget = ResourceManager.Instance == null ? int.MaxValue :
                ResourceManager.Instance.GetResource(_team) - (_needsSquad ? 0 : profile.ResourceReserve);
            int bestWork = profile.MaxPendingWorkPerFactory;
            int selected = -1;
            // За однакового навантаження чергуємо будівлі, незалежно від розміру їхніх каталогів.
            for (int i = 0; i < _ownFactories.Count && bestWork > 0; i++)
            {
                int index = (_nextFactory + i) % _ownFactories.Count;
                var factory = _ownFactories[index];
                if (factory.PendingWorkCount >= bestWork || !factory.CanAcceptOrders) continue;
                var items = factory.Items;
                for (int j = 0; j < items.Count; j++)
                {
                    if (!BuildingProduction.IsValidProductionItem(items[j]) || items[j].Cost > budget ||
                        _needsSquad && !items[j].Squad) continue;
                    if (selected != index)
                    {
                        selected = index;
                        bestWork = factory.PendingWorkCount;
                        _availableProductionItems.Clear();
                    }
                    _availableProductionItems.Add(items[j]);
                }
            }

            if (selected < 0) return;
            var item = profile.SelectProductionItem(_availableProductionItems);
            _productionTarget[0] = _ownFactories[selected].gameObject;
            PlayerCommand command = PlayerCommand.ProduceUnit(_team, _playerId, _productionTarget, item);
            if (CommandDispatcher.Dispatch(command, PlayerCommandExecutor.Execute))
                _nextFactory = selected + 1;
        }

        private bool TryDefend(float simulationTime)
        {
            if (_ownUnits.Count == 0 || _ownBuildings.Count == 0)
                return false;

            Transform threat = FindClosestThreatNearOwnBuilding(ResolveProfile().DefenseRadius);
            if (threat == null)
                return false;

            SelectClosestUnits(threat.position, Mathf.Min(_ownUnits.Count, ResolveProfile().AttackGroupSize), _squadObjects);
            if (!DispatchAttack(threat, _squadObjects))
                return false;

            _nextAttackTime = Mathf.Max(_nextAttackTime, simulationTime + 2f);
            return true;
        }

        private bool TryCaptureOutpost(float simulationTime)
        {
            AiDifficultyProfile profile = ResolveProfile();

            if (_ownUnits.Count == 0 ||
                simulationTime < _nextCaptureTime ||
                Outpost.GetOwnedCount(_team) >= profile.MinimumOwnedOutposts)
            {
                return false;
            }

            Outpost target = FindBestOutpostTarget();
            if (target == null)
                return false;

            foreach (var unit in _ownUnits)
                if (unit.Squad != null && unit.Squad.Zone && unit.Squad.Zone.Point == target) return false;
            SelectClosestUnits(target.transform.position, 1, _squadObjects, true);

            if (_squadObjects.Count == 0)
                return false;

            PlayerCommand command = PlayerCommand.Order(PlayerCommandType.Capture, _team, _playerId, _squadObjects, target: target.transform);
            if (!CommandDispatcher.Dispatch(command, PlayerCommandExecutor.Execute))
                return false;

            _nextCaptureTime = simulationTime + profile.CaptureCooldown;
            return true;
        }

        private void TryAttackEnemyBuildings(float simulationTime)
        {
            AiDifficultyProfile profile = ResolveProfile();

            if (_ownUnits.Count < profile.AttackGroupSize || simulationTime < _nextAttackTime)
                return;

            BuildingHealth target = AiTargetSelector.FindBestBuildingTarget(_team, profile.FocusHighValueBuildings);
            if (target == null)
                return;

            SelectClosestUnits(target.transform.position, profile.AttackGroupSize, _squadObjects);
            if (DispatchAttack(target.transform, _squadObjects))
                _nextAttackTime = simulationTime + profile.AttackCooldown;
        }

        private Transform FindClosestThreatNearOwnBuilding(float radius)
        {
            float radiusSqr = radius * radius;
            UnitCombat bestThreat = null;
            float bestDistanceSqr = float.MaxValue;

            for (int i = 0; i < UnitCombat.All.Count; i++)
            {
                UnitCombat candidate = UnitCombat.All[i];
                if (candidate == null || candidate.IsDead || !TeamRelations.AreHostile(_team, candidate.Team))
                    continue;

                for (int b = 0; b < _ownBuildings.Count; b++)
                {
                    BuildingHealth building = _ownBuildings[b];
                    if (building == null)
                        continue;

                    float distanceSqr = (candidate.transform.position - building.transform.position).sqrMagnitude;
                    if (distanceSqr > radiusSqr || distanceSqr >= bestDistanceSqr)
                        continue;

                    bestThreat = candidate;
                    bestDistanceSqr = distanceSqr;
                }
            }

            return bestThreat != null ? bestThreat.transform : null;
        }

        private Outpost FindBestOutpostTarget()
        {
            Outpost best = null;
            float bestDistanceSqr = float.MaxValue;
            Vector3 origin = ResolveArmyOrigin();

            for (int i = 0; i < Outpost.All.Count; i++)
            {
                Outpost outpost = Outpost.All[i];
                if (outpost == null)
                    continue;

                if (outpost.Owner != null && TeamRelations.AreAllied(_team, outpost.Owner.Value))
                    continue;

                float distanceSqr = (outpost.transform.position - origin).sqrMagnitude;
                if (distanceSqr >= bestDistanceSqr)
                    continue;

                best = outpost;
                bestDistanceSqr = distanceSqr;
            }

            return best;
        }

        private Vector3 ResolveArmyOrigin()
        {
            if (_ownUnits.Count > 0)
                return _ownUnits[0].transform.position;

            if (_ownBuildings.Count > 0)
                return _ownBuildings[0].transform.position;

            return transform.position;
        }

        private void SelectClosestUnits(Vector3 targetPosition, int maxCount, List<GameObject> results, bool infantryOnly = false)
        {
            results.Clear();
            maxCount = Mathf.Max(0, maxCount);

            while (results.Count < maxCount)
            {
                UnitCombat bestUnit = null;
                float bestDistanceSqr = float.MaxValue;

                for (int i = 0; i < _ownUnits.Count; i++)
                {
                    UnitCombat unit = _ownUnits[i];
                    if (unit == null || results.Contains(unit.gameObject) || unit.Squad?.Order == SquadOrder.Capture ||
                        infantryOnly && unit.Squad == null)
                        continue;

                    float distanceSqr = (unit.transform.position - targetPosition).sqrMagnitude;
                    if (distanceSqr >= bestDistanceSqr)
                        continue;

                    bestUnit = unit;
                    bestDistanceSqr = distanceSqr;
                }

                if (bestUnit == null)
                    break;

                results.Add(bestUnit.gameObject);
            }
        }

        private bool DispatchAttack(Transform target, IReadOnlyList<GameObject> units)
        {
            if (target == null || units == null || units.Count == 0)
                return false;

            PlayerCommand command = PlayerCommand.AttackTarget(_team, _playerId, units, target);
            return CommandDispatcher.Dispatch(command, PlayerCommandExecutor.Execute);
        }

        private bool BelongsToTeam(GameObject target)
        {
            ConstructionCenter constructionCenter =
                target != null ? target.GetComponentInParent<ConstructionCenter>() : null;
            if (constructionCenter != null)
                return constructionCenter.BelongsToTeam(_team);

            TeamComponent teamComponent = target != null ? target.GetComponentInParent<TeamComponent>() : null;
            return teamComponent != null && teamComponent.Team == _team;
        }
    }
}
