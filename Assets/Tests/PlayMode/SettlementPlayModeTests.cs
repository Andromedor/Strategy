#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

namespace Strategy.Tests
{
    public sealed class SettlementPlayModeTests
    {
        private static Type Script(string n)=>Type.GetType("Strategy.Buildings."+n+", Assembly-CSharp",true);
        private static object Read(Component c,string n)=>c.GetType().GetProperty(n).GetValue(c);
        private static void Write(Component c,string n,object value)=>c.GetType().GetField(n,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(c,value);
        private static object Call(Component c,string n,params object[] args)=>c.GetType().GetMethod(n).Invoke(c,args);

        [UnityTest]
        public IEnumerator DestructibleSettlementKeepsAuthorityAndRestoresWithoutReplaying()
        {
            var root=new GameObject("Settlement_Zone_Test_Building");
            root.SetActive(false);
            var visual=GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name="Walls";visual.transform.SetParent(root.transform,false);
            visual.transform.localPosition=Vector3.up;visual.transform.localScale=new Vector3(3,2,3);
            var obstacle=visual.AddComponent<NavMeshObstacle>();obstacle.carving=true;
            var slots=new GameObject("InteriorSlots");slots.transform.SetParent(root.transform,false);
            new GameObject("Slot").transform.SetParent(slots.transform,false);
            var ruins=GameObject.CreatePrimitive(PrimitiveType.Cube);
            ruins.name="DestroyedVisual";ruins.transform.SetParent(root.transform,false);
            ruins.transform.localScale=new Vector3(2,.2f,2);
            Object.DestroyImmediate(ruins.GetComponent<Collider>());ruins.SetActive(false);
            var interior=root.AddComponent(Script("BattlefieldInterior"));
            var destruction=root.AddComponent(Script("DestructibleBuilding"));
            Write(interior,"_maxHealth",1000f);Write(interior,"_slots",slots.transform);
            Write(interior,"_destroyedVisual",ruins);
            root.SetActive(true);
            try
            {
                Assert.AreEqual(1000f,Read(destruction,"CurrentHealth"));
                Assert.IsTrue((bool)Call(interior,"Contains",root.transform.position));
                Call(destruction,"TakeDamage",600f);
                Assert.AreEqual(400f,Read(interior,"CurrentHealth"));
                Assert.IsTrue((bool)Read(destruction,"IsSmoking"));
                Call(destruction,"TakeDamage",500f);
                Assert.IsTrue((bool)Read(interior,"IsDestroyed"));
                Assert.IsFalse((bool)Call(interior,"Contains",root.transform.position));
                Assert.IsFalse(obstacle.gameObject.activeInHierarchy,"Intact carving lasts only until gameplay death.");
                Assert.IsTrue(ruins.activeSelf);
                Assert.IsFalse((bool)Read(destruction,"IsSmoking"));
                Assert.IsTrue((bool)Read(destruction,"IsCollapsing"));
                Assert.IsFalse(ruins.GetComponent<Renderer>().enabled);
                yield return new WaitForSeconds(1.3f);
                Assert.IsFalse((bool)Read(destruction,"IsCollapsing"));
                Assert.IsTrue(ruins.GetComponent<Renderer>().enabled);
                Call(interior,"RestoreHealth",1000f);
                Assert.IsTrue(obstacle.gameObject.activeInHierarchy);
                Assert.IsFalse(ruins.activeSelf);
                Call(interior,"RestoreHealth",0f);
                Assert.IsTrue(ruins.GetComponent<Renderer>().enabled);
                Assert.IsFalse((bool)Read(destruction,"IsCollapsing"),"Loading a ruined structure does not replay collapse.");
                Call(interior,"RestoreHealth",1000f);
                Write(interior,"_slots",null);
                Assert.IsFalse((bool)Call(interior,"Contains",root.transform.position),"Non-garrisonable fences must not become interiors.");
            }
            finally{Object.Destroy(root);}
            yield return null;
        }
    }
}
#endif