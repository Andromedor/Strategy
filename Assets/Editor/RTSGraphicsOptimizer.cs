using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Strategy.Data;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Налаштовує тільки матеріали і локальні ефекти ігрових префабів та профілі URP.</summary>
public static class RTSGraphicsOptimizer
{
    private const int LocalParticleLimit = 50;
    private const string PcProfile = "Assets/Settings/PC_RPAsset.asset";
    private const string MobileProfile = "Assets/Settings/Mobile_RPAsset.asset";

    [MenuItem("Tools/OptimizeMaterialsForRTS")]
    public static void Apply()
    {
        var geometry = new HashSet<string>(StringComparer.Ordinal);
        foreach (var guid in AssetDatabase.FindAssets("t:UnitData"))
            AddPrefab(geometry, AssetDatabase.LoadAssetAtPath<UnitData>(AssetDatabase.GUIDToAssetPath(guid))?.Prefab);
        foreach (var guid in AssetDatabase.FindAssets("t:BuildingData"))
            AddPrefab(geometry, AssetDatabase.LoadAssetAtPath<BuildingData>(AssetDatabase.GUIDToAssetPath(guid))?.Prefab);
        AddPrefabs(geometry, new[] { "Assets/Prefabs/Battlefield", "Assets/SimpleNaturePack" });

        // Скануємо матеріали геометрії, а не UI, прозорі шлейфи чи частинки.
        var materials = new HashSet<Material>();
        foreach (var path in geometry)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab) continue;
            foreach (var renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
                foreach (var mat in renderer.sharedMaterials)
                    if (mat) materials.Add(mat);
        }

        int enabled = 0, already = 0, excluded = 0;
        var customShaderSources = new Dictionary<Shader, bool>();
        foreach (var mat in materials)
        {
            string path = AssetDatabase.GetAssetPath(mat);
            if (!path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase) ||
                !AssetDatabase.IsOpenForEdit(mat) ||
                mat.renderQueue >= (int)RenderQueue.Transparent ||
                (mat.HasProperty("_Surface") && mat.GetFloat("_Surface") >= 1f) ||
                !SupportsInstancing(mat.shader, customShaderSources))
            {
                excluded++;
                continue;
            }

