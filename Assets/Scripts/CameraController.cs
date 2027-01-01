using Strategy.Buildings;
using Strategy.Core;
using Strategy.Maps;
using Strategy.Units;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Strategy.Camera
{
    /// <summary>
    /// Керує RTS-камерою щокадру: панорамування за допомогою клавіатури та прокрутки по краях екрана, обертання
    /// клавішами або перетягуванням середньою кнопкою миші, та масштабування шляхом переміщення вперед/назад вздовж
    /// напрямку погляду камери в межах налаштованого діапазону висоти.
    /// </summary>
    public class CameraController : MonoBehaviour
    {
        [SerializeField] private float _moveSpeed = 10f;
        [SerializeField] private float _rotationSpeed = 100f;
        [SerializeField] private float _mouseRotationSpeed = 100f;
        [SerializeField] private float _zoomSpeed = 10f;
        [SerializeField] private float _minZoomHeight = 2f;
        [SerializeField] private float _maxZoomHeight = 20f;
        [SerializeField] private float _edgeScrollSpeed = 15f;
        [SerializeField] private float _edgeSize = 10f;
        [SerializeField] private bool _disableEdgeScrollInEditor = true;
        [SerializeField] private bool _focusOnLocalStartingBase = true;
        [SerializeField, Min(0f)] private float _startingBaseFocusHeight = 28f;
        [SerializeField, Min(0f)] private float _startingBaseBackDistance = 24f;
        [SerializeField] private Vector3 _startingBaseFocusOffset = Vector3.zero;

        private PlayerCameraInput _input;
        private UnityEngine.Camera _view;

        private void Awake()
        {
            _input = GetComponent<PlayerCameraInput>();
            _view = GetComponent<UnityEngine.Camera>();
        }

        private void OnEnable()
        {
            MatchStartSpawner.StartingBaseSpawned += HandleStartingBaseSpawned;
        }

        private void OnDisable()
        {
            MatchStartSpawner.StartingBaseSpawned -= HandleStartingBaseSpawned;
        }

        private void Update()
        {
            if (BattleTouchInput.Enabled)
            {
                UpdateTouchCamera();
                return;
            }

            if (_input == null || Mouse.current == null)
                return;

            MoveCamera();
            RotateByKeyboard();
            RotateByMouse();
            ZoomCamera();
        }

        private void LateUpdate()
        {
            // Застосовується до клавіатури, миші, сенсора, наближення і завантажених позицій.
            ClampToPlayableArea();
        }

        private void ClampToPlayableArea()
        {
            if (!_view || !PlayableMapBounds.TryGetBounds(out Bounds map)) return;
            if (!ProjectViewport(out Bounds footprint, out Vector3 center)) return;

            float fit = Mathf.Min(map.size.x / Mathf.Max(.01f, footprint.size.x),
                map.size.z / Mathf.Max(.01f, footprint.size.z));
            if (fit < 1f)
            {
                // Розмір огляду старого сейва може перевищувати карту за нових пропорцій екрана.
                if (_view.orthographic)
                    _view.orthographicSize *= fit * .998f;
                else if (transform.position.y > _minZoomHeight)
                {
                    float ratio = Mathf.Max(_minZoomHeight / transform.position.y, fit * .998f);
                    transform.position = center + (transform.position - center) * ratio;
                }
                if (!ProjectViewport(out footprint, out _)) return;
            }

            Vector3 p = transform.position;
            p.x += ClampAxis(footprint.min.x, footprint.max.x, map.min.x, map.max.x);
            p.z += ClampAxis(footprint.min.z, footprint.max.z, map.min.z, map.max.z);
            if (p != transform.position) transform.position = p;
        }

        private static float ClampAxis(float viewMin, float viewMax, float min, float max)
        {
            float lower = min - viewMin, upper = max - viewMax;
            return lower <= upper ? Mathf.Clamp(0f, lower, upper) : (lower + upper) * .5f;
        }

        private bool ProjectViewport(out Bounds footprint, out Vector3 center)
        {
            var ground = new Plane(Vector3.up, Vector3.zero);
            Ray ray = _view.ViewportPointToRay(new Vector3(.5f, .5f, 0f));
            if (!ground.Raycast(ray, out float distance))
            {
                center = default;
                footprint = default;
                return false;
            }
            center = ray.GetPoint(distance);
            footprint = new Bounds(center, Vector3.zero);
            for (int y = 0; y <= 1; y++)
            for (int x = 0; x <= 1; x++)
            {
                ray = _view.ViewportPointToRay(new Vector3(x, y, 0f));
                // Нижній кут великої ортографічної камери може починатися під землею.
                // Для визначення масштабу потрібен і перетин позаду ближньої площини.
                if (ray.direction.y >= 0f) return false;
                footprint.Encapsulate(ray.GetPoint(-ray.origin.y / ray.direction.y));
            }
            return true;
        }

        private void UpdateTouchCamera()
        {
            BattleTouchInput.Poll();
            if (Time.timeScale == 0f) return;
            var pan = BattleTouchInput.Pan;
            float scale = Mathf.Max(transform.position.y, 4f) * 1.6f / Mathf.Max(1, Screen.height);
            Vector3 right = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            transform.position -= (right * pan.x + forward * pan.y) * scale;
            var target = transform.position + transform.forward * BattleTouchInput.Zoom * scale;
            if (target.y >= _minZoomHeight && target.y <= _maxZoomHeight)
                transform.position = target;
        }

        private void HandleStartingBaseSpawned(GameObject baseObject, TeamType team)
        {
            if (!_focusOnLocalStartingBase || baseObject == null || !LocalPlayerContext.IsLocalTeam(team))
                return;

            FocusOnGroundPoint(baseObject.transform.position);
        }

        /// <summary>Фокусує камеру на базі, зберігаючи азимут огляду.</summary>
        public void FocusOnGroundPoint(Vector3 groundPoint)
        {
            Vector3 planarForward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (planarForward.sqrMagnitude < 0.001f)
                planarForward = Vector3.forward;

            planarForward.Normalize();

            float height = Mathf.Clamp(_startingBaseFocusHeight, _minZoomHeight, _maxZoomHeight);
            Vector3 desiredPosition = groundPoint - planarForward * _startingBaseBackDistance + _startingBaseFocusOffset;
            desiredPosition.y = groundPoint.y + height;
            transform.position = desiredPosition;
            ClampToPlayableArea();

            if (!_view || _view.orthographic || !PlayableMapBounds.TryGetBounds(out Bounds map) ||
                groundPoint.x < map.min.x || groundPoint.x > map.max.x ||
                groundPoint.z < map.min.z || groundPoint.z > map.max.z) return;

            // За пологого нахилу далекі кути огляду впираються в межу раніше,
            // ніж у кадр потрапляє сама база. Лише при фокусуванні дивимось крутіше вниз.
            Vector3 target = _view.WorldToViewportPoint(groundPoint);
            if (target.z > 0f && target.x >= .1f && target.x <= .9f &&
                target.y >= .1f && target.y <= .9f) return;

            const float edgePitch = 75f;
            transform.rotation = Quaternion.Euler(edgePitch, transform.eulerAngles.y, 0f);
            transform.position = groundPoint + _startingBaseFocusOffset -
                transform.forward * (height / -transform.forward.y);
            ClampToPlayableArea();
        }

        /// <summary>Переміщує камеру, використовуючи введення WASD та прокрутку по краях екрана, ігноруючи компонент Y векторів вперед/вправо.</summary>
        private void MoveCamera()
        {
            Vector2 moveInput = _input.MoveInput;
            Vector3 forward = transform.forward;
            Vector3 right = transform.right;

            forward.y = 0f;
            right.y = 0f;

            forward.Normalize();
            right.Normalize();

            Vector3 keyboardMove = forward * moveInput.y + right * moveInput.x;
            Vector3 edgeInput = GetEdgeScrollInput();
            Vector3 edgeMove = forward * edgeInput.z + right * edgeInput.x;

            Vector3 movement = keyboardMove * _moveSpeed + edgeMove * _edgeScrollSpeed;
            transform.position += movement * Time.deltaTime;
        }

        /// <summary>Обертає камеру навколо світової осі Y, використовуючи введення клавіатури; пригнічується під час розміщення будівель.</summary>
        private void RotateByKeyboard()
        {
            if (BuildingPlacementManager.IsPlacing)
                return;

            float rotation = _input.RotateInput;
            transform.Rotate(Vector3.up, rotation * _rotationSpeed * Time.deltaTime, Space.World);
        }

        /// <summary>Обертає камеру навколо світової осі Y, використовуючи горизонтальну дельту миші при утриманні середньої кнопки.</summary>
        private void RotateByMouse()
        {
            if (!Mouse.current.middleButton.isPressed)
                return;

            float mouseX = _input.MouseDelta.x;
            transform.Rotate(Vector3.up, mouseX * _mouseRotationSpeed * Time.deltaTime, Space.World);
        }

        /// <summary>Переміщує камеру вздовж вектора вперед пропорційно до введення колеса прокрутки, обмежуючи висоту в межах мін/макс.</summary>
        private void ZoomCamera()
        {
            float scroll = _input.MouseScroll;
            if (Mathf.Abs(scroll) < 0.01f)
                return;

            Vector3 newPosition = transform.position + transform.forward * scroll * _zoomSpeed * Time.deltaTime;

            if (newPosition.y >= _minZoomHeight && newPosition.y <= _maxZoomHeight)
                transform.position = newPosition;
        }

        /// <summary>Повертає спрямований Vector3 (компоненти x та z), що вказує, яких країв екрана торкається курсор.</summary>
        private Vector3 GetEdgeScrollInput()
        {
            if (_disableEdgeScrollInEditor && Application.isEditor)
                return Vector3.zero;

            Vector3 input = Vector3.zero;
            Vector2 mousePosition = Mouse.current.position.ReadValue();

            if (mousePosition.x <= _edgeSize)
                input.x = -1f;
            else if (mousePosition.x >= Screen.width - _edgeSize)
                input.x = 1f;

            if (mousePosition.y <= _edgeSize)
                input.z = -1f;
            else if (mousePosition.y >= Screen.height - _edgeSize)
                input.z = 1f;

            return input;
        }
    }
}
