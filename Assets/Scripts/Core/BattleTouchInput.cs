using Strategy.Buildings;
using Strategy.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Strategy.Core
{
    /// <summary>Спільний стан жестів поля бою: UI не передає дотики до світу.</summary>
    public static class BattleTouchInput
    {
        private static int _frame = -1;
        private static int _finger = -1;
        private static int _secondFinger = -1;
        private static bool _blocked, _pinching, _drag, _placing;
        private static float _startTime, _distance;
        private static Vector2 _start, _centroid;

#if UNITY_EDITOR
        internal static bool SimulateTouch;
        public static bool Enabled => Application.isMobilePlatform || SimulateTouch;
#else
        public static bool Enabled => Application.isMobilePlatform;
#endif
        public static bool BoxSelection { get; set; }
        public static bool Panning => _drag && !BoxSelection && !_placing && (Held || Released);
        public static Vector2 StartPosition => _start;
        public static Vector2 Position { get; private set; }
        public static bool Pressed { get; private set; }
        public static bool Held { get; private set; }
        public static bool Released { get; private set; }
        public static bool Command { get; private set; }
        public static bool Cancelled { get; private set; }
        public static bool Tap => Released && !_drag;
        public static Vector2 Pan { get; private set; }
        public static float ZoomFactor { get; private set; } = 1f;
        public static float DragThreshold => Mathf.Max(12f, Mathf.Min(Screen.width, Screen.height) * .018f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            _frame = -1;
            _finger = _secondFinger = -1;
            _blocked = _pinching = _drag = _placing = BoxSelection = false;
            Pressed = Held = Released = Command = Cancelled = false;
            Position = Pan = Vector2.zero;
            ZoomFactor = 1f;
#if UNITY_EDITOR
            SimulateTouch = false;
#endif
        }

        public static void Poll()
        {
            if (!Enabled || _frame == Time.frameCount) return;
            _frame = Time.frameCount;
            Pressed = Held = Released = Command = Cancelled = false;
            Pan = Vector2.zero;
            ZoomFactor = 1f;
            var screen = Touchscreen.current;
            if (screen == null)
            {
                CancelGesture(false);
                return;
            }
            TouchControl first = null, second = null, tracked = null, shortTap = null;
            int count = 0;
            foreach (var touch in screen.touches)
            {
                if (_finger != -1 && touch.touchId.ReadValue() == _finger) tracked = touch;
                // За один кадр фаза може встигнути змінитись із Began на Moved або Ended.
                bool started = touch.press.wasPressedThisFrame;
                if (!touch.press.isPressed)
                {
                    if (started && touch.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Ended)
                        shortTap = touch;
                    continue;
                }
                if (count == 0) first = touch;
                else if (count == 1) second = touch;
                count++;
            }

            if (_blocked || InGamePauseMenuUI.IsOpen || count > 2)
            {
                CancelGesture(count > 0);
                return;
            }

            if (count == 2)
            {
                UpdatePinch(first, second);
                return;
            }

            if (_pinching || (shortTap != null && (count > 0 || _finger != -1)))
            {
                CancelGesture(count > 0);
                return;
            }

            if (_finger == -1)
            {
                first ??= shortTap;
                if (first == null) return;
                if (!first.press.wasPressedThisFrame || IsOverUi(first.startPosition.ReadValue()))
                {
                    _blocked = count > 0;
                    return;
                }
                tracked = first;
                _finger = first.touchId.ReadValue();
                _start = first.startPosition.ReadValue();
                Position = _start;
                _placing = BuildingPlacementManager.ConsumesWorldClick;
                _startTime = Time.unscaledTime;
                _drag = false;
                Pressed = true;
            }

            if (tracked == null || tracked.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Canceled ||
                (first != null && first != tracked) || IsOverUi(tracked.position.ReadValue()))
            {
                CancelGesture(count > 0);
                return;
            }
            if (_placing != BuildingPlacementManager.ConsumesWorldClick)
            {
                CancelGesture(count > 0);
                return;
            }
            Vector2 previous = _drag ? Position : _start;
            Position = tracked.position.ReadValue();
            _drag |= (Position - _start).sqrMagnitude >= DragThreshold * DragThreshold;
            if (_drag && !BoxSelection && !_placing) Pan = Position - previous;
            if (tracked.press.isPressed) { Held = true; return; }
            _finger = -1;
            Command = !_placing && !_drag && Time.unscaledTime - _startTime >= .45f;
            Released = !Command;
        }

        private static void UpdatePinch(TouchControl first, TouchControl second)
        {
            Vector2 a = first.position.ReadValue(), b = second.position.ReadValue();
            if (IsOverUi(a) || IsOverUi(b) ||
                (first.press.wasPressedThisFrame && IsOverUi(first.startPosition.ReadValue())) ||
                (second.press.wasPressedThisFrame && IsOverUi(second.startPosition.ReadValue())))
            {
                CancelGesture(true);
                return;
            }

            Vector2 center = (a + b) * .5f;
            float distance = Mathf.Max(DragThreshold, Vector2.Distance(a, b));
            int firstId = first.touchId.ReadValue(), secondId = second.touchId.ReadValue();
            // Не переносимо зсув і масштаб від попередньої пари пальців.
            if (_pinching && _finger == firstId && _secondFinger == secondId)
            {
                Pan = center - _centroid;
                ZoomFactor = Mathf.Clamp(_distance / distance, .5f, 2f);
            }
            else Cancelled = true;
            _pinching = true;
            _drag = false;
            Position = center;
            _finger = firstId;
            _secondFinger = secondId;
            _centroid = center;
            _distance = distance;
        }

        private static void CancelGesture(bool blockUntilRelease)
        {
            Cancelled = _finger != -1;
            Pressed = false;
            _finger = _secondFinger = -1;
            _pinching = _drag = false;
            _blocked = blockUntilRelease;
        }

        public static bool IsOverUi(Vector2 position) => BattleInputGuard.IsOverUi(position);
    }
}
