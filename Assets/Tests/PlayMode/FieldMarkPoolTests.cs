#if UNITY_EDITOR
using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Strategy.Tests
{
    public sealed class FieldMarkPoolTests
    {
        [Test]
        public void AmbientRingDoesNotOverwriteImpactSeeds()
        {
            var type = Type.GetType("Strategy.Presentation.FieldEffects, Assembly-CSharp",true);
            var root = new GameObject("Inactive aerosol ring test");
            root.SetActive(false);
            try
            {
                var field = root.AddComponent(type);
                var next = type.GetMethod("NextSeed",BindingFlags.Instance|BindingFlags.NonPublic);
                Assert.IsNotNull(next);
                int impactStart = (int)next.Invoke(field,new object[] {true});
                Assert.AreEqual(512*3,impactStart);
                for(int i=0;i<768*3;i++)
                {
                    int ambient = (int)next.Invoke(field,new object[] {false});
                    Assert.That(ambient,Is.InRange(0,511*3));
                }
                // Атмосферні записи не можуть перемістити індекс наступної вибухової частинки.
                Assert.AreEqual(impactStart+3,(int)next.Invoke(field,new object[] {true}));
                for(int i=0;i<256;i++)
                {
                    int impact = (int)next.Invoke(field,new object[] {true});
                    Assert.That(impact,Is.InRange(512*3,767*3));
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void CraterPoolReuses150MarksAndAlignsToSurface()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Graphics device required");
            var managerType = Type.GetType("Strategy.Presentation.CraterPoolManager, Assembly-CSharp", true);
            var poolType = managerType.GetNestedType("MarkPool", BindingFlags.NonPublic);
            var material = Resources.Load<Material>("FieldMarks/Crater");
            Assert.IsNotNull(material,"Run FieldMarkSetup.Build before this test");
            const int capacity = 150;
            var root = new GameObject("Crater pool test root");
            try
            {
                object pool = Activator.CreateInstance(poolType, root.transform, capacity, material, false, null);
                var place = poolType.GetMethod("Place");
                Vector3 normal = new Vector3(.21f,.95f,.2f).normalized;
                for (int i = 0; i < capacity+12; i++)
                    place.Invoke(pool,new object[] { new Vector3(i,0,0),normal,Vector3.forward,
                        2f,2f,1f,45f,false,.8f });
                Assert.AreEqual(capacity,poolType.GetProperty("Count").GetValue(pool));
                Assert.AreEqual(capacity,poolType.GetProperty("Allocated").GetValue(pool));
                Assert.AreEqual(capacity,root.transform.childCount);
                Transform reused = root.transform.GetChild(11);
                Assert.AreEqual(capacity+11,reused.position.x,.01f);
                Assert.Greater(Vector3.Dot(-reused.forward,normal),.999f);
                Type projectorType = Type.GetType("UnityEngine.Rendering.Universal.DecalProjector, Unity.RenderPipelines.Universal.Runtime",true);
                var projector = reused.GetComponent(projectorType);
                Assert.IsNotNull(projector);
                Assert.AreEqual(70f,(float)projectorType.GetProperty("drawDistance").GetValue(projector),.01f);
                Assert.AreEqual(.8f,(float)projectorType.GetProperty("fadeScale").GetValue(projector),.01f);
                poolType.GetMethod("Fade").Invoke(pool,new object[] {Time.time+46f,null});
                Assert.AreEqual(0,poolType.GetProperty("Count").GetValue(pool));
                place.Invoke(pool,new object[] { Vector3.zero,Vector3.up,Vector3.forward,2f,2f,1f,45f,false,1f });
                Assert.AreEqual(1,poolType.GetProperty("Count").GetValue(pool));
                Assert.AreEqual(capacity,poolType.GetProperty("Allocated").GetValue(pool));
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
#endif
