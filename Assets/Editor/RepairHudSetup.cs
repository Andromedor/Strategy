using Strategy.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class RepairHudSetup
{
    [MenuItem("Strategy/UI/Apply paid repair button")]
    public static void Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        int count = 0;
        foreach (var entry in EditorBuildSettings.scenes)
        {
            if (!entry.enabled || !entry.path.Contains("Battlefield_")) continue;
            Scene scene = EditorSceneManager.OpenScene(entry.path, OpenSceneMode.Single);
            foreach (var root in scene.GetRootGameObjects())
                foreach (var panel in root.GetComponentsInChildren<SelectionInfoPanelUI>(true))
                {
                    Attach(panel);
                    count++;
                }
            EditorSceneManager.SaveScene(scene);
        }
        EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Single);
        AssetDatabase.SaveAssets();
        Debug.Log("STRATEGY_REPAIR_HUD_OK " + count);
    }

    internal static void Attach(SelectionInfoPanelUI panel)
    {
        var serialized = new SerializedObject(panel);
        var stats = serialized.FindProperty("_statsText").objectReferenceValue as TMP_Text;
        var existing = panel.transform.Find("RepairButton");
        GameObject root = existing ? existing.gameObject :
            new GameObject("RepairButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        root.transform.SetParent(panel.transform, false);
        var rect = (RectTransform)root.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 0);
        rect.anchoredPosition = new Vector2(-8, 8);
        rect.sizeDelta = new Vector2(122, 38);
        var image = root.GetComponent<Image>();
        image.color = new Color(.14f, .27f, .37f, 1);
        var button = root.GetComponent<Button>();
        button.targetGraphic = image;
        var child = root.transform.Find("Label");
        var label = child ? child.GetComponent<TextMeshProUGUI>() :
            new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI))
                .GetComponent<TextMeshProUGUI>();
        label.transform.SetParent(root.transform, false);
        var labelRect = label.rectTransform;
        labelRect.anchorMin = Vector2.zero; labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(4, 2); labelRect.offsetMax = new Vector2(-4, -2);
        if (stats && stats.font) label.font = stats.font;
        label.color = Color.white;
        label.text = "Ремонт";
        label.fontSize = 15;
        label.enableAutoSizing = true;
        label.fontSizeMin = 10;
        label.fontSizeMax = 15;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        serialized.FindProperty("_repairButton").objectReferenceValue = button;
        serialized.FindProperty("_repairLabel").objectReferenceValue = label;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        root.SetActive(false);
        EditorUtility.SetDirty(panel);
    }
}