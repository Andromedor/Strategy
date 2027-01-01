using System;
using System.Collections.Generic;
using Strategy.Data;
using Strategy.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>Оновлення лише командної частини HUD, без перебудови карт або решти сцени.</summary>
public static class RtsHudCategorySetup
{
    private const string CardPrefab = "Assets/Prefabs/UI/ProductionButtonPrefab.prefab";
    private const string Template = "Assets/Scenes/mainScene.unity";

    [MenuItem("Tools/RTS/UI/Compact command categories")]
    public static void ApplyProject()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode.");
        var original = EditorSceneManager.GetSceneManagerSetup();
        var paths = new HashSet<string>();
        foreach (var scene in EditorBuildSettings.scenes)
            if (scene.enabled && scene.path.Contains("Battlefield_")) paths.Add(scene.path);
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Template)) paths.Add(Template);

        UpdateProductionCard();
        int changed = 0;
        try
        {
            foreach (string path in paths)
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                var layout = Object.FindAnyObjectByType<RtsHudResponsiveLayout>(FindObjectsInactive.Include);
                if (!layout) throw new InvalidOperationException($"Missing HUD layout in {path}.");
                var deck = new SerializedObject(layout).FindProperty("_commandDeck").objectReferenceValue as RectTransform;
                if (!deck) throw new InvalidOperationException($"Missing command deck in {path}.");
                ApplyToDeck(deck);
                layout.ApplyLayout();
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene))
                    throw new InvalidOperationException($"Could not save HUD in {path}.");
                changed++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"STRATEGY_COMPACT_HUD_OK scenes={changed}");
        }
        finally
        {
            // Batch mode can start without any loaded or active scene.
            if (original != null && Array.Exists(original, scene => scene.isLoaded && scene.isActive) &&
                Array.TrueForAll(original, scene => !string.IsNullOrEmpty(scene.path)))
                EditorSceneManager.RestoreSceneManagerSetup(original);
        }
    }

    internal static void ApplyToDeck(RectTransform deck)
    {
        var tabs = deck.Find("CommandTabs");
        var build = tabs.Find("BuildTab");
        var units = tabs.Find("UnitsTab");
        var outpost = tabs.Find("OutpostTab");
        var defense = tabs.Find("DefenseTab") ?? CloneTab(build, "DefenseTab");
        var infantry = tabs.Find("InfantryTab") ?? CloneTab(units, "InfantryTab");
        var registry = AssetDatabase.LoadAssetAtPath<GameAssetRegistry>("Assets/Resources/GameAssetRegistry.asset");
        ConfigureTab(build, "Споруди", PanelType.Construction, RtsCommandConsoleKit.GetSprite("IconConstruction"), 0);
        ConfigureTab(defense, "Оборона", PanelType.Defense, RtsCommandConsoleKit.GetSprite("IconCover"), 1);
        ConfigureTab(infantry, "Піхота", PanelType.Barracks, RtsCommandConsoleKit.GetSprite("IconSquad"), 2);
        var vehicle = registry ? registry.GetProductionItem("medium_tank_production") : null;
        ConfigureTab(units, "Техніка", PanelType.Factory, vehicle ? vehicle.Icon : null, 3);
        ConfigureTab(outpost, "Аванпост", PanelType.Outpost, RtsCommandConsoleKit.GetSprite("IconMap"), 4);

        var commandContent = deck.Find("CommandContent");
        var outpostPanel = commandContent.Find("OutpostPanel");
        Place((RectTransform)outpostPanel.Find("OutpostInfo"), -4, 240, 50);
        Place((RectTransform)outpostPanel.Find("OutpostResources"), -56, 240, 24);
        Place((RectTransform)outpostPanel.Find("UpgradeButton"), -86, 240, 42);
        var manager = deck.GetComponentInParent<UIManager>(true);
        if (!manager) manager = Object.FindAnyObjectByType<UIManager>(FindObjectsInactive.Include);
        if (manager == null) throw new InvalidOperationException("Missing UIManager.");
        var so = new SerializedObject(manager);
        var panels = so.FindProperty("_panels");
        SetPanel(panels, PanelType.Barracks, commandContent.Find("FactoryPanel").gameObject);
        SetPanel(panels, PanelType.Defense, commandContent.Find("ConstructionPanel").gameObject);
        so.ApplyModifiedPropertiesWithoutUndo();

        // Звільняємо центр для командної сітки; залишаємо всі дані про вибраний об'єкт.
        var info = deck.parent.Find("SelectionInfoPanel");
        if (info)
        {
            var stats = info.Find("SelectionStats") as RectTransform;
            if (stats)
            {
                stats.anchorMin = Vector2.zero; stats.anchorMax = Vector2.one;
                stats.offsetMin = new Vector2(12, 8); stats.offsetMax = new Vector2(-12, -66);
                var label = stats.GetComponent<TMP_Text>();
                label.enableAutoSizing = true; label.fontSizeMin = 11; label.fontSizeMax = 16;
            }
            var title = info.Find("SelectionTitle")?.GetComponent<TMP_Text>();
            if (title) { title.enableAutoSizing = true; title.fontSizeMin = 16; title.fontSizeMax = 24; }
            var groups = deck.parent.Find("ControlGroupBar");
            if (groups)
            {
                foreach (Transform slot in groups)
                {
                    var key = slot.Find("KeyBadge") as RectTransform;
                    var count = slot.Find("CountBadge") as RectTransform;
                    if (key) { key.sizeDelta = new Vector2(13, 13); key.anchoredPosition = new Vector2(2,2); }
                    if (count)
                    {
                        count.sizeDelta = new Vector2(16, 13);
                        count.anchoredPosition = new Vector2(-2,2);
                        var amount = count.GetComponentInChildren<TMP_Text>(true);
                        if (amount)
                        {
                            amount.enableAutoSizing = true;
                            amount.fontSizeMin = 7;
                            amount.fontSizeMax = 11;
                            amount.textWrappingMode = TextWrappingModes.NoWrap;
                        }
                    }
                    var frame = slot.Find("IconFrame") as RectTransform;
                    if (frame) { frame.sizeDelta = new Vector2(26, 19); frame.anchoredPosition = new Vector2(0,5); }
                }
            }
        }
    }

    private static Transform CloneTab(Transform source, string name)
    {
        if (!source) throw new InvalidOperationException("Base tab missing.");
        var clone = Object.Instantiate(source.gameObject, source.parent, false);
        clone.name = name;
        return clone.transform;
    }

    private static void ConfigureTab(Transform tab, string label, PanelType type, Sprite iconSprite, int index)
    {
        tab.SetSiblingIndex(index);
        var serialized = new SerializedObject(tab.GetComponent<HudPanelButton>());
        serialized.FindProperty("_targetPanel").intValue = (int)type;
        serialized.FindProperty("_requiresConstructionCenter").boolValue = false;
        serialized.FindProperty("_requiresFactory").boolValue = false;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        var element = tab.GetComponent<LayoutElement>();
        element.minWidth = 0; element.preferredWidth = 1; element.flexibleWidth = 1;
        var labelText = tab.GetComponentInChildren<TMP_Text>(true);
        labelText.text = label;
        labelText.enableAutoSizing = true;
        labelText.fontSizeMin = 10; labelText.fontSizeMax = 20;
        labelText.rectTransform.anchorMin = new Vector2(.17f,0);
        labelText.rectTransform.anchorMax = Vector2.one;
        labelText.rectTransform.offsetMin = new Vector2(3,2);
        labelText.rectTransform.offsetMax = new Vector2(-3,-2);

        var icon = tab.Find("CategoryIcon")?.GetComponent<Image>();
        if (!icon)
        {
            icon = new GameObject("CategoryIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
            icon.transform.SetParent(tab, false);
        }
        icon.sprite = iconSprite;
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        icon.enabled = iconSprite != null;
        icon.rectTransform.anchorMin = new Vector2(0,.18f);
        icon.rectTransform.anchorMax = new Vector2(.18f,.82f);
        icon.rectTransform.offsetMin = new Vector2(4,0);
        icon.rectTransform.offsetMax = Vector2.zero;
    }

    private static void SetPanel(SerializedProperty panels, PanelType type, GameObject target)
    {
        int index = panels.arraySize;
        for (int i = 0; i < panels.arraySize; i++)
            if (panels.GetArrayElementAtIndex(i).FindPropertyRelative("_type").intValue == (int)type)
            { index = i; break; }
        if (index == panels.arraySize) panels.arraySize++;
        var entry = panels.GetArrayElementAtIndex(index);
        entry.FindPropertyRelative("_type").intValue = (int)type;
        entry.FindPropertyRelative("_panelObject").objectReferenceValue = target;
    }

    internal static void UpdateProductionCard()
    {
        var root = PrefabUtility.LoadPrefabContents(CardPrefab);
        try
        {
            root.GetComponent<RectTransform>().sizeDelta = new Vector2(116,136);
            Place(root.transform.Find("Icon") as RectTransform, -5, 88, 44);
            Place(root.transform.Find("FallbackIcon") as RectTransform, -5, 88, 44);
            var name = root.transform.Find("NameText").GetComponent<TMP_Text>();
            Place(name.rectTransform, -52, 106, 33);
            name.enableAutoSizing = true; name.fontSizeMin = 10; name.fontSizeMax = 16;
            var status = root.transform.Find("AvailabilityText")?.GetComponent<TMP_Text>();
            if (!status)
            {
                status = Object.Instantiate(name.gameObject, root.transform, false).GetComponent<TMP_Text>();
                status.name = "AvailabilityText";
            }
            status.text = "";
            status.color = new Color(.9f,.75f,.54f);
            status.enableAutoSizing = true; status.fontSizeMin = 8; status.fontSizeMax = 12;
            status.raycastTarget = false;
            Place(status.rectTransform, -85, 108, 19);
            var so = new SerializedObject(root.GetComponent<ProductionButtonUI>());
            so.FindProperty("_availabilityText").objectReferenceValue = status;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, CardPrefab, out bool saved);
            if (!saved) throw new InvalidOperationException($"Could not save {CardPrefab}.");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void Place(RectTransform rect, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(.5f,1);
        rect.pivot = new Vector2(.5f,1);
        rect.anchoredPosition = new Vector2(0,y);
        rect.sizeDelta = new Vector2(width,height);
    }
}
