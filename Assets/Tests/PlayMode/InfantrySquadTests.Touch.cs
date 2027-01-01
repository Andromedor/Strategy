#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace Strategy.Tests
{
    public sealed partial class InfantrySquadTests
    {
        // У batchmode немає активного Game View, тому за замовчуванням Editor перехоплює події вказівника.
        private sealed class PointerInputScope : System.IDisposable
        {
            private readonly InputSettings.BackgroundBehavior _background = InputSystem.settings.backgroundBehavior;
            private readonly InputSettings.EditorInputBehaviorInPlayMode _routing = InputSystem.settings.editorInputBehaviorInPlayMode;

            public PointerInputScope()
            {
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            }

            public void Dispose()
            {
                InputSystem.settings.editorInputBehaviorInPlayMode = _routing;
                InputSystem.settings.backgroundBehavior = _background;
            }
        }

        private static void SetMask(Component component, string field, params string[] layers) =>
            component.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(component, (LayerMask)LayerMask.GetMask(layers));

        [UnityTest]
        public IEnumerator TouchTapOrdersKeepSquadSelectedAndCameraGesturesDoNotOrder()
        {
            using var pointerInput = new PointerInputScope();
            var touch = Script("Core.BattleTouchInput");
            var reset = touch.GetMethod("Reset", BindingFlags.NonPublic | BindingFlags.Static);
            reset.Invoke(null, null);
            touch.GetField("SimulateTouch", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, true);
            var screen = InputSystem.AddDevice<Touchscreen>();
            var previousScale = Time.timeScale;
            Time.timeScale = 1;
            try
            {
                void Send(int id, TouchPhase phase, Vector2 position) =>
                    InputSystem.QueueStateEvent(screen, new TouchState { touchId = id, phase = phase, position = position });
                IEnumerator Tap(Vector2 point, bool expectConsumed = true)
                {
                    Send(1, TouchPhase.Began, point);
                    yield return null;
                    Assert.IsTrue(screen.touches[0].press.isPressed, $"Touch began at {point}, enabled={screen.enabled}");
                    Send(1, TouchPhase.Ended, point);
                    yield return null;
                    Assert.AreEqual(expectConsumed,
                        Script("Units.UnitCommandController").GetProperty("DidHandleLeftReleaseThisFrame").GetValue(null),
                        $"Tap at {point}, phase={screen.touches[0].phase.ReadValue()}, tap={touch.GetProperty("Tap").GetValue(null)}, " +
                        $"position={touch.GetProperty("Position").GetValue(null)}, frame={Time.frameCount}");
                }

                var squad = Form();
                var leader = (Component)Get(squad, "Leader");
                var ground = new GameObject("Touch ground", typeof(BoxCollider));
                ground.transform.SetParent(_root.transform);
                ground.layer = LayerMask.NameToLayer("Ground");
                ground.transform.position = Vector3.down * .5f;
                ground.GetComponent<BoxCollider>().size = new Vector3(155, 1, 155);
                var view = new GameObject("Touch camera").AddComponent<UnityEngine.Camera>();
                view.transform.SetParent(_root.transform);
                var camera = view.gameObject.AddComponent(Script("Camera.CameraController"));
                Call(camera, "FocusOnGroundPoint", Vector3.zero);
                var input = view.gameObject.AddComponent(Script("Units.UnitCommandController"));
                SetMask(input, "_cubeMask", "Ground");
                SetMask(input, "_enemyMask", "EnemyUnit");
                var selection = view.gameObject.AddComponent(Script("Buildings.SelectionManager"));
                selection.GetType().GetField("_camera", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(selection, view);
                SetMask(selection, "_buildingMask", "Building", "OutpostZone");
                if (!EventSystem.current) _root.AddComponent<EventSystem>();
                var controls = Object.Instantiate(Resources.Load<GameObject>("MobileBattleControls"), _root.transform);
                Call(controls.GetComponent(Script("UI.MobileBattleControls")), "Setup", input);
                var buttons = controls.transform.Find("Safe area/Controls");
                Canvas.ForceUpdateCanvases();
                yield return null;
                Physics.SyncTransforms();
                Vector2 Point(Vector3 world) => view.WorldToScreenPoint(world);
                yield return Tap(Point(leader.GetComponent<Collider>().bounds.center));
                Assert.AreEqual(1, Get(input, "SelectedUnitCount"));
                var start = leader.transform.position;
                yield return Tap(Point(Vector3.forward * 10));
                Assert.AreEqual("Move", Get(squad, "Order").ToString());
                Assert.AreEqual(1, Get(input, "SelectedUnitCount"));
                var goal = (Vector3)Get(squad, "Goal");
                Assert.Less(Vector3.Distance(goal, Vector3.forward * 10), .6f);
                float until = Time.realtimeSinceStartup + 3;
                while ((leader.transform.position - start).sqrMagnitude < .01f && Time.realtimeSinceStartup < until)
                    yield return null;
                Assert.Greater(Vector3.Distance(start, leader.transform.position), .09f);

                Vector2 center = view.pixelRect.center;
                Vector2 shift = Vector2.right * (Screen.height * .09f);
                Vector3 initial = view.transform.position;
                Send(1, TouchPhase.Began, center);
                yield return null;
                Send(1, TouchPhase.Moved, center + shift);
                yield return null;
                if (!Application.isFocused) Call(camera, "UpdateTouchCamera");
                Send(1, TouchPhase.Ended, center + shift);
                yield return null;
                Assert.Less(view.transform.position.x, initial.x - .2f);

                Send(1, TouchPhase.Began, center - shift);
                Send(2, TouchPhase.Began, center + shift);
                yield return null;
                Send(1, TouchPhase.Moved, center - shift * 1.4f);
                Send(2, TouchPhase.Moved, center + shift * 1.4f);
                yield return null;
                if (!Application.isFocused) Call(camera, "UpdateTouchCamera");
                Assert.Less(view.transform.position.y, initial.y - .2f);
                Send(2, TouchPhase.Ended, center + shift * 1.4f);
                yield return null;
                Send(1, TouchPhase.Ended, center - shift * 1.4f);
                yield return null;
                yield return Tap(buttons.Find("Menu").position, false);
                Assert.AreEqual(goal, Get(squad, "Goal"));
                Assert.AreEqual(1, Get(input, "SelectedUnitCount"));
                Call(camera, "FocusOnGroundPoint", Vector3.zero);

                var enemy = Spawn("Orion", new Vector3(12, 0, 3), 1);
                Script("Core.TeamObjectSetup").GetMethod("AssignUnitLayer").Invoke(null,
                    new object[] { enemy, Team(1) });
                Physics.SyncTransforms();
                yield return Tap(Point(enemy.GetComponent<Collider>().bounds.center));
                Assert.AreEqual("Attack", Get(squad, "Order").ToString());
                Assert.AreSame(enemy.transform, Get(squad, "Target"));
                var post = Spawn("Outpost", new Vector3(-14, 0, 12));
                Physics.SyncTransforms();
                yield return Tap(Point(post.GetComponent<BoxCollider>().bounds.center));
                Assert.AreEqual("Capture", Get(squad, "Order").ToString());
                Assert.AreEqual(1, Get(input, "SelectedUnitCount"));
                buttons.Find("Box select").GetComponent<Button>().onClick.Invoke();
                initial = view.transform.position;
                Send(1, TouchPhase.Began, center - shift);
                yield return null;
                Send(1, TouchPhase.Moved, center + shift + Vector2.up * 30);
                yield return null;
                Assert.IsTrue((bool)input.GetType().GetProperty("IsSelectionDragActive").GetValue(null));
                Assert.AreEqual(initial, view.transform.position);
                Send(1, TouchPhase.Ended, center + shift + Vector2.up * 30);
                yield return null;
                Assert.AreEqual("Capture", Get(squad, "Order").ToString());
                buttons.Find("Deselect").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual(0, Get(input, "SelectedUnitCount"));
            }
            finally
            {
                Time.timeScale = previousScale;
                InputSystem.RemoveDevice(screen);
                reset.Invoke(null, null);
            }
        }

        [Test]
        public void DesktopGroundLeftClickClearsAndRightClickMoves()
        {
            using var pointerInput = new PointerInputScope();
            var squad = Form();
            var leader = (Component)Get(squad, "Leader");
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                var view = new GameObject("Desktop camera").AddComponent<UnityEngine.Camera>();
                view.transform.SetParent(_root.transform);
                view.transform.SetPositionAndRotation(new Vector3(0, 20, 10), Quaternion.Euler(90, 0, 0));
                var ground = view.gameObject.AddComponent<BoxCollider>();
                ground.center = Vector3.forward * 20.5f;
                ground.size = new Vector3(60, 60, 1);
                ground.gameObject.layer = LayerMask.NameToLayer("Ground");
                var input = view.gameObject.AddComponent(Script("Units.UnitCommandController"));
                SetMask(input, "_cubeMask", "Ground");
                Call(input, "SelectUnits", (object)new[] { leader.gameObject });
                Physics.SyncTransforms();
                void Click(MouseState state)
                {
                    InputSystem.QueueStateEvent(mouse, state);
                    InputSystem.Update();
                    mouse.MakeCurrent();
                    Call(input, "Update");
                }
                MouseState Idle() => new MouseState { position = view.pixelRect.center };
                Click(Idle().WithButton(MouseButton.Right));
                Assert.IsTrue(mouse.rightButton.wasPressedThisFrame, $"Mouse enabled={mouse.enabled}");
                Assert.AreEqual("Move", Get(squad, "Order").ToString(), $"position={mouse.position.ReadValue()}, selected={Get(input, "SelectedUnitCount")}");
                Assert.AreEqual(1, Get(input, "SelectedUnitCount"));
                Click(Idle());
                Click(Idle().WithButton(MouseButton.Left));
                Click(Idle());
                Assert.AreEqual(0, Get(input, "SelectedUnitCount"));
            }
            finally { InputSystem.RemoveDevice(mouse); }
        }
    }
}
#endif
