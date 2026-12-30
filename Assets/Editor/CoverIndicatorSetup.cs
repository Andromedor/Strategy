using System;
using System.IO;
using Strategy.Units;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Produces one reusable original sprite and wires it into the six infantry prefabs.
public static class CoverIndicatorSetup
{
    private const string IconPath = "Assets/Art/UI/CommandConsole/IconCover.png";
    private const string MaterialPath = "Assets/Art/UI/CommandConsole/CoverIndicator.mat";
    private static readonly string[] Units = { "Iris", "Orion", "Lyra", "Bastion", "Vega", "Atlas" };

    [MenuItem("Strategy/Setup/Infantry Cover Indicators")]
    public static void Apply()
    {
        Sprite sprite = EnsureSprite();
        if (!sprite) throw new InvalidOperationException("Cover shield sprite did not import.");
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (!material)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (!shader) throw new InvalidOperationException("URP sprite unlit shader is unavailable.");
            material = new Material(shader) { name = "CoverIndicator" };
            AssetDatabase.CreateAsset(material, MaterialPath);
        }
        foreach (string unit in Units)
        {
            using var scope = new PrefabUtility.EditPrefabContentsScope($"Assets/Prefabs/{unit}.prefab");
            var presenter = scope.prefabContentsRoot.GetComponentInChildren<UnitHealthBarPresenter>(true);
            if (!presenter) throw new InvalidOperationException($"{unit} has no health bar presenter.");
            var data = new SerializedObject(presenter);
            var anchor = (Transform)data.FindProperty("_barRoot").objectReferenceValue;
            if (!anchor || !anchor.parent) throw new InvalidOperationException($"{unit} has no health bar anchor.");
            var badge = anchor.parent.Find("CoverIndicator");
            if (!badge)
            {
                badge = new GameObject("CoverIndicator").transform;
                badge.SetParent(anchor.parent, false);
            }
            badge.gameObject.layer = LayerMask.NameToLayer("UI");
            badge.localPosition = anchor.localPosition + Vector3.up * .5f;
            badge.localRotation = Quaternion.identity;
            badge.localScale = Vector3.one;
            var renderer = badge.GetComponent<SpriteRenderer>();
            if (!renderer) renderer = badge.gameObject.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sharedMaterial = material;
            renderer.sortingOrder = 502;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.enabled = false;
            data.FindProperty("_coverIndicator").objectReferenceValue = renderer;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
        AssetDatabase.SaveAssets();
        ExcludeFromMinimap();
        Validate();
        Debug.Log("Infantry cover indicators authored for six prefabs.");
    }

    private static void ExcludeFromMinimap()
    {
        int uiLayer = LayerMask.NameToLayer("UI");
        if (uiLayer < 0) throw new InvalidOperationException("UI layer not found.");
        foreach (string map in new[] { "FrontierJunction", "IronBasin", "MechanicsRange", "MeridianExpanse" })
        {
            string path = $"Assets/Scenes/Battlefield_{map}.unity";
            Scene scene = SceneManager.GetSceneByPath(path);
            bool alreadyLoaded = scene.IsValid() && scene.isLoaded;
            if (!alreadyLoaded) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                if (scene.isDirty) throw new InvalidOperationException($"Save {scene.name} before updating the minimap mask.");
                bool found = false, changed = false;
                foreach (var root in scene.GetRootGameObjects())
                foreach (var camera in root.GetComponentsInChildren<UnityEngine.Camera>(true))
                {
                    if (camera.name != "MinimapCamera") continue;
                    found = true;
                    int mask = camera.cullingMask & ~(1 << uiLayer);
                    if (camera.cullingMask == mask) continue;
                    camera.cullingMask = mask;
                    changed = true;
                }
                if (!found) throw new InvalidOperationException($"Minimap camera not found in {map}.");
                if (changed)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                }
            }
            finally { if (!alreadyLoaded) EditorSceneManager.CloseScene(scene, true); }
        }
    }

    private static void Validate()
    {
        foreach (string unit in Units)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{unit}.prefab");
            if (!prefab) throw new InvalidOperationException($"Missing infantry prefab: {unit}.");
            var presenter = prefab.GetComponentInChildren<UnitHealthBarPresenter>(true);
            if (!presenter) throw new InvalidOperationException($"Missing health bar presenter: {unit}.");
            var data = new SerializedObject(presenter);
            var renderer = (SpriteRenderer)data.FindProperty("_coverIndicator").objectReferenceValue;
            var anchor = (Transform)data.FindProperty("_barRoot").objectReferenceValue;
            if (!anchor || !renderer || !renderer.sprite || !renderer.sharedMaterial || renderer.enabled ||
                renderer.transform.parent != anchor.parent)
                throw new InvalidOperationException($"Invalid cover indicator on {unit}.");
        }
    }
    private static Sprite EnsureSprite()
    {
        if (!File.Exists(IconPath))
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            try
            {
                // Shield silhouette, dark rim, and bright center. The runtime tint distinguishes cover grades.
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float opacity = 0, bright = 0;
                    for (int sy = 0; sy < 4; sy++)
                    for (int sx = 0; sx < 4; sx++)
                    {
                        float u = x + (sx + .5f) / 4f - size * .5f;
                        float v = y + (sy + .5f) / 4f;
                        bool outer = v >= 5f && v <= 58f && Mathf.Abs(u) <= Mathf.Min(23f, (v - 5f) * 1.05f);
                        if (!outer) continue;
                        opacity++;
                        bool inner = v >= 12f && v <= 53f && Mathf.Abs(u) <= Mathf.Min(18f, (v - 12f) * 1.05f);
                        bright += inner ? 1f : .04f;
                    }
                    float shade = opacity > 0f ? bright / opacity : 0f;
                    texture.SetPixel(x, y, new Color(shade, shade, shade, opacity / 16f));
                }
                texture.Apply();
                File.WriteAllBytes(IconPath, texture.EncodeToPNG());
            }
            finally { Object.DestroyImmediate(texture); }
        }
        AssetDatabase.ImportAsset(IconPath, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(IconPath);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 128;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(IconPath);
    }
}