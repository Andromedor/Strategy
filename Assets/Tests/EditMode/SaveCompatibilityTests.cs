using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;

namespace Strategy.Tests
{
    public sealed class SaveCompatibilityTests
    {
        [TestCase("1", false)]
        [TestCase("2", true)]
        public void MissingRecoveryFieldsDefaultToZeroWithoutChangingEquipment(string version, bool unarmed)
        {
            var snapshotType = Type.GetType("Strategy.Save.SaveGameSnapshot, Assembly-CSharp", true);
            string equipment = unarmed ? ",\"unarmed\":true" : "";
            string json = "{\"version\":\"" + version + "\",\"units\":[{\"unitId\":\"iris\",\"currentHealth\":12" +
                          equipment + "}]}";
            object snapshot = JsonUtility.FromJson(json, snapshotType);
            var units = (IList)snapshotType.GetField("units").GetValue(snapshot);
            object unit = units[0];
            object Read(string field) => unit.GetType().GetField(field).GetValue(unit);
            Assert.AreEqual(12f, Read("currentHealth"));
            Assert.AreEqual(unarmed, Read("unarmed"));
            Assert.AreEqual(0f, Read("recoveryRemaining"));
            Assert.AreEqual(0f, Read("immobilizationRemaining"));
        }
    }
}
