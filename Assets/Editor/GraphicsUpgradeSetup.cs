using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Strategy.Editor
{
    /// <summary>Застосовує графічні інструменти послідовно, без побудови карт з нуля.</summary>
    public static class GraphicsUpgradeSetup
    {
        [MenuItem("Tools/RTS Apply Graphics Upgrade")]
        public static void ApplyAll()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            int.TryParse(Environment.GetEnvironmentVariable("STRATEGY_GRAPHICS_START_STEP"), out int start);
            int index = 0;
            void Run(string title, Action apply) { if (index++ >= start) Step(title, apply); }
            var original = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                // Візуальний набір від окремого генератора, без залежності runtime від редактора.
                var art = typeof(GraphicsUpgradeSetup).Assembly.GetTypes().FirstOrDefault(t => t.Name == "SettlementArtBuilder");
                var build = art?.GetMethod("Build", BindingFlags.Public | BindingFlags.Static) ??
                    art?.GetMethod("BuildAll", BindingFlags.Public | BindingFlags.Static);
                if (build == null) throw new InvalidOperationException("SettlementArtBuilder.Build/BuildAll missing");
                Run("settlement art", () => build.Invoke(null, null));
                Run("field decals", FieldMarkSetup.Build);
                Run("terrain and roads", global::BattlefieldMapsBuilder.ApplyMilitaryTerrain);
                Run("settlement prefabs", BattlefieldSettlements.GenerateTestPrefabs);
                Run("existing neutral buildings", BattlefieldSettlements.ApplyExistingMaps);
                Run("lighting and tactical markers", GraphicsSetupEditor.Apply);
                Run("material and quality optimization", global::RTSGraphicsOptimizer.Apply);
                AssetDatabase.SaveAssets();
                if (Application.isBatchMode && string.IsNullOrEmpty(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path))
                    EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Single);
                Run("settlement generation validation", BattlefieldSettlements.ValidateEditorGeneration);
                Run("road network validation", RoadNetworkGeneratorWindow.ValidateRoadNetwork);
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    Run("settlement art gallery", SettlementArtGallery.Render);
                    Run("battlefield gallery", global::BattlefieldMapsBuilder.LandscapeGallery);
                }
                Debug.Log("STRATEGY_GRAPHICS_UPGRADE_OK");
            }
            finally
            {
                if (original.Length > 0 && original.All(s => !string.IsNullOrEmpty(s.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(original);
            }
        }

        [MenuItem("Tools/RTS Verify HQ Textures and Roads")]
        public static void ApplyHQAndVerify()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var original = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                if (Environment.GetEnvironmentVariable("STRATEGY_HQ_VERIFY_ONLY") != "1") global::HQTextureSetup.Apply();
                if (Application.isBatchMode && string.IsNullOrEmpty(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path))
                    EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Single);
                RoadNetworkGeneratorWindow.ValidateRoadNetwork();
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    SettlementArtGallery.Render();
                    global::BattlefieldMapsBuilder.LandscapeGallery();
                }
                Debug.Log("STRATEGY_HQ_AND_ROAD_VERIFICATION_OK");
            }
            finally
            {
                if (original.Length > 0 && original.All(s => !string.IsNullOrEmpty(s.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(original);
            }
        }
        [MenuItem("Tools/RTS Final Audit Setup")]
        public static void ValidateFinalAudit()
        {
            MobileBattleControlsSetup.Build();
            var original = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                if (Application.isBatchMode && string.IsNullOrEmpty(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path))
                    EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Single);
                BattlefieldSettlements.ValidateEditorGeneration();
                RoadNetworkGeneratorWindow.ValidateRoadNetwork();
                Debug.Log("STRATEGY_FINAL_AUDIT_SETUP_OK");
            }
            finally
            {
                if (original.Length > 0 && original.All(s => !string.IsNullOrEmpty(s.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(original);
            }
        }
        [MenuItem("Tools/RTS Apply Texture Quality Upgrade")]
        public static void ApplyTextureQualityUpgrade()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            try
            {
                global::HQTextureSetup.Apply();
                bool textureOnly = Environment.GetEnvironmentVariable("STRATEGY_TEXTURE_ONLY") == "1";
                if (!textureOnly)
                {
                    global::GameMenuSetupBuilder.ApplyGraphicsQualitySelector();
                    GraphicsSetupEditor.Apply();
                }
                int high = Array.IndexOf(QualitySettings.names, "High");
                if (high >= 0) QualitySettings.SetQualityLevel(high, true);
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    if (!textureOnly) SettlementArtGallery.Render();
                    global::BattlefieldMapsBuilder.LandscapeGallery();
                }
                Debug.Log("STRATEGY_TEXTURE_QUALITY_UPGRADE_OK");
            }
            finally
            {
                // Постійне правило проєкту: не залишати тимчасову сцену після автоматизації.
                EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Single);
            }
        }
        [MenuItem("Tools/RTS Render Quality Proof")]
        public static void RenderQualityProof()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            try
            {
                int high = Array.IndexOf(QualitySettings.names, "High");
                if (high >= 0) QualitySettings.SetQualityLevel(high, true);
                global::BattlefieldMapsBuilder.LandscapeGallery();
                Debug.Log("STRATEGY_QUALITY_PROOF_OK");
            }
            finally { EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Single); }
        }
        private static void Step(string title, Action apply)
        {
            Debug.Log("STRATEGY_GRAPHICS_STEP " + title);
            apply();
        }
    }
}