using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Strategy.Tests
{
    public sealed class CameraBoundsPlayModeTests
    {
        [UnityTest]
        public IEnumerator CameraRetainsStablePitchAllowsOverscanAndZoomOut()
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene map = SceneManager.CreateScene("CameraBoundaryFixture");
            SceneManager.SetActiveScene(map);
            var boundary = new GameObject("MapBoundary");
            var border = new GameObject("RedBorder");
            border.transform.SetParent(boundary.transform);
            var line = border.AddComponent<LineRenderer>();
            line.positionCount = 4;
            line.SetPositions(new[]
            {
                new Vector3(-125f,0f,-100f), new Vector3(125f,0f,-100f),
                new Vector3(125f,0f,100f), new Vector3(-125f,0f,100f)
            });
            var go = new GameObject("Test Camera");
            var camera = go.AddComponent<Camera>();
            camera.enabled = false;
            camera.aspect = 2.3f;
            camera.fieldOfView = 60f;
            camera.transform.SetPositionAndRotation(new Vector3(600f, 30f, -700f), Quaternion.Euler(40f, 31f, 0f));
            Type controllerType = Type.GetType("Strategy.Camera.CameraController, Assembly-CSharp", true);
            var controller = go.AddComponent(controllerType);
            var minimapObject = new GameObject("Test minimap camera");
            var mapCamera = minimapObject.AddComponent<Camera>();
            mapCamera.enabled = false;
            mapCamera.orthographic = true;
            mapCamera.orthographicSize = 100f;
            mapCamera.aspect = 1.25f;
            mapCamera.transform.SetPositionAndRotation(new Vector3(0f,300f,0f), Quaternion.Euler(90f,0f,0f));
            var minimapView = new GameObject("Test minimap", typeof(RectTransform), typeof(RawImage));
            Type navigationType = Type.GetType("Strategy.UI.MinimapNavigation, Assembly-CSharp", true);
            var navigation = minimapView.AddComponent(navigationType);
            navigationType.GetMethod("Configure").Invoke(navigation, new object[] { mapCamera, controller });
            var focus = controllerType.GetMethod("FocusOnGroundPoint");
            var zoom = controllerType.GetMethod("ZoomByNotches", BindingFlags.Instance | BindingFlags.NonPublic);
            try
            {
                yield return null;
                yield return null;
                AssertFocusInsideOverscan(camera);
                AssertPitch(camera);

                camera.transform.SetPositionAndRotation(new Vector3(-400f, 34f, 300f), Quaternion.Euler(45f, 125f, 0f));
                yield return null;
                AssertFocusInsideOverscan(camera);
                AssertPitch(camera);

                camera.transform.rotation = Quaternion.Euler(58f, 0f, 0f);
                focus.Invoke(controller, new object[] { new Vector3(125f, 0f, 0f) });
                Bounds footprint = Footprint(camera);
                Assert.Greater(footprint.max.x, 125.5f, "Camera must be able to see past the red edge");
                AssertFocusInsideOverscan(camera);
                focus.Invoke(controller, new object[] { new Vector3(300f, 0f, 0f) });
                Assert.That(GroundFocus(camera).x, Is.EqualTo(137f).Within(.05f));
                AssertPitch(camera);

                var spawn = new Vector3(-107f, .05f, -72f);
                focus.Invoke(controller, new object[] { spawn });
                Vector3 target = camera.WorldToViewportPoint(spawn);
                Assert.Greater(target.z, 0f);
                Assert.That(target.x, Is.EqualTo(.5f).Within(.05f));
                Assert.That(target.y, Is.EqualTo(.5f).Within(.05f));
                AssertPitch(camera);

                // Великий zoom має зберігатися навіть якщо viewport ширший за межі карти.
                focus.Invoke(controller, new object[] { Vector3.zero });
                zoom.Invoke(controller, new object[] { -20f });
                yield return null;
                Assert.That(camera.transform.position.y, Is.EqualTo(60f).Within(.02f));
                AssertPitch(camera);
                AssertFocusInsideOverscan(camera);
                var uv = new Vector2(.8f,.25f);
                var mapRay = mapCamera.ViewportPointToRay(new Vector3(uv.x,uv.y,0f));
                Assert.IsTrue(new Plane(Vector3.up,Vector3.zero).Raycast(mapRay, out float distance));
                Vector3 expected = mapRay.GetPoint(distance);
                navigationType.GetMethod("PanUv", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(navigation, new object[] { uv });
                Assert.That(Vector3.Distance(GroundFocus(camera), expected), Is.LessThan(.1f));
                Assert.That(camera.transform.position.y, Is.EqualTo(60f).Within(.02f));
                zoom.Invoke(controller, new object[] { 3f });
                Assert.Less(camera.transform.position.y, 60f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(minimapView);
                UnityEngine.Object.DestroyImmediate(minimapObject);
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(boundary);
                SceneManager.SetActiveScene(previous);
            }
            yield return SceneManager.UnloadSceneAsync(map);
        }

        private static void AssertPitch(Camera camera) =>
            Assert.That(camera.transform.eulerAngles.x, Is.EqualTo(58f).Within(.1f));

        private static Bounds Footprint(Camera camera)
        {
            var ground = new Plane(Vector3.up, Vector3.zero);
            Bounds result = default;
            bool first = true;
            for (int y = 0; y <= 1; y++)
            for (int x = 0; x <= 1; x++)
            {
                Ray ray = camera.ViewportPointToRay(new Vector3(x,y,0f));
                Assert.IsTrue(ground.Raycast(ray,out float distance));
                Vector3 point = ray.GetPoint(distance);
                if (first) { result = new Bounds(point, Vector3.zero); first = false; }
                else result.Encapsulate(point);
            }
            return result;
        }

        private static Vector3 GroundFocus(Camera camera)
        {
            var ray = camera.ViewportPointToRay(new Vector3(.5f,.5f,0f));
            Assert.IsTrue(new Plane(Vector3.up,Vector3.zero).Raycast(ray,out float distance));
            return ray.GetPoint(distance);
        }

        private static void AssertFocusInsideOverscan(Camera camera)
        {
            Vector3 point = GroundFocus(camera);
            Assert.That(point.x, Is.InRange(-137.05f,137.05f));
            Assert.That(point.z, Is.InRange(-112.05f,112.05f));
        }
    }
}