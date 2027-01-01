using Strategy.Buildings;
using Strategy.Core;
using Strategy.Maps;
using Strategy.Units;
using Strategy.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Strategy.Camera
{
    /// <summary>RTS-камера зі стабільним нахилом, панорамуванням і запасом огляду за межами карти.</summary>
    [DefaultExecutionOrder(10)]
    public class CameraController : MonoBehaviour
    {
        [SerializeField] private float _moveSpeed = 10f;
        [SerializeField] private float _rotationSpeed = 100f;
        [SerializeField] private float _mouseRotationSpeed = 100f;
        [SerializeField] private float _zoomSpeed = 100f;
        [SerializeField] private float _minZoomHeight = 2f;
        [SerializeField] private float _maxZoomHeight = 60f;
        [SerializeField, Range(40f, 80f)] private float _pitchDegrees = 58f;
        [SerializeField, Min(0f)] private float _cameraBorderMargin = 12f;
        [SerializeField] private float _edgeScrollSpeed = 15f;
        [SerializeField] private float _edgeSize = 10f;
        [SerializeField] private bool _disableEdgeScrollInEditor = true;
        [SerializeField] private bool _focusOnLocalStartingBase = true;
        [SerializeField, Min(0f)] private float _startingBaseFocusHeight = 32f;
        [SerializeField] private Vector3 _startingBaseFocusOffset = Vector3.zero;

        private PlayerCameraInput _input;
        private UnityEngine.Camera _view;
        private bool _mouseRotationGesture;

        private void Awake()
        {
            _input = GetComponent<PlayerCameraInput>();
            _view = GetComponent<UnityEngine.Camera>();
            StabilizePitch();
        }

        private void OnEnable() => MatchStartSpawner.StartingBaseSpawned += HandleStartingBaseSpawned;
        private void OnDisable()
        {
            MatchStartSpawner.StartingBaseSpawned -= HandleStartingBaseSpawned;
            _mouseRotationGesture = false;
        }

        private void Update()
        {
            if (Time.timeScale <= 0f || BattleInputGuard.KeyboardCaptured || !Application.isFocused)
            {
                _mouseRotationGesture = false;
                return;
            }

            if (BattleTouchInput.Enabled)
            {
                UpdateTouchCamera();
                return;
            }

            if (_input == null) return;
            MoveCamera();
            RotateByKeyboard();
            if (Mouse.current == null) return;
            RotateByMouse();
            ZoomCamera();
        }

        private void LateUpdate()
        {
            StabilizePitch();
            ClampToPlayableArea();
        }

        private void StabilizePitch()
        {
            var rotation = Quaternion.Euler(_pitchDegrees, transform.eulerAngles.y, 0f);
            if (Quaternion.Angle(transform.rotation, rotation) > .05f)
                transform.rotation = rotation;
        }

        private void ClampToPlayableArea()
        {
            if (!_view || !PlayableMapBounds.TryGetBounds(out Bounds map) ||
                !TryGroundFocus(out Vector3 focus)) return;

            // Обмежуємо центр огляду, а не всі чотири кути viewport.
            // Це дозволяє бачити край карти, не відтинає стартову базу
            // і не наближає камеру примусово на широких екранах.
            float margin = Mathf.Max(0f, _cameraBorderMargin);
            Vector3 correction = new Vector3(
                Mathf.Clamp(focus.x, map.min.x - margin, map.max.x + margin) - focus.x,
                0f,
                Mathf.Clamp(focus.z, map.min.z - margin, map.max.z + margin) - focus.z);
            if (correction.sqrMagnitude > .000001f) transform.position += correction;
        }

        private bool TryGroundFocus(out Vector3 point)
        {
            point = default;
            if (!_view) return false;
            var ray = _view.ViewportPointToRay(new Vector3(.5f, .5f, 0f));
            if (!new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float distance)) return false;
            point = ray.GetPoint(distance);
            return true;
        }

        private void UpdateTouchCamera()
        {
            BattleTouchInput.Poll();
            Vector2 pan = BattleTouchInput.Pan;
            float zoom = BattleTouchInput.ZoomFactor;
            if (!_view || (pan == Vector2.zero && Mathf.Approximately(zoom, 1f))) return;

            // Точка під пальцем або серединою пари залишається під жестом і після масштабування.
            Vector2 point = BattleTouchInput.Position;
            var plane = new Plane(Vector3.up, Vector3.zero);
            var before = _view.ScreenPointToRay(point - pan);
            if (!plane.Raycast(before, out float previousDistance)) return;
            if (!Mathf.Approximately(zoom, 1f))
            {
                if (_view.orthographic)
                    _view.orthographicSize = Mathf.Clamp(_view.orthographicSize * zoom, _minZoomHeight, _maxZoomHeight);
                else SetZoomHeight(transform.position.y * zoom);
            }
            var after = _view.ScreenPointToRay(point);
            if (plane.Raycast(after, out float distance))
                transform.position += before.GetPoint(previousDistance) - after.GetPoint(distance);
        }

        private void HandleStartingBaseSpawned(GameObject baseObject, TeamType team)
        {
            if (_focusOnLocalStartingBase && baseObject && LocalPlayerContext.IsLocalTeam(team))
                FocusOnGroundPoint(baseObject.transform.position);
        }

        /// <summary>Центрує стартову базу без зміни заданого нахилу.</summary>
        public void FocusOnGroundPoint(Vector3 groundPoint)
        {
            StabilizePitch();
            Vector3 target = groundPoint + _startingBaseFocusOffset;
            float height = Mathf.Clamp(target.y + _startingBaseFocusHeight, _minZoomHeight, _maxZoomHeight);
            float verticalDistance = height - target.y;
            transform.position = target - transform.forward * (verticalDistance / Mathf.Max(.01f, -transform.forward.y));
            ClampToPlayableArea();
        }

        /// <summary>Переміщення центру огляду зі збереженням поточного zoom, зокрема з мінімапи.</summary>
        public void PanToGroundPoint(Vector3 point)
        {
            if (!TryGroundFocus(out Vector3 current)) return;
            transform.position += new Vector3(point.x - current.x, 0f, point.z - current.z);
            ClampToPlayableArea();
        }

        private void MoveCamera()
        {
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;
            Vector2 moveInput = Vector2.ClampMagnitude(_input.MoveInput, 1f);
            Vector3 move = forward * moveInput.y + right * moveInput.x;
            Vector3 edge = GetEdgeScrollInput();
            Vector3 edgeMove = Vector3.ClampMagnitude(forward * edge.z + right * edge.x, 1f);
            float heightFactor = Mathf.Clamp(transform.position.y / 32f, .55f, 2.1f);
            var keyboard = Keyboard.current;
            float sprint = keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed) ? 1.8f : 1f;
            transform.position += (move * _moveSpeed + edgeMove * _edgeScrollSpeed) * heightFactor * sprint * Time.deltaTime;
        }

        private void RotateByKeyboard()
        {
            if (BuildingPlacementManager.ConsumesWorldClick) return;
            RotateAroundFocus(_input.RotateInput * _rotationSpeed * Time.deltaTime);
        }

        private void RotateByMouse()
        {
            var mouse = Mouse.current;
            if (BuildingPlacementManager.ConsumesWorldClick || !mouse.middleButton.isPressed)
            {
                _mouseRotationGesture = false;
                return;
            }
            // Під час будівництва середня кнопка обертає споруду, а не камеру.
            if (mouse.middleButton.wasPressedThisFrame)
                _mouseRotationGesture = !BattleInputGuard.IsOverUi(mouse.position.ReadValue());
            if (!_mouseRotationGesture) return;
            RotateAroundFocus(mouse.delta.ReadValue().x * _mouseRotationSpeed * .0016f);
        }

        private void RotateAroundFocus(float angle)
        {
            if (Mathf.Abs(angle) < .001f) return;
            if (TryGroundFocus(out Vector3 focus))
                transform.RotateAround(focus, Vector3.up, angle);
            else transform.Rotate(Vector3.up, angle, Space.World);
        }

        private void ZoomCamera()
        {
            var mouse = Mouse.current;
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) < .001f || BattleInputGuard.IsOverUi(mouse.position.ReadValue())) return;
            if (InputSystem.settings.scrollDeltaBehavior == InputSettings.ScrollDeltaBehavior.KeepPlatformSpecificInputRange &&
                (Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor))
                scroll /= 120f;
            ZoomByNotches(Mathf.Clamp(scroll, -4f, 4f));
        }

        // Колесо є дельтою вводу, тому масштабування не залежить від FPS.
        private void ZoomByNotches(float steps)
        {
            float factor = Mathf.Pow(1.14f, -steps * Mathf.Clamp(_zoomSpeed / 100f, .1f, 3f));
            if (_view && _view.orthographic)
                _view.orthographicSize = Mathf.Clamp(_view.orthographicSize * factor, _minZoomHeight, _maxZoomHeight);
            else SetZoomHeight(transform.position.y * factor);
        }

        private void SetZoomHeight(float height)
        {
            height = Mathf.Clamp(height, _minZoomHeight, _maxZoomHeight);
            float deltaY = height - transform.position.y;
            if (Mathf.Abs(deltaY) > .001f)
                transform.position += transform.forward * (deltaY / Mathf.Min(-.01f, transform.forward.y));
        }

        private Vector3 GetEdgeScrollInput()
        {
            if ((_disableEdgeScrollInEditor && Application.isEditor) || Mouse.current == null) return Vector3.zero;
            Vector2 point = Mouse.current.position.ReadValue();
            if (point.x < 0f || point.x > Screen.width || point.y < 0f || point.y > Screen.height) return Vector3.zero;
            Vector3 edge = Vector3.zero;
            if (point.x <= _edgeSize) edge.x = -1f;
            else if (point.x >= Screen.width - _edgeSize) edge.x = 1f;
            if (point.y <= _edgeSize) edge.z = -1f;
            else if (point.y >= Screen.height - _edgeSize) edge.z = 1f;
            return edge.sqrMagnitude > 0f && BattleInputGuard.IsOverUi(point) ? Vector3.zero : edge;
        }

    }
}
