using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Strategy.Presentation
{
    /// <summary>Вибір профілю URP з окремим збереженням якості для ПК.</summary>
    public static class GraphicsQuality
    {
        private const string Preference = "Settings.GraphicsPreset";
        private static readonly string[] DesktopNames = { "Low", "Medium", "High", "Ultra" };
        private static readonly string[] DesktopLabels = { "Низька", "Середня", "Висока", "Ультра" };
        private static int _lastIndex = -1;
        private static string _lastName;
        public static string CurrentName
        {
            get
            {
                int index = QualitySettings.GetQualityLevel();
                if (_lastIndex != index || _lastName == null)
                {
                    string[] names = QualitySettings.names;
                    _lastName = index >= 0 && index < names.Length ? names[index] : "High";
                    _lastIndex = index;
                }
                return _lastName;
            }
        }

        // Unity вилучає недоступні для платформи рівні, тому індекс 0 на ПК може відповідати Low.
        public static bool UseReducedEffects => Application.isMobilePlatform ||
            CurrentName == "Mobile" || CurrentName == "Low";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            _lastIndex = -1;
            RestoreSaved();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            QualitySettings.activeQualityLevelChanged -= OnQualityChanged;
            QualitySettings.activeQualityLevelChanged += OnQualityChanged;
            ConfigureCamera(UnityEngine.Camera.main);
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ConfigureCamera(UnityEngine.Camera.main);

        private static void OnQualityChanged(int previous, int current)
        {
            // Профіль може змінити й сам редактор, оминаючи меню гри.
            _lastIndex = -1;
            if (Application.isPlaying) ConfigureCamera(UnityEngine.Camera.main);
        }

        private static void RestoreSaved()
        {
            if (Application.isMobilePlatform)
            {
                Select("Mobile", false);
                return;
            }
            string name = PlayerPrefs.GetString(Preference, "");
            if (Array.IndexOf(DesktopNames, name) >= 0) Select(name, false);
        }

        public static bool Select(string name, bool persist = true)
        {
            if (Application.isMobilePlatform && name != "Mobile") return false;
            if (name != "Mobile" && Array.IndexOf(DesktopNames, name) < 0) return false;
            int index = Array.IndexOf(QualitySettings.names, name);
            if (index < 0) return false;
            if (QualitySettings.GetQualityLevel() != index)
                QualitySettings.SetQualityLevel(index, true);
            else ConfigureCamera(UnityEngine.Camera.main);
            if (persist && !Application.isMobilePlatform && name != "Mobile")
            {
                PlayerPrefs.SetString(Preference, name);
                PlayerPrefs.Save();
            }
            return true;
        }

        public static void ConfigureCamera(UnityEngine.Camera view)
        {
            // Меню і мінімапа не потребують додаткового проходу постобробки.
            if (!view || !view.TryGetComponent<UniversalAdditionalCameraData>(out var data) ||
                !data.renderPostProcessing) return;
            bool reduced = UseReducedEffects;
            // SMAA згладжує контури без змішування рухомих юнітів і трасерів з попереднім кадром.
            data.antialiasing = reduced ? AntialiasingMode.None : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = CurrentName == "Medium" ? AntialiasingQuality.Medium : AntialiasingQuality.High;
        }

        public static Action AttachSelector(GameObject settingsPanel, TMP_Dropdown resolution)
        {
            if (!settingsPanel || !resolution) return null;
            Transform parent = resolution.transform.parent;
            var label = parent.Find("GraphicsQualityDropdownLabel");
            var dropdown = parent.Find("GraphicsQualityDropdown")?.GetComponent<TMP_Dropdown>();
            if (!label || !dropdown) return null;

            string[] available = QualitySettings.names;
            var names = new List<string>();
            var labels = new List<string>();
            for (int i = 0; i < DesktopNames.Length; i++)
            {
                if (Array.IndexOf(available, DesktopNames[i]) < 0) continue;
                names.Add(DesktopNames[i]);
                labels.Add(DesktopLabels[i]);
            }
            if (Application.isMobilePlatform || names.Count < 2)
            {
                label.gameObject.SetActive(false);
                dropdown.gameObject.SetActive(false);
                return null;
            }

            RestoreSaved();
            dropdown.ClearOptions();
            dropdown.AddOptions(labels);
            void Refresh(int previous, int current)
            {
                // У редакторі також доступний Mobile. Його не можна показувати як перший профіль ПК.
                int selected = current >= 0 && current < available.Length ? names.IndexOf(available[current]) : -1;
                label.gameObject.SetActive(selected >= 0);
                dropdown.gameObject.SetActive(selected >= 0);
                if (selected < 0) return;
                dropdown.SetValueWithoutNotify(selected);
                dropdown.RefreshShownValue();
            }
            void Choose(int index)
            {
                if (index >= 0 && index < names.Count) Select(names[index]);
            }
            Refresh(-1, QualitySettings.GetQualityLevel());
            dropdown.onValueChanged.AddListener(Choose);
            QualitySettings.activeQualityLevelChanged += Refresh;
            return () =>
            {
                QualitySettings.activeQualityLevelChanged -= Refresh;
                if (dropdown) dropdown.onValueChanged.RemoveListener(Choose);
            };
        }
    }
}
