using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Strategy.Tests
{
    public class BuildingGridPlacementPlayModeTests
    {
        private const string BuildingDataTypeName = "Strategy.Data.BuildingData, Assembly-CSharp";
        private const string BuildingPlacementGridConfigTypeName = "Strategy.Data.BuildingPlacementGridConfig, Assembly-CSharp";
        private const string BuildingGridPlacementServiceTypeName = "Strategy.Buildings.BuildingGridPlacementService, Assembly-CSharp";
        private const string BuildingGridOccupancyTypeName = "Strategy.Buildings.BuildingGridOccupancy, Assembly-CSharp";
        private const string BuildingConstructionStateTypeName = "Strategy.Buildings.BuildingConstructionState, Assembly-CSharp";
        private const string BuildingConstructionVisualTypeName = "Strategy.Buildings.BuildingConstructionVisual, Assembly-CSharp";
        private const string BuildingHealthTypeName = "Strategy.Buildings.BuildingHealth, Assembly-CSharp";
        private const string ConstructionCenterTypeName = "Strategy.Buildings.ConstructionCenter, Assembly-CSharp";
        private const string TeamTypeName = "Strategy.Units.TeamType, Assembly-CSharp";

        private readonly Type _buildingDataType = Type.GetType(BuildingDataTypeName);
        private readonly Type _gridConfigType = Type.GetType(BuildingPlacementGridConfigTypeName);
        private readonly Type _gridServiceType = Type.GetType(BuildingGridPlacementServiceTypeName);
        private readonly Type _gridOccupancyType = Type.GetType(BuildingGridOccupancyTypeName);
        private readonly Type _constructionStateType = Type.GetType(BuildingConstructionStateTypeName);
        private readonly Type _constructionVisualType = Type.GetType(BuildingConstructionVisualTypeName);
        private readonly Type _buildingHealthType = Type.GetType(BuildingHealthTypeName);
        private readonly Type _constructionCenterType = Type.GetType(ConstructionCenterTypeName);
        private readonly Type _teamType = Type.GetType(TeamTypeName);
        private readonly Type _teamComponentType = Type.GetType("Strategy.Units.TeamComponent, Assembly-CSharp");

        [SetUp]
        public void SetUp()
        {
            Assert.NotNull(_buildingDataType);
            Assert.NotNull(_gridConfigType);
            Assert.NotNull(_gridServiceType);
            Assert.NotNull(_gridOccupancyType);
            Assert.NotNull(_constructionStateType);
            Assert.NotNull(_constructionVisualType);
            Assert.NotNull(_buildingHealthType);
            Assert.NotNull(_constructionCenterType);
            Assert.NotNull(_teamType);
            Assert.NotNull(_teamComponentType);
        }

        [Test]
        public void RotatingFactoryFootprintSwapsCellDimensions()
        {
            ScriptableObject buildingData = CreateBuildingData(new Vector2Int(2, 3), Vector3.one, Vector3.zero);
            ScriptableObject gridConfig = CreateGridConfig(5f);

            try
            {
                Vector2Int zeroRotation = InvokeStatic<Vector2Int>(
                    "ResolveRotatedFootprint",
                    buildingData,
                    gridConfig,
                    0);
                Vector2Int quarterTurn = InvokeStatic<Vector2Int>(
                    "ResolveRotatedFootprint",
                    buildingData,
                    gridConfig,
                    1);

                Assert.AreEqual(new Vector2Int(2, 3), zeroRotation);
                Assert.AreEqual(new Vector2Int(3, 2), quarterTurn);

                List<Vector2Int> cells = new();
                InvokeStaticVoid(
                    "GetOccupiedCells",
                    buildingData,
                    Vector2Int.zero,
                    1,
                    gridConfig,
                    cells);

                Assert.AreEqual(6, cells.Count);
                Assert.AreEqual(6, new HashSet<Vector2Int>(cells).Count);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(buildingData);
                UnityEngine.Object.DestroyImmediate(gridConfig);
            }
        }

        [Test]
        public void PlacementFailsWhenAnyFootprintCellLeavesBuildRadius()
        {
            ScriptableObject buildingData = CreateBuildingData(new Vector2Int(2, 2), Vector3.one, Vector3.zero);
            ScriptableObject gridConfig = CreateGridConfig(5f);
            GameObject centerObject = new("Construction Center");
            centerObject.AddComponent(_constructionCenterType);
            SetField(centerObject.GetComponent(_constructionCenterType), "_buildRadius", 7.1f);

            try
            {
                Assert.IsFalse(CanPlace(buildingData, gridConfig, Vector2Int.zero), "An unowned center must not grant build access.");
                centerObject.AddComponent(_teamComponentType);
                Assert.IsTrue(CanPlace(buildingData, gridConfig, Vector2Int.zero));
                Assert.IsFalse(CanPlace(buildingData, gridConfig, new Vector2Int(3, 0)));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(centerObject);
                UnityEngine.Object.DestroyImmediate(buildingData);
                UnityEngine.Object.DestroyImmediate(gridConfig);
            }
        }

        [UnityTest]
        public IEnumerator BuildAreaAndFootprintStayInsideMapBoundary()
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene map = SceneManager.CreateScene("BuildingBoundaryFixture");
            SceneManager.SetActiveScene(map);
            GameObject boundary = new("MapBoundary");
            GameObject border = new("RedBorder");
            border.transform.SetParent(boundary.transform);
            LineRenderer line = border.AddComponent<LineRenderer>();
            line.positionCount = 4;
            line.SetPositions(new[]
            {
                new Vector3(-12f, 0f, -12f), new Vector3(11.5f, 0f, -12f),
                new Vector3(11.5f, 0f, 12f), new Vector3(-12f, 0f, 12f)
            });

            ScriptableObject data = CreateBuildingData(Vector2Int.one, Vector3.one, Vector3.zero);
            ScriptableObject config = CreateGridConfig(5f);
            GameObject center = new("Construction Center");
            center.SetActive(false);
            center.transform.position = new Vector3(9f, 0f, 0f);
            center.AddComponent(_teamComponentType);
            Component constructionCenter = center.AddComponent(_constructionCenterType);
            SetField(constructionCenter, "_buildRadius", 25f);
            GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Plane);
            visual.transform.SetParent(center.transform, false);
            visual.transform.localRotation = Quaternion.Euler(0, 37f, 0);
            SetField(constructionCenter, "_buildAreaVisual", visual);
            center.SetActive(true);
            AsyncOperation unload = null;

            try
            {
                Assert.IsTrue(CanPlace(data, config, new Vector2Int(1, 0)));
                Assert.IsFalse(CanPlace(data, config, new Vector2Int(2, 0)), "A cell center is inside but its footprint crosses the red border.");
                Assert.IsFalse(CanPlace(data, config, new Vector2Int(3, 0)));
                Assert.IsFalse(InvokeStatic<bool>("IsCellWithinMapBounds", new Vector3(10f, 0f, 0f), config));

                SetField(data, "_checkBoxSize", new Vector3(4f, 4f, 9f));
                SetField(data, "_checkBoxOffset", new Vector3(0f, 0f, 4f));
                Assert.IsTrue(InvokeStatic<bool>("IsBuildingFootprintWithinMapBounds", data, new Vector3(5f, 0f, 0f), Quaternion.identity));
                Assert.IsFalse(InvokeStatic<bool>("IsBuildingFootprintWithinMapBounds", data, new Vector3(5f, 0f, 0f), Quaternion.Euler(0f, 90f, 0f)));

                InvokeInstanceVoid(constructionCenter, "ShowBuildArea");
                Assert.IsTrue(visual.activeSelf);
                Vector3[] clipped = visual.GetComponent<MeshFilter>().sharedMesh.vertices;
                Assert.GreaterOrEqual(clipped.Length, 3);
                foreach (Vector3 vertex in clipped)
                {
                    Vector3 point = visual.transform.TransformPoint(vertex);
                    Assert.LessOrEqual(point.x, 11.501f);
                    Assert.GreaterOrEqual(point.x, -12.001f);
                    Assert.LessOrEqual(point.z, 12.001f);
                    Assert.GreaterOrEqual(point.z, -12.001f);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(center);
                UnityEngine.Object.DestroyImmediate(boundary);
                UnityEngine.Object.DestroyImmediate(data);
                UnityEngine.Object.DestroyImmediate(config);
                SceneManager.SetActiveScene(previous);
                unload = SceneManager.UnloadSceneAsync(map);
            }

            if (unload != null)
                yield return unload;
        }

        [UnityTest]
        public IEnumerator WaterAndBridgeRejectTheWholeBuildingFootprint()
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene map = SceneManager.CreateScene("BuildingWaterFixture");
            SceneManager.SetActiveScene(map);
            GameObject root = new("BattlefieldGenerated");
            GameObject river = new("RiverLandscape");
            river.transform.SetParent(root.transform, false);
            GameObject water = new("WaterSurface", typeof(MeshFilter), typeof(MeshRenderer));
            water.transform.SetParent(river.transform, false);
            Mesh mesh = new Mesh();
            mesh.vertices = new[]
            {
                new Vector3(7f, -1f, -10f), new Vector3(13f, -1f, -10f),
                new Vector3(7f, -1f, 10f), new Vector3(13f, -1f, 10f)
            };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            mesh.RecalculateBounds();
            water.GetComponent<MeshFilter>().sharedMesh = mesh;

            GameObject bridge = new("Bridge_1");
            bridge.transform.SetParent(river.transform, false);
            GameObject deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
            deck.name = "Deck";
            deck.transform.SetParent(bridge.transform, false);
            deck.transform.localPosition = new Vector3(10f, -.25f, 0f);
            deck.transform.localScale = new Vector3(18f, .5f, 4f);
            deck.layer = LayerMask.NameToLayer("Ground");

            ScriptableObject data = CreateBuildingData(Vector2Int.one, Vector3.one, Vector3.zero);
            ScriptableObject config = CreateGridConfig(5f);
            GameObject center = new("Construction Center");
            center.AddComponent(_teamComponentType);
            center.AddComponent(_constructionCenterType);
            SetField(center.GetComponent(_constructionCenterType), "_buildRadius", 50f);
            AsyncOperation unload = null;

            try
            {
                Assert.IsTrue(CanPlace(data, config, new Vector2Int(0, 1)), "Dry shore remains buildable.");
                Assert.IsFalse(CanPlace(data, config, new Vector2Int(2, 1)), "Water without a collider is not buildable.");
                Assert.IsFalse(CanPlace(data, config, new Vector2Int(1, 1)), "A dry cell center cannot hide a footprint crossing the water.");
                Assert.IsFalse(CanPlace(data, config, Vector2Int.zero), "The bridge deck remains a traffic route.");
                Assert.IsTrue(InvokeStatic<bool>("IsCellBlocked", new Vector3(5f, 0f, 5f), config, (LayerMask)0, null));

                SetField(data, "_checkBoxSize", new Vector3(6f, 1f, 1f));
                SetField(data, "_checkBoxOffset", new Vector3(6f, 0f, 0f));
                Assert.IsFalse(CanPlace(data, config, new Vector2Int(0, 1)), "An offset physical footprint crossing water is invalid.");
                Assert.IsFalse(InvokeStatic<bool>("IsBuildingFootprintOnBuildableTerrain", data, new Vector3(0f, 0f, 5f), Quaternion.identity));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(center);
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(mesh);
                UnityEngine.Object.DestroyImmediate(data);
                UnityEngine.Object.DestroyImmediate(config);
                SceneManager.SetActiveScene(previous);
                unload = SceneManager.UnloadSceneAsync(map);
            }

            if (unload != null)
                yield return unload;
        }

        [Test]
        public void ReservedCellsBlockOtherOwnersUntilReleased()
        {
            ScriptableObject buildingData = CreateBuildingData(new Vector2Int(2, 2), Vector3.one, Vector3.zero);
            ScriptableObject gridConfig = CreateGridConfig(5f);
            GameObject firstOwner = new("First Building");
            GameObject secondOwner = new("Second Building");

            try
            {
                Assert.IsTrue(Reserve(buildingData, gridConfig, Vector2Int.zero, firstOwner));
                Assert.IsTrue(IsReservedByOther(Vector2Int.zero, secondOwner));
                Assert.IsFalse(Reserve(buildingData, gridConfig, Vector2Int.zero, secondOwner));

                Release(firstOwner);

                Assert.IsTrue(Reserve(buildingData, gridConfig, Vector2Int.zero, secondOwner));
            }
            finally
            {
                Release(firstOwner);
                Release(secondOwner);
                UnityEngine.Object.DestroyImmediate(firstOwner);
                UnityEngine.Object.DestroyImmediate(secondOwner);
                UnityEngine.Object.DestroyImmediate(buildingData);
                UnityEngine.Object.DestroyImmediate(gridConfig);
            }
        }

        [Test]
        public void DensePreviewCannotHideAnExternalBlocker()
        {
            GameObject preview = new("Preview");
            GameObject blocker = new("Blocker");
            Vector3 cell = new(150f, 0f, 150f);
            preview.transform.position = blocker.transform.position = cell;
            preview.layer = blocker.layer = LayerMask.NameToLayer("Building");
            LayerMask mask = 1 << preview.layer;
            try
            {
                for (int i = 0; i < 20; i++)
                    preview.AddComponent<BoxCollider>().isTrigger = true;

                Physics.SyncTransforms();
                Assert.IsFalse(InvokeStatic<bool>("IsCellBlocked", cell, null, mask, preview.transform));
                blocker.AddComponent<BoxCollider>().isTrigger = true;
                Physics.SyncTransforms();
                Assert.IsTrue(InvokeStatic<bool>("IsCellBlocked", cell, null, mask, preview.transform));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(preview);
                UnityEngine.Object.DestroyImmediate(blocker);
            }
        }

        [Test]
        public void TriggerBuildingColliderMarksOnlyBlockedFootprintCellInvalid()
        {
            ScriptableObject buildingData = CreateBuildingData(new Vector2Int(2, 2), new Vector3(10f, 6f, 10f), new Vector3(0f, 3f, 0f));
            ScriptableObject gridConfig = CreateGridConfig(5f);
            GameObject centerObject = new("Construction Center");
            centerObject.AddComponent(_teamComponentType);
            centerObject.AddComponent(_constructionCenterType);
            SetField(centerObject.GetComponent(_constructionCenterType), "_buildRadius", 50f);
            GameObject blocker = new("MilitaryBase Trigger Blocker");
            blocker.layer = LayerMask.NameToLayer("Building");
            BoxCollider blockerCollider = blocker.AddComponent<BoxCollider>();
            blockerCollider.isTrigger = true;
            blockerCollider.size = Vector3.one;

            try
            {
                List<Vector2Int> cells = new();
                List<Vector3> centers = new();
                List<Vector2Int> invalidCells = new();
                object team = Enum.ToObject(_teamType, 0);
                LayerMask blockMask = 1 << LayerMask.NameToLayer("Building");

                bool canPlace = InvokeStatic<bool>(
                    "EvaluatePlacement",
                    buildingData,
                    Vector2Int.zero,
                    0,
                    gridConfig,
                    team,
                    blockMask,
                    null,
                    cells,
                    centers,
                    invalidCells);

                Assert.IsFalse(canPlace);
                Assert.AreEqual(1, invalidCells.Count);
                Assert.AreEqual(Vector2Int.zero, invalidCells[0]);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(blocker);
                UnityEngine.Object.DestroyImmediate(centerObject);
                UnityEngine.Object.DestroyImmediate(buildingData);
                UnityEngine.Object.DestroyImmediate(gridConfig);
            }
        }

        [Test]
        public void SceneBuildingOccupancySnapsMisalignedTransformBeforeReservation()
        {
            ScriptableObject buildingData = CreateBuildingData(new Vector2Int(3, 3), new Vector3(15f, 8f, 15f), new Vector3(0f, 4f, 0f));
            ScriptableObject gridConfig = CreateGridConfig(5f);
            GameObject building = new("Scene Military Base");
            GameObject otherOwner = new("Other Owner");
            building.SetActive(false);
            Component occupancy = building.AddComponent(_gridOccupancyType);
            building.transform.position = new Vector3(-29.4f, 0.25f, -16.8f);
            SetField(occupancy, "_buildingData", buildingData);
            SetField(occupancy, "_gridConfig", gridConfig);
            SetField(occupancy, "_reserveOnEnable", true);
            SetField(occupancy, "_snapTransformToGridOnEnable", true);

            try
            {
                building.SetActive(true);

                Assert.AreEqual(-30f, building.transform.position.x, 0.001f);
                Assert.AreEqual(0.25f, building.transform.position.y, 0.001f);
                Assert.AreEqual(-15f, building.transform.position.z, 0.001f);
                Assert.IsTrue(IsReservedByOther(new Vector2Int(-6, -3), otherOwner));
            }
            finally
            {
                Release(building);
                UnityEngine.Object.DestroyImmediate(otherOwner);
                UnityEngine.Object.DestroyImmediate(building);
                UnityEngine.Object.DestroyImmediate(buildingData);
                UnityEngine.Object.DestroyImmediate(gridConfig);
            }
        }

        [Test]
        public void ConstructionVisualKeepsFoundationVisibleAtZeroProgress()
        {
            ScriptableObject buildingData = CreateBuildingData(Vector2Int.one, Vector3.one, Vector3.zero);
            SetField(buildingData, "_buildTime", 10f);

            GameObject building = new("Building Under Construction");
            GameObject foundation = GameObject.CreatePrimitive(PrimitiveType.Cube);
            foundation.name = "Foundation";
            foundation.transform.SetParent(building.transform, false);
            Renderer foundationRenderer = foundation.GetComponent<Renderer>();

            Component construction = building.AddComponent(_constructionStateType);
            building.AddComponent(_constructionVisualType);

            try
            {
                InvokeInstanceVoid(construction, "Begin", buildingData);

                Assert.IsTrue(
                    foundationRenderer.enabled,
                    "A newly placed building must have a visible foundation immediately after construction starts.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(building);
                UnityEngine.Object.DestroyImmediate(buildingData);
            }
        }

        [Test]
        public void ConstructionHealthStartsAtOneAndPreservesDamage()
        {
            GameObject building = new("Building Health Under Construction");
            Component health = building.AddComponent(_buildingHealthType);

            try
            {
                InvokeInstanceVoid(health, "BeginConstructionHealth");
                Assert.AreEqual(1f, GetProperty<float>(health, "CurrentHealth"), 0.01f);

                InvokeInstanceVoid(health, "UpdateConstructionHealth", 0.5f);
                float halfBuiltHealth = GetProperty<float>(health, "CurrentHealth");
                Assert.Greater(halfBuiltHealth, 1f);

                InvokeInstanceVoid(health, "TakeDamage", 100f);
                InvokeInstanceVoid(health, "UpdateConstructionHealth", 1f);
                InvokeInstanceVoid(health, "CompleteConstructionHealth");

                float maxHealth = GetProperty<float>(health, "MaxHealth");
                float finalHealth = GetProperty<float>(health, "CurrentHealth");
                Assert.AreEqual(maxHealth - 100f, finalHealth, 0.1f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(building);
            }
        }

        private ScriptableObject CreateBuildingData(Vector2Int footprint, Vector3 checkBoxSize, Vector3 checkBoxOffset)
        {
            ScriptableObject buildingData = ScriptableObject.CreateInstance(_buildingDataType);
            SetField(buildingData, "_gridFootprintCells", footprint);
            SetField(buildingData, "_checkBoxSize", checkBoxSize);
            SetField(buildingData, "_checkBoxOffset", checkBoxOffset);
            return buildingData;
        }

        private ScriptableObject CreateGridConfig(float cellSize)
        {
            ScriptableObject gridConfig = ScriptableObject.CreateInstance(_gridConfigType);
            SetField(gridConfig, "_cellSize", cellSize);
            return gridConfig;
        }

        private bool CanPlace(ScriptableObject buildingData, ScriptableObject gridConfig, Vector2Int originCell)
        {
            List<Vector2Int> cells = new();
            List<Vector3> centers = new();
            object team = Enum.ToObject(_teamType, 0);
            LayerMask blockMask = default;

            return InvokeStatic<bool>(
                "CanPlace",
                buildingData,
                originCell,
                0,
                gridConfig,
                team,
                blockMask,
                null,
                cells,
                centers);
        }

        private bool Reserve(ScriptableObject buildingData, ScriptableObject gridConfig, Vector2Int originCell, GameObject owner)
        {
            return InvokeStatic<bool>("Reserve", buildingData, originCell, 0, gridConfig, owner);
        }

        private bool IsReservedByOther(Vector2Int cell, GameObject owner)
        {
            return InvokeStatic<bool>("IsReservedByOther", cell, owner);
        }

        private void Release(GameObject owner)
        {
            InvokeStaticVoid("Release", owner);
        }

        private T InvokeStatic<T>(string methodName, params object[] args)
        {
            MethodInfo method = _gridServiceType.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static);
            Assert.NotNull(method);
            return (T)method.Invoke(null, args);
        }

        private void InvokeStaticVoid(string methodName, params object[] args)
        {
            MethodInfo method = _gridServiceType.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static);
            Assert.NotNull(method);
            method.Invoke(null, args);
        }

        private static void InvokeInstanceVoid(object target, string methodName, params object[] args)
        {
            MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public);
            Assert.NotNull(method);
            method.Invoke(target, args);
        }

        private static void SetField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(field, $"Missing field {fieldName} on {target.GetType().Name}");
            field.SetValue(target, value);
        }

        private static T GetProperty<T>(object target, string propertyName)
        {
            PropertyInfo property = target.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public);
            Assert.NotNull(property, $"Missing property {propertyName} on {target.GetType().Name}");
            return (T)property.GetValue(target);
        }
    }
}
