#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Strategy.Tests
{
    public sealed class TacticalGraphicsPlayModeTests
    {
        private static Type RuntimeType(string shortName) =>
            Type.GetType("Strategy." + shortName + ", Assembly-CSharp", true);

        private static void Raise(string name, params object[] args) =>
            RuntimeType("Core.EventManager").GetMethod(name, BindingFlags.Public | BindingFlags.Static).Invoke(null, args);

        [UnityTest]
        public IEnumerator TacticalMarkersFollowGroundAndClearWhenOrdersCancel()
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var unit = new GameObject("Marker test local unit");
            var enemy = new GameObject("Marker test target");
            var otherEnemy = new GameObject("Marker test opportunistic target");
            var manager = new GameObject("Marker test manager");
            var fogObject = new GameObject("Marker test fog");
            var fogType = RuntimeType("Maps.FogOfWar");
            var activeFog = fogType.GetProperty("Active", BindingFlags.Public | BindingFlags.Static);
            var previousFog = activeFog.GetValue(null);
            var setter = activeFog.GetSetMethod(true);
            var localTeam = RuntimeType("Core.LocalPlayerContext").GetProperty("LocalTeam").GetValue(null);
            try
            {
                ground.layer = LayerMask.NameToLayer("Ground");
                ground.transform.localScale = new Vector3(38f, .2f, 38f);
                ground.transform.rotation = Quaternion.Euler(0, 0, 16);
                Physics.SyncTransforms();
                float Height(Vector3 p)
                {
                    Assert.IsTrue(Physics.Raycast(p + Vector3.up * 12f, Vector3.down, out var hit, 32f,
                        LayerMask.GetMask("Ground"), QueryTriggerInteraction.Ignore));
                    return hit.point.y;
                }

                unit.transform.position = new Vector3(0, Height(Vector3.zero), 0);
                enemy.transform.position = new Vector3(8, Height(Vector3.right * 8), 0);
                // Інші Play Mode тести можуть залишити активний туман реальної карти.
                // Тут свій контрольований Fog і видима ціль, окремо перевіряємо втрату видимості.
                setter.Invoke(null, new object[] { null });
                var fog = fogObject.AddComponent(fogType);
                fogType.GetMethod("Initialize").Invoke(fog, new object[] { new Bounds(Vector3.zero, new Vector3(40, 10, 40)), false });
                var cells = (bool[][])fogType.GetField("_visible", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fog);
                foreach (var sideCells in cells) Array.Clear(sideCells, 0, sideCells.Length);
                fogType.GetMethod("Reveal", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(fog, new object[] { localTeam, new Vector3(4f, 0f, 0f), 10f });
                var canSee = fogType.GetMethod("CanSee");
                Assert.IsTrue((bool)canSee.Invoke(null, new object[] { localTeam, enemy.transform.position }));
                unit.AddComponent(RuntimeType("Units.UnitSelectionState"));
                var arrowManager = manager.AddComponent(RuntimeType("Units.UnitCommandArrowManager"));
                Raise("RaiseUnitSelected", unit);
                var ring = unit.transform.Find("Tactical Selection Ring").GetComponent<LineRenderer>();
                Assert.IsTrue(ring.loop);
                Assert.AreEqual(32, ring.positionCount);
                for (int i = 0; i < ring.positionCount; i++)
                {
                    Vector3 point = ring.transform.TransformPoint(ring.GetPosition(i));
                    Assert.That(point.y - Height(point), Is.InRange(.02f, .15f));
                }

                Raise("RaiseUnitMoveCommand", unit, enemy.transform.position);
                var move = GameObject.Find("CommandLine_" + unit.name).GetComponent<LineRenderer>();
                Assert.Greater(move.positionCount, 2);
                Assert.AreEqual(LineTextureMode.Tile, move.textureMode);
                Assert.Greater(move.GetPosition(move.positionCount - 1).y - move.GetPosition(0).y, .5f);
                for (int i = 0; i < move.positionCount; i++)
                {
                    Vector3 p = move.GetPosition(i);
                    Assert.That(p.y - Height(p), Is.InRange(.03f, .15f));
                }
                // Координату висоти під туманом навмисно робимо відмінною від землі:
                // прямий індикатор не має видати її або приховані кути маршруту.
                Vector3 hiddenDestination = new Vector3(17f, 9f, 17f);
                Assert.IsFalse((bool)canSee.Invoke(null, new object[] { localTeam, hiddenDestination }));
                Raise("RaiseUnitMoveCommand", unit, hiddenDestination);
                var hiddenLine = GameObject.Find("CommandLine_" + unit.name).GetComponent<LineRenderer>();
                Assert.AreEqual(2, hiddenLine.positionCount);
                Assert.AreEqual(hiddenLine.GetPosition(0).y, hiddenLine.GetPosition(1).y, .001f);
                Assert.AreEqual(hiddenDestination.x, hiddenLine.GetPosition(1).x, .001f);
                Assert.AreEqual(hiddenDestination.z, hiddenLine.GetPosition(1).z, .001f);

                var combatType = RuntimeType("Units.UnitCombat");
                var actorCombat = unit.AddComponent(combatType);
                var relations = RuntimeType("Core.TeamRelations");
                var hostile = relations.GetMethod("AreHostile");
                object hostileTeam = Enum.GetValues(localTeam.GetType()).Cast<object>()
                    .First(side => (bool)hostile.Invoke(null, new[] { localTeam, side }));
                foreach (var target in new[] { enemy, otherEnemy })
                {
                    var team = target.AddComponent(RuntimeType("Units.TeamComponent"));
                    team.GetType().GetMethod("SetTeam").Invoke(team, new[] { hostileTeam });
                    target.AddComponent(combatType);
                }
                combatType.GetMethod("SetManualAttackTarget").Invoke(actorCombat, new object[] { enemy.transform });
                Assert.IsNotNull(GameObject.Find("CommandLine_" + unit.name));
                Vector3 visible = enemy.transform.position;
                enemy.transform.position = new Vector3(17f, 2f, 17f);
                Assert.IsFalse((bool)canSee.Invoke(null, new object[] { localTeam, enemy.transform.position }));
                // Other smoke tests can leave the real battlefield command manager active.
                // It subscribed to the same command event, so update every active instance.
                var update = arrowManager.GetType().GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
                foreach (var instance in Object.FindObjectsByType(arrowManager.GetType(), FindObjectsSortMode.None))
                    update.Invoke(instance, null);
                Assert.IsNull(GameObject.Find("CommandLine_" + unit.name));
                enemy.transform.position = visible;

                combatType.GetMethod("SetManualAttackTarget").Invoke(actorCombat, new object[] { enemy.transform });
                Assert.IsNotNull(GameObject.Find("CommandLine_" + unit.name));
                combatType.GetMethod("SetManualAttackTarget").Invoke(actorCombat, new object[] { null });
                Assert.IsNull(GameObject.Find("CommandLine_" + unit.name));

                // Справжні combat-компоненти: опортуністична стрільба не замінює наказ.
                otherEnemy.transform.position = visible + Vector3.forward;
                Raise("RaiseUnitMoveCommand", unit, hiddenDestination);
                Raise("RaiseUnitAttackTargetChanged", unit, enemy.transform);
                var commandLine = GameObject.Find("CommandLine_" + unit.name).GetComponent<LineRenderer>();
                Assert.AreEqual(hiddenDestination.x, commandLine.GetPosition(1).x, .001f);
                Assert.AreEqual(hiddenDestination.z, commandLine.GetPosition(1).z, .001f);

                combatType.GetMethod("SetManualAttackTarget").Invoke(actorCombat, new object[] { enemy.transform });
                commandLine = GameObject.Find("CommandLine_" + unit.name).GetComponent<LineRenderer>();
                Vector3 explicitEnd = commandLine.GetPosition(commandLine.positionCount - 1);
                Raise("RaiseUnitAttackTargetChanged", unit, otherEnemy.transform);
                Assert.AreEqual(explicitEnd, commandLine.GetPosition(commandLine.positionCount - 1));
                Raise("RaiseUnitDeselected", unit);
                Assert.IsFalse(ring.gameObject.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(manager);
                Object.DestroyImmediate(fogObject);
                setter.Invoke(null, new[] { previousFog });
                Object.DestroyImmediate(otherEnemy);
                Object.DestroyImmediate(enemy);
                Object.DestroyImmediate(unit);
                Object.DestroyImmediate(ground);
            }
            yield return null;
        }

        [Test]
        public void HighResolutionTexturesAreAssignedWithDesktopFiltering()
        {
            const string folder = "Assets/Art/Battlefield/HQTextures/";
            foreach (string name in new[] { "FrontierAlbedo", "FrontierMask", "FrontierNormal", "SettlementAlbedo", "SettlementMask", "SettlementNormal", "GroundColorAtlas" })
            {
                var path = folder + name + ".png";
                var asset = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                Assert.NotNull(asset, name);
                Assert.AreEqual(4096, asset.width, name);
                Assert.AreEqual(name == "GroundColorAtlas" ? 4096 : 2048, asset.height, name);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                Assert.IsTrue(importer.mipmapEnabled, name);
                Assert.AreEqual(16, importer.anisoLevel, name);
                Assert.AreEqual(1024, importer.GetPlatformTextureSettings("Android").maxTextureSize, name);
            }
            var photo = AssetDatabase.LoadAssetAtPath<Texture2D>(folder + "GroundColorAtlas.png");
            foreach (string map in new[] { "FrontierJunction", "IronBasin", "MeridianExpanse", "MechanicsRange" })
            {
                var ground = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Battlefield/Battlefield_" + map + "_Ground.mat");
                Assert.NotNull(ground, map);
                Assert.AreSame(photo, ground.GetTexture("_GroundColorAtlas"), map);
                Assert.Greater(ground.GetFloat("_PhotoDetail"), .5f, map);
            }
        }
        [Test]
        public void DesktopGraphicsProfilesRetainDepthAndSelectNonTemporalAA()
        {
            string[] names = { "Low", "Medium", "High", "Ultra" };
            string[] paths = { "PC_Low", "PC_Medium", "PC", "PC_Ultra" };
            float[] scales = { .9f, 1f, 1f, 1.15f };
            int[] shadowResolutions = { 1024, 2048, 2048, 4096 };
            var graphics = RuntimeType("Presentation.GraphicsQuality");
            var cameraDataType = Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime", true);
            int previous = QualitySettings.GetQualityLevel();
            var cameraObject = new GameObject("Graphics profile test camera");
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                var cameraData = cameraObject.AddComponent(cameraDataType);
                cameraDataType.GetProperty("renderPostProcessing").SetValue(cameraData, true);
                for (int i = 0; i < names.Length; i++)
                {
                    var asset = AssetDatabase.LoadMainAssetAtPath("Assets/Settings/" + paths[i] + "_RPAsset.asset");
                    Assert.NotNull(asset);
                    var profile = new SerializedObject(asset);
                    Assert.AreEqual(scales[i], profile.FindProperty("m_RenderScale").floatValue, .001f);
                    Assert.AreEqual(shadowResolutions[i], profile.FindProperty("m_MainLightShadowmapResolution").intValue);
                    Assert.IsTrue(profile.FindProperty("m_RequireDepthTexture").boolValue);
                    Assert.IsFalse(profile.FindProperty("m_RequireOpaqueTexture").boolValue);
                    Assert.IsTrue(profile.FindProperty("m_UseSRPBatcher").boolValue);
                    Assert.AreEqual(1, profile.FindProperty("m_ColorGradingMode").enumValueIndex);
                    Assert.IsTrue((bool)graphics.GetMethod("Select").Invoke(null, new object[] { names[i], false }));
                    graphics.GetMethod("ConfigureCamera").Invoke(null, new object[] { camera });
                    Assert.AreEqual(i == 0 ? "None" : "SubpixelMorphologicalAntiAliasing",
                        cameraDataType.GetProperty("antialiasing").GetValue(cameraData).ToString());
                }
                var mobile = new SerializedObject(AssetDatabase.LoadMainAssetAtPath("Assets/Settings/Mobile_RPAsset.asset"));
                Assert.AreEqual(.8f, mobile.FindProperty("m_RenderScale").floatValue, .001f);
                Assert.AreEqual(1024, mobile.FindProperty("m_MainLightShadowmapResolution").intValue);
            }
            finally
            {
                QualitySettings.SetQualityLevel(previous, true);
                graphics.GetMethod("ConfigureCamera").Invoke(null, new object[] { Camera.main });
                Object.DestroyImmediate(cameraObject);
            }
        }

        [UnityTest]
        public IEnumerator CloudCookieMovesWithoutChangingWeatherLightAndAtmosphereRetainsAces()
        {
            var profile = AssetDatabase.LoadAllAssetsAtPath("Assets/Art/Battlefield/Atmosphere.asset");
            var bloom = profile.First(asset => asset && asset.name == "Bloom");
            var bloomSettings = new SerializedObject(bloom);
            Assert.AreEqual(1.1f, bloomSettings.FindProperty("threshold.m_Value").floatValue, .001f);
            Assert.AreEqual(.3f, bloomSettings.FindProperty("intensity.m_Value").floatValue, .001f);
            var tonemapping = profile.First(asset => asset && asset.name == "Tonemapping");
            Assert.AreEqual(2, new SerializedObject(tonemapping).FindProperty("mode.m_Value").enumValueIndex);
            var vignette = profile.First(asset => asset && asset.name == "Vignette");
            Assert.AreEqual(.17f, new SerializedObject(vignette).FindProperty("intensity.m_Value").floatValue, .001f);

            var cookie = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Battlefield/CloudShadowCookie.png");
            Assert.IsNotNull(cookie);
            Assert.AreEqual(TextureWrapMode.Repeat, cookie.wrapMode);
            var sunObject = new GameObject("Cloud cookie test");
            float previousScale = Time.timeScale;
            try
            {
                Time.timeScale = 1f;
                var sun = sunObject.AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.intensity = .74f;
                sun.color = new Color(.5f, .7f, .9f);
                sun.shadowStrength = .56f;
                sun.cookie = cookie;
                sunObject.AddComponent(RuntimeType("Weather.CloudShadowDrift"));
                var data = sunObject.GetComponents<Component>().First(c => c.GetType().Name == "UniversalAdditionalLightData");
                PropertyInfo offset = data.GetType().GetProperty("lightCookieOffset");
                Vector2 before = (Vector2)offset.GetValue(data);
                yield return null;
                yield return null;
                Assert.AreNotEqual(before, (Vector2)offset.GetValue(data));
                Assert.AreSame(cookie, sun.cookie);
                Assert.AreEqual(.74f, sun.intensity, .001f);
                Assert.AreEqual(.56f, sun.shadowStrength, .001f);
                Assert.AreEqual(new Color(.5f, .7f, .9f), sun.color);
            }
            finally
            {
                Time.timeScale = previousScale;
                Object.DestroyImmediate(sunObject);
            }
        }
    }
}
#endif
