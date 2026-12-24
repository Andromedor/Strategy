#if UNITY_EDITOR
using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Strategy.Tests
{
    public sealed class CargoFlightTests
    {
        [Test]
        public void DynamicPressureAndCrosswindAffectActualApproachButNotDelivery()
        {
            var profile = Object.Instantiate(AssetDatabase.LoadMainAssetAtPath("Assets/Balance/CargoAirframe.asset"));
            var carrier = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Barracks.prefab")
                .transform.Find("Carrier"));
            try
            {
                var type = Type.GetType("Strategy.Presentation.CargoFlight, Assembly-CSharp", true);
                var flight = carrier.GetComponent(type);
                var settings = new SerializedObject(flight);
                settings.FindProperty("_airframe").objectReferenceValue = profile;
                settings.ApplyModifiedPropertiesWithoutUndo();
                var force = profile.GetType().GetMethod("AirForce");
                Vector3 Sample(float speed) => (Vector3)force.Invoke(profile,
                    new object[] {Vector3.forward * speed, Vector3.forward});
                Assert.Less(Sample(15).z, 0);
                Assert.Greater(Sample(15).y, 0);
                Assert.AreEqual(Sample(15) * 4, Sample(30));
                var evaluate = type.GetMethod("Evaluate");
                void Pose(float progress) => evaluate.Invoke(flight, new object[] { progress });
                Pose(.11f);
                var calm = carrier.localPosition;
                Pose(0);
                profile.GetType().GetField("Wind").SetValue(profile, Vector3.right * 18);
                Pose(.11f);
                Assert.Greater(carrier.localPosition.x, calm.x + .01f);
                var wind = carrier.localPosition;
                Pose(0);
                for (int i = 1; i <= 11; i++) Pose(i * .01f);
                Assert.Less(Vector3.Distance(wind, carrier.localPosition), .0001f);
                Pose(.5f);
                Assert.AreEqual(0f, carrier.localPosition.x);
                Assert.AreEqual(0f, carrier.localPosition.z);
            }
            finally
            {
                Object.DestroyImmediate(profile);
                Object.DestroyImmediate(carrier.gameObject);
            }
        }

        [TestCase("HeavyFactory")]
        [TestCase("Barracks")]
        [TestCase("MilitaryBase")]
        public void TiltRotorTracksApproachHoverAndRestoredDeparture(string building)
        {
            var data = AssetDatabase.LoadMainAssetAtPath("Assets/Balance/" + building + ".asset");
            var prefab = (GameObject)new SerializedObject(data).FindProperty("_prefab").objectReferenceValue;
            var carrier = Object.Instantiate(prefab.transform.Find("Carrier"));
            try
            {
                var type = Type.GetType("Strategy.Presentation.CargoFlight, Assembly-CSharp", true);
                var flight = carrier.GetComponent(type);
                var evaluate = type.GetMethod("Evaluate");
                float Pose(float p) => (float)evaluate.Invoke(flight, new object[] { p });

                var port = carrier.Find("Duct-1_1/Fan-1_1");
                var starboard = carrier.Find("Duct1_1/Fan1_1");
                var flap = carrier.Find("Flap1");
                Assert.AreEqual(0f, Pose(.01f));
                Assert.Less(carrier.localPosition.z, -20f);
                Assert.Greater(Vector3.Angle(port.parent.localRotation * Vector3.up, Vector3.up), 35f);
                Assert.Greater(Quaternion.Angle(flap.localRotation, Quaternion.identity), 3f);

                Assert.That(Pose(.5f), Is.InRange(.45f, .55f));
                Assert.AreEqual(0f, carrier.localPosition.x);
                Assert.AreEqual(0f, carrier.localPosition.z);
                Assert.Less(Quaternion.Angle(port.parent.localRotation, Quaternion.identity), .1f);
                Assert.Greater(Quaternion.Angle(carrier.Find("Jaw1").localRotation, Quaternion.identity), 55f);
                Quaternion previousPort = port.localRotation;
                Quaternion previousStarboard = starboard.localRotation;
                Pose(.51f);
                float left = Mathf.DeltaAngle(previousPort.eulerAngles.y, port.localEulerAngles.y);
                float right = Mathf.DeltaAngle(previousStarboard.eulerAngles.y, starboard.localEulerAngles.y);
                Assert.Less(left * right, 0);

                Assert.AreEqual(1f, Pose(.935f));
                Assert.Greater(carrier.localPosition.z, 0f);
                var parts = carrier.GetComponentsInChildren<Transform>();
                var rotations = Array.ConvertAll(parts, part => part.localRotation);
                var exit = carrier.localPosition;
                Pose(.2f);
                Pose(.935f);
                Assert.AreEqual(exit, carrier.localPosition);
                for (int i = 0; i < parts.Length; i++)
                    Assert.Less(Quaternion.Angle(rotations[i], parts[i].localRotation), .1f, parts[i].name);
            }
            finally
            {
                Object.DestroyImmediate(carrier.gameObject);
            }
        }
    }
}
#endif
