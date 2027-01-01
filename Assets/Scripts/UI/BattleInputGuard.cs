using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Strategy.UI
{
    internal static class BattleInputGuard
    {
        private static readonly List<RaycastResult> Hits = new();
        private static EventSystem _eventSystem;
        private static PointerEventData _pointer;
        private static int _pointerFrame = -1;
        private static bool _overUi;

        public static bool KeyboardCaptured
        {
            get
            {
                if (InGamePauseMenuUI.IsOpen) return true;
                var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
                return selected && ((selected.TryGetComponent<TMP_InputField>(out var tmp) && tmp.isFocused) ||
                                    (selected.TryGetComponent<InputField>(out var legacy) && legacy.isFocused));
            }
        }

        // EventSystem може ще не обробити переміщення вказівника цього кадру.
        public static bool IsOverUi(Vector2 position)
        {
            if (InGamePauseMenuUI.IsOpen) return true;
            var current = EventSystem.current;
            if (!current) return false;
            if (_eventSystem != current)
            {
                _eventSystem = current;
                _pointer = new PointerEventData(current);
            }
            else if (_pointerFrame == Time.frameCount && _pointer.position == position)
                return _overUi;

            _pointerFrame = Time.frameCount;
            _pointer.Reset();
            _pointer.position = position;
            current.RaycastAll(_pointer, Hits);
            _overUi = false;
            foreach (var hit in Hits)
            {
                if (hit.module is not GraphicRaycaster) continue;
                _overUi = true;
                break;
            }
            Hits.Clear();
            return _overUi;
        }
    }
}
