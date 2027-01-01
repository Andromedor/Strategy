using Strategy.Buildings;
using Strategy.Core;
using Strategy.Units;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Strategy.UI
{
    public sealed class MobileBattleControls : MonoBehaviour
    {
        [SerializeField] private RectTransform _safeRoot;
        [SerializeField] private Button _clear, _box, _rotate, _cancel, _menu;
        [SerializeField] private GameObject _panHint, _boxHint, _boxActive;
        private Rect _lastSafeArea;
        private Vector2Int _lastSize;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            if (!Application.isMobilePlatform) return;
            Application.targetFrameRate = 30;
            Texture.SetGlobalAnisotropicFilteringLimits(1, 4);
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            var units = FindFirstObjectByType<UnitCommandController>();
            if (!units || FindFirstObjectByType<MobileBattleControls>()) return;
            var prefab = Resources.Load<GameObject>("MobileBattleControls");
            if (!prefab)
            {
                Debug.LogError("Не знайдено MobileBattleControls. Запустіть Strategy/Setup/Mobile Battle Controls.");
                return;
            }
            Instantiate(prefab).GetComponent<MobileBattleControls>().Setup(units);
        }

        private void Setup(UnitCommandController units)
        {
            var placement = FindFirstObjectByType<BuildingPlacementManager>();
            var pause = FindFirstObjectByType<InGamePauseMenuUI>(FindObjectsInactive.Include);
            _clear.onClick.AddListener(units.ClearSelection);
            _box.onClick.AddListener(() => BattleTouchInput.BoxSelection = !BattleTouchInput.BoxSelection);
            if (placement)
            {
                _rotate.onClick.AddListener(placement.RotateMobilePlacement);
                _cancel.onClick.AddListener(placement.CancelMobilePlacement);
            }
            if (pause) _menu.onClick.AddListener(pause.ToggleMobileMenu);
            Update();
        }

        private void OnDisable() => BattleTouchInput.BoxSelection = false;

        private void Update()
        {
            var safe = Screen.safeArea;
            var size = new Vector2Int(Screen.width, Screen.height);
            if ((_lastSafeArea != safe || _lastSize != size) && size.x > 0 && size.y > 0)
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
            if (!selecting) BattleTouchInput.BoxSelection = false;
            Show(_rotate.gameObject, placing);
            Show(_cancel.gameObject, placing);
            Show(_clear.gameObject, selecting);
            Show(_box.gameObject, selecting);
            Show(_boxActive, BattleTouchInput.BoxSelection);
            Show(_panHint, selecting && !BattleTouchInput.BoxSelection);
            Show(_boxHint, selecting && BattleTouchInput.BoxSelection);
        }

        private static void Show(GameObject item, bool visible)
        {
            if (item.activeSelf != visible) item.SetActive(visible);
        }
    }
}
