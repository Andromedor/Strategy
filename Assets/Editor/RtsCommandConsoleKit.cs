using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Єдиний візуальний набір. Працює лише у редакторі, без перебудови ієрархії.
public static class RtsCommandConsoleKit
{
    private const string ArtFolder = "Assets/Art/UI/CommandConsole";
    private const string PrefabFolder = "Assets/Prefabs/UI";
    private static readonly string[] Frames = { "Window", "Panel", "Button", "Slot", "Badge", "Tooltip", "ProgressTrack", "ProgressFill" };
    private static readonly Color PrimaryText = new Color32(232, 244, 250, 255);
    private static readonly Color SecondaryText = new Color32(173, 199, 214, 255);

    [MenuItem("Tools/RTS/UI/Import Command Console Kit")]
    public static void Import()
    {
        foreach (string name in Frames)
            ConfigureSprite(name, true);
        foreach (string path in Directory.GetFiles(ArtFolder, "Icon*.png"))
            ConfigureSprite(Path.GetFileNameWithoutExtension(path), false);
    }

    public static Sprite GetSprite(string name)
    {
        return AssetDatabase.LoadAssetAtPath<Sprite>($"{ArtFolder}/{FileName(name)}.png");
    }

    private static string FileName(string name) => name == "Button" ? "CommandConsoleButton" : name;

    private static void ConfigureSprite(string name, bool sliced)
    {
        string path = $"{ArtFolder}/{FileName(name)}.png";
        if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            importer = AssetImporter.GetAtPath(path) as TextureImporter;
        }
        if (importer == null)
            throw new InvalidOperationException($"Missing UI texture: {path}");

