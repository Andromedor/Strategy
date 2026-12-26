#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Strategy.Tests
{
    public sealed class VehicleDrivingTests
    {
        private GameObject _unit;
        private NavMeshData _road;
        private NavMeshDataInstance _instance;

        private NavMeshAgent CreateRoadAndVehicle(string name, bool separated = false)
        {
            var data = AssetDatabase.LoadMainAssetAtPath("Assets/Balance/" + name + ".asset");
            var prefab = (GameObject)new SerializedObject(data).FindProperty("_prefab").objectReferenceValue;
            int type = prefab.GetComponent<NavMeshAgent>().agentTypeID;
            var origin = new Vector3(300,0,500);
            var size = new Vector3(separated ? 16 : 60, 1, 60);
            var shape = new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Box,
                transform = Matrix4x4.Translate(origin-Vector3.up*.5f),
                size = size
            };
            var surfaces = new List<NavMeshBuildSource> { shape };
            if (separated)
            {
                shape.transform = Matrix4x4.Translate(origin + Vector3.right * 22 - Vector3.up * .5f);
                surfaces.Add(shape);
            }
            _road = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(type),
                surfaces, new Bounds(origin,new Vector3(64,12,64)),Vector3.zero,Quaternion.identity);
            _instance = NavMesh.AddNavMeshData(_road);
            Assert.IsTrue(_instance.valid);
            _unit = Object.Instantiate(prefab,origin,Quaternion.identity);
            var agent = _unit.GetComponent<NavMeshAgent>();
            Assert.IsTrue(agent.isOnNavMesh);
            if (!separated) Assert.IsTrue(agent.SetDestination(origin-Vector3.forward*10));
            return agent;
        }

        [TearDown]
        public void TearDown()
        {
            if (_unit != null) Object.DestroyImmediate(_unit);
            if (_instance.valid) _instance.Remove();
            if (_road != null) Object.DestroyImmediate(_road);
        }

        private static BoxCollider Ground(Transform parent, Vector3 center, Vector3 size)
        {
            var block = new GameObject("Ground") { layer = LayerMask.NameToLayer("Ground") };
            block.transform.SetParent(parent);
            block.transform.position = center;
            var box = block.AddComponent<BoxCollider>();
            box.size = size;
            return box;
        }

        [UnityTest]
        public IEnumerator UnequalTractionSlowsAccelerationAndSpinsOnlySlipperyTrack()
        {
            var agent = CreateRoadAndVehicle("MeadleTank");
            var floor = new GameObject("Split surface");
            var ice = new PhysicsMaterial { dynamicFriction = .035f };
            try
            {
                var origin = _unit.transform.position - Vector3.up * .5f;
                var size = new Vector3(4,1,35);
                Ground(floor.transform, origin - Vector3.right * 2, size).sharedMaterial = ice;
                Ground(floor.transform, origin + Vector3.right * 2, size);
                Physics.SyncTransforms();
                float normal = agent.acceleration;
                agent.SetDestination(_unit.transform.position + Vector3.forward * 10);
                var motor = _unit.GetComponent(Type.GetType("Strategy.Units.TrackedVehicleMotor, Assembly-CSharp",true));
                var slip = motor.GetType().GetProperty("SlipSpeed");
                float peak = 0;
                for (float end = Time.time + .85f; Time.time < end;)
                {
                    yield return null;
                    var speed = (Vector2)slip.GetValue(motor);
                    peak = Mathf.Max(peak, speed.x);
                    Assert.Less(Mathf.Abs(speed.y), .04f);
                }
                Assert.Less(agent.acceleration, normal * .8f);
                Assert.Greater(peak, .4f);
                Assert.Greater(agent.velocity.z, 0f);
                floor.SetActive(false);
                yield return new WaitForSeconds(.75f);
                Assert.AreEqual(normal, agent.acceleration, .01f);
                Assert.Less(((Vector2)slip.GetValue(motor)).magnitude, .05f);
            }
            finally
            {
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(ice);
            }
        }

        [Test]
        public void FlatGroundCachesSmallMotionAndRefreshesBothSidesOnFrictionChange()
        {
            var agent = CreateRoadAndVehicle("LightTank", true);
            var floor = new GameObject("Surface");
            var ice = new PhysicsMaterial { dynamicFriction = .03f };
            try
            {
                var start = agent.transform.position;
                var slab = Ground(floor.transform, start - Vector3.up * .5f, new Vector3(12, 1, 12));
                Physics.SyncTransforms();
                var type = Type.GetType("Strategy.Units.VehicleSuspension, Assembly-CSharp", true);
                var suspension = _unit.GetComponent(type);
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                                                             System.Reflection.BindingFlags.NonPublic;
                var simulate = type.GetMethod("Simulate", flags);
                var group = type.GetField("_nextGroup", flags);
                var grip = type.GetProperty("Grip");
                void Step(float z)
                {
                    _unit.transform.position = start + Vector3.forward * z;
                    simulate.Invoke(suspension, new object[] { Vector3.zero, 1f / 60 });
                }

                Step(0);
                Step(.025f);
                Assert.AreEqual(0, group.GetValue(suspension));
                Step(.07f);
                Assert.AreEqual(1, group.GetValue(suspension));
                slab.sharedMaterial = ice;
                Step(.14f);
                var slippery = (Vector2)grip.GetValue(suspension);
                Assert.Less(slippery.x, .1f);
                Assert.Less(slippery.y, .1f);
                slab.sharedMaterial = null;
                Step(1f);
                Assert.Greater(((Vector2)grip.GetValue(suspension)).x, .99f);
            }
            finally
            {
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(ice);
            }
        }

        [UnityTest]
        public IEnumerator BumpMovesRollerAndBeltBeforeDampedHullSettles()
        {
            var agent = CreateRoadAndVehicle("MeadleTank", true);
            var floor = new GameObject("Bump surface");
            try
            {
                // Спочатку агент має прив'язатися до висоти запеченої сітки.
                yield return null;
                yield return null;
                var start = agent.transform.position;
                var left = _unit.transform.Find("Frame/Suspension-1/Roller-1_3");
                var right = _unit.transform.Find("Frame/Suspension1/Roller1_3");
                var frame = _unit.transform.Find("Frame");
                var belt = _unit.transform.Find("Track Motion Visuals");
                var rest = left.localPosition;
                Ground(floor.transform, start - Vector3.up * .5f, new Vector3(12, 1, 12));
                var bump = Ground(floor.transform, start + new Vector3(-1.22f, .08f, 0), new Vector3(.8f, .16f, .65f));
                Physics.SyncTransforms();
                yield return new WaitForSeconds(.52f);
                Assert.Greater(left.localPosition.y - right.localPosition.y, .1f);
                Assert.Greater(frame.localPosition.y, .004f);
                Assert.Less(Quaternion.Angle(frame.rotation, belt.rotation), .01f);
                bool lifted = false;
                foreach (Transform pad in belt)
                    if (pad.localPosition.x < 0 && Mathf.Abs(pad.localPosition.z) < .19f &&
                        pad.localPosition.y > .11f && pad.localPosition.y < .3f) lifted = true;
                Assert.IsTrue(lifted);
                // Обидві осі опинились за межами вузької сходинки, проте краї котків ще мають опору.
                bump.transform.position = start + new Vector3(-1.22f, .08f, .333f);
                bump.size = new Vector3(.8f, .16f, .26f);
                Physics.SyncTransforms();
                yield return new WaitForSeconds(.5f);
                Assert.Greater(left.localPosition.y - rest.y, .045f);
                Assert.Greater(left.parent.Find("Roller-1_4").localPosition.y - rest.y, .045f);
                bump.enabled = false;
                yield return new WaitForSeconds(1f);
                Assert.Less((left.localPosition - rest).magnitude, .003f);
                Assert.AreEqual(start.y, frame.position.y, .003f);
                Assert.Less((agent.transform.position - start).magnitude, .015f);
            }
            finally { Object.DestroyImmediate(floor); }
        }

        [UnityTest]
        public IEnumerator ScoutRestsOnSlopeWithEachTyreInContact()
        {
            var agent = CreateRoadAndVehicle("LightTank", true);
            var floor = new GameObject("Slope");
            try
            {
                yield return null;
                yield return null;
                var start = agent.transform.position;
                var slab = Ground(floor.transform, start - Vector3.up * .5f, new Vector3(12, 1, 12));
                slab.transform.rotation = Quaternion.Euler(-6, 0, 0);
                Physics.SyncTransforms();
                yield return new WaitForSeconds(1f);
                var frame = _unit.transform.Find("Frame");
                Assert.Less(Quaternion.Angle(slab.transform.rotation, frame.rotation), .15f);
                foreach (var name in new[] {"Fore1", "Fore-1", "Aft1", "Aft-1"})
                {
                    Vector3 local = slab.transform.InverseTransformPoint(frame.Find(name).position);
                    Assert.AreEqual(.52f, local.y - .5f, .015f, name);
                }
                Assert.Less(Vector3.Distance(start, agent.transform.position), .01f);
            }
            finally { Object.DestroyImmediate(floor); }
        }

        [UnityTest]
        public IEnumerator ScoutTurnsBeforeTravellingToRearDestination()
        {
            var agent = CreateRoadAndVehicle("LightTank");
            var tyre = _unit.transform.Find("Frame/Fore1");
            var before = tyre.localRotation;
            Vector3 start = agent.transform.position;
            for (float until = Time.time + 5f; Time.time < until && start.z - agent.transform.position.z < 8f;)
            {
                yield return null;
                if (agent.transform.forward.z > 0)
                    Assert.Less(start.z - agent.transform.position.z, .08f, "Розвідник рушив заднім ходом");
            }
            Assert.Greater(start.z - agent.transform.position.z, 7.9f);
            Assert.Greater(Vector3.Dot(Vector3.back, _unit.transform.forward), .98f);
            Assert.Greater(Quaternion.Angle(before,tyre.localRotation),10f);
        }

        [UnityTest]
        public IEnumerator ScoutCanChangeDestinationMidTurn()
        {
            var agent = CreateRoadAndVehicle("LightTank");
            Vector3 start = agent.transform.position;
            for (float until = Time.time + 1f; Time.time < until && agent.transform.forward.z > .75f;)
                yield return null;
            Assert.IsTrue(agent.isStopped);
            Assert.IsTrue(agent.SetDestination(start + Vector3.forward * 8f));
            for (float until = Time.time + 4f; Time.time < until && agent.transform.position.z - start.z < 6f;)
                yield return null;
            Assert.Greater(agent.transform.position.z - start.z, 5.9f);
            Assert.Greater(agent.transform.forward.z, .97f);
        }

        [UnityTest]
        public IEnumerator MovingScoutTurnsAndDrivesAroundCarvedObstacle()
        {
            var agent = CreateRoadAndVehicle("LightTank");
            Vector3 origin = agent.transform.position;
            var wall = new GameObject("Перешкода");
            float originalDelta = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = 1f / 30;
                wall.transform.position = origin + Vector3.back * 6;
                var obstacle = wall.AddComponent<NavMeshObstacle>();
                obstacle.shape = NavMeshObstacleShape.Box;
                obstacle.size = new Vector3(8, 3, 3);
                obstacle.carveOnlyStationary = false;
                obstacle.carving = true;

                Assert.IsTrue(agent.SetDestination(origin + Vector3.forward * 12));
                for (int i = 0; i < 60 && agent.velocity.z < 4; i++) yield return null;
                Assert.Greater(agent.velocity.z, 3);
                Vector3 goal = origin + Vector3.back * 14;
                Assert.IsTrue(agent.SetDestination(goal));
                float detour = 0, backwards = 0;
                for (int i = 0; i < 300 && Vector3.Distance(agent.transform.position, goal) > agent.stoppingDistance + .3f; i++)
                {
                    Vector3 previous = agent.transform.position;
                    Vector3 forward = agent.transform.forward;
                    yield return null;
                    Vector3 position = agent.transform.position;
                    detour = Mathf.Max(detour, Mathf.Abs(position.x - origin.x));
                    backwards += Mathf.Max(0, -Vector3.Dot(position - previous, forward));
                }
                Assert.Greater(detour, 3.9f);
                Assert.Less(Vector3.Distance(agent.transform.position, goal), agent.stoppingDistance + .4f);
                Assert.Less(backwards, .1f, "Сумарний рух проти напрямку корпусу");
            }
            finally
            {
                Time.captureDeltaTime = originalDelta;
                Object.DestroyImmediate(wall);
            }
        }

        [UnityTest]
        public IEnumerator TankPivotsBeforeAdvancing()
        {
            var agent = CreateRoadAndVehicle("MeadleTank");
            var start = agent.transform.position;
            var left = _unit.transform.Find("Frame/Suspension-1/Roller-1_0");
            var right = _unit.transform.Find("Frame/Suspension1/Roller1_0");
            for (float until=Time.time+3f;Time.time<until && Vector3.Angle(Vector3.forward,agent.transform.forward)<18;)
                yield return null;
            Assert.Greater(Vector3.Angle(Vector3.forward,agent.transform.forward),12f);
            Assert.Less(Vector3.Distance(start,agent.transform.position),.35f);
            Assert.Less(Mathf.DeltaAngle(0,left.localEulerAngles.x) * Mathf.DeltaAngle(0,right.localEulerAngles.x),0);
        }

        [Test]
        public void PartialPathStopsAtGapAndIsRejectedForTrafficYield()
        {
            var agent = CreateRoadAndVehicle("LightTank", true);
            var start = agent.transform.position;
            var query = Activator.CreateInstance(Type.GetType("Strategy.Units.UnitPathQuery, Assembly-CSharp", true));
            var resolve = query.GetType().GetMethod("TryResolve");
            object[] args = { agent, start + Vector3.right * 22, null, false };
            Assert.IsTrue((bool)resolve.Invoke(query, args));
            Assert.That(((Vector3)args[2]).x - start.x, Is.InRange(5f, 8f));
            args[3] = true;
            Assert.IsFalse((bool)resolve.Invoke(query, args));
            args[1] = start + Vector3.forward * 5;
            Assert.IsTrue((bool)resolve.Invoke(query, args));
            Assert.AreEqual(args[1], args[2]);
        }
    }
}
#endif
