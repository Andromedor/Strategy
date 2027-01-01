#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Strategy.Tests
{
    public sealed class TurretSelectionPlayModeTests
    {
        private static Type Script(string name) => Type.GetType("Strategy." + name + ", Assembly-CSharp", true);
        private static void Select(GameObject building) => Script("Core.EventManager").GetMethod("RaiseBuildingSelected").Invoke(null, new object[] { building });
        private static void Deselect(GameObject building) => Script("Core.EventManager").GetMethod("RaiseBuildingDeselected").Invoke(null, new object[] { building });
        private static LineRenderer Outline(GameObject building) => building.GetComponentsInChildren<LineRenderer>(true)
            .Single(r => r.gameObject.name == "Building Selection Visual");

        [Test]
        public void ManualDefenseOrdersSurviveSaveAndRemainPrivateToTheirOwner()
        {
            var root = new GameObject("Turret order snapshot");
            var defense = Script("Buildings.DefenseEmplacement");
            var health = Script("Buildings.BuildingHealth");
            var team = Script("Units.TeamType");
            object Side(int id) => Enum.ToObject(team, id);
            object Read(object obj, string field) => obj.GetType().GetField(field).GetValue(obj);
            object Call(Component obj, string method, params object[] args) =>
                obj.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                    .Invoke(obj, args);
            Component Tower(string name, float x, int side)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{name}.prefab");
                var actor = Object.Instantiate(prefab, Vector3.right * x, Quaternion.identity, root.transform);
                Call(actor.GetComponent(Script("Units.TeamComponent")), "SetTeam", Side(side));
                return actor.GetComponent(defense);
            }
            object Building(object snapshot, string id) => ((IEnumerable)Read(snapshot, "buildings"))
                .Cast<object>().Single(item => (string)Read(item, "buildingId") == id);

            try
            {
                var area = Tower("DefenseArea", -8, 0);
                var armour = Tower("DefenseArmour", 0, 0);
                var enemy = Tower("DefenseInfantry", 8, 1);
                var point = new Vector3(-9, 0, 7);
                Physics.SyncTransforms();
                Assert.IsTrue((bool)Call(area, "OrderPoint", point));
                Assert.IsTrue((bool)Call(armour, "OrderTarget", enemy.transform));
                var manager = root.AddComponent(Script("Save.SaveGameManager"));
                var snapshot = Call(manager, "CaptureSnapshot");
                var local = JsonUtility.FromJson(JsonUtility.ToJson(snapshot), snapshot.GetType());
                Assert.Greater((int)Read(Building(local, "DefenseArmour"), "defenseTargetBuildingPlusOne"), 0);

                var owner = Call(manager, "CaptureForNetwork", Side(0));
                var ownTurret = Building(owner, "DefenseArmour");
                Assert.AreEqual(true, Read(ownTurret, "defenseNetworkHasManualTarget"));
                Assert.AreEqual(0, Read(ownTurret, "defenseTargetBuildingPlusOne"));
                Assert.AreEqual(true, Read(Building(owner, "DefenseArea"), "defenseHasManualPoint"));
                var opponent = Call(manager, "CaptureForNetwork", Side(1));
                Assert.AreEqual(false, Read(Building(opponent, "DefenseArmour"), "defenseNetworkHasManualTarget"));
                var foreignArea = Building(opponent, "DefenseArea");
                Assert.AreEqual(false, Read(foreignArea, "defenseHasManualPoint"));
                var hiddenPoint = Read(foreignArea, "defenseManualPoint");
                Assert.AreEqual(Vector3.zero, hiddenPoint.GetType().GetMethod("ToVector3").Invoke(hiddenPoint, null));

                Call(manager, "RestoreSnapshot", local);
                var restored = ((IEnumerable)health.GetField("All").GetValue(null)).Cast<Component>()
                    .Select(h => h.GetComponent(defense)).Where(d => d).ToArray();
                Component Restored(string role) => restored.Single(t => defense.GetProperty("Profile")
                    .GetValue(t) is ScriptableObject profile && profile.name == role + "Profile");
                var restoredArea = Restored("DefenseArea");
                Assert.AreEqual(true, defense.GetProperty("HasManualPoint").GetValue(restoredArea));
                Assert.AreEqual(point, defense.GetProperty("ManualPoint").GetValue(restoredArea));
                Assert.AreSame(Restored("DefenseInfantry").transform,
                    defense.GetProperty("ManualTarget").GetValue(Restored("DefenseArmour")));
            }
            finally
            {
                Object.DestroyImmediate(root);
                var runtime = GameObject.Find("Runtime Objects");
                if (runtime) Object.DestroyImmediate(runtime);
            }
        }

        [Test]
        public void TurretSelectionOutlineFollowsRootFootprintAndIgnoresWorldEffects()
        {
            var root = new GameObject("Selection footprint test");
            try
            {
                string[] names = { "DefenseInfantry", "DefenseArmour", "DefenseArea" };
                for (int i = 0; i < names.Length; i++)
                {
                    root.SetActive(false);
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{names[i]}.prefab");
                    Assert.NotNull(prefab, names[i]);
                    var turret = Object.Instantiate(prefab, root.transform);
                    if (turret.GetComponent(Script("Buildings.BuildingGridOccupancy")) is Behaviour occupancy)
                        occupancy.enabled = false;
                    turret.transform.SetPositionAndRotation(new Vector3(75f + 15f * i, 1.5f, -60f), Quaternion.Euler(0f, 37f + 45f * i, 0f));
                    turret.transform.localScale = new Vector3(1.2f, 1f, .9f);
                    root.SetActive(true);
                    var footprint = turret.GetComponent<BoxCollider>();
                    Assert.NotNull(footprint);
                    var effect = turret.GetComponentsInChildren<LineRenderer>(true).FirstOrDefault(r => r.gameObject.name == "GameEffect");
                    if (!effect)
                    {
                        var effectObject = new GameObject("TestWorldEffect");
                        effectObject.transform.SetParent(turret.transform, false);
                        effect = effectObject.AddComponent<LineRenderer>();
                    }
                    effect.useWorldSpace = true;
                    effect.positionCount = 2;
                    effect.SetPosition(0, Vector3.zero);
                    effect.SetPosition(1, new Vector3(-150f, 0f, 120f));
                    effect.enabled = false;
                    Physics.SyncTransforms();

                    // Вибір працює як зі старими, так і з активними світовими точками візуальних ефектів.
                    Select(turret);
                    var outline = Outline(turret);
                    AssertMatchesFootprint(footprint, outline);
                    effect.enabled = true;
                    Select(turret);
                    AssertMatchesFootprint(footprint, outline);
                    Deselect(turret);
                    Assert.IsFalse(outline.enabled, names[i]);
                }

                // Будівля з trigger-колайдером зберігає звичайний прямокутний контур.
                var factory = new GameObject("Fallback building");
                factory.transform.SetParent(root.transform, false);
                factory.transform.position = new Vector3(-38f, 2f, 54f);
                var box = factory.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.center = new Vector3(0f, 3f, 0f);
                box.size = new Vector3(10f, 6f, 8f);
                factory.AddComponent(Script("Buildings.BuildingSelectionState"));
                Physics.SyncTransforms();
                Select(factory);
                AssertMatchesFootprint(box, Outline(factory));
                Deselect(factory);
                Assert.IsFalse(Outline(factory).enabled);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static void AssertMatchesFootprint(BoxCollider footprint, LineRenderer outline)
        {
            Assert.IsTrue(outline.enabled, footprint.name);
            Assert.IsTrue(outline.useWorldSpace);
            Assert.AreEqual(4, outline.positionCount);
            var vertices = new Vector3[4];
            outline.GetPositions(vertices);
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] = footprint.transform.InverseTransformPoint(vertices[i] - Vector3.up * .08f);
            Vector3 min = footprint.center - footprint.size * .5f;
            Vector3 max = footprint.center + footprint.size * .5f;
            Assert.AreEqual(min.x, vertices.Min(v => v.x), .001f, footprint.name);
            Assert.AreEqual(max.x, vertices.Max(v => v.x), .001f, footprint.name);
            Assert.AreEqual(min.z, vertices.Min(v => v.z), .001f, footprint.name);
            Assert.AreEqual(max.z, vertices.Max(v => v.z), .001f, footprint.name);
            foreach (var vertex in vertices)
            {
                Assert.That(vertex.y, Is.EqualTo(min.y).Within(.001f), footprint.name);
                Assert.IsTrue(Mathf.Abs(vertex.x - min.x) < .001f || Mathf.Abs(vertex.x - max.x) < .001f, footprint.name);
                Assert.IsTrue(Mathf.Abs(vertex.z - min.z) < .001f || Mathf.Abs(vertex.z - max.z) < .001f, footprint.name);
            }
        }
    }
}
#endif
