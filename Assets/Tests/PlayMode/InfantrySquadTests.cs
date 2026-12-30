#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Strategy.Tests
{
    public sealed class InfantrySquadTests
    {
        private static Type Script(string name) => Type.GetType("Strategy." + name + ", Assembly-CSharp", true);
        private static readonly Type Combat = Script("Units.UnitCombat");
        private static readonly Type Squad = Script("Units.SquadController");
        private static readonly Type Side = Script("Units.TeamType");
        private static object Team(int index) => Enum.ToObject(Side, index);
        private static Object Data(string name) => AssetDatabase.LoadMainAssetAtPath("Assets/Balance/" + name + ".asset");
        private static object Get(object o, string key) => o.GetType().GetProperty(key).GetValue(o);
        private static object Call(object o, string key, params object[] args) => o.GetType()
            .GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            .Single(m => m.Name == key && m.GetParameters().Length == args.Length).Invoke(o, args);
        private static Component[] All => ((IEnumerable)Combat.GetField("All").GetValue(null)).Cast<Component>().ToArray();
        private GameObject _root;
        private Component _money;
        private NavMeshData _mesh;
        private NavMeshDataInstance _instance;
        private int Cash => (int)Call(_money, "GetResource", Team(0));

        [SetUp]
        public void Setup()
        {
            _root = new GameObject("Squad test");
            _money = _root.AddComponent(Script("Core.ResourceManager"));
            Call(_money, "SetResource", Team(0), 4000);
            _mesh = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0),
                new List<NavMeshBuildSource> { new() { shape = NavMeshBuildSourceShape.Box,
                    size = new Vector3(160, 1, 160), transform = Matrix4x4.Translate(Vector3.down * .5f) } },
                new Bounds(Vector3.zero, new Vector3(165, 10, 165)), Vector3.zero, Quaternion.identity);
            _instance = NavMesh.AddNavMeshData(_mesh);
        }

        [TearDown]
        public void Cleanup()
        {
            foreach (Component weapon in ((IEnumerable)Script("Units.InfantryWeapon")
                .GetProperty("Dropped").GetValue(null)).Cast<Component>().ToArray())
                if (weapon) Object.DestroyImmediate(weapon.gameObject);
            Object.DestroyImmediate(_root);
            var runtime = GameObject.Find("Runtime Objects");
            if (runtime) Object.DestroyImmediate(runtime);
            _instance.Remove();
            Object.DestroyImmediate(_mesh);
        }

        private GameObject Spawn(string name, Vector3 position, int side = 0)
        {
            var prefab = name == "Outpost" ? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Outpost.prefab")
                : (GameObject)Get(Data(name), "Prefab");
            var obj = Object.Instantiate(prefab, position, Quaternion.identity, _root.transform);
            var team = obj.GetComponent(Script("Units.TeamComponent"));
            if (team) Call(team, "SetTeam", Team(side));
            return obj;
        }

        private object Form()
        {
            var roster = Array.CreateInstance(Combat, 5);
            string[] names = { "Orion", "Orion", "Iris", "Vega", "Bastion" };
            for (int i = 0; i < 5; i++)
                roster.SetValue(Spawn(names[i], new Vector3(i * 2, 0, 0)).GetComponent(Combat), i);
            return Squad.GetMethod("Form").Invoke(null, new object[] { Data("Generalist"), roster });
        }

        private static bool Order(string type, GameObject[] actors, int option = 0, Transform target = null, int team = 0)
        {
            var cmd = Script("Core.PlayerCommand").GetMethod("Order").Invoke(null, new object[] {
                Enum.Parse(Script("Core.PlayerCommandType"), type), Team(team), 0, actors, Vector3.right * 15, target, option });
            return (bool)Script("Core.PlayerCommandExecutor").GetMethod("Execute").Invoke(null, new[] { cmd });
        }

        [TestCase("Assault", "IIOVAIVIOA")]
        [TestCase("AntiTank", "BBOOIBOBOI")]
        [TestCase("Generalist", "OOIVBIAOIL")]
        [TestCase("Sharpshooters", "LLIIOIOLIO")]
        public void RosterAndProduction(string type, string expected)
        {
            var data = Data(type);
            var slots = (Array)data.GetType().GetField("Slots").GetValue(data);
            string names = string.Concat(slots.Cast<object>().Select(role => ((Object)Get(role,"Model")).name[0]));
            Assert.AreEqual(expected, names);
            CollectionAssert.AreEqual(new[] { 5, 7, 10 }, Enumerable.Range(0, 3).Select(i => Call(data, "Capacity", i)));
            var item = Data(type + "Production");
            Assert.AreSame(data, Get(item, "Squad"));
            Assert.Greater((int)Get(item, "Cost"), 100);
        }

        [UnityTest]
        public IEnumerator OneOrderOnePaymentAndFiveDistinctSoldiers()
        {
            var factory = Spawn("Barracks", Vector3.zero).GetComponent(Script("Buildings.BuildingProduction"));
            var item = Data("GeneralistProduction");
            Assert.IsFalse((bool)Call(factory, "AddToQueue", Data("IrisProduction")));
            Assert.IsTrue((bool)Call(factory, "AddToQueue", item));
            Assert.AreEqual(3850, Cash);
            Assert.AreEqual(1, Get(factory, "PendingWorkCount"));
            Call(factory, "RestoreProductionState", item, 0f, null);
            float limit = Time.time + 6;
            while (All.Length < 5 && Time.time < limit) yield return null;
            Assert.AreEqual(5, All.Length);
            Assert.AreEqual(1, All.Select(c => Get(c,"Squad")).Distinct().Count());
            Assert.IsNotNull(Get(All[0],"Squad"));
            Assert.AreEqual(3850, Cash);
            Assert.IsTrue(All.All(u => u.GetComponent<NavMeshAgent>().isOnNavMesh));
        }

        [Test]
        public void HoldKeepsDispersedGuardsAtTheirAssignedPositions()
        {
            var squad = Form();
            var guard = All[1].GetComponent<NavMeshAgent>();
            Assert.IsTrue(guard.Warp(Vector3.right * 14));
            Assert.IsTrue((bool)Call(squad, "Hold"));
            Call(squad, "Tick", 1f);
            Assert.IsFalse(guard.pathPending || guard.hasPath);
        }

        [Test]
        public void HoldingSquadLetsSoldierClearAnAlliedVehicleCorridor()
        {
            var squad = Form();
            Assert.IsTrue((bool)Call(squad, "Hold"));
            var guard = All[1].GetComponent<NavMeshAgent>();
            var traffic = Script("Units.UnitTrafficCoordinator");
            var coordinator = traffic.GetMethod("Ensure").Invoke(null, new object[] { guard.gameObject });
            Assert.IsTrue(guard.Warp(guard.transform.position + Vector3.forward * 1.5f));
            var from = guard.transform.position - Vector3.forward * 4;
            var to = from + Vector3.forward * 8;
            Assert.IsTrue((bool)traffic.GetMethod("RequestYieldForCorridor").Invoke(null,
                new object[] { _root, from, to, 1.1f }));
            Assert.IsTrue(guard.hasPath && !guard.pathPending);
            Assert.IsTrue((bool)Get(coordinator, "IsYielding"));
            var destination = guard.destination;
            Assert.Greater(Vector3.Distance(guard.transform.position, destination), 2f);
            Call(squad, "Tick", 1f);
            Assert.Less(Vector3.Distance(guard.destination, destination), .25f);
        }

        [Test]
        public void SelectionControlGroupDeathAndOrders()
        {
            var squad = Form();
            var input = _root.AddComponent(Script("Units.UnitCommandController"));
            var groups = _root.AddComponent(Script("Units.UnitControlGroupController"));
            var objects = All.Select(c => c.gameObject).Reverse().ToArray();
            Call(input, "SelectUnits", (object)objects);
            Call(groups, "SaveGroup", 1);
            Assert.AreEqual(1, Call(groups, "GetGroupUnitCount", 1));
            Assert.IsFalse(Order("MoveUnits", objects, team: 1));
            Assert.IsTrue(Order("MoveUnits", objects));
            var first = (Component)Get(squad, "Leader");
            Call(first, "TakeDamage", 1000f);
            Assert.AreEqual(4, Get(squad, "Count"));
            Assert.AreEqual("Move", Get(squad, "Order").ToString());
            Assert.AreNotSame(first, Get(squad, "Leader"));
            Call(groups, "RecallGroup", 1);
            var selected = new List<GameObject>();
            Call(input, "CopySelectedUnits", selected);
            Assert.AreEqual(1, selected.Count);
            Assert.AreSame(Get(squad, "Leader"), selected[0].GetComponent(Combat));
            Assert.IsTrue(Order("Stance", objects, 2));
            Assert.AreEqual("HoldFire", Get(squad,"Stance").ToString());
            foreach (var unit in All) Call(unit, "TakeDamage", 1000f);
            Assert.AreEqual(0, Get(squad,"Count"));
            Assert.AreEqual(0, Call(groups, "GetGroupUnitCount", 1));
            Assert.IsFalse(Order("Reinforce", objects));
        }

        [UnityTest]
        public IEnumerator FlagArrivalBlockReplacementAndRetreat()
        {
            var squad = Form();
            var point = Spawn("Outpost", new Vector3(12,0,12));
            var banner = point.transform.Find("Banner").GetComponent<MeshRenderer>();
            var oldStandard = point.transform.Find("Frame/Standard").GetComponent<MeshRenderer>();
            Assert.IsFalse(oldStandard.enabled, "No duplicate flag on the building.");
            Assert.AreEqual(oldStandard.sharedMaterial, banner.sharedMaterial, "The original faction material is reused.");
            Assert.AreEqual("Faction Capture Banner", banner.GetComponent<MeshFilter>().sharedMesh.name);
            Assert.IsFalse(banner.enabled, "Neutral point has no faction flag yet.");
            float restingFlagHeight = banner.transform.localPosition.y;
            var zone = point.GetComponent(Script("Buildings.OutpostCaptureZone"));
            var post = point.GetComponent(Script("Buildings.Outpost"));
            var tank = Spawn("LightTank", new Vector3(15,0,5));
            Assert.IsFalse(Order("Capture", new[] { tank }, target: point.transform));
            var actors = new[] { All[0].gameObject };
            var input = _root.AddComponent(Script("Units.UnitCommandController"));
            var captureCollider=point.GetComponentsInChildren<Collider>()
                .First(c=>c.gameObject.layer==LayerMask.NameToLayer("OutpostZone"));
            Physics.SyncTransforms();
            var hoverRay=new Ray(captureCollider.bounds.center+Vector3.up*25,Vector3.down);
            Call(input,"SelectUnits",(object)new[]{tank});
            Assert.IsFalse((bool)Call(input,"TryRaycastCaptureZone",new object[]{hoverRay,null}),"A tank cannot show the capture cursor.");
            Call(input,"SelectUnits",(object)actors);
            var hoverArgs=new object[]{hoverRay,null};
            Assert.IsTrue((bool)Call(input,"TryRaycastCaptureZone",hoverArgs),"A selected infantry squad can show the capture cursor.");
            Assert.AreSame(zone,hoverArgs[1]);
            Call(input,"ClearSelection");
            Assert.IsTrue(Order("Capture", actors, target: point.transform));
            var flag = (Vector3)Get(zone, "Flag");
            var carrier = (Component)Get(squad, "Carrier");
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(0f, Get(post, "CaptureProgress"));
            Assert.IsTrue(carrier.GetComponent<NavMeshAgent>().Warp(flag));
            yield return new WaitForSeconds(.12f);
            Assert.AreSame(carrier, Get(zone, "Raising"));
            Assert.Greater((float)Get(post, "CaptureProgress"), 0);
            yield return null;
            Assert.IsTrue(banner.enabled, "Faction flag appears during capture.");
            Assert.Greater(banner.transform.localPosition.y, restingFlagHeight, "Flag rises with progress.");
            var propertyBlock = new MaterialPropertyBlock();
            banner.GetPropertyBlock(propertyBlock);
            Color expected = (Color)Call(post, "GetColorForTeam", Get(post, "CapturingTeam"));
            expected.a = 1f;
            Assert.Less(Vector4.Distance((Vector4)expected,(Vector4)propertyBlock.GetColor("_Livery")),.001f);
            var hostile = Spawn("LightTank", new Vector3(15,0,-4), 1);
            yield return new WaitForSeconds(.1f);
            float pause = (float)Get(post, "CaptureProgress");
            yield return new WaitForSeconds(.12f);
            Assert.AreEqual(pause, Get(post,"CaptureProgress"));
            hostile.SetActive(false);
            Call(carrier, "TakeDamage", 1000f);
            Call(squad, "Tick", 1f);
            var next = (Component)Get(squad, "Carrier");
            Assert.IsNotNull(next);
            Assert.AreNotSame(carrier, next);
            yield return new WaitForSeconds(.1f);
            Assert.AreEqual(pause, Get(post, "CaptureProgress"));
            next.GetComponent<NavMeshAgent>().Warp(flag);
            yield return new WaitForSeconds(.15f);
            Assert.Greater((float)Get(post, "CaptureProgress"), pause);
            Spawn("MilitaryBase", new Vector3(-40,0,0));
            Assert.IsTrue(Order("Retreat", new[] { next.gameObject }));
            Assert.AreEqual(0f, Get(post, "CaptureProgress"));
            Assert.IsFalse(Order("Hold", new[] { next.gameObject }));
        }

        private void AdvanceResearch(float seconds)
        {
            var tick = Activator.CreateInstance(Script("Core.GameTickContext"), new object[] { 1L, seconds, seconds });
            Call(_money, "Tick", tick);
        }

        [UnityTest]
        public IEnumerator DomeRingsFollowOnlyTheirTeamsResearch()
        {
            var lab = Spawn("ResearchCenter", Vector3.zero);
            var sibling = Spawn("ResearchCenter", Vector3.right * 20);
            var enemy = Spawn("ResearchCenter", Vector3.left * 20, 1);
            var inner = lab.transform.Find("Frame/Meridian0");
            var outer = lab.transform.Find("Frame/Meridian1");
            var second = sibling.transform.Find("Frame/Meridian0");
            var other = enemy.transform.Find("Frame/Meridian0");
            var state = sibling.GetComponent(Script("Buildings.BuildingConstructionState"));
            Call(state, "Begin", Data("ResearchCenter"));
            var rest = second.localRotation;
            var pivot = inner.localPosition;
            var tilt = inner.localRotation * Vector3.up;
            float Yaw(Transform ring)
            {
                var axis = ring.localRotation * Vector3.right;
                return Mathf.Atan2(-axis.z, axis.x) * Mathf.Rad2Deg;
            }

            int rate = Time.captureFramerate;
            float scale = Time.timeScale;
            try
            {
                Time.captureFramerate = 30;
                yield return null;
                float a = Yaw(inner), b = Yaw(outer);
                for (int i = 0; i < 8; i++) yield return null;
                float idle = Mathf.DeltaAngle(a, Yaw(inner));
                float reverse = Mathf.DeltaAngle(b, Yaw(outer));
                Assert.Greater(idle, 0);
                Assert.Less(reverse, 0);

                Assert.IsTrue(Order("Research", new[] { lab }));
                for (int i = 0; i < 31; i++) yield return null;
                Assert.AreEqual(rest, second.localRotation);
                Call(state, "CompleteImmediately");
                for (int i = 0; i < 31; i++) yield return null;
                a = Yaw(inner);
                b = Yaw(outer);
                float ally = Yaw(second), enemyStart = Yaw(other);
                for (int i = 0; i < 8; i++) yield return null;
                Assert.AreEqual(idle * 5, Mathf.DeltaAngle(a, Yaw(inner)), .1f);
                Assert.AreEqual(reverse * 5, Mathf.DeltaAngle(b, Yaw(outer)), .1f);
                Assert.AreEqual(idle * 5, Mathf.DeltaAngle(ally, Yaw(second)), .1f);
                Assert.AreEqual(idle, Mathf.DeltaAngle(enemyStart, Yaw(other)), .1f);
                Assert.AreEqual(pivot, inner.localPosition);
                Assert.AreEqual(tilt.y, (inner.localRotation * Vector3.up).y, .001f);

                Time.timeScale = 0;
                yield return null;
                a = Yaw(inner);
                yield return null;
                Assert.AreEqual(a, Yaw(inner));
                Time.timeScale = scale;
                AdvanceResearch(16);
                for (int i = 0; i < 31; i++) yield return null;
                a = Yaw(inner);
                for (int i = 0; i < 8; i++) yield return null;
                Assert.AreEqual(idle, Mathf.DeltaAngle(a, Yaw(inner)), .1f);

                Call(_money, "ClearResearch");
                Call(Call(_money, "Research", Team(0)), "Restore", 1, 1, 12f);
                for (int i = 0; i < 31; i++) yield return null;
                a = Yaw(inner);
                for (int i = 0; i < 8; i++) yield return null;
                Assert.AreEqual(idle * 5, Mathf.DeltaAngle(a, Yaw(inner)), .1f);
            }
            finally
            {
                Time.timeScale = scale;
                Time.captureFramerate = rate;
            }
        }

        [Test]
        public void PerTeamResearchAndRearmUseOneSpecialSlot()
        {
            var squad = Form();
            var center = new[] { Spawn("ResearchCenter", Vector3.right * 25) };
            Assert.IsFalse(Order("Research", center, 1));
            Assert.IsFalse(Order("Research", center, 0, team: 1));
            Assert.IsTrue(Order("Research", center));
            Assert.IsFalse(Order("Research", center));
            Assert.AreEqual(3870, Cash);
            AdvanceResearch(16);
            Assert.AreEqual(7, Get(squad, "Capacity"));
            Assert.AreEqual(5, Get(squad, "Count"));
            Assert.AreEqual(0, Get(Call(_money,"Research",Team(1)), "Level"));
            Assert.IsFalse(Order("Research", center));
            Assert.IsTrue(Order("Research", center, 1));
            AdvanceResearch(25);
            Assert.AreEqual(10, Get(squad, "Capacity"));
            var units = All.Select(u => u.gameObject).ToArray();
            Spawn("MilitaryBase", Vector3.back * 15);
            Assert.IsFalse(Order("Rearm", units, 2));
            Assert.IsTrue(Order("Research", center, 5));
            AdvanceResearch(20);
            int before = Cash;
            Assert.IsTrue(Order("Rearm", units, 2));
            Assert.AreEqual(before - 35, Cash);
            Assert.AreEqual(1, Get(Get(squad,"Equipment"),"Used"));
            Assert.IsTrue(Order("Rearm", units, 7));
            Assert.IsFalse(Order("Rearm", units, 12));
        }

        [Test]
        public void BridgeAppliesTeamAndAllianceChecksToSquadTargets()
        {
            var squad = Form();
            var actors = All.Select(c => c.gameObject).ToArray();
            var other = Spawn("LightTank", Vector3.forward*28, 3);
            var bridge = _root.AddComponent(Script("Networking.NetworkCommandBridge"));
            var alliance = Script("Core.TeamRelations").GetMethod("SetAlliance");
            void Attack(int team)
            {
                var cmd = Script("Core.PlayerCommand").GetMethod("AttackTarget").Invoke(null,
                    new object[] { Team(team), 1, actors, other.transform });
                Call(bridge,"SubmitCommand",cmd);
            }
            try
            {
                alliance.Invoke(null,new object[] {Team(0),Team(3),true});
                Attack(0);
                Assert.AreEqual("Idle",Get(squad,"Order").ToString());
                alliance.Invoke(null,new object[] {Team(0),Team(3),false});
                Attack(1);
                Assert.AreEqual("Idle",Get(squad,"Order").ToString());
                Attack(0);
                Assert.AreEqual("Attack",Get(squad,"Order").ToString());
                Call(All[0],"TakeDamage",1000f);
                Call(squad,"Tick",1f);
                Assert.AreSame(other.transform,Get(squad,"Target"));
                Assert.IsTrue(Order("AttackMove",actors));
                Assert.AreEqual("AttackMove",Get(squad,"Order").ToString());
                Assert.IsTrue(Order("Hold",actors));
                Assert.AreEqual("Hold",Get(squad,"Order").ToString());
            }
            finally { alliance.Invoke(null,new object[] {Team(0),Team(3),false}); }
        }

        [Test]
        public void BaseIncomeIsOncePerTeamAndStopsWithoutBase()
        {
            AdvanceResearch(5);
            Assert.AreEqual(4000, Cash);
            var one = Spawn("MilitaryBase", Vector3.back * 15);
            var two = Spawn("MilitaryBase", Vector3.forward * 25);
            AdvanceResearch(5);
            Assert.AreEqual(4003, Cash);
            one.SetActive(false);
            AdvanceResearch(5);
            Assert.AreEqual(4006, Cash);
            two.SetActive(false);
            AdvanceResearch(5);
            Assert.AreEqual(4006, Cash);
        }

        [Test]
        public void OrganizationVacanciesArePaidAndCompletedOneAtATime()
        {
            var squad = Form();
            var center = Spawn("ResearchCenter", Vector3.right*30);
            var medical = Spawn("MedicalCenter", Vector3.left*30);
            Spawn("MilitaryBase", Vector3.back*15);
            var actors = All.Select(c => c.gameObject).ToArray();
            var building = medical.GetComponent(Script("Buildings.BuildingConstructionState"));
            Call(building,"Begin",Data("MedicalCenter"));
            Assert.IsTrue(Order("Research",new[] {center},0));
            AdvanceResearch(16);
            Assert.IsFalse(Order("Reinforce",actors));
            Call(building,"CompleteImmediately");
            Call(_money,"SetResource",Team(0),1);
            Assert.IsFalse(Order("Reinforce",actors));
            Call(_money,"SetResource",Team(0),100);
            Assert.IsTrue(Order("Reinforce",actors));
            Assert.AreEqual(80,Cash);
            Assert.IsTrue(Order("Reinforce",actors));
            Assert.AreEqual(32,Cash);
            Assert.IsFalse(Order("Reinforce",actors));
            for (int i=0;i<=2;i++) Call(squad,"Tick",(float)i);
            Assert.AreEqual(6,Get(squad,"Count"));
            for (int i=3;i<=6;i++) Call(squad,"Tick",(float)i);
            Assert.AreEqual(7,Get(squad,"Count"));
            Assert.AreEqual(32,Cash);
        }

        [Test]
        public void LegacySoldierKeepsHisModelWeaponAndHealthInOneSlot()
        {
            var manager = _root.AddComponent(Script("Save.SaveGameManager"));
            var snapshot = JsonUtility.FromJson(
                "{\"version\":\"2\",\"units\":[{\"unitId\":\"rifle_atlas\",\"weaponId\":\"rifle_iris\",\"currentHealth\":32,\"rotation\":{\"w\":1}}]}",
                Script("Save.SaveGameSnapshot"));
            Call(manager,"RestoreUnits",snapshot);
            var unit = All.Single();
            Assert.AreSame(Data("Atlas"),Get(unit,"UnitData"));
            Assert.AreSame(Data("Iris"),Get(unit,"WeaponData"));
            Assert.AreEqual(32f,Get(unit,"CurrentHealth"));
            Assert.AreEqual(1,Get(Get(unit,"Squad"),"Count"));
        }

        [Test]
        public void CaptureRestoresOriginalBearerAndProgressWithoutExtraCopies()
        {
            var squad = Form();
            var post = Spawn("Outpost",new Vector3(20,0,12));
            var zone = post.GetComponent(Script("Buildings.OutpostCaptureZone"));
            var point = post.GetComponent(Script("Buildings.Outpost"));
            var member = All[2];
            Assert.IsTrue((bool)Call(squad,"Capture",zone,member));
            member.GetComponent<NavMeshAgent>().Warp((Vector3)Get(zone,"Flag"));
            Call(point,"AdvanceCapture",Team(0),7.5f);
            var manager = _root.AddComponent(Script("Save.SaveGameManager"));
            var saved = Call(manager,"CaptureSnapshot");
            Call(manager,"RestoreSnapshot",JsonUtility.FromJson(JsonUtility.ToJson(saved), saved.GetType()));
            Assert.AreEqual(5,All.Length);
            var loaded = Get(All[0],"Squad");
            Assert.AreEqual("Capture",Get(loaded,"Order").ToString());
            Assert.AreEqual(Data("Iris"),Get(Get(loaded,"Carrier"),"UnitData"));
            Assert.AreEqual(.25f,Get(point,"CaptureProgress"));
            Assert.IsTrue((bool)Call(loaded,"Hold"));
            Assert.AreEqual(0f,Get(point,"CaptureProgress"));
        }

        [Test]
        public void BattlefieldPickupTransfersOnlyOnceAndPreservesPrimary()
        {
            var squad = Form();
            var member = All[0];
            var weapon = Script("Units.InfantryLoadout").GetMethod("CreateWeapon").Invoke(null,new object[]{Data("Bastion")});
            Call(weapon,"Place",member.transform.position,Quaternion.identity,false);
            var loadout = member.GetComponent(Script("Units.InfantryLoadout"));
            var primary=Get(loadout,"Held");
            Assert.IsTrue((bool)Call(loadout,"TryPickup",weapon));
            Assert.AreSame(primary,Get(loadout,"Held"));
            Assert.AreSame(weapon,Get(loadout,"Secondary"));
            Assert.IsFalse((bool)Call(loadout,"TryPickup",weapon));
            Assert.AreEqual(1,Get(Get(squad,"Equipment"),"Used"));
        }

        [UnityTest]
        public IEnumerator FacilityAndSquadPanelBindToSelection()
        {
            var squad = Form();
            var research = Spawn("ResearchCenter",Vector3.forward*20);
            var medical = Spawn("MedicalCenter",Vector3.left*20);
            var input = _root.AddComponent(Script("Units.UnitCommandController"));
            var canvas = new GameObject("HUD",typeof(RectTransform),typeof(Canvas));
            canvas.transform.SetParent(_root.transform);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/SquadOrders.prefab");
            var view = Object.Instantiate(prefab,canvas.transform);
            var panel = view.transform.Find("Panel").gameObject;
            Call(input,"SelectObjects",(object)new[]{research});
            yield return null;
            Assert.IsTrue(panel.activeSelf);
            var buttons = panel.GetComponentsInChildren<UnityEngine.UI.Button>();
            Assert.AreEqual(6,buttons.Length);
            Assert.IsFalse(buttons[1].interactable);
            var hint = panel.transform.Find("ResearchHint");
            Assert.IsNotNull(hint);
            Assert.IsTrue(hint.gameObject.activeSelf);
            var hintText = hint.GetComponent(Type.GetType("TMPro.TextMeshProUGUI, Unity.TextMeshPro"));
            string Hint() => (string)Get(hintText, "text");
            var trigger = buttons[1].GetComponent<UnityEngine.EventSystems.EventTrigger>();
            Assert.IsNotNull(trigger);
            trigger.OnPointerEnter(null);
            StringAssert.Contains("7 → 10", Hint());
            StringAssert.Contains("Потрібно: Загін до 7", Hint());
            trigger.OnPointerExit(null);
            StringAssert.Contains("Наведіть".ToLowerInvariant(), Hint());
            buttons[2].GetComponent<UnityEngine.EventSystems.EventTrigger>().OnPointerEnter(null);
            StringAssert.Contains("+12%", Hint());
            buttons[2].GetComponent<UnityEngine.EventSystems.EventTrigger>().OnPointerExit(null);
            buttons[0].onClick.Invoke();
            Assert.AreEqual(0,Get(Get(squad,"Research"),"Pending"));
            Call(input,"SelectObjects",(object)new[]{medical});
            Assert.AreEqual(0,panel.GetComponentsInChildren<UnityEngine.UI.Button>().Length);
            Assert.IsFalse(hint.gameObject.activeSelf);
            Call(input,"SelectUnits",(object)new[]{All[2].gameObject});
            Assert.AreEqual(9,panel.GetComponentsInChildren<UnityEngine.UI.Button>().Length);
        }

        [UnityTest, Explicit("Графічна перевірка готових префабів та підписів HUD")]
        public IEnumerator FacilityPreview()
        {
            var camera = _root.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 15;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.095f,.14f,.19f);
            camera.transform.position = new Vector3(12,30,34);
            camera.transform.LookAt(new Vector3(-3,0,1));
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.transform.SetParent(_root.transform);
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(55,210,0);
            var rt = RenderTexture.GetTemporary(1440,900,24);
            var previous = RenderTexture.active;
            var frame = new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture = rt;
                var canvas = new GameObject("HUD",typeof(RectTransform),typeof(Canvas)).GetComponent<Canvas>();
                canvas.transform.SetParent(_root.transform, false);
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/SquadOrders.prefab");
                Object.Instantiate(prefab,canvas.transform);
                var container = new GameObject("Input");
                container.transform.SetParent(_root.transform);
                var input = container.AddComponent(Script("Units.UnitCommandController"));
                var research = Spawn("ResearchCenter", Vector3.right*10);
                Spawn("MedicalCenter", Vector3.left*5);
                Form();
                foreach (var unit in All) unit.GetComponent<NavMeshAgent>().Warp(unit.transform.position + Vector3.forward * 9);
                foreach (var actor in new[] { research, All[1].gameObject })
                {
                    Call(input,"SelectObjects",(object)new[]{actor});
                    yield return null;
                    yield return null;
                    RenderTexture.active = rt;
                    frame.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                    System.IO.File.WriteAllBytes("Logs/Squad" + (actor==research ? "Lab":"Orders") + ".png", frame.EncodeToPNG());
                    RenderTexture.active = previous;
                }
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(frame);
            }
        }

        [Test]
        public void HealingAndPaidQueueSurviveLoadAndPauseOutsideBase()
        {
            var squad = Form();
            var id = Get(squad,"Id");
            Call(All[4],"TakeDamage",1000f);
            Call(All[1],"TakeDamage",8f);
            var actors = new[] { All[0].gameObject };
            Assert.IsFalse(Order("Reinforce", actors));
            var medical = Spawn("MedicalCenter", Vector3.left * 25);
            Assert.IsFalse(Order("Reinforce", actors));
            Spawn("MilitaryBase", Vector3.back * 15);
            var center = Spawn("ResearchCenter", Vector3.right * 25);
            Assert.IsTrue(Order("Research", new[] { center }));
            AdvanceResearch(4);
            Assert.IsTrue(Order("Reinforce", actors));
            Assert.IsFalse(Order("Reinforce", actors));
            Assert.AreEqual(3828, Cash);
            Call(squad,"Tick",0f);
            Call(squad,"Tick",1f);
            Assert.Greater((float)Get(All[1],"CurrentHealth"),34);
            var recovery = Get(squad,"Recovery");
            Assert.AreEqual(4f, Get(recovery,"Remaining"));
            medical.SetActive(false);
            Call(squad,"Tick",2f);
            Assert.AreEqual(4f, Get(recovery,"Remaining"));
            medical.SetActive(true);
            All[1].GetComponent<NavMeshAgent>().Warp(Vector3.right * 55);
            Call(squad,"Tick",3f);
            Assert.AreEqual(4f, Get(recovery,"Remaining"));
            All[1].GetComponent<NavMeshAgent>().Warp(Vector3.right * 2);
            var manager = _root.AddComponent(Script("Save.SaveGameManager"));
            var snapshot = Call(manager,"CaptureSnapshot");
            var saved = JsonUtility.FromJson(JsonUtility.ToJson(snapshot), snapshot.GetType());
            Call(manager,"RestoreSnapshot",saved);
            Assert.AreEqual(4, All.Length);
            var restored = Get(All[0],"Squad");
            Assert.AreEqual(id, Get(restored,"Id"));
            Assert.AreEqual(4f, Get(Get(restored,"Recovery"),"Remaining"));
            Assert.AreEqual(11f, Get(Get(restored,"Research"),"Remaining"));
            for (int i = 0; i < 7; i++) Call(restored,"Tick",(float)i);
            Assert.AreEqual(5, Get(restored,"Count"));
            Assert.AreEqual(3828, Cash);
            Assert.AreEqual(1, All.Count(u => Equals(Get(u,"UnitData"), Data("Bastion"))));
        }
    }
}
#endif
