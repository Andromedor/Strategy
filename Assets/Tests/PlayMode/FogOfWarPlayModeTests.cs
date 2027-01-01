using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Strategy.Tests
{
    public class FogOfWarPlayModeTests
    {
        private static Type T(string name) => Type.GetType("Strategy." + name + ", Assembly-CSharp", true);
        private static object Team(string name) => Enum.Parse(T("Units.TeamType"), name);
        private static bool Vision(Type fog, string method, string team, Vector3 position) =>
            (bool)fog.GetMethod(method).Invoke(null, new[] { Team(team), (object)position });

        [Test]
        public void ExpandedFrontierRestoresExplorationAtOriginalWorldPosition()
        {
            var fogType = T("Maps.FogOfWar");
            var snapshotType = T("Maps.FogExplorationSnapshot");
            var saved = (IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(snapshotType));
            var entry = Activator.CreateInstance(snapshotType);
            var bits = new byte[(90 * 73 + 7) / 8];
            bits[0] = 1;
            snapshotType.GetField("team").SetValue(entry, Team("Player"));
            snapshotType.GetField("width").SetValue(entry, 90);
            snapshotType.GetField("height").SetValue(entry, 73);
            snapshotType.GetField("minX").SetValue(entry, -90f);
            snapshotType.GetField("minZ").SetValue(entry, -73f);
            snapshotType.GetField("sizeX").SetValue(entry, 180f);
            snapshotType.GetField("sizeZ").SetValue(entry, 146f);
            snapshotType.GetField("visited").SetValue(entry, Convert.ToBase64String(bits));
            saved.Add(entry);

            var root = new GameObject("Expanded map fog");
            try
            {
                var fog = root.AddComponent(fogType);
                fogType.GetMethod("Initialize").Invoke(fog, new object[] { new Bounds(Vector3.zero, new Vector3(252, 0, 204)), false });
                fogType.GetMethod("RestoreExplored").Invoke(fog, new object[] { saved });
                var original = new Vector3(-89f, 0f, -71.5f);
                Assert.IsTrue(Vision(fogType, "HasExplored", "Player", original));
                Assert.IsFalse(Vision(fogType, "CanSee", "Player", original));
                Assert.IsFalse(Vision(fogType, "HasExplored", "Enemy", original));
                Assert.IsFalse(Vision(fogType, "HasExplored", "Player", new Vector3(-125f, 0f, -101f)));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [UnityTest]
        public IEnumerator FogSharesAlliedVisionHidesEnemiesAndRestoresExploration()
        {
            var fogType = T("Maps.FogOfWar");
            var relations = T("Core.TeamRelations");
            var selector = T("AI.AiTargetSelector");
            var snapshotType = T("Maps.FogExplorationSnapshot");
            var listType = typeof(System.Collections.Generic.List<>).MakeGenericType(snapshotType);
            object saved = Activator.CreateInstance(listType);
            var origin = new Vector3(-32, 0, -32);
            var distant = new Vector3(32, 0, 32);
            var own = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var enemy = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var fogObject = new GameObject("Fog test");
            try
            {
                own.transform.position = origin;
                enemy.transform.position = distant;
                foreach (var entry in new[] { (obj: own, team: "Player"), (obj: enemy, team: "Enemy") })
                {
                    var tc = entry.obj.AddComponent(T("Units.TeamComponent"));
                    tc.GetType().GetMethod("SetTeam").Invoke(tc, new[] { Team(entry.team) });
                    entry.obj.AddComponent(T("Buildings.BuildingHealth"));
                }
                relations.GetMethod("SetAlliance").Invoke(null, new[] { Team("Player"), Team("Team3"), (object)true });
                var fog = fogObject.AddComponent(fogType);
                fogType.GetMethod("Initialize").Invoke(fog, new object[] { new Bounds(Vector3.zero, new Vector3(120,0,120)), true });
                Assert.That(Vision(fogType,"CanSee","Player",origin), Is.True);
                Assert.That(Vision(fogType,"CanSee","Team3",origin), Is.True);
                Assert.That(Vision(fogType,"CanSee","Enemy",origin), Is.False);
                Assert.That(Vision(fogType,"CanSee","Player",distant), Is.False);
                Assert.That(enemy.GetComponent<Renderer>().forceRenderingOff, Is.True);
                Assert.That(own.GetComponent<Renderer>().forceRenderingOff, Is.False);
                Assert.That(selector.GetMethod("FindBestBuildingTarget").Invoke(null,new[] { Team("Player"), (object)false }), Is.Null);
                own.transform.position = distant + Vector3.left * 4;
                fogType.GetMethod("Refresh").Invoke(fog,null);
                Assert.That(enemy.GetComponent<Renderer>().forceRenderingOff, Is.False);
                Assert.That(selector.GetMethod("FindBestBuildingTarget").Invoke(null,new[] { Team("Player"), (object)false }), Is.Not.Null);
                Assert.That(Vision(fogType,"CanSee","Player",origin), Is.False);
                Assert.That(Vision(fogType,"HasExplored","Player",origin), Is.True);
                fogType.GetMethod("CaptureExplored").Invoke(fog, new[] { saved });
                fogType.GetMethod("RestoreExplored").Invoke(fog, new object[] { null });
                Assert.That(Vision(fogType,"HasExplored","Player",origin), Is.False);
                fogType.GetMethod("RestoreExplored").Invoke(fog, new[] { saved });
                Assert.That(Vision(fogType,"HasExplored","Player",origin), Is.True);
                Assert.That(Vision(fogType,"CanSee","Player",origin), Is.False);
            }
            finally
            {
                Object.Destroy(fogObject);
                Object.Destroy(own);
                Object.Destroy(enemy);
                relations.GetMethod("SetAlliance").Invoke(null, new[] { Team("Player"), Team("Team3"), (object)false });
            }
            yield return null;
        }
    }
}
