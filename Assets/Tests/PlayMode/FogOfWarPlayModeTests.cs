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
