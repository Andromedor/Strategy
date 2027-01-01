using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Strategy.Weather
{
    /// <summary>Рух хмар переміщує тільки cookie, не змінюючи дощ, інтенсивність чи колір сонця.</summary>
    [RequireComponent(typeof(Light))]
    public sealed class CloudShadowDrift : MonoBehaviour
    {
        [SerializeField] private Vector2 _size = new(145f, 145f);
        [SerializeField] private Vector2 _velocity = new(.65f, .32f);
        private UniversalAdditionalLightData _data;
        private Vector2 _offset;

        private void OnEnable()
        {
            var light = GetComponent<Light>();
            if (light.type != LightType.Directional || !light.cookie) return;
            _data = light.GetUniversalAdditionalLightData();
            _data.lightCookieSize = _size;
            _offset = Vector2.zero;
            _data.lightCookieOffset = _offset;
        }

        private void Update()
        {
            if (!_data) return;
            _offset += _velocity * Time.deltaTime;
            _offset.x = Mathf.Repeat(_offset.x, Mathf.Max(1f, _size.x));
            _offset.y = Mathf.Repeat(_offset.y, Mathf.Max(1f, _size.y));
            _data.lightCookieOffset = _offset;
        }

#if UNITY_EDITOR
        public void Configure(Texture cookie)
        {
            var light = GetComponent<Light>();
            light.cookie = cookie;
            _data = light.GetUniversalAdditionalLightData();
            _data.lightCookieSize = _size;
            _data.lightCookieOffset = Vector2.zero;
        }
#endif
    }
}
