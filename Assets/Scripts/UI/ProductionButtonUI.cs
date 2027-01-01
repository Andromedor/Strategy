using System;
using Strategy.Data;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Strategy.UI
{
    /// <summary>
    /// Самодостатня кнопка черги виробництва, яка відображає іконку, назву, вартість та час будівництва юніта.
    /// Обробляє підсвічування за доступністю ресурсів, відображення підказки при наведенні курсору,
    /// та делегує кліки наданому ззовні зворотному виклику. Єдиний спільний оверлей підказки
    /// створюється ліниво при першому використанні.
    /// </summary>
    public class ProductionButtonUI : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerMoveHandler
    {
        private const float TooltipPadding = 12f;
        private static readonly Color ButtonFillColor = new Color(0.08f, 0.16f, 0.22f, 1f);
        private static readonly Color DisabledFillColor = new Color(0.15f, 0.19f, 0.23f, 1f);

        [SerializeField] private Image _icon;
        [SerializeField] private TMP_Text _fallbackText;
        [SerializeField] private TMP_Text _nameText;
        [SerializeField] private TMP_Text _costText;
        [SerializeField] private TMP_Text _timeText;
        [SerializeField] private Button _button;
        [SerializeField] private GameObject _queueBadgeRoot;
        [SerializeField] private TMP_Text _queueCountText;
        [SerializeField] private GameObject _progressRoot;
        [SerializeField] private Image _progressFill;
        [SerializeField] private Vector2 _tooltipOffset = new Vector2(0f, 10f);
        [SerializeField] private TMP_FontAsset _fontAsset;
        [SerializeField] private Sprite _buttonSprite;

        private ProductionItemData _item;
        private Action<ProductionItemData> _onClick;
        private ProductionItemViewModel _model;
        private Image _background;
        [SerializeField] private TMP_Text _availabilityText;
        private string _availabilityReason = string.Empty;
        private Vector2 _lastTooltipPointerPosition;
        private static ProductionButtonUI _tooltipOwner;
        private static RectTransform _tooltipRoot;
        private static TMP_Text _tooltipText;
        private static Canvas _tooltipCanvas;
        private static readonly Vector3[] ButtonCorners = new Vector3[4];

        public ProductionItemData Item => _item;

        public void SetStyle(TMP_FontAsset fontAsset, Sprite buttonSprite)
        {
            _fontAsset = fontAsset;
            _buttonSprite = buttonSprite;
        }

        public void Initialize(ProductionItemData item, Action<ProductionItemData> onClick)
        {
            _item = item;
            _onClick = onClick;

            CacheReferences();

            if (_item == null)
            {
                gameObject.SetActive(false);
                return;
            }

            Bind(ProductionItemViewModel.From(item, int.MaxValue));
            _availabilityReason = string.Empty;
            if (_availabilityText) _availabilityText.text = string.Empty;
            SetProductionState(ProductionButtonRuntimeState.Empty);

            if (_tooltipOwner == this)
                ShowTooltip(_lastTooltipPointerPosition);

            if (_button != null)
            {
                _button.onClick.RemoveListener(Click);
                _button.onClick.AddListener(Click);
            }
        }

        /// <summary>
        /// Оновлює лише стан інтерактивності та колір фону, відображаючи, чи може гравець
        /// зараз дозволити собі цю позицію. Викликається щоразу при зміні ресурсів.
        /// </summary>
        public void RefreshAvailability(int playerResource)
        {
            if (_button == null || _item == null)
                return;

            BindAvailability(_item.Cost <= playerResource);
        }

        public void SetAvailabilityReason(string reason)
        {
            reason ??= string.Empty;
            bool changed = _availabilityReason != reason;
            _availabilityReason = reason;
            if (_availabilityText) _availabilityText.text = _availabilityReason;
            BindAvailability(string.IsNullOrEmpty(_availabilityReason));
            if (changed && _tooltipOwner == this)
                ShowTooltip(_lastTooltipPointerPosition);
        }

        public void SetProductionState(ProductionButtonRuntimeState state)
        {
            CacheStatusReferences();

            int pendingCount = state.PendingCount;
            bool hasPendingWork = pendingCount > 0;
            bool showProgress = hasPendingWork && state.HasActiveProgress;

            if (_queueBadgeRoot != null)
                _queueBadgeRoot.SetActive(hasPendingWork);

            if (_queueCountText != null)
                _queueCountText.text = hasPendingWork ? FormatQueueCount(pendingCount) : string.Empty;

            if (_progressRoot != null)
                _progressRoot.SetActive(showProgress);

            SetProgressFill(showProgress ? state.Progress : 0f);

            if (_timeText != null)
                _timeText.text = showProgress ? FormatRemainingSeconds(state.RemainingSeconds) : _model.TimeText;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            ShowTooltip(eventData.position);
        }

        public void OnPointerMove(PointerEventData eventData)
        {
            MoveTooltip(eventData.position);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            HideTooltip();
        }

        private void OnDisable()
        {
            HideTooltip();
        }

        /// <summary>Викликає наданий ззовні зворотний виклик із виробничою позицією цієї кнопки.</summary>
        private void Click()
        {
            _onClick?.Invoke(_item);
        }

        /// <summary>
        /// Заповнює всі візуальні піделементи (іконка, назва, вартість, час) з моделі представлення,
        /// потім делегує забарвлення за доступністю ресурсів до <see cref="BindAvailability"/>.
        /// </summary>
        private void Bind(ProductionItemViewModel model)
        {
            _model = model;

            if (_icon != null)
            {
                _icon.sprite = model.Icon;
                _icon.enabled = model.Icon != null;
            }

            if (_fallbackText != null)
            {
                _fallbackText.text = model.FallbackText;
                _fallbackText.gameObject.SetActive(model.Icon == null);
            }

            if (_nameText != null)
                _nameText.text = model.DisplayName;

            if (_costText != null)
                _costText.text = model.CostText;

            if (_timeText != null)
                _timeText.text = model.TimeText;

            BindAvailability(model.IsAffordable);
        }

        /// <summary>Встановлює інтерактивність кнопки та колір фону на основі <see cref="ProductionItemViewModel.IsAffordable"/>.</summary>
        private void BindAvailability(bool isAffordable)
        {
            if (_button != null)
                _button.interactable = isAffordable;

            if (_background != null)
            {
                bool usesCommandConsole = _background.sprite != null && _background.sprite.name == "CommandConsoleButton";
                _background.color = usesCommandConsole
                    ? (isAffordable ? Color.white : new Color(0.48f, 0.54f, 0.58f, 0.85f))
                    : (isAffordable ? ButtonFillColor : DisabledFillColor);
            }
        }

        /// <summary>
        /// Знаходить дочірні посилання на компоненти UI за пошуком імені, створюючи відсутні
        /// піделементи (<see cref="Image"/>, <see cref="TMP_Text"/>) під час виконання, якщо вони не знайдені.
        /// </summary>
        private void CacheReferences()
        {
            if (_button == null)
                _button = GetComponent<Button>();

            _background = GetComponent<Image>();

            if (_icon == null || _icon.transform == transform)
                _icon = FindChild<Image>("Icon") ?? CreateImage("Icon");

            if (_nameText == null)
                _nameText = FindChild<TMP_Text>("NameText") ??
                    FindChild<TMP_Text>("Text (TMP)") ??
                    CreateText("NameText");

            if (_costText == null)
                _costText = FindChild<TMP_Text>("CostText") ?? CreateText("CostText");

            if (_timeText == null)
                _timeText = FindChild<TMP_Text>("TimeText") ?? CreateText("TimeText");

            if (_fallbackText == null)
                _fallbackText = FindChild<TMP_Text>("FallbackIcon") ?? CreateText("FallbackIcon");

            CacheStatusReferences();
        }

        private void CacheStatusReferences()
        {
            if (_queueBadgeRoot == null)
                _queueBadgeRoot = FindDescendant<RectTransform>("QueueBadge")?.gameObject;

            if (_queueCountText == null)
                _queueCountText = FindDescendant<TMP_Text>("QueueCountText");

            if (_progressRoot == null)
                _progressRoot = FindDescendant<RectTransform>("ProgressRoot")?.gameObject;

            if (_progressFill == null)
                _progressFill = FindDescendant<Image>("ProgressFill");
        }

        /// <summary>Шукає прямого дочірнього об'єкта за іменем та повертає запитаний компонент або null.</summary>
        private T FindChild<T>(string objectName) where T : Component
        {
            Transform child = transform.Find(objectName);
            return child != null ? child.GetComponent<T>() : null;
        }

        private T FindDescendant<T>(string objectName) where T : Component
        {
            T[] components = GetComponentsInChildren<T>(true);

            for (int i = 0; i < components.Length; i++)
            {
                T component = components[i];
                if (component != null && component.name == objectName)
                    return component;
            }

            return null;
        }

        /// <summary>Створює дочірній GameObject із компонентом <see cref="Image"/> без рейкасту та повертає його.</summary>
        private Image CreateImage(string objectName)
        {
            GameObject imageObject = new GameObject(
                objectName,
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image));

            imageObject.transform.SetParent(transform, false);
            Image image = imageObject.GetComponent<Image>();
            image.raycastTarget = false;
            return image;
        }

        /// <summary>Створює дочірній GameObject із компонентом <see cref="TextMeshProUGUI"/> без рейкасту та повертає його.</summary>
        private TMP_Text CreateText(string objectName)
        {
            GameObject textObject = new GameObject(
                objectName,
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(TextMeshProUGUI));

            textObject.transform.SetParent(transform, false);

            TMP_Text text = textObject.GetComponent<TMP_Text>();
            text.raycastTarget = false;
            return text;
        }

        private void SetProgressFill(float progress)
        {
            progress = Mathf.Clamp01(progress);

            if (_progressFill == null)
                return;

            _progressFill.type = Image.Type.Simple;
            _progressFill.fillAmount = progress;
            SetLeftFillRect(_progressFill.rectTransform, progress);
        }

        private static void SetLeftFillRect(RectTransform rectTransform, float progress)
        {
            if (rectTransform == null)
                return;

            progress = Mathf.Clamp01(progress);
            rectTransform.anchorMin = Vector2.zero;
            rectTransform.anchorMax = new Vector2(progress, 1f);
            rectTransform.pivot = new Vector2(0f, 0.5f);
            rectTransform.offsetMin = Vector2.zero;
            rectTransform.offsetMax = Vector2.zero;
        }

        /// <summary>
        /// Заповнює та позиціонує спільний оверлей підказки із характеристиками цієї позиції,
        /// ліниво створюючи GameObject підказки через <see cref="EnsureTooltip"/> за потреби.
        /// </summary>
        private void ShowTooltip(Vector2 screenPosition)
        {
            if (_item == null)
                return;

            EnsureTooltip();

            if (_tooltipRoot == null || _tooltipText == null)
                return;

            _tooltipOwner = this;
            _tooltipText.text = string.IsNullOrEmpty(_availabilityReason)
                ? _model.TooltipText : _availabilityReason + "\n\n" + _model.TooltipText;
            _tooltipText.ForceMeshUpdate();

            _tooltipRoot.sizeDelta = new Vector2(
                300f,
                Mathf.Max(170f, _tooltipText.preferredHeight + TooltipPadding * 2f));

            _tooltipRoot.gameObject.SetActive(true);
            _tooltipRoot.SetAsLastSibling();
            MoveTooltip(screenPosition);
        }

        /// <summary>
        /// Переміщує підказку так, щоб вона з'являлась над кнопкою, обмежуючись межами канвасу
        /// та перевертаючись донизу, якщо вона виходить за верхній край.
        /// </summary>
        private void MoveTooltip(Vector2 screenPosition)
        {
            if (_tooltipOwner != this || _tooltipRoot == null || !_tooltipRoot.gameObject.activeSelf)
                return;

            _lastTooltipPointerPosition = screenPosition;
            RectTransform buttonRect = transform as RectTransform;
            RectTransform canvasRect = _tooltipCanvas != null
                ? _tooltipCanvas.transform as RectTransform
                : null;

            if (buttonRect == null || canvasRect == null)
            {
                _tooltipRoot.position = screenPosition + _tooltipOffset;
                return;
            }

            // Розміри підказки та межі канвасу мають бути в одній системі координат за будь-якого CanvasScaler.
            buttonRect.GetWorldCorners(ButtonCorners);
            Vector3 bottomLeft = canvasRect.InverseTransformPoint(ButtonCorners[0]);
            Vector3 topLeft = canvasRect.InverseTransformPoint(ButtonCorners[1]);
            Rect bounds = canvasRect.rect;
            float x = bottomLeft.x + _tooltipOffset.x;
            float y = topLeft.y + _tooltipOffset.y + _tooltipRoot.rect.height;

            float minX = bounds.xMin + TooltipPadding;
            float maxX = bounds.xMax - _tooltipRoot.rect.width - TooltipPadding;
            float minY = bounds.yMin + _tooltipRoot.rect.height + TooltipPadding;
            float maxY = bounds.yMax - TooltipPadding;

            x = Mathf.Clamp(x, minX, maxX);

            if (y > maxY)
                y = bottomLeft.y - _tooltipOffset.y;

            y = Mathf.Clamp(y, minY, maxY);

            _tooltipRoot.localPosition = new Vector3(x, y, 0f);
        }

        /// <summary>Приховує спільний оверлей підказки, якщо він існує.</summary>
        private void HideTooltip()
        {
            if (_tooltipOwner != this)
                return;

            _tooltipOwner = null;
            if (_tooltipRoot != null)
                _tooltipRoot.gameObject.SetActive(false);
        }

        /// <summary>
        /// Створює спільну панель підказки (фонове зображення + TMP_Text) як оверлей рівня канвасу
        /// при першій необхідності. Наступні виклики повертаються одразу, якщо вже створено.
        /// </summary>
        private void EnsureTooltip()
        {
            if (_tooltipRoot != null)
                return;

            Canvas canvas = GetComponentInParent<Canvas>();

            if (canvas == null)
                return;

            _tooltipCanvas = canvas;

            GameObject tooltipObject = new GameObject(
                "ProductionTooltip",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image));

            tooltipObject.transform.SetParent(canvas.transform, false);

            _tooltipRoot = (RectTransform)tooltipObject.transform;
            _tooltipRoot.pivot = new Vector2(0f, 1f);
            _tooltipRoot.SetAsLastSibling();

            Image background = tooltipObject.GetComponent<Image>();
            background.color = new Color(0.95f, 0.98f, 1f, 0.97f);
            background.raycastTarget = false;

            GameObject textObject = new GameObject(
                "TooltipText",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(TextMeshProUGUI));

            textObject.transform.SetParent(tooltipObject.transform, false);

            RectTransform textRect = (RectTransform)textObject.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(TooltipPadding, TooltipPadding);
            textRect.offsetMax = new Vector2(-TooltipPadding, -TooltipPadding);

            _tooltipText = textObject.GetComponent<TMP_Text>();
            if (_fontAsset != null)
                _tooltipText.font = _fontAsset;

            _tooltipText.fontSize = 18f;
            _tooltipText.enableAutoSizing = true;
            _tooltipText.fontSizeMin = 14f;
            _tooltipText.fontSizeMax = 18f;
            _tooltipText.color = new Color(0.08f, 0.1f, 0.12f, 1f);
            _tooltipText.alignment = TextAlignmentOptions.TopLeft;
            _tooltipText.raycastTarget = false;

            tooltipObject.SetActive(false);
        }

        private static string FormatQueueCount(int count)
        {
            if (count <= 0)
                return string.Empty;

            return count > 99 ? "99+" : count.ToString();
        }

        private static string FormatRemainingSeconds(float seconds)
        {
            if (seconds <= 0f)
                return "0s";

            if (seconds < 1f)
                return $"{seconds:0.0}s";

            return $"{Mathf.CeilToInt(seconds)}s";
        }
    }
}
