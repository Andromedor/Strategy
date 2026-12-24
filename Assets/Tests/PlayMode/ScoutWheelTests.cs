#if UNITY_EDITOR
using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Strategy.Tests
{
    public sealed class ScoutWheelTests
    {
        private const float Wheelbase = 2.26f;
        private const float Side = 1.054f;

        private static (float yaw, float ratio) Sample(float x, bool front, float tangent)
        {
            var type = Type.GetType("Strategy.Units.WheeledVehicleAnimator, Assembly-CSharp", true);
            var calculate = type.GetMethod("WheelMotion", BindingFlags.Static | BindingFlags.NonPublic);
            var point = new Vector3(x, 0, front ? Wheelbase : 0f);
            return ((float, float))calculate.Invoke(null, new object[] { Wheelbase, point, front, tangent });
        }

        [TestCase(-1f)]
        [TestCase(1f)]
        public void InnerWheelSteersMoreAndCoversLessDistance(float sign)
        {
            float tangent = sign * .5f;
            var inner = Sample(sign * Side, true, tangent);
            var outer = Sample(-sign * Side, true, tangent);
            var rear = Sample(sign * Side, false, tangent);
            Assert.Greater(inner.yaw * sign, outer.yaw * sign);
            Assert.Greater(outer.yaw * sign, 0f);
            Assert.Less(inner.ratio, outer.ratio);
            Assert.Less(rear.ratio, inner.ratio);
            Assert.AreEqual(0f, rear.yaw);
            float radius = sign * Side + Wheelbase / Mathf.Tan(inner.yaw * Mathf.Deg2Rad);
            Assert.AreEqual(Wheelbase / tangent, radius, .0001f);
        }

        [Test]
        public void StraightTravelHasUnitRatioOnBothAxles()
        {
            Assert.AreEqual((0f, 1f), Sample(Side, true, 0));
            Assert.AreEqual((0f, 1f), Sample(-Side, false, 0));
        }
    }
}
#endif
