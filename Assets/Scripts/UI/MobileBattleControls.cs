using Strategy.Buildings;
using Strategy.Units;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Strategy.UI
{
    /// <summary>Додаткові команди, для яких на сенсорному екрані немає клавіш.</summary>
    public sealed class MobileBattleControls : MonoBehaviour
    {
        private BuildingPlacementManager _placement;
        private GameObject _rotate, _cancel, _clear, _hint;
        private InGamePauseMenuUI _pause;
        private RectTransform _safeRoot;
        private Rect _lastSafeArea;
        private Vector2Int _lastSize;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            if (!Application.isMobilePlatform) return;
            Application.targetFrameRate = 30;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            var units = FindFirstObjectByType<UnitCommandController>();
            if (!units || FindFirstObjectByType<MobileBattleControls>()) return;
            var root = new GameObject("Mobile battle controls", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(MobileBattleControls));
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 150;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 1f;
            root.GetComponent<MobileBattleControls>().Setup(units);
        }

        private void Setup(UnitCommandController units)
        {
            _placement = FindFirstObjectByType<BuildingPlacementManager>();
            _pause = FindFirstObjectByType<InGamePauseMenuUI>(FindObjectsInactive.Include);
            var safe = new GameObject("Safe area", typeof(RectTransform));
            _safeRoot = safe.GetComponent<RectTransform>();
            _safeRoot.SetParent(transform, false);
            var row = new GameObject("Controls", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            var rect = row.GetComponent<RectTransform>();
            rect.SetParent(_safeRoot, false);
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1f);
            rect.pivot = new Vector2(.5f, 1f);
            rect.anchoredPosition = new Vector2(0, -8);
            rect.sizeDelta = new Vector2(268, 42);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 6;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            layout.childAlignment = TextAnchor.MiddleCenter;
            _clear = AddButton(row.transform, "Clear", units.ClearSelection);
            _rotate = AddButton(row.transform, "Rotate", () => { if (_placement) _placement.RotateMobilePlacement(); });
            _cancel = AddButton(row.transform, "Cancel", () => { if (_placement) _placement.CancelMobilePlacement(); });
            AddButton(row.transform, "Menu", () => { if (_pause) _pause.ToggleMobileMenu(); });
            var hint = new GameObject("Touch help", typeof(RectTransform), typeof(TextMeshProUGUI));
            var hintRect = hint.GetComponent<RectTransform>();
            hintRect.SetParent(_safeRoot, false);
            hintRect.anchorMin = hintRect.anchorMax = new Vector2(.5f, 1f);
            hintRect.pivot = new Vector2(.5f, 1f);
            hintRect.anchoredPosition = new Vector2(0, -50);
            hintRect.sizeDelta = new Vector2(480, 30);
            var label = hint.GetComponent<TextMeshProUGUI>();
            label.text = "Tap: select | Hold: order | Drag: group | Two fingers: camera";
            label.alignment = TextAlignmentOptions.Center;
            label.fontSize = 15;
            label.color = Color.white;
            label.raycastTarget = false;
            _hint = hint;
            Update();
        }

        private static GameObject AddButton(Transform parent, string title, UnityEngine.Events.UnityAction action)
        {
            var go = new GameObject(title, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var layout = go.GetComponent<LayoutElement>();
            layout.preferredWidth = 82;
            layout.preferredHeight = 42;
            var image = go.GetComponent<Image>();
            image.color = new Color(.08f, .17f, .23f, .95f);
            var button = go.GetComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
            var child = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            var rect = child.GetComponent<RectTransform>();
            rect.SetParent(go.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var label = child.GetComponent<TextMeshProUGUI>();
            label.text = title;
            label.fontSize = 20;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;
            label.raycastTarget = false;
            return go;
        }

        private void Update()
        {
            if (!_safeRoot) return;
            var safe = Screen.safeArea;
            var size = new Vector2Int(Screen.width, Screen.height);
            if (_lastSafeArea != safe || _lastSize != size)
            {
                _lastSafeArea = safe;
                _lastSize = size;
                _safeRoot.anchorMin = new Vector2(safe.xMin / size.x, safe.yMin / size.y);
                _safeRoot.anchorMax = new Vector2(safe.xMax / size.x, safe.yMax / size.y);
                _safeRoot.offsetMin = _safeRoot.offsetMax = Vector2.zero;
            }
            bool canInteract = !InGamePauseMenuUI.IsOpen;
            bool placing = canInteract && BuildingPlacementManager.IsPlacing;
            bool selecting = canInteract && !placing;
            if (_rotate.activeSelf != placing) _rotate.SetActive(placing);
            if (_cancel.activeSelf != placing) _cancel.SetActive(placing);
            if (_clear.activeSelf != selecting) _clear.SetActive(selecting);
            if (_hint.activeSelf != selecting) _hint.SetActive(selecting);
        }
    }
}
