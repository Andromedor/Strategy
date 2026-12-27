using System.Collections.Generic;
using Strategy.Buildings;
using Strategy.Core;
using Strategy.Data;
using Strategy.Maps;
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
        private bool _hasSquad, _needsSquad, _canTrainSquad;
        private int _squads, _pendingSquads, _vehicles, _pendingVehicles;
        private int _ownedPoints, _pointGoal, _captureOrders, _productionDecisions, _nextCenter;
        private float _incomePerMinute, _saveUntil, _resumeSaving;
        private int _reserved;
        private SupportCenter _medical, _lab;
        private Outpost _captureTarget, _upgradeTarget, _lastCaptureTarget;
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
        private readonly Dictionary<BuildingData, int> _structures = new();
        private readonly Dictionary<Object, int> _composition = new();
        private readonly HashSet<Object> _countedItems = new();

        private float _nextAttackTime;
        private float _nextCaptureTime;
        private float _nextBuildTime;
        private bool _registered;

        public TeamType Team => _team;
        public AiDifficultyProfile Profile => ResolveProfile();
        public string LastDecision { get; private set; }

        private void Report(string reason)
        {
            LastDecision = reason;
            AiRuntimeSettings.Report(this);
        }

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
            _nextCenter = _productionDecisions = _reserved = 0;
            _saveUntil = _resumeSaving = _nextAttackTime = _nextCaptureTime = _nextBuildTime = 0;
            LastDecision = null;
            _lastCaptureTarget = null;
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
            _reserved = 0;
            float now = context.SimulationTime;
            var build = TryBuildFactory(now);
            if (build == BuildResult.Skipped && _reserved == 0 && !_needsSquad)
                TryResearch(now);
            TryProduceUnit(now);
            if (_reserved == 0 && !_needsSquad) TryUpgradeOutpost();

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

            float interval = Profile.DecisionInterval;
            float phase = Mathf.Repeat((int)_team * .618034f, 1f);
            GameTickRunner.Register(this, interval, interval * phase);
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
            _structures.Clear();
            _composition.Clear();
            _squads = _pendingSquads = _vehicles = _pendingVehicles = _captureOrders = 0;
            _medical = _lab = null;
            _canTrainSquad = false;

            for (int i = 0; i < UnitCombat.All.Count; i++)
            {
                UnitCombat unit = UnitCombat.All[i];
                if (unit == null || unit.IsDead || unit.Team != _team)
                    continue;

                if (unit.Squad != null)
                {
                    if (unit.Squad.Leader != unit) continue;
                    _hasSquad = true;
                    _squads++;
                    CountModel(unit.Squad.Data, 1);
                    if (unit.Squad.Order == SquadOrder.Capture) _captureOrders++;
                    if (unit.Squad.Locked || unit.Squad.Order == SquadOrder.Reinforce) continue;
                }
                else if (unit.UnitData && !unit.UnitData.IsInfantry)
                {
                    _vehicles++;
                    CountModel(unit.UnitData.Prefab, 1);
                }
                UnitSpawnActivator spawnActivator = unit.GetComponent<UnitSpawnActivator>();
                if (spawnActivator != null && spawnActivator.IsSpawning)
                    continue;

                _ownUnits.Add(unit);
            }

            int funds = Funds;
            for (int i = 0; i < BuildingProduction.All.Count; i++)
            {
                BuildingProduction factory = BuildingProduction.All[i];
                if (factory == null || !factory.isActiveAndEnabled || !BelongsToTeam(factory.gameObject))
                    continue;

                _ownFactories.Add(factory);
                _countedItems.Clear();
                var items = factory.Items;
                for (int j = 0; j < items.Count; j++)
                {
                    var item = items[j];
                    if (!BuildingProduction.IsValidProductionItem(item)) continue;
                    if (item.Squad && item.Cost <= funds && factory.CanAcceptOrders &&
                        factory.PendingWorkCount < Profile.MaxPendingWorkPerFactory) _canTrainSquad = true;
                    if (factory.PendingWorkCount == 0) continue;
                    var key = ProductionKey(item);
                    if (!_countedItems.Add(key)) continue;
                    int count = factory.CountPendingWorkFor(item);
                    if (count == 0) continue;
                    CountModel(key, count);
                    if (item.Squad) _pendingSquads += count;
                    else _pendingVehicles += count;
                }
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
                if (!building || building.IsDead || !BelongsToTeam(building.gameObject)) continue;
                _ownBuildings.Add(building);
                if (building.TryGetComponent(out SupportCenter support) && support.Ready(_team))
                {
                    if (support.Medical) _medical = support;
                    else _lab = support;
                }
                // Недобудовані споруди вже займають клітинки, хоча їхнє виробництво вимкнене.
                if (!building.TryGetComponent(out BuildingGridOccupancy grid) || !grid.BuildingData) continue;
                _structures.TryGetValue(grid.BuildingData, out int existing);
                _structures[grid.BuildingData] = existing + 1;
            }
            RefreshOutposts();
            _needsSquad = !_hasSquad && _pendingSquads == 0 && _canTrainSquad &&
                (_ownedPoints < _pointGoal || _pointGoal == 0 && Profile.MinimumOwnedOutposts > 0);
        }

        private bool Order(GameObject actor, PlayerCommandType type, int option = 0)
        {
            _productionTarget[0] = actor;
            return CommandDispatcher.Dispatch(PlayerCommand.Order(type, _team, _playerId, _productionTarget,
                option: option), PlayerCommandExecutor.Execute);
        }

        private void ManageSquads()
        {
            if (!_hasSquad || !_medical) return;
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

        private int Funds => ResourceManager.Instance ? ResourceManager.Instance.GetResource(_team) : 0;

        private void ReserveFor(int cost, float now, float window, int minimumForce = 3)
        {
            // Фінансуємо тільки близьку ціль із реальним доходом. Після вікна накопичення
            // гарантуємо хоча б одне рішення без резерву, навіть якщо поточний дохід зник.
            if (_ownUnits.Count < minimumForce || _needsSquad || !ResourceManager.Instance) return;
            float income = _incomePerMinute + ResourceManager.Instance.BaseIncomePerMinute(_team);
            if (income <= 0) return;
            int available = Funds - Profile.ResourceReserve;
            if (available <= 0 || cost - available > window * income / 60f) return;
            if (now >= _saveUntil)
            {
                if (now < _resumeSaving) return;
                _saveUntil = now + window;
                _resumeSaving = _saveUntil + 2f * Profile.DecisionInterval;
            }
            _reserved = Mathf.Min(available, cost);
            Report("резерв");
        }

        private bool TryResearch(float now)
        {
            if (!_lab || !ResourceManager.Instance || !_hasSquad) return false;
            var progress = ResourceManager.Instance.Research(_team);
            if (progress.Pending >= 0) return false;
            int choice = -1;
            float best = 0;
            for (int i = 0; i <= (int)Technology.CrossTraining; i++)
            {
                if (!progress.Available(i)) continue;
                var tech = (Technology)i;
                var project = _lab.Rules.Project(tech);
                float benefit = tech is Technology.OrganizationI or Technology.OrganizationII
                    ? 1f + _squads : Mathf.Max(1f, project.Multiplier);
                float score = benefit / Mathf.Max(1f, project.Cost + project.Seconds);
                if (score <= best) continue;
                best = score;
                choice = i;
            }
            if (choice < 0) return false;
            int cost = _lab.Rules.Project((Technology)choice).Cost;
            if (Funds < cost + Profile.ResourceReserve)
            {
                ReserveFor(cost, now, Mathf.Max(6f, 3f * Profile.DecisionInterval));
                return false;
            }
            if (!Order(_lab.gameObject, PlayerCommandType.Research, choice)) return false;
            Report("розвиток");
            return true;
        }

        private void TryUpgradeOutpost()
        {
            if (!_upgradeTarget || !_upgradeTarget.CanUpgradeFor(_team)) return;
            int cost = _upgradeTarget.UpgradeCost;
            if (Funds < Mathf.Max(cost + Profile.ResourceReserve, cost * Profile.OutpostUpgradeResourceMultiplier)) return;
            var command = PlayerCommand.UpgradeOutpost(_team, _playerId, _upgradeTarget.transform);
            if (CommandDispatcher.Dispatch(command, PlayerCommandExecutor.Execute)) Report("дохід");
        }

        private BuildingData NextProductionBuilding(int desiredFactories)
        {
            if (_barracksData && !_structures.ContainsKey(_barracksData)) return _barracksData;
            int vehicles = _factoryData && _structures.TryGetValue(_factoryData, out int count) ? count : 0;
            if (vehicles > 0 && _ownUnits.Count >= 3)
            {
                if (_medicalData && !_structures.ContainsKey(_medicalData)) return _medicalData;
                if (_researchData && !_structures.ContainsKey(_researchData)) return _researchData;
            }
            return vehicles < desiredFactories ? _factoryData : null;
        }

        private enum BuildResult { Skipped, Blocked, Started }

        private BuildResult TryBuildFactory(float simulationTime)
        {
            if (_ownConstructionCenters.Count == 0 || simulationTime < _nextBuildTime || _needsSquad)
                return BuildResult.Skipped;

            var profile = Profile;
            var next = NextProductionBuilding(profile.DesiredFactoryCount);
            if (!next && _ownUnits.Count >= 4 && _defenseData != null)
            {
                foreach (var candidate in _defenseData)
                    if (candidate && !_structures.ContainsKey(candidate) &&
                        Funds >= candidate.EconomyCost + profile.ResourceReserve + 120)
                    {
                        next = candidate;
                        break;
                    }
            }
            if (!next || !next.Prefab) return BuildResult.Skipped;
            bool opening = next == _barracksData && !_hasSquad;
            if (Funds < next.EconomyCost + (opening ? 0 : profile.ResourceReserve))
            {
                // Даємо часу на різницю між ціною загону й заводу за доходу однієї точки.
                ReserveFor(next.EconomyCost, simulationTime, 45f, 2);
                return BuildResult.Skipped;
            }

            var center = _ownConstructionCenters[_nextCenter % _ownConstructionCenters.Count];
            Vector3 direction = next == _barracksData ? center.transform.right :
                next == _medicalData ? -center.transform.right : next == _researchData ? -center.transform.forward :
                center.transform.forward;
            Vector3 target = center.Position + direction * Mathf.Min(12f, center.BuildRadius * .5f);
            var command = PlayerCommand.BuildStructure(_team, _playerId, next, target);
            if (!CommandDispatcher.Dispatch(command, ExecuteBuild))
            {
                _nextCenter = (_nextCenter + 1) % _ownConstructionCenters.Count;
                _nextBuildTime = simulationTime + Mathf.Max(3f, profile.DecisionInterval * 2);
                Report("нема місця");
                return BuildResult.Blocked;
            }
            _nextBuildTime = simulationTime + profile.BuildCooldown;
            Report("будівництво");
            return BuildResult.Started;
        }

        private bool ExecuteBuild(PlayerCommand command)
        {
            return BuildingCommandExecutor.TryExecuteBuildStructure(
                command, _gridConfig, _buildingBlockMask, _buildSearchRadiusCells, out _);
        }

        // Ключ повторює еквівалентність замовлень у BuildingProduction для різних записів каталогу.
        private static Object ProductionKey(ProductionItemData item) => item.Squad ? item.Squad : item.UnitData.Prefab;

        private void CountModel(Object model, int count)
        {
            if (!model) return;
            _composition.TryGetValue(model, out int total);
            _composition[model] = total + count;
        }

        private void TryProduceUnit(float now)
        {
            if (_reserved > 0) return;
            var profile = Profile;
            int budget = Funds - (_needsSquad ? 0 : profile.ResourceReserve) - _reserved;
            int bestWork = profile.MaxPendingWorkPerFactory;
            bool needCapture = _ownedPoints + _squads + _pendingSquads < _pointGoal;
            bool needVehicles = _vehicles + _pendingVehicles < _squads + _pendingSquads;
            (int index, ProductionItemData item, float score) best = default, second = default;
            (int cost, float score) alternative = default;
            for (int i = 0; i < _ownFactories.Count; i++)
            {
                int index = (_nextFactory + i) % _ownFactories.Count;
                var factory = _ownFactories[index];
                int work = factory.PendingWorkCount;
                if (!factory.CanAcceptOrders || work >= profile.MaxPendingWorkPerFactory || work > bestWork) continue;
                var items = factory.Items;
                for (int j = 0; j < items.Count; j++)
                {
                    var item = items[j];
                    if (!BuildingProduction.IsValidProductionItem(item) ||
                        _needsSquad && !item.Squad) continue;
                    _composition.TryGetValue(ProductionKey(item), out int count);
                    float score = profile.ProductionUtility(item, count, work, needCapture, needVehicles, budget);
                    if (score <= 0) continue;
                    if (item.Cost > budget)
                    {
                        if (now >= _nextBuildTime && work == 0 && score > alternative.score)
                            alternative = (item.Cost, score);
                        continue;
                    }
                    // Порівнюємо доступні варіанти серед найменш завантажених виробників.
                    if (work < bestWork)
                    {
                        bestWork = work;
                        best = second = default;
                    }
                    if (score > best.score)
                    {
                        second = best;
                        best = (index, item, score);
                    }
                    else if (score > second.score) second = (index, item, score);
                }
            }

            if (!best.item) return;
            // Інакше дешевий юніт щоразу витрачає бюджет до появи кращого варіанта.
            if (alternative.score > best.score)
            {
                ReserveFor(alternative.cost, now, profile.AttackCooldown);
                if (_reserved > 0) return;
            }
            var choice = second.item && !_needsSquad && profile.PreferRunnerUp(_productionDecisions + 1)
                ? second : best;
            _productionTarget[0] = _ownFactories[choice.index].gameObject;
            var command = PlayerCommand.ProduceUnit(_team, _playerId, _productionTarget, choice.item);
            if (!CommandDispatcher.Dispatch(command, PlayerCommandExecutor.Execute)) return;
            _nextFactory = choice.index + 1;
            _productionDecisions++;
            Report(choice.item.Squad ? (needCapture ? "для точок" : "піхота") : "техніка");
        }

        private bool TryDefend(float simulationTime)
        {
            if (_ownUnits.Count == 0 || _ownBuildings.Count == 0)
                return false;

            Transform threat = FindClosestThreatNearOwnBuilding(ResolveProfile().DefenseRadius);
            if (threat == null)
                return false;

            SelectClosestUnits(threat.position, Mathf.Min(_ownUnits.Count, ResolveProfile().AttackGroupSize), _squadObjects);
            if (!DispatchAttack(threat, _squadObjects, "захист"))
                return false;

            _nextAttackTime = Mathf.Max(_nextAttackTime, simulationTime + 2f);
            return true;
        }

        private bool TryCaptureOutpost(float simulationTime)
        {
            AiDifficultyProfile profile = ResolveProfile();

            Outpost target = _captureTarget;
            if (!target || simulationTime < _nextCaptureTime || _ownedPoints + _captureOrders >= _pointGoal)
                return false;

            SelectClosestUnits(target.transform.position, 1, _squadObjects, true);

            if (_squadObjects.Count == 0)
                return false;

            bool visible = FogOfWar.CanSee(_team, target.transform.position);
            PlayerCommand command = visible
                ? PlayerCommand.Order(PlayerCommandType.Capture, _team, _playerId, _squadObjects, target: target.transform)
                : PlayerCommand.Order(PlayerCommandType.AttackMove, _team, _playerId, _squadObjects, position: target.transform.position);
            if (!CommandDispatcher.Dispatch(command, PlayerCommandExecutor.Execute))
                return false;

            _nextCaptureTime = simulationTime + profile.CaptureCooldown;
            _lastCaptureTarget = target;
            Report("точка");
            return true;
        }

        private void TryAttackEnemyBuildings(float simulationTime)
        {
            AiDifficultyProfile profile = ResolveProfile();

            if (_ownUnits.Count < profile.AttackGroupSize || simulationTime < _nextAttackTime)
                return;

            BuildingHealth target = AiTargetSelector.FindBestBuildingTarget(_team, profile.FocusHighValueBuildings);
            if (target == null)
            {
                if (FogOfWar.Active && FogOfWar.Active.TryFindExplorationDestination(_team, ResolveArmyOrigin(), out var destination))
                {
                    SelectClosestUnits(destination, profile.AttackGroupSize, _squadObjects);
                    if (CommandDispatcher.Dispatch(PlayerCommand.Order(PlayerCommandType.AttackMove, _team, _playerId,
                        _squadObjects, position: destination), PlayerCommandExecutor.Execute))
                        _nextAttackTime = simulationTime + profile.AttackCooldown;
                }
                return;
            }

            SelectClosestUnits(target.transform.position, profile.AttackGroupSize, _squadObjects);
            if (DispatchAttack(target.transform, _squadObjects, "атака"))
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
                if (candidate == null || candidate.IsDead || !TeamRelations.AreHostile(_team, candidate.Team) ||
                    !FogOfWar.CanSee(_team, candidate.transform.position))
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

        private void RefreshOutposts()
        {
            _captureTarget = _upgradeTarget = null;
            _ownedPoints = 0;
            _incomePerMinute = 0;
            int points = 0;
            int bestPriority = int.MaxValue;
            float bestDistance = float.PositiveInfinity;
            Vector3 origin = ResolveArmyOrigin();
            for (int i = 0; i < Outpost.All.Count; i++)
            {
                var point = Outpost.All[i];
                if (!point || !point.isActiveAndEnabled) continue;
                if (point.Owner == _team)
                {
                    if (point == _lastCaptureTarget) _lastCaptureTarget = null;
                    _ownedPoints++;
                    _incomePerMinute += point.CurrentResourcePerMinute;
                    if (!_upgradeTarget && point.CanUpgradeFor(_team)) _upgradeTarget = point;
                }
                if (!point.TryGetComponent(out OutpostCaptureZone zone) || !zone.isActiveAndEnabled) continue;
                points++;
                bool visible = FogOfWar.CanSee(_team, point.transform.position);
                if (!_hasSquad || point.Owner == _team || zone.HasAlliedOrder(_team) ||
                    visible && (!zone.CanTake(_team) ||
                    point.CapturingTeam.HasValue && TeamRelations.AreAllied(_team, point.CapturingTeam.Value))) continue;
                // Після зриву наказу спершу пробуємо інший вільний прапор.
                int priority = visible && (point.Owner.HasValue || point.IsBeingCaptured) || point == _lastCaptureTarget ? 1 : 0;
                float distance = (zone.Flag - origin).sqrMagnitude;
                if (priority > bestPriority || priority == bestPriority && distance >= bestDistance) continue;
                _captureTarget = point;
                bestPriority = priority;
                bestDistance = distance;
            }
            _pointGoal = Profile.OutpostGoal(points, MatchTeamSettings.Active?.Teams.Count ?? 2);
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
                        infantryOnly && (unit.Squad == null || !unit.Navigation || !unit.Navigation.isOnNavMesh))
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

        private bool DispatchAttack(Transform target, List<GameObject> units, string reason)
        {
            if (target == null || units == null || units.Count == 0)
                return false;

            for (int i = units.Count - 1; i >= 0; i--)
            {
                var unit = units[i].GetComponent<UnitCombat>();
                if (unit.Squad != null ? unit.Squad.Order == SquadOrder.Attack && unit.Squad.Target == target
                    : unit.ManualAttackTarget == target) units.RemoveAt(i);
            }
            if (units.Count == 0) return true;
            PlayerCommand command = PlayerCommand.AttackTarget(_team, _playerId, units, target);
            if (!CommandDispatcher.Dispatch(command, PlayerCommandExecutor.Execute)) return false;
            Report(reason);
            return true;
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
