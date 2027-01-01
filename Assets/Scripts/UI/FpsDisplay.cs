using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Strategy.UI
{
    [DisallowMultipleComponent]
    public sealed class FpsDisplay : MonoBehaviour
    {
        private const string Preference = "Settings.ShowFPS";
        private const string Resource = "FPSDisplay";
        private static FpsDisplay _instance;
        [SerializeField] private TMP_Text _label;
        [SerializeField] private RectTransform _safeAnchor;
        private double _start;
        private int _frames;
        private Vector2Int _screen;
        private Rect _safeArea;

        public static bool Visible => PlayerPrefs.GetInt(Preference, 1) != 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => _instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            if (Visible) EnsureDisplay();
        }

        private static void EnsureDisplay()
        {
            if (_instance) return;
            var prefab = Resources.Load<GameObject>(Resource);
            if (!prefab) return;
            var root = Instantiate(prefab);
            root.name = Resource;
            DontDestroyOnLoad(root);
            _instance = root.GetComponent<FpsDisplay>();
        }

        public static void SetVisible(bool visible)
        {
            PlayerPrefs.SetInt(Preference, visible ? 1 : 0);
            PlayerPrefs.Save();
            if (visible) EnsureDisplay();
            if (_instance) _instance.gameObject.SetActive(visible);
        }

        private void OnEnable()
        {
            _start = Time.realtimeSinceStartupAsDouble;
            _frames = 0;
            if (_label) _label.SetText("FPS --");
            UpdateSafeArea();
        }

        private void Update()
        {
            _frames++;
            double now = Time.realtimeSinceStartupAsDouble;
            double elapsed = now - _start;
            if (elapsed < .5) return;
            UpdateSafeArea();
            // Усереднюємо реальні кадри за пів секунди, незалежно від Time.timeScale.
            if (_label) _label.SetText("FPS {0:0}", (float)(_frames / elapsed));
            _start = now;
            _frames = 0;
        }

        private void UpdateSafeArea()
        {
            if (!_safeAnchor || Screen.width <= 0 || Screen.height <= 0) return;
            var screen = new Vector2Int(Screen.width, Screen.height);
            var safe = Screen.safeArea;
            if (_screen == screen && _safeArea == safe) return;
            _screen = screen;
            _safeArea = safe;
            _safeAnchor.anchorMin = new Vector2(safe.xMin / screen.x, safe.yMin / screen.y);
            _safeAnchor.anchorMax = new Vector2(safe.xMax / screen.x, safe.yMax / screen.y);
            _safeAnchor.offsetMin = _safeAnchor.offsetMax = Vector2.zero;
        }

        public static Action BindSettings(GameObject panel)
        {
            if (!panel) return null;
            Button button = null;
            foreach (var candidate in panel.GetComponentsInChildren<Button>(true))
                if (candidate.name == "FPSDisplayButton") { button = candidate; break; }
            if (!button) return null;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            void Refresh() { if (label) label.text = Visible ? "Показ FPS: УВІМК." : "Показ FPS: ВИМК."; }
            void Toggle() { SetVisible(!Visible); Refresh(); }
            Refresh();
            button.onClick.AddListener(Toggle);
            return () => { if (button) button.onClick.RemoveListener(Toggle); };
        }
    }
}
