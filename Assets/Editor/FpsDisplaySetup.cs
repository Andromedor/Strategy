using System;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Strategy.UI;

public static class FpsDisplaySetup
{
    private const string MainMenu = "Assets/Scenes/MainMenu.unity";
    private const string Prefab = "Assets/Prefabs/UI/Resources/FPSDisplay.prefab";

    // Один пакет змін HUD, без повної повторної генерації карт чи меню.
    public static void ApplyHudUpdates()
    {
        Apply();
        RepairHudSetup.Apply();
        BattleDebugPanelRemoval.ApplyProject();
    }
    [MenuItem("Tools/RTS/Apply FPS Display")]
    public static void Apply()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play Mode first.");
        BuildPrefab();
        var scene = EditorSceneManager.OpenScene(MainMenu, OpenSceneMode.Single);
        RectTransform panel = null;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var rect in root.GetComponentsInChildren<RectTransform>(true))
                if (rect.name == "SettingsPanel") panel = rect;
        if (!panel) throw new InvalidOperationException("SettingsPanel missing.");
        var window = panel.Find("SettingsWindow") as RectTransform;
        if (!window) throw new InvalidOperationException("SettingsWindow missing.");
        AddSettingsButton(window);
        // Один додатковий рядок, центр і ширина залишаються незмінними.
        panel.anchorMin = new Vector2(panel.anchorMin.x, .12f);
        panel.anchorMax = new Vector2(panel.anchorMax.x, .80f);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("STRATEGY_FPS_SETUP_OK");
    }

    public static void AddSettingsButton(Transform window)
    {
        if (window.Find("FPSDisplayButton")) return;
        var source = window.Find("ApplyResolutionButton")?.GetComponent<Button>();
        if (!source) throw new InvalidOperationException("ApplyResolutionButton missing.");
        var button = UnityEngine.Object.Instantiate(source, window, false);
        button.name = "FPSDisplayButton";
        button.onClick = new Button.ButtonClickedEvent();
        button.interactable = true;
        var back = window.Find("BackFromSettingsButton");
        if (back) button.transform.SetSiblingIndex(back.GetSiblingIndex());
        var label = button.GetComponentInChildren<TMP_Text>(true);
        if (label) label.text = "Показ FPS: УВІМК.";
    }

    private static void BuildPrefab()
    {
        var root = new GameObject("FPSDisplay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(FpsDisplay));
        try
        {
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1;
            var safe = Rect(root.transform, "Safe area");
            safe.anchorMin = Vector2.zero; safe.anchorMax = Vector2.one;
            safe.offsetMin = safe.offsetMax = Vector2.zero;
            var box = Rect(safe, "FPS");
            box.anchorMin = box.anchorMax = box.pivot = Vector2.one;
            box.anchoredPosition = new Vector2(-12, -12);
            box.sizeDelta = new Vector2(112, 36);
            var background = box.gameObject.AddComponent<Image>();
            background.color = new Color(.03f, .06f, .08f, .52f);
            background.raycastTarget = false;
            var labelRect = Rect(box, "Value");
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(4, 2);
            labelRect.offsetMax = new Vector2(-4, -2);
            var label = labelRect.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = TMP_Settings.defaultFontAsset;
            label.fontSize = 22;
            label.enableAutoSizing = false;
            label.color = new Color(.93f, .97f, .98f);
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            label.text = "FPS --";
            var data = new SerializedObject(root.GetComponent<FpsDisplay>());
            data.FindProperty("_label").objectReferenceValue = label;
            data.FindProperty("_safeAnchor").objectReferenceValue = safe;
            data.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, Prefab, out bool saved);
            if (!saved) throw new InvalidOperationException("Cannot save FPSDisplay prefab.");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    private static RectTransform Rect(Transform parent, string name)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        return rect;
    }
}
