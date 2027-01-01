using System.IO;
using Strategy.Weather;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Strategy.Editor
{
    /// <summary>Один повторюваний крок налаштування графіки, без створення дублікатів профілю або SSAO.</summary>
    public static class GraphicsSetupEditor
    {
        private const string ProfilePath = "Assets/Art/Battlefield/Atmosphere.asset";
        private const string CookiePath = "Assets/Art/Battlefield/CloudShadowCookie.png";
        private const string TacticalDirectory = "Assets/Resources/Graphics";
        private const string TacticalMaterial = TacticalDirectory + "/TacticalMarker.mat";

        [MenuItem("Tools/SetupGraphics")]
        public static void Apply()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            ConfigureTacticalMaterial();
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (!profile) throw new System.InvalidOperationException("Missing battlefield atmosphere profile: " + ProfilePath);
            ConfigureAtmosphere(profile);
            ConfigureAmbientOcclusion();

            var cookie = EnsureCloudCookie();
            var original = EditorSceneManager.GetSceneManagerSetup();
            int count = 0;
            try
            {
                foreach (var entry in EditorBuildSettings.scenes)
                {
                    if (!entry.enabled || !(Path.GetFileNameWithoutExtension(entry.path).StartsWith("Battlefield_") ||
                        Path.GetFileNameWithoutExtension(entry.path) == "mainScene")) continue;
                    ApplyScene(entry.path, profile, cookie);
                    count++;
                }
                // Шаблон використовується для генерації карт, але не обов'язково входить до білду.
                const string template = "Assets/Scenes/mainScene.unity";
                bool templateApplied = System.Array.Exists(EditorBuildSettings.scenes, entry =>
                    entry.enabled && entry.path == template);
                if (!templateApplied && AssetDatabase.LoadAssetAtPath<SceneAsset>(template))
                {
                    ApplyScene(template, profile, cookie);
                    count++;
                }
            }
            finally
            {
                if (original.Length > 0 && System.Array.TrueForAll(original, item => !string.IsNullOrEmpty(item.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(original);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"STRATEGY_GRAPHICS_SETUP_OK scenes={count}");
        }

        private static void ApplyScene(string path, VolumeProfile profile, Texture cookie)
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var sunObject = GameObject.Find("Directional Light");
            var volumeObject = GameObject.Find("Global Volume");
            var camera = UnityEngine.Camera.main;
            if (!sunObject || !sunObject.TryGetComponent(out Light sun) || sun.type != LightType.Directional)
                throw new System.InvalidOperationException("Missing Directional Light in " + path);
            if (!volumeObject || !volumeObject.TryGetComponent(out Volume volume))
                throw new System.InvalidOperationException("Missing Global Volume in " + path);
            if (!camera) throw new System.InvalidOperationException("Missing MainCamera in " + path);

            ConfigureCloudShadow(sun, cookie);
            volume.sharedProfile = profile;
            volume.priority = 1;
            camera.allowHDR = true;
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android || EditorUserBuildSettings.activeBuildTarget == BuildTarget.iOS ? AntialiasingMode.None : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            data.requiresDepthTexture = true;
            data.volumeLayerMask |= 1 << volumeObject.layer;
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new System.InvalidOperationException("Failed to save " + path);
        }

        internal static void ConfigureAtmosphere(VolumeProfile profile)
        {
            T Override<T>() where T : VolumeComponent
            {
                if (profile.TryGet<T>(out var item)) return item;
                var added = profile.Add<T>(true);
                AssetDatabase.AddObjectToAsset(added, profile);
                return added;
            }
            var bloom = Override<Bloom>();
            bloom.active = true;
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(.3f);
            bloom.scatter.Override(.62f);
            // Плавний кінематографічний контраст, без втрати читабельності HUD.
            var tonemapping = Override<Tonemapping>();
            tonemapping.active = true;
            tonemapping.mode.Override(TonemappingMode.ACES);
            var vignette = Override<Vignette>();
            vignette.active = true;
            vignette.intensity.Override(.17f);
            foreach (var component in profile.components) EditorUtility.SetDirty(component);
            EditorUtility.SetDirty(profile);
        }

        private static void ConfigureAmbientOcclusion()
        {
            var desktop = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");
            if (!desktop) throw new System.InvalidOperationException("Missing PC_Renderer.asset");
            ScreenSpaceAmbientOcclusion ssao = null;
            foreach (var feature in desktop.rendererFeatures)
                if (feature is ScreenSpaceAmbientOcclusion existing) { ssao = existing; break; }
            if (!ssao)
            {
                ssao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
                ssao.name = "ScreenSpaceAmbientOcclusion";
                AssetDatabase.AddObjectToAsset(ssao, desktop);
                desktop.rendererFeatures.Add(ssao);
            }
            ssao.SetActive(true);
            var settings = new SerializedObject(ssao);
            settings.FindProperty("m_Settings.Intensity").floatValue = .4f;
            settings.FindProperty("m_Settings.DirectLightingStrength").floatValue = .25f;
            settings.FindProperty("m_Settings.Radius").floatValue = .3f;
            settings.ApplyModifiedPropertiesWithoutUndo();
            ssao.Create();
            EditorUtility.SetDirty(ssao);
            EditorUtility.SetDirty(desktop);
            // Mobile_Renderer залишаємо без SSAO; це окремий оптимізований профіль.
        }

        internal static void ConfigureCloudShadow(Light sun, Texture cookie = null)
        {
            if (!sun || sun.type != LightType.Directional) return;
            if (!cookie) cookie = EnsureCloudCookie();
            var drift = sun.GetComponent<CloudShadowDrift>();
            if (!drift) drift = sun.gameObject.AddComponent<CloudShadowDrift>();
            drift.Configure(cookie);
            EditorUtility.SetDirty(sun);
            EditorUtility.SetDirty(drift);
        }

        private static Texture2D EnsureCloudCookie()
        {
            var cookie = AssetDatabase.LoadAssetAtPath<Texture2D>(CookiePath);
            if (!cookie)
            {
                const int size = 256;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float v = (float)y / size;
                    float n = .57f * Noise(u, v, 4) + .27f * Noise(u, v, 8) +
                              .12f * Noise(u, v, 16) + .04f * Noise(u, v, 32);
                    float cloud = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.38f, .68f, n));
                    byte shade = (byte)Mathf.RoundToInt(Mathf.Lerp(1f, .73f, cloud) * 255f);
                    pixels[y * size + x] = new Color32(shade, shade, shade, 255);
                }
                texture.SetPixels32(pixels);
                texture.Apply();
                File.WriteAllBytes(CookiePath, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(CookiePath, ImportAssetOptions.ForceSynchronousImport);
            }
            var importer = (TextureImporter)AssetImporter.GetAtPath(CookiePath);
            if (importer != null && (importer.sRGBTexture || importer.wrapMode != TextureWrapMode.Repeat ||
                importer.mipmapEnabled || importer.textureCompression != TextureImporterCompression.Uncompressed ||
                importer.filterMode != FilterMode.Bilinear))
            {
                importer.sRGBTexture = false;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.filterMode = FilterMode.Bilinear;
                importer.SaveAndReimport();
            }
            var imported = AssetDatabase.LoadAssetAtPath<Texture2D>(CookiePath);
            if (!imported) throw new System.InvalidOperationException("Failed to import " + CookiePath);
            return imported;
        }

        private static float Noise(float u, float v, int period)
        {
            float x = u * period, y = v * period;
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = Mathf.SmoothStep(0, 1, x - ix), fy = Mathf.SmoothStep(0, 1, y - iy);
            float a = Mathf.Lerp(Hash(ix, iy, period), Hash(ix + 1, iy, period), fx);
            float b = Mathf.Lerp(Hash(ix, iy + 1, period), Hash(ix + 1, iy + 1, period), fx);
            return Mathf.Lerp(a, b, fy);
        }

        private static float Hash(int x, int y, int period)
        {
            // Періодичний детермінований шум: краї текстури стикуються при прокручуванні cookie.
            unchecked
            {
                uint h = (uint)(x % period) * 374761393u + (uint)(y % period) * 668265263u + (uint)period * 2246822519u;
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0x00ffffffu) / 16777215f;
            }
        }

        private static void ConfigureTacticalMaterial()
        {
            if (!AssetDatabase.IsValidFolder(TacticalDirectory))
                AssetDatabase.CreateFolder("Assets/Resources", "Graphics");
            var shader = Shader.Find("Strategy/TacticalMarker");
            if (!shader) throw new System.InvalidOperationException("Missing Strategy/TacticalMarker shader");
            var material = AssetDatabase.LoadAssetAtPath<Material>(TacticalMaterial);
            if (!material)
            {
                material = new Material(shader) { name = "TacticalMarker" };
                AssetDatabase.CreateAsset(material, TacticalMaterial);
            }
            material.shader = shader;
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Dashed", 0f);
            EditorUtility.SetDirty(material);
        }
    }
}
