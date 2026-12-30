using System;
using System.Reflection;
using NUnit.Framework;

namespace Strategy.Tests
{
    public sealed class OnlineProtocolTests
    {
        [Test]
        public void WireRoundTripPreservesStateAndRejectsInvalidPacket()
        {
            var type = Type.GetType("Strategy.Networking.OnlineWire, Assembly-CSharp", true);
            var pack = type.GetMethod("Pack", BindingFlags.Public | BindingFlags.Static);
            var unpack = type.GetMethod("Unpack", BindingFlags.Public | BindingFlags.Static);
            string original = new string('x', 10000) + "загін";
            string wire = (string)pack.Invoke(null, new object[] { original });
            Assert.AreEqual(original, unpack.Invoke(null, new object[] { wire }));
            Assert.Less(wire.Length, original.Length);
            Assert.Throws<TargetInvocationException>(() => unpack.Invoke(null, new object[] { "not base64" }));
        }
    }
}
