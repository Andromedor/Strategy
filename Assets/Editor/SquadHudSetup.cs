using System;
using Strategy.AI;
using Strategy.Buildings;
using Strategy.Core;
using Strategy.Data;
using Strategy.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static partial class SquadSetup
{
    public static void Hud()
    {
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
            AssetDatabase.GUIDToAssetPath("38fc5a74a5afa2d4aa89aa1085d4b9ba"));
        RectTransform Rect(Transform parent, string name, float x, float y, float width, float height)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.gameObject.layer = LayerMask.NameToLayer("UI");
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new(x, -y);
            rect.sizeDelta = new(width, height);
            return rect;
        }
        TMP_Text Text(Transform parent, string name, float x, float y, float w, float h, float size, Color color)
        {
            var label = Rect(parent, name, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            label.raycastTarget = false;
            label.font = font;
            label.fontSize = size;
            label.enableAutoSizing = true;
            label.fontSizeMin = 11;
            label.fontSizeMax = size;
            label.color = color;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.text = "";
            return label;
        }

        var root = Rect(null, "SquadOrders", 0, 0, 420, 276);
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(1, 0);
        root.anchoredPosition = new Vector2(-28, 340);
        try
        {
            var view = root.gameObject.AddComponent<SquadPanelUI>();
            var panel = Rect(root, "Panel", 0, 0, 420, 276);
            view.Panel = panel.gameObject;
            view.Panel.AddComponent<Image>().color = new Color(.035f,.075f,.115f,.96f);
            var accent = new Color(.35f,.92f,.88f);
            Rect(panel, "Edge", 0, 0, 420, 3).gameObject.AddComponent<Image>().color = accent;
            view.Title = Text(panel, "Title", 16, 10, 390, 30, 23, Color.white);
            view.Title.fontStyle = FontStyles.Bold;
            view.Status = Text(panel, "Status", 16, 41, 390, 22, 16, accent);
            view.Detail = Text(panel, "Detail", 16, 65, 390, 22, 16, new Color(.8f,.86f,.92f));
            view.ResearchHint = Text(panel, "ResearchHint", 16, 211, 390, 54, 16, new Color(.8f,.86f,.92f));
            view.ResearchHint.gameObject.SetActive(false);
            view.Actions = new Button[9];
            view.Labels = new TMP_Text[9];
            for (int i = 0; i < 9; i++)
            {
                var button = Rect(panel, "Action " + i, 14 + i % 3 * 133, 98 + i / 3 * 56, 126, 50);
                var image = button.gameObject.AddComponent<Image>();
                image.color = new Color(.15f,.34f,.47f);
                var action = button.gameObject.AddComponent<Button>();
                action.targetGraphic = image;
                var colors = action.colors;
                colors.highlightedColor = new Color(.68f, 1, 1);
                colors.disabledColor = new Color(.48f,.56f,.65f);
                action.colors = colors;
                view.Actions[i] = action;
                view.Labels[i] = Text(button, "Label", 4, 1, 118, 48, 16, Color.white);
                view.Labels[i].alignment = TextAlignmentOptions.Center;
            }
            view.Panel.SetActive(false);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root.gameObject, "Assets/Prefabs/UI/SquadOrders.prefab");
            foreach (string path in new[] { Registry, "Assets/Resources/GameAssetRegistry.asset" })
            {
                var registry = AssetDatabase.LoadAssetAtPath<GameAssetRegistry>(path);
                Reference(registry, "_squadPanel", prefab.GetComponent<SquadPanelUI>());
                AssetDatabase.SaveAssetIfDirty(registry);
            }
        }
        finally { Object.DestroyImmediate(root.gameObject); }
        Validate();
    }

    public static void Validate()
    {
        var registry = Resources.Load<GameAssetRegistry>("GameAssetRegistry");
        if (!registry.SquadPanel || !registry.SquadPanel.Title.font) throw new InvalidOperationException("HUD");
        foreach (string id in new[] { "ResearchCenter", "MedicalCenter" })
        {
            var data = registry.GetBuilding(id);
            if (!data.Icon || !data.Prefab.GetComponent<SupportCenter>().Rules ||
                data.Prefab.GetComponent<BuildingGridOccupancy>().BuildingData != data ||
                !data.Prefab.GetComponent<BuildingHealthBarPresenter>() || data.Prefab.GetComponent<BuildingProduction>())
                throw new InvalidOperationException(id);
        }
        foreach (var scene in EditorBuildSettings.scenes)
        {
            if (!scene.enabled || scene.path.EndsWith("MainMenu.unity")) continue;
            EditorSceneManager.OpenScene(scene.path);
            int Count<T>() where T : Component => Object.FindObjectsByType<T>(FindObjectsInactive.Include).Length;
            Debug.Log($"SQUAD MAP {scene.path} HUD={Count<SelectionInfoPanelUI>()} construction={Count<ConstructionPanelUI>()} AI={Count<AiDirector>()} ticks={Count<GameTickRunner>()} outposts={Count<OutpostCaptureZone>()} save={Count<Strategy.Save.SaveGameManager>()}");
        }
    }
}
