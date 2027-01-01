using Strategy.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Strategy.Editor
{
    internal static class BattleAudioSetup
    {
        private const string Path = "Assets/Resources/Audio/AudioVolumePanel.prefab";
        private const string ClipFolder = "Assets/Resources/Audio/Battlefield";
        private static readonly Color Panel = new(.055f, .11f, .17f, .98f);
        private static readonly Color Blue = new(.14f, .48f, .65f);
        private static TMP_FontAsset _font;

        [MenuItem("Strategy/Audio/Setup")]
        public static void Build()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { ClipFolder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (!importer) continue;
                bool rain = path.EndsWith("/rain.wav", System.StringComparison.Ordinal) ||
                    path.EndsWith("/nature.wav", System.StringComparison.Ordinal) ||
                    path.Contains("/distant_battle_");
                importer.forceToMono = !rain;
                var settings = importer.defaultSampleSettings;
                settings.loadType = rain ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = .62f;
                settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                importer.defaultSampleSettings = settings;
                importer.SaveAndReimport();
            }

            _font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Unity UI Samples/Fonts/Jupiter/Jupiter TMP.asset");
            var root = new GameObject("Audio Volume", typeof(RectTransform), typeof(Image), typeof(AudioVolumePanel));
            try
            {
                var rootRect = (RectTransform)root.transform;
                rootRect.sizeDelta = new Vector2(268, 316);
                root.GetComponent<Image>().color = Panel;
                var title = Label(root.transform, "Title", "ЗВУК", 0, -12, 244, 28, 20, TextAlignmentOptions.Center);
                title.color = new Color(.7f,.91f,1f);
                string[] names = { "Загальна", "Бій / ефекти", "Двигуни", "Атмосфера", "Інтерфейс" };
                var sliders = new Slider[5];
                var values = new TMP_Text[5];
                for (int i = 0; i < names.Length; i++)
                {
                    float y = -49 - i * 51;
                    Label(root.transform, names[i], names[i], 12, y, 166, 21, 15, TextAlignmentOptions.Left);
                    values[i] = Label(root.transform, "Value " + i, "100%", 184, y, 72, 21, 15, TextAlignmentOptions.Right);
                    sliders[i] = MakeSlider(root.transform, "Volume " + i, y - 23);
                }
                var controller = root.GetComponent<AudioVolumePanel>();
                var serialized = new SerializedObject(controller);
                var sp = serialized.FindProperty("_sliders");
                var vp = serialized.FindProperty("_values");
                sp.arraySize = vp.arraySize = names.Length;
                for (int i = 0; i < names.Length; i++)
                { sp.GetArrayElementAtIndex(i).objectReferenceValue = sliders[i]; vp.GetArrayElementAtIndex(i).objectReferenceValue = values[i]; }
                serialized.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, Path);
            }
            finally { Object.DestroyImmediate(root); }
            AssetDatabase.SaveAssets();
            Debug.Log("STRATEGY_AUDIO_SETUP_OK");
        }

        private static RectTransform Rect(Transform parent, string name, float x, float y, float width, float height)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        private static TMP_Text Label(Transform parent, string name, string text, float x, float y, float width, float height,
            float size, TextAlignmentOptions alignment)
        {
            var rect = Rect(parent, name, x, y, width, height);
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            if (_font) label.font = _font;
            label.text = text;
            label.fontSize = size;
            label.alignment = alignment;
            label.color = Color.white;
            label.raycastTarget = false;
            return label;
        }

        private static Image Img(Transform parent, string name, Color color)
        {
            var rect = Rect(parent, name, 0, 0, 0, 0);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static void Stretch(RectTransform rect, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = min; rect.anchorMax = max;
            rect.offsetMin = offsetMin; rect.offsetMax = offsetMax;
        }

        private static Slider MakeSlider(Transform parent, string name, float y)
        {
            var rect = Rect(parent, name, 13, y, 242, 22);
            var slider = rect.gameObject.AddComponent<Slider>();
            var target = rect.gameObject.AddComponent<Image>();
            target.color = new Color(0,0,0,0);
            var track = Img(rect, "Track", new Color(.09f,.18f,.25f));
            Stretch(track.rectTransform, new Vector2(0,.25f), new Vector2(1,.75f), Vector2.zero, Vector2.zero);
            var fillArea = Rect(rect, "Fill Area", 0, 0, 0, 0);
            Stretch(fillArea,new Vector2(0,.25f),new Vector2(1,.75f),new Vector2(5,0),new Vector2(-5,0));
            var fill = Img(fillArea, "Fill", Blue);
            Stretch(fill.rectTransform,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
            var handleArea = Rect(rect,"Handle Area",0,0,0,0);
            Stretch(handleArea,Vector2.zero,Vector2.one,new Vector2(8,0),new Vector2(-8,0));
            var handle = Img(handleArea,"Handle",new Color(.65f,.87f,.97f));
            handle.raycastTarget = true;
            var hr = handle.rectTransform;
            hr.anchorMin = hr.anchorMax = new Vector2(.5f,.5f);
            hr.pivot = new Vector2(.5f,.5f);
            hr.anchoredPosition = Vector2.zero; hr.sizeDelta = new Vector2(15,20);
            slider.fillRect = fill.rectTransform;
            slider.handleRect = hr;
            slider.targetGraphic = handle;
            slider.minValue = 0f; slider.maxValue = 1f; slider.value = .8f;
            return slider;
        }
    }
}
