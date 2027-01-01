using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

namespace Strategy.Core
{
    /// <summary>Спільний стан жестів поля бою: UI не передає дотики до світу.</summary>
    public static class BattleTouchInput
    {
        private static readonly List<RaycastResult> Hits = new();
        private static int _frame = -1;
        private static int _finger = -1;
        private static bool _blocked, _pinching, _drag;
        private static float _startTime, _distance;
        private static Vector2 _start, _centroid;

        public static bool Enabled => Application.isMobilePlatform;
        public static Vector2 Position { get; private set; }
        public static bool Pressed { get; private set; }
        public static bool Held { get; private set; }
        public static bool Released { get; private set; }
        public static bool Command { get; private set; }
        public static bool Cancelled { get; private set; }
        public static bool Tap => Released && !_drag;
        public static Vector2 Pan { get; private set; }
        public static float Zoom { get; private set; }
        public static float DragThreshold => Mathf.Max(12f, Mathf.Min(Screen.width, Screen.height) * .018f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            _frame = -1;
            _finger = -1;
            _blocked = _pinching = _drag = false;
            Position = Vector2.zero;
        }

        public static void Poll()
        {
            if (!Enabled || _frame == Time.frameCount) return;
            _frame = Time.frameCount;
            Pressed = Held = Released = Command = Cancelled = false;
            Pan = Vector2.zero;
            Zoom = 0f;
            var screen = Touchscreen.current;
            if (screen == null) return;
            TouchControl first = null, second = null, tracked = null;
            int count = 0;
            foreach (var touch in screen.touches)
            {
                if (_finger != -1 && touch.touchId.ReadValue() == _finger) tracked = touch;
                if (!touch.press.isPressed) continue;
                if (count == 0) first = touch;
                else if (count == 1) second = touch;
                count++;
            }

            if (count >= 2)
            {
                if (!_blocked && !_pinching)
                {
                    _blocked = IsOverUi(first.position.ReadValue()) || IsOverUi(second.position.ReadValue());
                    _pinching = !_blocked;
                    Cancelled = true;
                    _finger = -1;
                    _centroid = (first.position.ReadValue() + second.position.ReadValue()) * .5f;
                    _distance = Vector2.Distance(first.position.ReadValue(), second.position.ReadValue());
                }
                if (_pinching)
                {
                    var center = (first.position.ReadValue() + second.position.ReadValue()) * .5f;
                    float distance = Vector2.Distance(first.position.ReadValue(), second.position.ReadValue());
                    Pan = center - _centroid;
                    Zoom = distance - _distance;
                    _centroid = center;
                    _distance = distance;
                }
                return;
            }

            if (_pinching || _blocked)
            {
                if (count == 0) { _blocked = _pinching = false; _finger = -1; }
                return;
            }

            if (_finger == -1 && first != null)
            {
                if (first.phase.ReadValue() != UnityEngine.InputSystem.TouchPhase.Began)
                {
                    _blocked = true;
                    return;
                }
                var position = first.position.ReadValue();
                if (IsOverUi(position)) { _blocked = true; return; }
                _finger = first.touchId.ReadValue();
                _start = Position = position;
                _startTime = Time.unscaledTime;
                _drag = false;
                Pressed = Held = true;
                return;
            }

            if (_finger == -1) return;
            if (tracked == null || tracked.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Canceled)
            {
                Cancelled = true;
                _finger = -1;
                return;
            }
            Position = tracked.position.ReadValue();
            _drag |= (Position - _start).sqrMagnitude >= DragThreshold * DragThreshold;
            if (tracked.press.isPressed) { Held = true; return; }
            _finger = -1;
            if (IsOverUi(Position)) { Cancelled = true; return; }
            Command = !_drag && Time.unscaledTime - _startTime >= .45f;
            Released = !Command;
        }

        public static bool IsOverUi(Vector2 position)
        {
            if (EventSystem.current == null) return false;
            Hits.Clear();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = position }, Hits);
            foreach (var hit in Hits)
                if (hit.module is GraphicRaycaster) return true;
            return false;
        }
    }
}