        Vector4 border = sliced ? new Vector4(32, 32, 32, 32) : Vector4.zero;
        if (importer.textureType == TextureImporterType.Sprite && importer.spriteImportMode == SpriteImportMode.Single &&
            importer.spriteBorder == border && !importer.mipmapEnabled && importer.spritePixelsPerUnit == 100 &&
            importer.textureCompression == TextureImporterCompression.Uncompressed)
            return;

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spriteBorder = border;
        importer.spritePixelsPerUnit = 100;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
    }

    [MenuItem("Tools/RTS/UI/Apply Command Console to Open Scenes")]
    public static void ApplyOpenScenes()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play Mode before applying the UI theme.");
        Import();
        int changed = 0;
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (!scene.isLoaded || !scene.path.StartsWith("Assets/Scenes/", StringComparison.Ordinal))
                continue;
            int count = ApplyScene(scene, true);
            if (count > 0)
                EditorSceneManager.MarkSceneDirty(scene);
            changed += count;
        }
        Debug.Log($"Command Console: {changed} UI properties updated. Review and save the open scenes.");
    }

    // Застосовує тему до існуючих сцен і UI-prefab, не змінюючи посилання, команди чи gameplay.
    // Запускається явно; при незбережених сценах зупиняється.
    [MenuItem("Tools/RTS/UI/Apply Command Console to Project")]
    public static void ApplyProject()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play Mode before applying the UI theme.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
                throw new InvalidOperationException("Save or close dirty scenes before applying the UI theme.");

        Import();
        string backup = $"Temp/restore/command-console-{DateTime.Now:yyyyMMdd-HHmmss}";
        var prefabPaths = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { PrefabFolder }))
            prefabPaths.Add(AssetDatabase.GUIDToAssetPath(guid));

        var scenePaths = new List<string>();
        foreach (EditorBuildSettingsScene entry in EditorBuildSettings.scenes)
            if (entry.enabled && entry.path.StartsWith("Assets/Scenes/", StringComparison.Ordinal))
                scenePaths.Add(entry.path);

        foreach (string path in prefabPaths)
            Backup(path, backup);
        foreach (string path in scenePaths)
            Backup(path, backup);

        int changed = 0;
        foreach (string path in prefabPaths)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                int count = ApplyHierarchy(root, false);
                if (count > 0)
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                changed += count;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        SceneSetup[] setup = EditorSceneManager.GetSceneManagerSetup();
        try
        {
            foreach (string path in scenePaths)
            {
                Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                int count = ApplyScene(scene, false);
                if (count > 0 && !EditorSceneManager.SaveScene(scene))
                    throw new IOException($"Could not save {path}");
                changed += count;
            }
        }
        finally
        {
            if (setup.Length > 0)
                EditorSceneManager.RestoreSceneManagerSetup(setup);
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"Command Console: {changed} UI properties updated; previous prefabs and scenes backed up to {backup}.");
    }

    private static void Backup(string path, string folder)
    {
        string destination = Path.Combine(folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        File.Copy(path, destination, false);
        if (File.Exists(path + ".meta"))
            File.Copy(path + ".meta", destination + ".meta", false);
    }

    private static int ApplyScene(Scene scene, bool undo)
    {
        int changed = 0;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Canvas canvas in root.GetComponentsInChildren<Canvas>(true))
            {
                if (canvas.renderMode == RenderMode.WorldSpace || canvas.rootCanvas != canvas)
                    continue;
                changed += ApplyHierarchy(canvas.gameObject, undo);
            }
        }
        return changed;
    }

    private static int ApplyHierarchy(GameObject root, bool undo)
    {
        int changed = 0;
        foreach (VerticalLayoutGroup layout in root.GetComponentsInChildren<VerticalLayoutGroup>(true))
        {
            if (layout.name is not ("SettingsWindow" or "AiDebugPanel") || layout.childControlHeight)
                continue;
            Record(layout, undo);
            layout.childControlHeight = true;
            Dirty(layout);
            changed++;
        }
        foreach (Image image in root.GetComponentsInChildren<Image>(true))
        {
            string role = ResolveRole(image);
            if (role == null)
                continue;
            Sprite sprite = GetSprite(role);
            if (sprite == null)
                throw new InvalidOperationException($"Missing imported UI sprite: {role}");
            if (image.sprite != sprite || image.type != Image.Type.Sliced || image.color != Color.white)
            {
                Record(image, undo);
                image.sprite = sprite;
                image.type = Image.Type.Sliced;
                image.color = Color.white;
                Dirty(image);
                changed++;
            }

            if (role == "Button" && image.TryGetComponent(out Button button) && button.targetGraphic == image)
            {
                ColorBlock colors = button.colors;
                ColorBlock original = colors;
                colors.normalColor = new Color(0.88f, 0.92f, 0.96f, 1f);
                colors.highlightedColor = Color.white;
                colors.selectedColor = new Color(0.78f, 1f, 1f, 1f);
                colors.pressedColor = new Color(0.66f, 0.78f, 0.88f, 1f);
                colors.disabledColor = new Color(0.48f, 0.54f, 0.60f, 0.85f);
                colors.colorMultiplier = 1f;
                colors.fadeDuration = 0.12f;
                if (!colors.Equals(original))
                {
                    Record(button, undo);
                    button.colors = colors;
                    Dirty(button);
                    changed++;
                }
            }
        }

        foreach (TextMeshProUGUI label in root.GetComponentsInChildren<TextMeshProUGUI>(true))
        {
            // Лише старі темні кольори HUD, не семантичні кольори команд.
            Color old = label.color;
            Color next = old;
            if (Near(old, new Color(0.04f, 0.075f, 0.11f, 1f)))
                next = PrimaryText;
            else if (Near(old, new Color(0.22f, 0.34f, 0.44f, 1f)))
                next = SecondaryText;

            // У компактних кнопках текст не повинен виходити за межі.
            bool compact = label.GetComponentInParent<Button>(true) != null;
            bool needsOverflow = compact && label.overflowMode == TextOverflowModes.Overflow;
            if (next == old && !needsOverflow)
                continue;
            Record(label, undo);
            label.color = next;
            if (needsOverflow)
                label.overflowMode = TextOverflowModes.Ellipsis;
            Dirty(label);
            changed++;
        }
        return changed;
    }

    private static bool Near(Color a, Color b)
    {
        return Mathf.Abs(a.r - b.r) < 0.015f && Mathf.Abs(a.g - b.g) < 0.015f &&
               Mathf.Abs(a.b - b.b) < 0.015f && Mathf.Abs(a.a - b.a) < 0.015f;
    }

    private static string ResolveRole(Image image)
    {
        string name = image.name;
        string path = image.sprite != null ? AssetDatabase.GetAssetPath(image.sprite) : string.Empty;
        if (path.StartsWith(ArtFolder + "/", StringComparison.Ordinal))
            return null;

        // Не підмінюємо портрети, мінімапу, індикатори команди, предметні іконки.
        if (image.type == Image.Type.Filled || name == "Icon" || name == "MapPreview" ||
            name == "ActiveFrame" || name == "ProgressFill")
            return null;

        if (name is "BottomHud" or "PauseWindow" or "MatchResultPanel")
            return "Window";
        if (name is "MinimapSlot" or "SelectionInfoPanel" or "CommandDeck" or "SaveGameToast" ||
            (name == "Panel" && image.transform.parent != null && image.transform.parent.name == "SquadOrders"))
            return "Panel";
        if (name is "CountBadge" or "QueueBadge" or "KeyBadge")
            return "Badge";
        if (name.StartsWith("ControlGroup_", StringComparison.Ordinal) || name == "SelectionUnitCard")
            return "Slot";
        if (name == "ProductionButtonPrefab" || name == "ProductionButton")
            return "Button";
        if (image.TryGetComponent(out Button button) && button.targetGraphic == image &&
            image.GetComponentInChildren<TextMeshProUGUI>(true) != null)
            return "Button";
        if (path.EndsWith("/SF Window.psd", StringComparison.OrdinalIgnoreCase))
            return "Window";
        if (path.EndsWith("/SF Generic.psd", StringComparison.OrdinalIgnoreCase))
            return "Panel";
        if (path.EndsWith("/SF Button.psd", StringComparison.OrdinalIgnoreCase))
            return "Button";
        return null;
    }

    private static void Record(Object target, bool undo)
    {
        if (undo)
            Undo.RecordObject(target, "Apply Command Console theme");
    }

    private static void Dirty(Component component)
    {
        EditorUtility.SetDirty(component);
        if (PrefabUtility.IsPartOfPrefabInstance(component))
            PrefabUtility.RecordPrefabInstancePropertyModifications(component);
    }
}
