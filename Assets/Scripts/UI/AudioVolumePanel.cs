using Strategy.Presentation;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Strategy.UI
{
    public sealed class AudioVolumePanel : MonoBehaviour
    {
        [SerializeField] private Slider[] _sliders;
        [SerializeField] private TMP_Text[] _values;
        private UnityAction<float>[] _listeners;

        public static AudioVolumePanel Attach(Transform parent)
        {
            if (!parent) return null;
            var existing = parent.GetComponentInChildren<AudioVolumePanel>(true);
            if (existing) return existing;
            var prefab = Resources.Load<GameObject>("Audio/AudioVolumePanel");
            if (!prefab) return null;
            var panel = Instantiate(prefab, parent, false).GetComponent<AudioVolumePanel>();
            var rect = (RectTransform)panel.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, .5f);
            rect.pivot = new Vector2(0f, .5f);
            rect.anchoredPosition = new Vector2(12f, 0f);
            return panel;
        }

        public bool ContainsScreenPoint(Vector2 point, UnityEngine.Camera camera) =>
            isActiveAndEnabled && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)transform, point, camera);

        private void OnEnable()
        {
            if (_sliders == null || _sliders.Length != 5) return;
            _listeners ??= new UnityAction<float>[5];
            for (int i = 0; i < _sliders.Length; i++)
            {
                int index = i;
                float value = AudioVolumes.Get((AudioChannel)index);
                _sliders[i].SetValueWithoutNotify(value);
                SetLabel(index, value);
                _listeners[i] ??= v => { AudioVolumes.Set((AudioChannel)index, v); SetLabel(index, v); };
                _sliders[i].onValueChanged.AddListener(_listeners[i]);
            }
        }

        private void OnDisable()
        {
            if (_listeners == null) return;
            for (int i = 0; i < _sliders.Length; i++)
                if (_sliders[i] && _listeners[i] != null) _sliders[i].onValueChanged.RemoveListener(_listeners[i]);
            AudioVolumes.Save();
        }

        private void SetLabel(int index, float value)
        {
            if (_values != null && index < _values.Length && _values[index])
                _values[index].text = Mathf.RoundToInt(value * 100f) + "%";
        }
    }
}
