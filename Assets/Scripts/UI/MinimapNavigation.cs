using Strategy.Camera;
using Strategy.Maps;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Strategy.UI
{
    /// <summary>Навігація кліком або перетягуванням мінімапи без зміни масштабу камери.</summary>
    [RequireComponent(typeof(RawImage))]
    public sealed class MinimapNavigation : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        [SerializeField] private UnityEngine.Camera _mapCamera;
        [SerializeField] private CameraController _mainCamera;
        private RawImage _view;

        private void Awake() => _view = GetComponent<RawImage>();

        public void Configure(UnityEngine.Camera mapCamera, CameraController mainCamera)
        {
            _mapCamera = mapCamera;
            _mainCamera = mainCamera;
            _view = GetComponent<RawImage>();
            _view.raycastTarget = true;
        }

        public void OnPointerDown(PointerEventData eventData) => Navigate(eventData);
        public void OnDrag(PointerEventData eventData) => Navigate(eventData);

        private void Navigate(PointerEventData eventData)
        {
            if (!_view || eventData.button != PointerEventData.InputButton.Left || InGamePauseMenuUI.IsOpen) return;
            RectTransform rect = _view.rectTransform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, eventData.position,
                eventData.pressEventCamera, out Vector2 local)) return;

            Rect area = rect.rect;
            Vector2 normalized = new Vector2(Mathf.InverseLerp(area.xMin, area.xMax, local.x),
                Mathf.InverseLerp(area.yMin, area.yMax, local.y));
            Rect uv = _view.uvRect;
            PanUv(new Vector2(uv.x + normalized.x * uv.width, uv.y + normalized.y * uv.height));
        }

        internal void PanUv(Vector2 uv)
        {
            if (!_mapCamera || !_mainCamera) return;
            Ray ray = _mapCamera.ViewportPointToRay(new Vector3(uv.x, uv.y, 0f));
            if (!new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float distance)) return;
            Vector3 point = ray.GetPoint(distance);
            if (PlayableMapBounds.TryGetBounds(out Bounds map))
            {
                point.x = Mathf.Clamp(point.x, map.min.x, map.max.x);
                point.z = Mathf.Clamp(point.z, map.min.z, map.max.z);
            }
            _mainCamera.PanToGroundPoint(point);
        }
    }
}
