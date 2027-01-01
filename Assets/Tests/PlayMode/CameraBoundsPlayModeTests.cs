using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Strategy.Tests
{
    public sealed class CameraBoundsPlayModeTests
    {
        [UnityTest]
        public IEnumerator CameraViewportStaysInsidePlayableMapAfterFocusAndPan()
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
            try
            {
                yield return null;
                yield return null;
                AssertViewport(camera);
                controllerType.GetMethod("FocusOnGroundPoint").Invoke(controller, new object[] { new Vector3(-130f,0f,102f) });
                AssertViewport(camera);
                camera.transform.SetPositionAndRotation(new Vector3(-400f, 38f, 300f), Quaternion.Euler(45f, 125f, 0f));
                yield return null;
                yield return null;
                AssertViewport(camera);

                // Стартова база стоїть за 18 м від краю. Самих перевірок кутів огляду недостатньо.
                camera.transform.rotation = Quaternion.Euler(40f, 0f, 0f);
                var spawn = new Vector3(-107f, .05f, -72f);
                controllerType.GetMethod("FocusOnGroundPoint").Invoke(controller, new object[] { spawn });
                AssertViewport(camera);
                Vector3 target = camera.WorldToViewportPoint(spawn);
                Assert.Greater(target.z, 0f);
                Assert.That(target.x, Is.InRange(.1f, .9f));
                Assert.That(target.y, Is.InRange(.1f, .9f));

                camera.orthographic = true;
                camera.orthographicSize = 120f;
                yield return null;
                AssertViewport(camera);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(boundary);
                SceneManager.SetActiveScene(previous);
            }
            yield return SceneManager.UnloadSceneAsync(map);
        }

        private static void AssertViewport(Camera camera)
        {
            var ground = new Plane(Vector3.up, Vector3.zero);
            for (int y = 0; y <= 1; y++)
            for (int x = 0; x <= 1; x++)
            {
                Ray ray = camera.ViewportPointToRay(new Vector3(x,y,0f));
                Assert.IsTrue(ground.Raycast(ray,out float distance));
                Vector3 point = ray.GetPoint(distance);
                Assert.That(point.x, Is.InRange(-125.05f,125.05f));
                Assert.That(point.z, Is.InRange(-100.05f,100.05f));
            }
        }
    }
}
