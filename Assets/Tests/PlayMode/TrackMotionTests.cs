#if UNITY_EDITOR
using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace Strategy.Tests
{
    public sealed class TrackMotionTests
    {
        private static Type Script(string name) => Type.GetType("Strategy.Units." + name + ", Assembly-CSharp", true);
        private const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;

        [TestCase(0f, 0f, 0f, 0f)]
        [TestCase(2f, 0f, 2f, 2f)]
        [TestCase(-2f, 0f, -2f, -2f)]
        [TestCase(0f, 90f, 1.570796f, -1.570796f)]
        [TestCase(0f, -90f, -1.570796f, 1.570796f)]
        [TestCase(2f, 45f, 2.785398f, 1.214602f)]
        public void TrackTravelMatchesHullMotion(float distance, float yaw, float left, float right)
        {
            var before = Vector3.forward;
            var after = Quaternion.Euler(0, yaw, 0) * before;
            float angle = Mathf.Deg2Rad * yaw;
            var chord = yaw == 0 ? before * distance :
                new Vector3(1 - Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (distance / angle);
            var method = Script("TrackedVehicleMotor").GetMethod("MeasureTravel",
                BindingFlags.NonPublic | BindingFlags.Static);
            var travel = (Vector2)method.Invoke(null, new object[]{chord, before, after, 1f});
            Assert.AreEqual(left, travel.x, .0001f);
            Assert.AreEqual(right, travel.y, .0001f);
        }

        [TestCase("MeadleTank", 7)]
        [TestCase("SelfPropelledArtillery", 8)]
        public void PadsAndWheelsFollowBothSides(string unit, int count)
        {
            var data = AssetDatabase.LoadMainAssetAtPath("Assets/Balance/" + unit + ".asset");
            var prefab = (GameObject)new SerializedObject(data).FindProperty("_prefab").objectReferenceValue;
            var scene = new GameObject("Track test");
            try
            {
                scene.SetActive(false);
                var body = Object.Instantiate(prefab, scene.transform);
                body.GetComponent<NavMeshAgent>().enabled = false;
                scene.SetActive(true);
                var animator = body.GetComponent(Script("TankTrackAnimator"));
                var visual = body.transform.Find("Track Motion Visuals");
                var left = body.transform.Find("Frame/Suspension-1");
                var right = body.transform.Find("Frame/Suspension1");
                Assert.AreEqual(count, left.childCount);
                Assert.AreEqual(count, right.childCount);
                var advance = animator.GetType().GetMethod("Advance", PrivateInstance);
                Vector3 top = visual.GetChild(1).localPosition;
                Vector3 bottom = visual.GetChild(1 + visual.childCount / 4).localPosition;
                advance.Invoke(animator, new object[]{ .1f, -.1f });
                Assert.AreEqual(.1f, visual.GetChild(1).localPosition.z - top.z, .0001f);
                Assert.AreEqual(-.1f, visual.GetChild(1 + visual.childCount / 4).localPosition.z - bottom.z, .0001f);
                for (int i = 0; i < count; i++)
                {
                    float radius = i == 0 || i == count - 1 ? .353f : .306f;
                    float pitch = .1f / radius * Mathf.Rad2Deg;
                    Assert.AreEqual(pitch, Mathf.DeltaAngle(0, left.GetChild(i).localEulerAngles.x), .001f);
                    Assert.AreEqual(-pitch, Mathf.DeltaAngle(0, right.GetChild(i).localEulerAngles.x), .001f);
                }
                advance.Invoke(animator, new object[]{ -.1f, .1f });
                Assert.Less(Vector3.Distance(visual.GetChild(1).localPosition, top), .0001f);
            }
            finally { Object.DestroyImmediate(scene); }
        }
    }
}
#endif
