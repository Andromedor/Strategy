using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Strategy.Tests
{
    public class AiAndMatchPlayModeTests
    {
        private const string AiDifficultyProfileTypeName = "Strategy.AI.AiDifficultyProfile, Assembly-CSharp";
        private const string AiDifficultyLevelTypeName = "Strategy.AI.AiDifficultyLevel, Assembly-CSharp";
        private const string AiRuntimeSettingsTypeName = "Strategy.AI.AiRuntimeSettings, Assembly-CSharp";
        private const string BuildingDataTypeName = "Strategy.Data.BuildingData, Assembly-CSharp";
        private const string BuildingConstructionStateTypeName = "Strategy.Buildings.BuildingConstructionState, Assembly-CSharp";
        private const string BuildingHealthTypeName = "Strategy.Buildings.BuildingHealth, Assembly-CSharp";
        private const string BuildingProductionTypeName = "Strategy.Buildings.BuildingProduction, Assembly-CSharp";
        private const string ConstructionCenterTypeName = "Strategy.Buildings.ConstructionCenter, Assembly-CSharp";
        private const string ConstructionPanelUITypeName = "Strategy.UI.ConstructionPanelUI, Assembly-CSharp";
        private const string MatchVictorySystemTypeName = "Strategy.Core.MatchVictorySystem, Assembly-CSharp";
        private const string MatchTeamSettingsTypeName = "Strategy.Core.MatchTeamSettings, Assembly-CSharp";
        private const string PlayerCommandTypeName = "Strategy.Core.PlayerCommand, Assembly-CSharp";
        private const string PlayerCommandExecutorTypeName = "Strategy.Core.PlayerCommandExecutor, Assembly-CSharp";
        private const string ProductionConfigTypeName = "Strategy.Data.ProductionConfig, Assembly-CSharp";
        private const string ProductionItemDataTypeName = "Strategy.Data.ProductionItemData, Assembly-CSharp";
        private const string ResourceManagerTypeName = "Strategy.Core.ResourceManager, Assembly-CSharp";
        private const string TeamComponentTypeName = "Strategy.Units.TeamComponent, Assembly-CSharp";
        private const string TeamTypeName = "Strategy.Units.TeamType, Assembly-CSharp";
        private const string UnitDataTypeName = "Strategy.Data.UnitData, Assembly-CSharp";
        private const string OutpostTypeName = "Strategy.Buildings.Outpost, Assembly-CSharp";

        [Test]
        public void RuntimeDifficultyDefaultsUsePlannedAttackGroupSizes()
        {
            Type profileType = RequireType(AiDifficultyProfileTypeName);
            Type levelType = RequireType(AiDifficultyLevelTypeName);
            MethodInfo factory = profileType.GetMethod("CreateRuntimeDefault", BindingFlags.Static | BindingFlags.Public);
            Assert.NotNull(factory);

            ScriptableObject easy = (ScriptableObject)factory.Invoke(null, new[] { Enum.Parse(levelType, "Easy") });
            ScriptableObject medium = (ScriptableObject)factory.Invoke(null, new[] { Enum.Parse(levelType, "Medium") });
            ScriptableObject hard = (ScriptableObject)factory.Invoke(null, new[] { Enum.Parse(levelType, "Hard") });

            Assert.AreEqual(4, GetPropertyValue<int>(easy, "AttackGroupSize"));
            Assert.AreEqual(6, GetPropertyValue<int>(medium, "AttackGroupSize"));
            Assert.AreEqual(8, GetPropertyValue<int>(hard, "AttackGroupSize"));
            Assert.Less(GetPropertyValue<float>(hard, "DecisionInterval"), GetPropertyValue<float>(easy, "DecisionInterval"));
            Assert.AreEqual(6, InvokeInt(medium, "OutpostGoal", 12, 2));
            Assert.AreEqual(3, InvokeInt(medium, "OutpostGoal", 12, 4));
            Assert.AreEqual(4, InvokeInt(hard, "OutpostGoal", 12, 4));
            var mistake = profileType.GetMethod("PreferRunnerUp", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.AreEqual(true, mistake.Invoke(easy, new object[] { 4 }));
            Assert.AreEqual(false, mistake.Invoke(hard, new object[] { 4 }));

            UnityEngine.Object.DestroyImmediate(easy);
            UnityEngine.Object.DestroyImmediate(medium);
            UnityEngine.Object.DestroyImmediate(hard);
        }

        [Test]
        public void AiRuntimeToggleCanDisableAndEnableAi()
        {
            Type settingsType = RequireType(AiRuntimeSettingsTypeName);
            MethodInfo setEnabled = settingsType.GetMethod("SetAllAiEnabled", BindingFlags.Static | BindingFlags.Public);
            PropertyInfo isEnabled = settingsType.GetProperty("IsAiEnabled", BindingFlags.Static | BindingFlags.Public);
            Assert.NotNull(setEnabled);
            Assert.NotNull(isEnabled);

            setEnabled.Invoke(null, new object[] { false });
            Assert.IsFalse((bool)isEnabled.GetValue(null));

            setEnabled.Invoke(null, new object[] { true });
            Assert.IsTrue((bool)isEnabled.GetValue(null));
        }

        [Test]
        public void OutpostCanBeCapturedByTeam3()
        {
            Type outpostType = RequireType(OutpostTypeName);
            Type teamType = RequireType(TeamTypeName);
            object team3 = Enum.Parse(teamType, "Team3");
            GameObject outpostObject = new("Team3 Capture Outpost");
            Component outpost = outpostObject.AddComponent(outpostType);
            SetField(outpost, "_captureTime", 0.25f);
            InvokeVoid(outpost, "Awake");

            Type dictionaryType = typeof(Dictionary<,>).MakeGenericType(teamType, typeof(int));
            object counts = Activator.CreateInstance(dictionaryType);
            dictionaryType.GetMethod("Add")?.Invoke(counts, new[] { team3, 1 });

            MethodInfo tickCapture = null;
            foreach (MethodInfo method in outpostType.GetMethods(BindingFlags.Instance | BindingFlags.Public))
            {
                if (method.Name == "TickCapture" && method.GetParameters().Length == 3)
                {
                    tickCapture = method;
                    break;
                }
            }

            Assert.NotNull(tickCapture);
            tickCapture.Invoke(outpost, new[] { counts, false, 0.3f });

            object owner = GetPropertyValue<object>(outpost, "Owner");
            Assert.AreEqual(team3, owner);

            UnityEngine.Object.DestroyImmediate(outpostObject);
        }

        [UnityTest]
        public IEnumerator EnemyProductionCommandSpendsEnemyResources()
        {
            Type resourceType = RequireType(ResourceManagerTypeName);
            Type teamType = RequireType(TeamTypeName);
            Type teamComponentType = RequireType(TeamComponentTypeName);
            Type productionType = RequireType(BuildingProductionTypeName);
            Type configType = RequireType(ProductionConfigTypeName);
            Type itemType = RequireType(ProductionItemDataTypeName);
            Type unitDataType = RequireType(UnitDataTypeName);
            Type commandType = RequireType(PlayerCommandTypeName);
            Type executorType = RequireType(PlayerCommandExecutorTypeName);

            object enemy = Enum.Parse(teamType, "Enemy");
            GameObject resourceObject = new("Test Resource Manager");
            Component resource = resourceObject.AddComponent(resourceType);
            InvokeVoid(resource, "SetResource", enemy, 500);

            GameObject unitPrefab = new("AI Unit Prefab");
            ScriptableObject unitData = ScriptableObject.CreateInstance(unitDataType);
            InvokeVoid(
                unitData,
                "Configure",
                unitPrefab,
                100f,
                10f,
                4f,
                20f,
                1f,
                4f,
                180f,
                90f,
                -5f,
                20f,
                3f,
                2f,
                90f,
                "AI Test Unit",
                null,
                null);

            ScriptableObject item = ScriptableObject.CreateInstance(itemType);
            InvokeVoid(item, "Configure", "AI Test Unit", unitData, 120, 10f, null);

            ScriptableObject config = ScriptableObject.CreateInstance(configType);
            InvokeVoid(config, "AddItem", item);

            GameObject factoryObject = new("Enemy Test Factory");
            Component team = factoryObject.AddComponent(teamComponentType);
            InvokeVoid(team, "SetTeam", enemy);
            Component factory = factoryObject.AddComponent(productionType);
            Transform spawn = new GameObject("Spawn").transform;
            spawn.SetParent(factoryObject.transform);
            SetField(factory, "_unitSpawnPoint", spawn);
            SetField(factory, "_productionConfig", config);

            MethodInfo produceFactory = commandType.GetMethod("ProduceUnit", BindingFlags.Static | BindingFlags.Public);
            Assert.NotNull(produceFactory);
            object command = produceFactory.Invoke(null, new object[] { enemy, 1, new[] { factoryObject }, item });
            executorType.GetMethod("Execute", BindingFlags.Static | BindingFlags.Public)?.Invoke(null, new[] { command });

            Assert.AreEqual(380, InvokeInt(resource, "GetResource", enemy));

            UnityEngine.Object.Destroy(factoryObject);
            UnityEngine.Object.Destroy(unitPrefab);
            UnityEngine.Object.Destroy(unitData);
            UnityEngine.Object.Destroy(item);
            UnityEngine.Object.Destroy(config);
            UnityEngine.Object.Destroy(resourceObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator BuildingConstructionTimerBlocksFactoryAndBuildAreaUntilComplete()
        {
            Type stateType = RequireType(BuildingConstructionStateTypeName);
            Type productionType = RequireType(BuildingProductionTypeName);
            Type constructionCenterType = RequireType(ConstructionCenterTypeName);
            Type buildingDataType = RequireType(BuildingDataTypeName);

            GameObject buildingObject = new("Construction Timer Test Building");
            Behaviour production = buildingObject.AddComponent(productionType) as Behaviour;
            Behaviour constructionCenter = buildingObject.AddComponent(constructionCenterType) as Behaviour;
            Component state = buildingObject.AddComponent(stateType);
            ScriptableObject buildingData = ScriptableObject.CreateInstance(buildingDataType);
            SetField(buildingData, "_buildTime", 0.05f);

            InvokeVoid(state, "Begin", buildingData);

            Assert.IsFalse(production.enabled);
            Assert.IsFalse(constructionCenter.enabled);
            Assert.IsTrue(GetPropertyValue<bool>(state, "IsUnderConstruction"));

            yield return new WaitForSeconds(0.08f);

            Assert.IsFalse(GetPropertyValue<bool>(state, "IsUnderConstruction"));
            Assert.IsTrue(production.enabled);
            Assert.IsTrue(constructionCenter.enabled);

            UnityEngine.Object.DestroyImmediate(buildingData);
            UnityEngine.Object.DestroyImmediate(buildingObject);
        }

        [Test]
        public void MatchVictorySystemReportsVictoryWhenOnlyLocalBuildingsRemain()
        {
            Type victoryType = RequireType(MatchVictorySystemTypeName);
            Type matchTeamSettingsType = RequireType(MatchTeamSettingsTypeName);
            Type buildingHealthType = RequireType(BuildingHealthTypeName);
            Type teamComponentType = RequireType(TeamComponentTypeName);
            Type teamType = RequireType(TeamTypeName);
            object player = Enum.Parse(teamType, "Player");

            GameObject settingsObject = new("Match Team Settings");
            settingsObject.AddComponent(matchTeamSettingsType);

            GameObject buildingObject = new("Local Building");
            Component team = buildingObject.AddComponent(teamComponentType);
            InvokeVoid(team, "SetTeam", player);
            buildingObject.AddComponent(buildingHealthType);

            GameObject systemObject = new("Victory System");
            Component victorySystem = systemObject.AddComponent(victoryType);
            SetField(victorySystem, "_startEvaluationDelay", 0f);
            SetField(victorySystem, "_startTime", -10f);
            SetField(victorySystem, "_hasSeenCompleteStartingState", true);

            InvokeVoid(victorySystem, "Evaluate");
            Assert.IsTrue(GetFieldValue<bool>(victorySystem, "_isEnded"));

            UnityEngine.Object.DestroyImmediate(systemObject);
            UnityEngine.Object.DestroyImmediate(buildingObject);
            UnityEngine.Object.DestroyImmediate(settingsObject);
        }

        [Test]
        public void MatchVictorySystemWaitsForExpectedEnemyBaseBeforeDeclaringVictory()
        {
            Type victoryType = RequireType(MatchVictorySystemTypeName);
            Type matchTeamSettingsType = RequireType(MatchTeamSettingsTypeName);
            Type buildingHealthType = RequireType(BuildingHealthTypeName);
            Type teamComponentType = RequireType(TeamComponentTypeName);
            Type teamType = RequireType(TeamTypeName);
            object player = Enum.Parse(teamType, "Player");

            GameObject settingsObject = new("Match Team Settings");
            settingsObject.AddComponent(matchTeamSettingsType);

            GameObject localBuilding = new("Local Building");
            Component team = localBuilding.AddComponent(teamComponentType);
            InvokeVoid(team, "SetTeam", player);
            localBuilding.AddComponent(buildingHealthType);

            GameObject systemObject = new("Victory System");
            Component victorySystem = systemObject.AddComponent(victoryType);
            SetField(victorySystem, "_startEvaluationDelay", 0f);
            SetField(victorySystem, "_startTime", -10f);

            InvokeVoid(victorySystem, "Evaluate");
            Assert.IsFalse(GetFieldValue<bool>(victorySystem, "_isEnded"));

            UnityEngine.Object.DestroyImmediate(systemObject);
            UnityEngine.Object.DestroyImmediate(localBuilding);
            UnityEngine.Object.DestroyImmediate(settingsObject);
        }

        [Test]
        public void MatchVictorySystemAcceptsRestoredStateWithEliminatedTeamButWaitsForLoad()
        {
            Type victory = RequireType(MatchVictorySystemTypeName);
            Type launchContext = RequireType("Strategy.Core.MatchLaunchContext, Assembly-CSharp");
            Type saveManager = RequireType("Strategy.Save.SaveGameManager, Assembly-CSharp");
            GameObject settings = new("Restored match teams");
            GameObject baseObject = new("Surviving base");
            GameObject system = new("Restored victory system");
            try
            {
                launchContext.GetMethod("Clear").Invoke(null, null);
                settings.AddComponent(RequireType(MatchTeamSettingsTypeName));
                Component team = baseObject.AddComponent(RequireType(TeamComponentTypeName));
                InvokeVoid(team, "SetTeam", Enum.Parse(RequireType(TeamTypeName), "Player"));
                baseObject.AddComponent(RequireType(BuildingHealthTypeName));
                Component component = system.AddComponent(victory);
                SetField(component, "_startEvaluationDelay", 0f);
                SetField(component, "_startTime", -10f);
                launchContext.GetMethod("SetPendingSaveLoad").Invoke(null, new object[] { "test-save.json", null });
                InvokeVoid(component, "Evaluate");
                Assert.IsFalse(GetFieldValue<bool>(component, "_isEnded"));
                // Сигнал виконується реальним менеджером лише після відновлення всіх об'єктів.
                Action restored = (Action)saveManager.GetField("MatchStateRestored", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
                Assert.NotNull(restored);
                restored.Invoke();
                InvokeVoid(component, "Evaluate");
                Assert.IsFalse(GetFieldValue<bool>(component, "_isEnded"), "Не завершувати матч до закінчення завантаження.");
                launchContext.GetMethod("ClearPendingSaveLoad").Invoke(null, null);
                InvokeVoid(component, "Evaluate");
                Assert.IsTrue(GetFieldValue<bool>(component, "_isEnded"), "Відсутність уже вибитої команди не повинна блокувати перемогу.");
            }
            finally
            {
                launchContext.GetMethod("Clear").Invoke(null, null);
                UnityEngine.Object.DestroyImmediate(system);
                UnityEngine.Object.DestroyImmediate(baseObject);
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void DisablingPlacementManagerReleasesWorldInput()
        {
            Type placement = RequireType("Strategy.Buildings.BuildingPlacementManager, Assembly-CSharp");
            PropertyInfo placing = placement.GetProperty("IsPlacing");
            GameObject center = new("Player base");
            GameObject manager = new("Placement");
            GameObject prefab = new("Preview source");
            ScriptableObject building = ScriptableObject.CreateInstance(RequireType(BuildingDataTypeName));
            Component controller = manager.AddComponent(placement);
            try
            {
                center.AddComponent(RequireType(TeamComponentTypeName));
                center.AddComponent(RequireType(ConstructionCenterTypeName));
                SetField(building, "_prefab", prefab);
                InvokeVoid(controller, "StartPlacement", building);
                Assert.IsTrue((bool)placing.GetValue(null));
                Assert.IsFalse(GetFieldValue<bool>(controller, "_isValidPlacement"), "Placement requires a ground hit.");
                manager.SetActive(false);
                Assert.IsFalse((bool)placing.GetValue(null));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(manager);
                UnityEngine.Object.DestroyImmediate(center);
                UnityEngine.Object.DestroyImmediate(prefab);
                UnityEngine.Object.DestroyImmediate(building);
            }
        }

        [UnityTest]
        public IEnumerator MiddleClickRotatesPlacementOncePerPress()
        {
            var previousBackground = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var mouse = InputSystem.AddDevice<Mouse>();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            GameObject center = new("Player base");
            GameObject manager = new("Placement");
            GameObject prefab = new("Preview source");
            var building = ScriptableObject.CreateInstance(RequireType(BuildingDataTypeName));
            try
            {
                center.AddComponent(RequireType(TeamComponentTypeName));
                center.AddComponent(RequireType(ConstructionCenterTypeName));
                var camera = manager.AddComponent<Camera>();
                camera.enabled = false;
                camera.transform.SetPositionAndRotation(Vector3.up * 20f, Quaternion.Euler(90f, 0f, 0f));
                var ground = center.AddComponent<BoxCollider>();
                ground.size = new Vector3(20f, .1f, 20f);
                var controller = manager.AddComponent(RequireType("Strategy.Buildings.BuildingPlacementManager, Assembly-CSharp"));
                SetField(controller, "_camera", camera);
                SetField(controller, "_groundMask", (LayerMask)(1 << center.layer));
                SetField(building, "_prefab", prefab);
                InvokeVoid(controller, "StartPlacement", building);
                var preview = GetFieldValue<GameObject>(controller, "_previewObject");
                Assert.IsNotNull(preview);

                var idle = new MouseState { position = camera.pixelRect.center };
                InputSystem.QueueStateEvent(mouse, idle.WithButton(MouseButton.Middle));
                InputSystem.Update();
                mouse.MakeCurrent();
                keyboard.MakeCurrent();
                InvokeVoid(controller, "Update");
                Assert.That(preview.transform.eulerAngles.y, Is.EqualTo(90f).Within(.01f), $"Middle held={mouse.middleButton.isPressed}, pressed={mouse.middleButton.wasPressedThisFrame}, deviceEnabled={mouse.enabled}, mobile={Application.isMobilePlatform}, rotationSteps={GetFieldValue<int>(controller, "_rotationSteps")}, EventSystem={UnityEngine.EventSystems.EventSystem.current}");
                InputSystem.Update();
                mouse.MakeCurrent();
                keyboard.MakeCurrent();
                InvokeVoid(controller, "Update");
                Assert.That(preview.transform.eulerAngles.y, Is.EqualTo(90f).Within(.01f), $"Middle held={mouse.middleButton.isPressed}, pressed={mouse.middleButton.wasPressedThisFrame}, deviceEnabled={mouse.enabled}, mobile={Application.isMobilePlatform}, rotationSteps={GetFieldValue<int>(controller, "_rotationSteps")}, EventSystem={UnityEngine.EventSystems.EventSystem.current}");

                InputSystem.QueueStateEvent(mouse, new MouseState { position = idle.position, scroll = Vector2.up });
                InputSystem.Update();
                mouse.MakeCurrent();
                keyboard.MakeCurrent();
                InvokeVoid(controller, "Update");
                Assert.That(preview.transform.eulerAngles.y, Is.EqualTo(90f).Within(.01f), $"Middle held={mouse.middleButton.isPressed}, pressed={mouse.middleButton.wasPressedThisFrame}, deviceEnabled={mouse.enabled}, mobile={Application.isMobilePlatform}, rotationSteps={GetFieldValue<int>(controller, "_rotationSteps")}, EventSystem={UnityEngine.EventSystems.EventSystem.current}");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftShift));
                InputSystem.QueueStateEvent(mouse, idle.WithButton(MouseButton.Middle));
                InputSystem.Update();
                mouse.MakeCurrent();
                keyboard.MakeCurrent();
                InvokeVoid(controller, "Update");
                Assert.That(Quaternion.Angle(preview.transform.rotation, Quaternion.identity), Is.LessThan(.01f));
            }
            finally
            {
                InputSystem.settings.backgroundBehavior = previousBackground;
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveDevice(mouse);
                UnityEngine.Object.DestroyImmediate(manager);
                UnityEngine.Object.DestroyImmediate(center);
                UnityEngine.Object.DestroyImmediate(prefab);
                UnityEngine.Object.DestroyImmediate(building);
            }
            yield break;
        }

        [Test]
        public void ConstructionPanelDisablesBuildButtonWhenResourcesAreInsufficient()
        {
            Type panelType = RequireType(ConstructionPanelUITypeName);
            Type buildingDataType = RequireType(BuildingDataTypeName);
            Type constructionCenterType = RequireType(ConstructionCenterTypeName);
            Type resourceType = RequireType(ResourceManagerTypeName);
            Type teamComponentType = RequireType(TeamComponentTypeName);
            Type teamType = RequireType(TeamTypeName);
            object player = Enum.Parse(teamType, "Player");

            GameObject resourceObject = new("Resource Manager");
            Component resources = resourceObject.AddComponent(resourceType);
            InvokeVoid(resources, "SetResource", player, 230);

            GameObject centerObject = new("Construction Center");
            Component team = centerObject.AddComponent(teamComponentType);
            InvokeVoid(team, "SetTeam", player);
            centerObject.AddComponent(constructionCenterType);

            ScriptableObject building = ScriptableObject.CreateInstance(buildingDataType);
            SetField(building, "_buildingName", "Heavy Factory");
            SetField(building, "_economyCost", 250);

            Type buildingListType = typeof(List<>).MakeGenericType(buildingDataType);
            IList buildings = (IList)Activator.CreateInstance(buildingListType);
            buildings.Add(building);

            GameObject contentObject = new("Construction Content", typeof(RectTransform));
            GameObject panelObject = new("Construction Panel");
            panelObject.SetActive(false);
            Component panel = panelObject.AddComponent(panelType);
            SetField(panel, "_contentRoot", contentObject.transform);
            SetField(panel, "_buildings", buildings);
            SetField(panel, "_team", player);
            panelObject.SetActive(true);

            Button button = contentObject.GetComponentInChildren<Button>();
            Assert.NotNull(button);
            Assert.IsFalse(button.interactable);

            panelObject.SetActive(false);
            InvokeVoid(resources, "SetResource", player, 300);
            panelObject.SetActive(true);
            Assert.AreEqual(1, contentObject.transform.childCount);
            Assert.IsTrue(button.interactable);
            InvokeVoid(resources, "SetResource", player, 230);
            Assert.IsFalse(button.interactable);

            UnityEngine.Object.DestroyImmediate(panelObject);
            UnityEngine.Object.DestroyImmediate(contentObject);
            UnityEngine.Object.DestroyImmediate(building);
            UnityEngine.Object.DestroyImmediate(centerObject);
            UnityEngine.Object.DestroyImmediate(resourceObject);
        }

#if UNITY_EDITOR
        [Test]
        public void BlockedAiHasBuildCooldownAndProducesFromActualMixedQueue()
        {
            var root = new GameObject("Mixed producer");
            var profile = ScriptableObject.CreateInstance(RequireType(AiDifficultyProfileTypeName));
            var catalog = ScriptableObject.CreateInstance(RequireType(ProductionConfigTypeName));
            var enemy = Enum.Parse(RequireType(TeamTypeName), "Enemy");
            var vehicle = AssetDatabase.LoadMainAssetAtPath("Assets/Balance/LightTankProduction.asset");
            var squad = AssetDatabase.LoadMainAssetAtPath("Assets/Balance/AssaultProduction.asset");
            try
            {
                var resources = root.AddComponent(RequireType(ResourceManagerTypeName));
                InvokeVoid(resources, "SetResource", enemy, 700);
                InvokeVoid(root.AddComponent(RequireType(TeamComponentTypeName)), "SetTeam", enemy);
                root.AddComponent(RequireType(BuildingHealthTypeName));
                var center = root.AddComponent(RequireType(ConstructionCenterTypeName));
                SetField(center, "_buildRadius", 0f);
                root.transform.position = new Vector3(1.23f, 0, 2.34f);
                var producer = root.AddComponent(RequireType(BuildingProductionTypeName));
                InvokeVoid(catalog, "AddItem", vehicle);
                InvokeVoid(catalog, "AddItem", squad);
                SetField(producer, "_unitSpawnPoint", root.transform);
                SetField(producer, "_productionConfig", catalog);
                var owner = new GameObject("Bot");
                owner.transform.SetParent(root.transform);
                owner.SetActive(false);
                var ai = owner.AddComponent(RequireType("Strategy.AI.AiController, Assembly-CSharp"));
                SetField(ai, "_profile", profile);
                SetField(ai, "_buildSearchRadiusCells", 0);
                SetField(ai, "_factoryData", AssetDatabase.LoadMainAssetAtPath("Assets/Balance/HeavyFactory.asset"));
                var context = RequireType("Strategy.Core.GameTickContext, Assembly-CSharp");
                InvokeVoid(producer, "AddToQueue", squad);
                InvokeVoid(ai, "Tick", Activator.CreateInstance(context, 1L, 1f, 10f));
                Assert.Greater(GetFieldValue<float>(ai, "_nextBuildTime"), 10f);
                Assert.AreEqual(1, GetFieldValue<int>(ai, "_pendingSquads"));
                Assert.AreEqual(0, GetFieldValue<int>(ai, "_pendingVehicles"));
                Assert.AreEqual(1, InvokeInt(producer, "CountPendingWorkFor", vehicle));
                Assert.AreEqual(700 - 145 - 80, InvokeInt(resources, "GetResource", enemy));
                InvokeVoid(ai, "RefreshWorldState");
                Assert.AreEqual(1, GetFieldValue<int>(ai, "_pendingVehicles"));
                Assert.AreEqual(1, GetFieldValue<int>(ai, "_pendingSquads"));

                // За однакових умов змінюється саме замовлення, а не лише значення профілю.
                SetField(profile, "_minimumOwnedOutposts", 0);
                var style = RequireType("Strategy.AI.AiPlayStyle, Assembly-CSharp");
                foreach (string name in new[] { "Expansion", "Mechanized" })
                {
                    SetField(profile, "_style", Enum.Parse(style, name));
                    InvokeVoid(producer, "RestoreProductionState", null, 0f, null);
                    InvokeVoid(resources, "SetResource", enemy, 300);
                    InvokeVoid(ai, "Tick", Activator.CreateInstance(context, 2L, 1f, 18f));
                    Assert.AreEqual(1, InvokeInt(producer, "CountPendingWorkFor", name == "Expansion" ? squad : vehicle), name);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void AiCountsConstructionAndLimitsEachAffordableProductionQueue()
        {
            var root = new GameObject("AI production");
            var profile = ScriptableObject.CreateInstance(RequireType(AiDifficultyProfileTypeName));
            var enemy = Enum.Parse(RequireType(TeamTypeName), "Enemy");
            var factoryData = AssetDatabase.LoadMainAssetAtPath("Assets/Balance/HeavyFactory.asset");
            var barracksData = AssetDatabase.LoadMainAssetAtPath("Assets/Balance/Barracks.asset");
            try
            {
                var resources = root.AddComponent(RequireType(ResourceManagerTypeName));
                var aiType = RequireType("Strategy.AI.AiController, Assembly-CSharp");
                var owner = new GameObject("Controller");
                owner.transform.SetParent(root.transform);
                owner.SetActive(false);
                var ai = owner.AddComponent(aiType);
                SetField(ai, "_profile", profile);
                SetField(ai, "_factoryData", factoryData);
                SetField(ai, "_barracksData", barracksData);
                var next = aiType.GetMethod("NextProductionBuilding", BindingFlags.Instance | BindingFlags.NonPublic);
                var factory = CreateProducer(factoryData, "Factory");
                InvokeVoid(ai, "RefreshWorldState");
                Assert.AreSame(barracksData, next.Invoke(ai, new object[] { 1 }));
                var barracks = CreateProducer(barracksData, "Barracks");
                InvokeVoid(ai, "RefreshWorldState");
                Assert.IsNull(next.Invoke(ai, new object[] { 1 }));
                Assert.AreSame(factoryData, next.Invoke(ai, new object[] { 2 }));
                InvokeVoid(factory.GetComponent(RequireType(BuildingConstructionStateTypeName)), "CompleteImmediately");
                InvokeVoid(barracks.GetComponent(RequireType(BuildingConstructionStateTypeName)), "CompleteImmediately");
                InvokeVoid(ai, "RefreshWorldState");

                InvokeVoid(resources, "SetResource", enemy, 100);
                InvokeVoid(ai, "TryProduceUnit", 0f);
                Assert.AreEqual(100, InvokeInt(resources, "GetResource", enemy));
                Assert.AreEqual(0, GetPropertyValue<int>(barracks, "PendingWorkCount"));
                InvokeVoid(resources, "SetResource", enemy, 225);
                InvokeVoid(ai, "TryProduceUnit", 0f);
                Assert.AreEqual(80, InvokeInt(resources, "GetResource", enemy));
                Assert.AreEqual(1, GetPropertyValue<int>(barracks, "PendingWorkCount"));
                InvokeVoid(resources, "SetResource", enemy, 5000);
                InvokeVoid(ai, "RefreshWorldState");
                InvokeVoid(ai, "TryProduceUnit", 0f);
                Assert.AreEqual(1, GetPropertyValue<int>(factory, "PendingWorkCount"));
                for (int i = 0; i < 8; i++) InvokeVoid(ai, "TryProduceUnit", 0f);
                Assert.AreEqual(2, GetPropertyValue<int>(factory, "PendingWorkCount"));
                Assert.AreEqual(2, GetPropertyValue<int>(barracks, "PendingWorkCount"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(profile);
            }

            Component CreateProducer(UnityEngine.Object data, string name)
            {
                var building = new GameObject(name);
                building.transform.SetParent(root.transform);
                InvokeVoid(building.AddComponent(RequireType(TeamComponentTypeName)), "SetTeam", enemy);
                building.AddComponent(RequireType(BuildingHealthTypeName));
                var grid = building.AddComponent(RequireType("Strategy.Buildings.BuildingGridOccupancy, Assembly-CSharp"));
                SetField(grid, "_buildingData", data);
                var production = building.AddComponent(RequireType(BuildingProductionTypeName));
                SetField(production, "_unitSpawnPoint", building.transform);
                SetField(production, "_productionConfig",
                    AssetDatabase.LoadMainAssetAtPath($"Assets/Balance/{name} Production Config.asset"));
                InvokeVoid(building.AddComponent(RequireType(BuildingConstructionStateTypeName)), "Begin", data);
                return production;
            }
        }

        [Test]
        public void BalanceAssetsHaveExpectedCosts()
        {
            ScriptableObject mediumTank = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Balance/MeadleTankProduction.asset");
            ScriptableObject factory = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Balance/HeavyFactory.asset");
            ScriptableObject militaryBase = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Balance/MilitaryBase.asset");

            Assert.NotNull(mediumTank);
            Assert.NotNull(factory);
            Assert.NotNull(militaryBase);
            Assert.AreEqual(120, GetPropertyValue<int>(mediumTank, "Cost"));
            Assert.AreEqual(250, GetPropertyValue<int>(factory, "EconomyCost"));
            Assert.AreEqual(600, GetPropertyValue<int>(militaryBase, "EconomyCost"));
            Assert.AreEqual(10f, GetPropertyValue<float>(factory, "BuildTime"));
            Assert.AreEqual(10f, GetPropertyValue<float>(militaryBase, "BuildTime"));
        }

        [Test]
        public void ProductionAndBuildingAssetsHaveNonZeroCosts()
        {
            Type buildingDataType = RequireType(BuildingDataTypeName);
            Type productionItemType = RequireType(ProductionItemDataTypeName);
            string[] guids = AssetDatabase.FindAssets("t:ScriptableObject", new[] { "Assets/Balance" });

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                ScriptableObject asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);

                if (asset == null)
                    continue;

                if (productionItemType.IsInstanceOfType(asset))
                {
                    Assert.Greater(GetPropertyValue<int>(asset, "Cost"), 0, path);
                    continue;
                }

                if (buildingDataType.IsInstanceOfType(asset))
                    Assert.Greater(GetPropertyValue<int>(asset, "EconomyCost"), 0, path);
            }
        }
#endif

        private static Type RequireType(string typeName)
        {
            Type type = Type.GetType(typeName);
            Assert.NotNull(type, "Missing type " + typeName);
            return type;
        }

        private static void InvokeVoid(object target, string methodName, params object[] args)
        {
            MethodInfo method = target.GetType().GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.NotNull(method, $"Missing method {methodName} on {target.GetType().Name}");
            method.Invoke(target, args);
        }

        private static int InvokeInt(object target, string methodName, params object[] args)
        {
            MethodInfo method = target.GetType().GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.NotNull(method, $"Missing method {methodName} on {target.GetType().Name}");
            return (int)method.Invoke(target, args);
        }

        private static void SetField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(field, $"Missing field {fieldName} on {target.GetType().Name}");
            field.SetValue(target, value);
        }

        private static T GetPropertyValue<T>(object target, string propertyName)
        {
            PropertyInfo property = target.GetType().GetProperty(
                propertyName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.NotNull(property, $"Missing property {propertyName} on {target.GetType().Name}");
            return (T)property.GetValue(target);
        }

        private static T GetFieldValue<T>(object target, string fieldName)
        {
            FieldInfo field = target.GetType().GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(field, $"Missing field {fieldName} on {target.GetType().Name}");
            return (T)field.GetValue(target);
        }
    }
}
