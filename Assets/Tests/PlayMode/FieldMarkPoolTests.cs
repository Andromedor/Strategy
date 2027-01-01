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
        public void VehicleHeadlampsSwitchAsPairAtNightAndRemainOffInRainyDaylight()
        {
            var fieldType=Type.GetType("Strategy.Presentation.FieldEffects, Assembly-CSharp",true);
            var rainType=Type.GetType("Strategy.Weather.Rain, Assembly-CSharp",true);
            var fogType=Type.GetType("Strategy.Maps.FogOfWar, Assembly-CSharp",true);
            const BindingFlags priv=BindingFlags.Instance|BindingFlags.NonPublic;
            var fogProperty=fogType.GetProperty("Active");
            var fogSetter=fogProperty.GetSetMethod(true);
            var priorFog=fogProperty.GetValue(null);
            var priorColor=RenderSettings.fogColor;
            float priorDensity=RenderSettings.fogDensity,priorAmbient=RenderSettings.ambientIntensity,priorReflection=RenderSettings.reflectionIntensity;
            var root=new GameObject("Inactive headlamp test");
            root.SetActive(false);
            var vehicle=new GameObject("Headlamp test vehicle");
            try
            {
                fogSetter.Invoke(null,new object[]{null});
                var camera=root.AddComponent<Camera>();
                camera.transform.SetPositionAndRotation(new Vector3(0,15,-10),Quaternion.Euler(55,0,0));
                var field=root.AddComponent(fieldType);
                fieldType.GetField("_view",priv).SetValue(field,camera);
                var lights=(Light[])fieldType.GetField("_lights",priv).GetValue(field);
                var shafts=(MeshRenderer[])fieldType.GetField("_shafts",priv).GetValue(field);
                var cones=(MaterialPropertyBlock[])fieldType.GetField("_cones",priv).GetValue(field);
                for(int i=0;i<2;i++)
                {
                    var light=new GameObject("Pair light"); light.transform.SetParent(root.transform);
                    lights[i]=light.AddComponent<Light>();
                    shafts[i]=light.AddComponent<MeshRenderer>();
                    cones[i]=new MaterialPropertyBlock();
                }
                var weather=root.AddComponent(rainType);
                var sunObject=new GameObject("Test Sun");sunObject.transform.SetParent(root.transform);
                var sun=sunObject.AddComponent<Light>();
                rainType.GetField("_light",priv).SetValue(weather,sun);
                var time=rainType.GetMethod("SetTimeOfDay");
                var night=rainType.GetProperty("NightFactor");
                var updatePair=fieldType.GetMethod("UpdateVehiclePair",priv);
                Vector3 offset=new(.8f,.95f,2.3f);
                bool Update(float wet)=>(bool)updatePair.Invoke(field,new object[]{0,vehicle.transform,offset,(float)night.GetValue(weather),wet});

                time.Invoke(weather,new object[]{.5f});
                rainType.GetMethod("Apply").Invoke(weather,new object[]{1f});
                float daylight=sun.intensity;
                Assert.AreEqual(0f,(float)night.GetValue(weather),.001f);
                Assert.IsFalse(Update(1f));
                Assert.IsFalse(lights[0].enabled || lights[1].enabled || shafts[0].enabled || shafts[1].enabled);

                time.Invoke(weather,new object[]{0f});
                Assert.AreEqual(1f,(float)night.GetValue(weather),.001f);
                Assert.Less(sun.intensity,daylight);
                Assert.IsTrue(Update(1f));
                Assert.IsTrue(lights[0].enabled && lights[1].enabled && shafts[0].enabled && shafts[1].enabled);
                Assert.AreEqual(lights[0].intensity,lights[1].intensity,.001f);
                Assert.AreEqual(1.6f,Vector3.Distance(lights[0].transform.position,lights[1].transform.position),.01f);
                Assert.AreEqual(vehicle.transform.position.z+offset.z,lights[0].transform.position.z,.01f);
                time.Invoke(weather,new object[]{.75f});
                Assert.That((float)night.GetValue(weather),Is.InRange(.1f,.9f));
                Assert.IsTrue(Update(1f));
                Assert.Less(lights[0].intensity,50f);
                Assert.AreEqual(lights[0].intensity,lights[1].intensity,.001f);
                time.Invoke(weather,new object[]{.5f});
                Assert.IsFalse(Update(1f));
                Assert.IsFalse(lights[0].enabled || lights[1].enabled || shafts[0].enabled || shafts[1].enabled);
            }
            finally
            {
                Object.DestroyImmediate(vehicle);Object.DestroyImmediate(root);
                fogSetter.Invoke(null,new[]{priorFog});
                RenderSettings.fogColor=priorColor;RenderSettings.fogDensity=priorDensity;
                RenderSettings.ambientIntensity=priorAmbient;RenderSettings.reflectionIntensity=priorReflection;
                Shader.SetGlobalFloat("_FieldRain",0);
            }
        }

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
        public void FarZoomEffectsRemainVisibleButOffscreenEffectsAreCulled()
        {
            var fieldType = Type.GetType("Strategy.Presentation.FieldEffects, Assembly-CSharp", true);
            var combatType = Type.GetType("Strategy.Presentation.CombatFx, Assembly-CSharp", true);
            var root = new GameObject("Inactive far zoom FX test");
            root.SetActive(false);
            try
            {
                var view = root.AddComponent<Camera>();
                view.fieldOfView = 60f;
                view.aspect = 16f / 9f;
                view.transform.SetPositionAndRotation(new Vector3(0, 60, 0), Quaternion.Euler(58, 0, 0));
                var field = root.AddComponent(fieldType);
                fieldType.GetField("_view", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(field, view);
                var inView = fieldType.GetMethod("InView", BindingFlags.Instance | BindingFlags.NonPublic);
                var inCombatView = combatType.GetMethod("InCameraView", BindingFlags.Static | BindingFlags.NonPublic);
                var plane = new Plane(Vector3.up, Vector3.zero);
                Ray ray = view.ViewportPointToRay(new Vector3(.96f, .96f));
                Assert.IsTrue(plane.Raycast(ray, out float distance));
                Vector3 impact = ray.GetPoint(distance);
                Assert.Greater(Vector3.Distance(view.transform.position, impact), 100f);
                Assert.Less(Vector3.Distance(view.transform.position, impact), 220f);
                Assert.IsTrue((bool)inView.Invoke(field, new object[] { impact, 0f }));
                Assert.IsTrue((bool)inCombatView.Invoke(null, new object[] { view, impact, .12f }));
                Vector3 offscreen = view.ViewportToWorldPoint(new Vector3(1.6f, .5f, 110f));
                Assert.IsFalse((bool)inView.Invoke(field, new object[] { offscreen, .07f }));
                Assert.IsFalse((bool)inCombatView.Invoke(null, new object[] { view, offscreen, .12f }));

                foreach (string name in new[] { "PC", "Mobile" })
                {
                    var assets = UnityEditor.AssetDatabase.LoadAllAssetsAtPath("Assets/Settings/" + name + "_Renderer.asset");
                    var decal = Array.Find(assets, asset => asset && asset.GetType().Name == "DecalRendererFeature");
                    Assert.IsNotNull(decal);
                    Assert.AreEqual(220f, new UnityEditor.SerializedObject(decal)
                        .FindProperty("m_Settings.maxDrawDistance").floatValue);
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
                Assert.AreEqual(220f,(float)projectorType.GetProperty("drawDistance").GetValue(projector),.01f);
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