            if (mat.enableInstancing)
            {
                already++;
                continue;
            }

            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            enabled++;
        }

        // Локальні префаби обмежуємо. Спільні VFX-пули обслуговують весь бій;
        // їх загальний бюджет налаштовується окремо, а не стискається до 50.
        var particlePrefabs = new HashSet<string>(geometry, StringComparer.Ordinal);
        AddPrefabs(particlePrefabs, new[] { "Assets/Prefabs", "Assets/Resources", "Assets/Art" });
        int scanned = 0, prefabChanged = 0, particleChanged = 0;
        foreach (var path in particlePrefabs)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!asset || PrefabUtility.GetPrefabAssetType(asset) == PrefabAssetType.Model ||
                !path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) ||
                !AssetDatabase.IsOpenForEdit(asset))
                continue;

            var localSystems = asset.GetComponentsInChildren<ParticleSystem>(true);
            if (localSystems.Length == 0) continue;
            scanned++;
            if (!Array.Exists(localSystems, NeedsParticleTuning)) continue;

            GameObject contents = PrefabUtility.LoadPrefabContents(path);
            try
            {
                int changed = 0;
                foreach (var particle in contents.GetComponentsInChildren<ParticleSystem>(true))
                {
                    if (!NeedsParticleTuning(particle)) continue;
                    var main = particle.main;
                    main.maxParticles = Mathf.Min(main.maxParticles, LocalParticleLimit);
                    if (main.loop && main.simulationSpace == ParticleSystemSimulationSpace.Local)
                        main.cullingMode = ParticleSystemCullingMode.Pause;
                    if (particle.TryGetComponent<ParticleSystemRenderer>(out var renderer))
                    {
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                        renderer.receiveShadows = false;
                        // Billboard вже є типовим дешевим рендером. Mesh, Stretch
                        // і спрямовані білборди не замінюємо, бо вони визначають форму VFX.
                    }
                    changed++;
                }
                if (changed > 0)
                {
                    if (!PrefabUtility.SaveAsPrefabAsset(contents, path))
                        throw new InvalidOperationException("Failed to save VFX prefab: " + path);
                    prefabChanged++;
                    particleChanged += changed;
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(contents); }
        }

        string opaqueConsumer = FindOpaqueTextureConsumer();
        int changedProfiles = 0;
        changedProfiles += TuneProfile(PcProfile, false, opaqueConsumer == null) ? 1 : 0;
        changedProfiles += TuneProfile(MobileProfile, true, opaqueConsumer == null) ? 1 : 0;
        AssetDatabase.SaveAssets();

        // Шейдерна перевірка — діагностична: MPB на бойових моделях
        // навмисно залишає GPU-instancing доступним для їх індивідуальних параметрів.
        AuditCustomShaders();
        Debug.Log($"STRATEGY_RTS_OPTIMIZATION_OK materials_scanned={materials.Count} " +
                  $"instancing_changed={enabled} instancing_already={already} materials_excluded={excluded} " +
                  $"particle_prefabs_scanned={scanned} particle_prefabs_changed={prefabChanged} " +
                  $"particle_systems_changed={particleChanged} urp_profiles_changed={changedProfiles} " +
                  $"opaque_texture={(opaqueConsumer == null ? "disabled (no project consumer)" : "preserved: " + opaqueConsumer)} " +
                  $"desktop_shadows=Balanced_2048_55m mobile_shadows=1024_45m local_particle_cap={LocalParticleLimit}; shared VFX budgets and purposeful mesh/stretch modes preserved. " +
                  "Atlas recommendation: pack same-blend smoke/dust frames into one shared flipbook; do not merge additive and alpha-blended layers.");
    }

    [MenuItem("Tools/RTS Desktop Shadows/Balanced (2048, 55 m)")]
    public static void ApplyBalancedDesktopShadows()
    {
        ApplyDesktopShadows(false);
    }

    [MenuItem("Tools/RTS Desktop Shadows/Ultra (4096, 75 m)")]
    public static void ApplyUltraDesktopShadows()
    {
        ApplyDesktopShadows(true);
    }

    private static void ApplyDesktopShadows(bool ultra)
    {
        bool changed = TuneProfile(PcProfile, false, FindOpaqueTextureConsumer() == null, ultra);
        AssetDatabase.SaveAssets();
        Debug.Log($"STRATEGY_RTS_DESKTOP_SHADOWS {(ultra ? "Ultra" : "Balanced")} " +
                  $"resolution={(ultra ? 4096 : 2048)} distance={(ultra ? 75 : 55)}m changed={changed}; mobile untouched.");
    }

    private static void AddPrefab(HashSet<string> paths, GameObject prefab)
    {
        if (!prefab) return;
        string path = AssetDatabase.GetAssetPath(prefab);
        if (!string.IsNullOrEmpty(path)) paths.Add(path);
    }

    private static void AddPrefabs(HashSet<string> paths, string[] folders)
    {
        foreach (string folder in folders)
        {
            if (!AssetDatabase.IsValidFolder(folder)) continue;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { folder }))
                paths.Add(AssetDatabase.GUIDToAssetPath(guid));
        }
    }

    private static bool SupportsInstancing(Shader shader, Dictionary<Shader, bool> cache)
    {
        if (!shader || (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null && !shader.isSupported)) return false;
        if (cache.TryGetValue(shader, out bool result)) return result;

        // Типові URP shaders мають інстанс-варіанти. У власних перевіряємо
        // і прагму, і ініціалізацію ID, а не вмикаємо прапорець наосліп.
        result = shader.name == "Universal Render Pipeline/Lit" ||
                 shader.name == "Universal Render Pipeline/Simple Lit" ||
                 shader.name == "Universal Render Pipeline/Baked Lit" ||
                 shader.name == "Universal Render Pipeline/Unlit";
        string path = AssetDatabase.GetAssetPath(shader);
        if (!result && path.EndsWith(".shader", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
        {
            string source = File.ReadAllText(path);
            result = source.Contains("#pragma multi_compile_instancing") &&
                     source.Contains("UNITY_SETUP_INSTANCE_ID");
        }
        cache[shader] = result;
        return result;
    }

    private static bool NeedsParticleTuning(ParticleSystem particle)
    {
        var main = particle.main;
        if (main.maxParticles > LocalParticleLimit ||
            (main.loop && main.simulationSpace == ParticleSystemSimulationSpace.Local &&
             main.cullingMode != ParticleSystemCullingMode.Pause))
            return true;
        return particle.TryGetComponent<ParticleSystemRenderer>(out var renderer) &&
               (renderer.shadowCastingMode != ShadowCastingMode.Off || renderer.receiveShadows);
    }

    private static string FindOpaqueTextureConsumer()
    {
        // Перевіряємо всі графічні ресурси та runtime C#; не шукаємо
        // у редакторському оптимізаторі, щоб його власні рядки не були збігом.
        foreach (string file in Directory.EnumerateFiles(Application.dataPath, "*.*", SearchOption.AllDirectories))
        {
            string ext = Path.GetExtension(file);
            bool shaderFile = ext == ".shader" || ext == ".hlsl" || ext == ".shadergraph";
            bool runtimeFile = ext == ".cs" && Path.GetFullPath(file).StartsWith(Path.GetFullPath(Path.Combine(Application.dataPath, "Scripts")) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase);
            if (!shaderFile && !runtimeFile) continue;

            string source = File.ReadAllText(file);
            if (source.Contains("_CameraOpaqueTexture") || source.Contains("DeclareOpaqueTexture") ||
                source.Contains("SampleSceneColor") || source.Contains("SceneColorNode") ||
                source.Contains("ScriptableRenderPassInput.Color") || source.Contains("requiresColorTexture"))
                return "Assets" + file.Substring(Application.dataPath.Length).Replace('\\', '/');
        }
        return null;
    }

    private static bool TuneProfile(string path, bool mobile, bool opaqueUnused, bool ultraDesktopShadows = false)
    {
        var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
        if (!asset) throw new InvalidOperationException("Missing URP profile: " + path);

        // Balanced PC shadows are the default; Ultra is explicit opt-in.
        // Keep the battery-friendly mobile profile unchanged.
        float distance = mobile ? 45f : (ultraDesktopShadows ? 75f : 55f);
        int resolution = mobile ? 1024 : (ultraDesktopShadows ? 4096 : 2048);
        int cascades = mobile ? 1 : 4;
        // В URP 17.7 сетери м'яких тіней внутрішні, використовуємо
        // серіалізовані поля профілю, не чіпаючи Renderer Features.
        var serialized = new SerializedObject(asset);
        var softEnabled = serialized.FindProperty("m_SoftShadowsSupported");
        var softQuality = serialized.FindProperty("m_SoftShadowQuality");
        int quality = (int)(mobile ? SoftShadowQuality.Low : SoftShadowQuality.High);
        bool changed = !asset.useSRPBatcher || !asset.supportsCameraDepthTexture ||
                       (opaqueUnused && asset.supportsCameraOpaqueTexture) ||
                       !Mathf.Approximately(asset.shadowDistance, distance) ||
                       asset.mainLightShadowmapResolution != resolution ||
                       asset.shadowCascadeCount != cascades ||
                       (softEnabled != null && softEnabled.boolValue == mobile) ||
                       (softQuality != null && softQuality.intValue != quality);
        if (!changed) return false;

        asset.useSRPBatcher = true;
        // Depth використовується водою, м'якими частинками і світловими променями.
        asset.supportsCameraDepthTexture = true;
        if (opaqueUnused) asset.supportsCameraOpaqueTexture = false;
        asset.shadowDistance = distance;
        asset.mainLightShadowmapResolution = resolution;
        asset.shadowCascadeCount = cascades;
        // Оновлюємо serialized view після зміни відкритих властивостей URP.
        serialized.Update();
        if (softEnabled != null) softEnabled.boolValue = !mobile;
        if (softQuality != null) softQuality.intValue = quality;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(asset);
        return true;
    }

    private static void AuditCustomShaders()
    {
        MethodInfo query = typeof(ShaderUtil).GetMethod("GetSRPBatcherCompatibilityCode",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null,
            new[] { typeof(Shader), typeof(int) }, null);
        int compatible = 0, incompatible = 0, unavailable = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Shader", new[] { "Assets/Art", "Assets/Resources" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            if (!shader || !shader.name.StartsWith("Strategy/", StringComparison.Ordinal)) continue;
            if (query == null)
            {
                unavailable++;
                continue;
            }
            try
            {
                int code = Convert.ToInt32(query.Invoke(null, new object[] { shader, 0 }));
                if (code == 0) compatible++;
                else
                {
                    incompatible++;
                    Debug.Log($"RTS SRP Batcher: {shader.name}, compatibility code {code} (check material uniforms or intended MPB/procedural path).", shader);
                }
            }
            catch (Exception)
            {
                unavailable++;
            }
        }
        Debug.Log($"RTS_SHADER_AUDIT compatible={compatible} other={incompatible} unavailable={unavailable}");
    }
}
