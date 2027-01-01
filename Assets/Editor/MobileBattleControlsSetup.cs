using System.IO;
using Strategy.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Strategy.Editor
{
    public static class MobileBattleControlsSetup
    {
        private const string Folder = "Assets/Prefabs/UI/Resources";
        private const string Path = Folder + "/MobileBattleControls.prefab";

        [MenuItem("Strategy/Setup/Mobile Battle Controls")]
        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder("Assets/Prefabs/UI", "Resources");
            var root = new GameObject("MobileBattleControls", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(MobileBattleControls));
            try
            {
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 150;
                var scaler = root.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1280, 720);
                scaler.matchWidthOrHeight = 1f;

                var view = new SerializedObject(root.GetComponent<MobileBattleControls>());
                void Bind(string key, Object value) => view.FindProperty(key).objectReferenceValue = value;
                var safe = Rect(root.transform, "Safe area");
                Bind("_safeRoot", safe);
                var row = Rect(safe, "Controls", 8, 346, 48);
                var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                layout.childAlignment = TextAnchor.MiddleCenter;
                layout.childForceExpandHeight = layout.childForceExpandWidth = false;
                layout.spacing = 8;

                Button Control(string key, string title, bool visible = true)
                {
                    var rect = Rect(row, title);
                    var sizing = rect.gameObject.AddComponent<LayoutElement>();
                    sizing.preferredWidth = 110;
                    sizing.preferredHeight = 48;
                    var image = rect.gameObject.AddComponent<Image>();
                    image.color = new Color(.08f, .17f, .23f, .97f);
                    var button = rect.gameObject.AddComponent<Button>();
                    button.targetGraphic = image;
                    button.navigation = new Navigation { mode = Navigation.Mode.None };
                    Label(rect, title, 19);
                    Bind(key, button);
                    rect.gameObject.SetActive(visible);
                    return button;
                }

                Control("_clear", "Deselect");
                var box = Control("_box", "Box select");
                var active = Rect(box.transform, "Active");
                active.anchorMax = Vector2.right;
                active.sizeDelta = new Vector2(0, 4);
                active.pivot = new Vector2(.5f, 0);
                var indicator = active.gameObject.AddComponent<Image>();
                indicator.color = new Color(.25f, .95f, .78f);
                indicator.raycastTarget = false;
                Bind("_boxActive", active.gameObject);
                active.gameObject.SetActive(false);
                Control("_rotate", "Rotate", false);
                Control("_cancel", "Cancel", false);
                Control("_menu", "Menu");

                var hints = Rect(safe, "Touch help", 61, 408, 28);
                var panHint = Label(hints, "Tap to select or order   |   Drag to pan   |   Pinch to zoom", 15);
                var boxHint = Label(hints, "Drag a box over units   |   Tap Box select to pan", 15);
                panHint.name = "Pan hint";
                boxHint.name = "Box hint";
                Bind("_panHint", panHint);
                Bind("_boxHint", boxHint);
                boxHint.SetActive(false);
                view.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, Path, out bool saved);
                if (!saved) throw new IOException(Path);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static RectTransform Rect(Transform parent, string name, float top = 0, float width = 0, float height = 0)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            if (width > 0)
            {
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, 1);
                rect.sizeDelta = new Vector2(width, height);
                rect.anchoredPosition = Vector2.down * top;
            }
            else
            {
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
            }
            return rect;
        }

        private static GameObject Label(Transform parent, string title, float size)
        {
            var rect = Rect(parent, "Label");
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = TMP_Settings.defaultFontAsset;
            label.fontSize = size;
            label.text = title;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            return rect.gameObject;
        }
    }
}
