#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
using UnityEngine.VFX;
using Object = UnityEngine.Object;

namespace Strategy.Tests
{
    public class AndroidPresentationTests
    {
        private GameObject _scene;
        private GameObject _wreck;
        private Component[] _existingWeapons;

        [SetUp]
        public void SetUp()
        {
            _scene = new GameObject("Presentation tests");
            _scene.SetActive(false);
            _existingWeapons = Dropped();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var weapon in Dropped().Except(_existingWeapons))
                if (weapon != null) Object.DestroyImmediate(weapon.gameObject);
            if (_wreck != null) Object.DestroyImmediate(_wreck);
            Object.DestroyImmediate(_scene);
        }

        private static Type Script(string name) => Type.GetType("Strategy." + name + ", Assembly-CSharp", true);
        private static Object Data(string name) => AssetDatabase.LoadMainAssetAtPath("Assets/Balance/" + name + ".asset");
        private static Object Field(Object owner, string name) => new SerializedObject(owner).FindProperty(name).objectReferenceValue;
        private static Component[] Dropped() => ((IEnumerable)Script("Units.InfantryWeapon")
            .GetProperty("Dropped").GetValue(null)).Cast<Component>().ToArray();
        private static Component Combat(GameObject unit) => unit.GetComponent(Script("Units.UnitCombat"));
        private static Component Gear(GameObject unit) => unit.GetComponent(Script("Units.InfantryLoadout"));
        private static object Read(Component component, string key) => component.GetType().GetProperty(key).GetValue(component);
        private static object Call(Component component, string method, params object[] args) =>
            component.GetType().GetMethod(method).Invoke(component, args);

        private GameObject Spawn(string name)
        {
            var prefab = name == "Outpost"
                ? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Outpost.prefab")
                : (GameObject)Field(Data(name), "_prefab");
            _scene.SetActive(false);
            var instance = Object.Instantiate(prefab, _scene.transform);
            if (instance.TryGetComponent(out NavMeshAgent agent)) agent.enabled = false;
            if (instance.GetComponent(Script("Buildings.BuildingGridOccupancy")) is Behaviour grid) grid.enabled = false;
            _scene.SetActive(true);
            return instance;
        }

        private static void Team(GameObject unit, int id) =>
            Call(unit.GetComponent(Script("Units.TeamComponent")), "SetTeam", Enum.ToObject(Script("Units.TeamType"), id));

        [UnityTest]
        public IEnumerator TankFiresBothWeaponsAtDifferentTargetsAndTracksWhileTurning()
        {
            var tank = Spawn("MeadleTank");
            var scout = Spawn("LightTank");
            var infantry = Spawn("Iris");
            var friendly = Spawn("Orion");
            Team(tank, 0);
            Team(scout, 1);
            Team(infantry, 1);
            Team(friendly, 0);
            scout.transform.position = Vector3.forward * 9f;
            infantry.transform.position = Vector3.right * 11f;
            friendly.transform.position = Vector3.left * 4f;
            var gun = tank.GetComponent(Script("Units.TankMachineGun"));
            var barrel = (Transform)Field(gun, "_barrel");
            Assert.IsNull(friendly.GetComponent(gun.GetType()));
            Assert.IsNull(scout.GetComponent(gun.GetType()));
            var pool = CreateTestPool();
            var ammo = (GameObject)Call(pool, "GetBullet");
            Call(pool, "ReturnBullet", ammo);
            try
            {
                Physics.SyncTransforms();
                var primary = Combat(tank);
                float initial = (float)Read(Combat(scout), "CurrentHealth");
                Call(primary, "SetManualAttackTarget", scout.transform);
                yield return new WaitForSeconds(.55f);
                primary.GetType().GetMethod("CheckEnemies", System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Instance).Invoke(primary, null);
                yield return new WaitForSeconds(1f);
                Assert.Less((float)Read(Combat(scout), "CurrentHealth"), initial);
                Assert.Less((float)Read(Combat(infantry), "CurrentHealth"), 42f);
                Assert.AreEqual(42f, Read(Combat(friendly), "CurrentHealth"));
                Assert.AreSame(Combat(infantry), Read(gun, "Target"));
                Assert.Greater(Vector3.Dot(barrel.forward, Vector3.right), .95f);
                Assert.Greater(Vector3.Dot(tank.transform.Find("Frame/Mantle").forward, Vector3.forward), .99f);
                scout.transform.position = Vector3.left * 10;
                yield return new WaitForSeconds(.35f);
                Assert.Greater(Vector3.Dot(tank.transform.Find("Frame/Mantle").forward, Vector3.left), .99f);
                Assert.Greater(Vector3.Dot(barrel.forward, Vector3.right), .95f);
                Team(infantry, 0);
                float hp = (float)Read(Combat(infantry), "CurrentHealth");
                yield return new WaitForSeconds(.46f);
                Assert.IsNull(Read(gun, "Target"));
                Assert.AreEqual(hp, Read(Combat(infantry), "CurrentHealth"));
            }
            finally { if (ammo != null) Object.DestroyImmediate(ammo); }
        }

        [UnityTest]
        public IEnumerator CupolaRejectsCoverAndDistantInfantry()
        {
            var tank = Spawn("MeadleTank");
            var infantry = Spawn("Bastion");
            Team(tank, 0);
            Team(infantry, 1);
            infantry.transform.position = Vector3.forward * 8f;
            var wall = new GameObject("Cover") { layer = LayerMask.NameToLayer("Obstacle") };
            wall.transform.SetParent(_scene.transform);
            wall.transform.position = Vector3.forward * 4;
            wall.AddComponent<BoxCollider>().size = new Vector3(6, 10, .25f);
            Physics.SyncTransforms();
            yield return new WaitForSeconds(.5f);
            var gun = tank.GetComponent(Script("Units.TankMachineGun"));
            Assert.IsNull(Read(gun, "Target"));
            wall.SetActive(false);
            infantry.transform.position = Vector3.forward * 21f;
            yield return new WaitForSeconds(.35f);
            Assert.AreEqual(55f, Read(Combat(infantry), "CurrentHealth"));
            infantry.transform.position = Vector3.forward * 10f;
            yield return new WaitForSeconds(.45f);
            Assert.Less((float)Read(Combat(infantry), "CurrentHealth"), 55f);
        }

        private static MaterialPropertyBlock Panel(GameObject root)
        {
            var block = new MaterialPropertyBlock();
            root.transform.Find("Frame").GetComponentInChildren<MeshRenderer>().GetPropertyBlock(block);
            return block;
        }

        [UnityTest]
        public IEnumerator InfantryFeetMeetGroundBelowAgentWithoutMovingRoot()
        {
            var unit = Spawn("Orion");
            var ground = new GameObject("Ground") { layer = LayerMask.NameToLayer("Ground") };
            ground.transform.SetParent(_scene.transform);
            ground.transform.position = new Vector3(10, -.5f, 10);
            ground.AddComponent<BoxCollider>().size = new Vector3(3, 1, 3);
            var root = new Vector3(10, .12f, 10);
            unit.transform.position = root;
            Physics.SyncTransforms();
            yield return new WaitForSeconds(.25f);
            Assert.AreEqual(root, unit.transform.position);
            foreach (int sign in new[] { -1, 1 })
            {
                var foot = unit.transform.Find($"Frame/Hip{sign}/Knee{sign}/Ankle{sign}");
                Assert.AreEqual(0f, foot.GetComponent<MeshRenderer>().bounds.min.y, .012f);
            }
        }

        [UnityTest]
        public IEnumerator InfantryStepsIntoLeftAndRightTurns()
        {
            var unit = Spawn("Iris");
            var left = unit.transform.Find("Frame/Hip-1/Knee-1/Ankle-1");
            var right = unit.transform.Find("Frame/Hip1/Knee1/Ankle1");
            float previousDelta = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = 1f / 60;
                yield return null;
                foreach (int sign in new[] { -1, 1 })
                {
                    var lead = sign < 0 ? left : right;
                    var support = sign < 0 ? right : left;
                    Vector3 anchor = support.position;
                    float restHeight = lead.position.y;
                    bool lifted = false, followed = false;
                    for (int frame = 0; frame < 48; frame++)
                    {
                        if (frame < 15) unit.transform.Rotate(0, sign * 6, 0);
                        yield return null;
                        if (!lifted && lead.position.y > restHeight + .045f)
                        {
                            Assert.Less(Vector3.Distance(anchor, support.position), .025f);
                            lifted = true;
                        }
                        if (lifted && support.position.y > restHeight + .045f) followed = true;
                    }
                    Assert.IsTrue(lifted && followed, $"Потрібен крок обома ногами, напрямок {sign}");
                    foreach (var foot in new[] { left, right })
                    {
                        Assert.AreEqual(restHeight, foot.position.y, .015f);
                        Assert.Less(Vector3.Angle(unit.transform.forward, foot.forward), 21f);
                    }
                }
            }
            finally { Time.captureDeltaTime = previousDelta; }
        }

        [Test]
        public void RifleSmokeAndFlashUseSeparateTransparentMaterials()
        {
            var unit = Spawn("Orion");
            var muzzle = (Transform)Field(Combat(unit), "_pointPosition");
            var flash = muzzle.Find("Muzzle Flash").GetComponent<ParticleSystem>();
            var smoke = muzzle.Find("Muzzle Smoke").GetComponent<ParticleSystem>();
            var bright = flash.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            var dim = smoke.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            Assert.AreNotEqual(bright, dim);
            foreach (var material in new[] { bright, dim })
            {
                Assert.IsTrue(material.shader.isSupported);
                Assert.GreaterOrEqual(material.renderQueue, (int)UnityEngine.Rendering.RenderQueue.Transparent);
            }
            Assert.Less(flash.main.startSize.constantMax, .45f);
            Assert.Less(smoke.main.startLifetime.constantMax, .5f);
        }

        private static Component CombatFx() => (Component)Script("Presentation.CombatFx").GetMethod("InScene",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, null);

        [UnityTest]
        public IEnumerator DistantRifleRetainsFlashSmokeAndSparksAndRestoresDetailOnZoom()
        {
            var fx = CombatFx();
            var view = new GameObject("Test view").AddComponent<Camera>();
            var rt = RenderTexture.GetTemporary(640, 360, 16);
            try
            {
                view.tag = "MainCamera";
                view.targetTexture = rt;
                view.transform.position = Vector3.back * 40;
                view.orthographic = false;
                yield return null;
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Instance;
                var rifle = Enum.Parse(Script("Presentation.ShotKind"), "Rifle");
                var muzzle = fx.GetType().GetMethod("Muzzle", flags);
                var args = new object[] { Vector3.zero, Vector3.forward, rifle };
                var muzzleArgs = new object[] { Vector3.zero, Vector3.forward, rifle, false, null };
                Assert.AreEqual(true, muzzle.Invoke(fx, muzzleArgs));
                fx.GetType().GetMethod("Impact", flags).Invoke(fx, args);
                foreach (string layer in new[] { "Impact Flash", "Smoke and dust", "Sparks" })
                    Assert.Positive(fx.transform.Find(layer).GetComponent<ParticleSystem>().particleCount);
                view.transform.position = Vector3.back * 3;
                yield return null;
                Assert.AreEqual(false, muzzle.Invoke(fx, muzzleArgs));
                view.orthographic = true;
                view.orthographicSize = 25;
                yield return null;
                Assert.AreEqual(true, muzzle.Invoke(fx, muzzleArgs));
            }
            finally
            {
                view.targetTexture = null;
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(view.gameObject);
                Object.DestroyImmediate(fx.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator MissedArtilleryShellLeavesSmokeAndReusesFragments()
        {
            var gun = Spawn("SelfPropelledArtillery");
            var muzzle = (Transform)Field(Combat(gun), "_pointPosition");
            var fx = CombatFx();
            var fire = fx.transform.Find("Fire").GetComponent<ParticleSystem>();
            var smoke = fx.transform.Find("Smoke and dust").GetComponent<ParticleSystem>();
            var create = Script("Units.ArtilleryProjectile").GetMethod("Create");
            var jets = Resources.Load<VisualEffectAsset>("WeaponFX/MuzzleJets");
            var fragments = Resources.Load<VisualEffectAsset>("WeaponFX/HotFragments");
            Assert.IsNotNull(jets);
            Assert.IsNotNull(fragments);
            VisualEffect first = null;
            try
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    fire.Clear();
                    smoke.Clear();
                    var point = new Vector3(4 * pass, 0, 20);
                    Call(gun.GetComponent(Script("Units.TankCannonEffects")), "PlayShotEffect");
                    if (SystemInfo.supportsComputeShaders)
                        Assert.IsTrue(fx.GetComponentsInChildren<VisualEffect>().Any(v => v.visualEffectAsset == jets));
                    var shell = (Component)create.Invoke(null, new object[] { muzzle.position });
                    shell.transform.SetParent(_scene.transform);
                    Call(shell, "Initialize", muzzle.position, point, 5f, .05f, gun,
                        gun.GetComponent(Script("Units.TeamComponent")), null, false, 10f, 4f, 1f, 1f, .5f, .5f);
                    yield return new WaitForSeconds(.14f);
                    Assert.IsTrue(shell == null);
                    Assert.Positive(fire.particleCount);
                    if (SystemInfo.supportsComputeShaders)
                    {
                        var burst = fx.GetComponentsInChildren<VisualEffect>().Single(v =>
                            v.visualEffectAsset == fragments && v.transform.position == point);
                        if (pass == 0) first = burst;
                        else Assert.AreSame(first, burst);
                    }
                    else Assert.Positive(fx.transform.Find("Sparks").GetComponent<ParticleSystem>().particleCount);
                    yield return new WaitForSeconds(.86f);
                    Assert.Positive(smoke.particleCount);
                    Assert.IsFalse(fx.GetComponentsInChildren<Light>().Any(light => light.enabled));
                    if (first != null) Assert.IsFalse(first.gameObject.activeSelf);
                }
            }
            finally { Object.DestroyImmediate(fx.gameObject); }
        }

        [Test]
        public void PooledRoundsShowOnlyConfirmedHitsWithTheirOwnCalibre()
        {
            var rifle = Spawn("Iris");
            var tank = Spawn("MeadleTank");
            var scout = Spawn("LightTank");
            Team(rifle, 0);
            Team(tank, 0);
            Team(scout, 1);
            scout.transform.position = Vector3.forward * 7;
            Physics.SyncTransforms();

            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bullet.prefab"),
                _scene.transform);
            var round = instance.GetComponent(Script("Units.BulletController"));
            var trigger = round.GetType().GetMethod("OnTriggerEnter", System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance);
            var fx = CombatFx();
            var flash = fx.transform.Find("Impact Flash").GetComponent<ParticleSystem>();
            var fire = fx.transform.Find("Fire").GetComponent<ParticleSystem>();
            var smoke = fx.transform.Find("Smoke and dust").GetComponent<ParticleSystem>();
            flash.Clear();
            fire.Clear();
            smoke.Clear();
            try
            {
                instance.transform.position = Vector3.up;
                Call(round, "Initialize", 1f, 65f, scout.transform, rifle, 1f);
                trigger.Invoke(round, new object[] { tank.GetComponentInChildren<Collider>() });
                Assert.IsTrue(instance.activeSelf);
                Assert.Zero(flash.particleCount);
                instance.transform.position = scout.transform.position + Vector3.up * .2f;
                trigger.Invoke(round, new object[] { scout.GetComponentInChildren<Collider>() });
                Assert.IsFalse(instance.activeSelf);
                Assert.AreEqual(1, flash.particleCount);
                Assert.Zero(fire.particleCount);
                Assert.Positive(smoke.particleCount);
                int rifleSmoke = smoke.particleCount;

                instance.SetActive(true);
                Call(round, "Initialize", 1f, 10f, scout.transform, tank, 1f);
                round.GetType().GetMethod("FlyBullet", System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Instance).Invoke(round, null);
                Assert.IsFalse(instance.activeSelf);
                Assert.AreEqual(2, flash.particleCount);
                Assert.Positive(fire.particleCount);
                Assert.Greater(smoke.particleCount, 2 * rifleSmoke);
            }
            finally { Object.DestroyImmediate(fx.gameObject); }
        }

        [Test]
        public void ProjectilesHideLaunchInFogAndStartFreshTrailsOnEnteringVision()
        {
            var observer = Spawn("Iris");
            var gun = Spawn("SelfPropelledArtillery");
            Team(observer, 0);
            Team(gun, 1);
            observer.transform.position = Vector3.zero;
            var start = gun.transform.position = Vector3.right * 52f;
            var fog = _scene.AddComponent(Script("Maps.FogOfWar"));
            Call(fog, "Initialize", new Bounds(Vector3.zero, Vector3.one * 160f), false);
            var fx = CombatFx();
            try
            {
                var shell = (Component)Script("Units.ArtilleryProjectile").GetMethod("Create")
                    .Invoke(null, new object[] { start });
                shell.transform.SetParent(_scene.transform);
                Call(shell, "Initialize", start, Vector3.zero, 5f, 10f, gun,
                    gun.GetComponent(Script("Units.TeamComponent")), null, false, 10f, 4f, 1f, 1f, .5f, .5f);
                var round = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bullet.prefab"),
                    start, Quaternion.identity, _scene.transform).GetComponent(Script("Units.BulletController"));
                Call(round, "Initialize", 10f, 0f, observer.transform, gun, 1f);
                void Check(Component shot, bool visible)
                {
                    var trail = shot.GetComponentInChildren<TrailRenderer>();
                    Assert.AreEqual(!visible, shot.GetComponent<MeshRenderer>().forceRenderingOff);
                    Assert.AreEqual(!visible, trail.forceRenderingOff);
                    Assert.AreEqual(visible, trail.emitting);
                    if (!visible) Assert.AreEqual(0, trail.positionCount);
                    else for (int i = 0; i < trail.positionCount; i++)
                        Assert.Less(trail.GetPosition(i).x, 14f);
                }

                Check(shell, false);
                Check(round, false);
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Instance;
                shell.GetType().GetField("_elapsed", flags).SetValue(shell, 7.5f);
                shell.GetType().GetMethod("Update", flags).Invoke(shell, null);
                Assert.Less(shell.transform.position.x, 14f);
                round.transform.position = Vector3.right * 12f;
                round.GetType().GetMethod("FlyBullet", flags).Invoke(round, null);
                Check(shell, true);
                Check(round, true);
            }
            finally { Object.DestroyImmediate(fx.gameObject); }
        }

        [Test]
        public void RifleTracerResetsForPooledTankRound()
        {
            var rifle = Spawn("Iris");
            var tank = Spawn("MeadleTank");
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bullet.prefab"),
                _scene.transform);
            var bullet = instance.GetComponent(Script("Units.BulletController"));
            var trail = instance.GetComponentInChildren<TrailRenderer>();
            var body = instance.GetComponent<MeshRenderer>();
            var original = (trail.sharedMaterial, trail.time, trail.widthMultiplier);
            Call(bullet, "Initialize", 4f, 65f, tank.transform, rifle, 1f);
            Assert.IsFalse(body.enabled);
            Assert.Less(trail.time, .1f);
            Assert.Less(trail.widthMultiplier, .25f);
            Assert.AreNotEqual(original.sharedMaterial, trail.sharedMaterial);
            instance.SetActive(false);
            instance.SetActive(true);
            Call(bullet, "Initialize", 10f, 10f, rifle.transform, tank, 1f);
            Assert.IsTrue(body.enabled);
            Assert.AreEqual(original, (trail.sharedMaterial, trail.time, trail.widthMultiplier));
        }

        [UnityTest]
        public IEnumerator TeamSurvivesDamageAndWreckHasNoGameplay()
        {
            var unit = Spawn("MeadleTank");
            var team = unit.GetComponent(Script("Units.TeamComponent"));
            var colors = new HashSet<Color>();
            for (int i = 0; i < 9; i++)
            {
                team.GetType().GetMethod("SetTeam").Invoke(team, new[] { Enum.ToObject(Script("Units.TeamType"), i) });
                Assert.That(colors.Add(Panel(unit).GetColor("_Livery")), Is.True);
            }
            var last = Panel(unit).GetColor("_Livery");
            var combat = unit.GetComponent(Script("Units.UnitCombat"));
            var damage = combat.GetType().GetMethod("TakeDamage");
            damage.Invoke(combat, new object[]{55f});
            Assert.That(Panel(unit).GetFloat("_Damage"), Is.GreaterThan(.5f));
            Assert.That(Panel(unit).GetColor("_Livery"), Is.EqualTo(last));
            _wreck = unit.transform.Find("Frame").gameObject;
            damage.Invoke(combat, new object[]{1000f});
            yield return null;
            Assert.IsTrue(unit == null);
            Assert.IsTrue(_wreck != null && _wreck.transform.parent == null);
            Assert.IsEmpty(_wreck.GetComponentsInChildren<Collider>());
            Assert.IsNull(_wreck.GetComponent(Script("Units.UnitCombat")));
            Assert.IsTrue(_wreck.GetComponent(Script("Presentation.WreckMotion")) is Behaviour {enabled:true});
        }

        [TestCase("HeavyFactory")]
        [TestCase("Barracks")]
        [TestCase("MilitaryBase")]
        [TestCase("MedicalCenter")]
        [TestCase("ResearchCenter")]
        public void DeliveryFollowsRestoredConstruction(string name)
        {
            var building = Spawn(name);
            var state = building.GetComponent(Script("Buildings.BuildingConstructionState"));
            var carrier = building.transform.Find("Carrier").gameObject;
            Assert.IsFalse(carrier.activeSelf);
            var health = building.GetComponent(Script("Buildings.BuildingHealth"));
            float halfBuilt = Mathf.Lerp(1f, (float)Read(health,"MaxHealth"), .5f);
            Call(state, "RestoreForLoad", Data(name), true, 5f, 10f, halfBuilt);
            Assert.IsTrue(carrier.activeSelf);
            Assert.Greater(carrier.transform.localPosition.y, 10f);
            Assert.AreEqual(0, Panel(building).GetFloat("_Damage"));
            var parts = building.transform.Find("Frame").GetComponentsInChildren<MeshRenderer>();
            Assert.IsTrue(parts.Any(p=>p.enabled) && parts.Any(p=>!p.enabled));
            state.GetType().GetMethod("CompleteImmediately").Invoke(state,null);
            Assert.IsFalse(carrier.activeSelf);
            Assert.IsTrue(parts.All(p=>p.enabled));
            Assert.IsNotNull(building.transform.Find("Frame/Standard"));
        }

        [TestCase("Barracks", 2)]
        [TestCase("MedicalCenter", 2)]
        [TestCase("HeavyFactory", 2)]
        [TestCase("MilitaryBase", 4)]
        [TestCase("Outpost", 2)]
        public void RoofFansHaveIndependentPivotsAndFixedHousings(string name, int count)
        {
            var frame = Spawn(name).transform.Find("Frame");
            int fans = 0;
            var surface = new List<Vector4>();
            foreach (var part in frame.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = part.sharedMesh;
                mesh.GetUVs(1, surface);
                var rotors = Enumerable.Range(0, surface.Count).Where(i => surface[i].y < -1)
                    .GroupBy(i => new Vector2(surface[i].z, surface[i].w)).ToArray();
                if (rotors.Length == 0) continue;
                Vector3[] positions = mesh.vertices;
                var dents = new List<Vector4>();
                mesh.GetUVs(0, dents);
                foreach (var rotor in rotors)
                {
                    fans++;
                    float Radius(int i) => Vector2.Distance(rotor.Key, new Vector2(positions[i].x, positions[i].z));
                    float outer = rotor.Max(Radius);
                    Vector3 dent = dents[rotor.First()];
                    Assert.That(outer, Is.InRange(.7f, 1.1f), part.name);
                    Assert.IsTrue(rotor.Any(i => Radius(i) < .3f), part.name);
                    Assert.AreEqual(1, rotor.Select(i => surface[i].y).Distinct().Count(), part.name);
                    Assert.IsTrue(rotor.All(i => (Vector3)dents[i] == dent), part.name);
                    Assert.IsTrue(Enumerable.Range(0, surface.Count).Any(i => surface[i].y == 0 &&
                        (Vector3)dents[i] == dent && Radius(i) > outer), part.name);
                }
            }
            Assert.AreEqual(count, fans);
        }

        [TestCase("MedicalCenter", "MedicalPad")]
        [TestCase("ResearchCenter", "Observatory")]
        public void SupportCenterModulesKeepTeamAndDamageTogether(string name, string landmark)
        {
            var building = Spawn(name);
            var frame = building.transform.Find("Frame");
            Assert.IsNotNull(frame.Find(landmark));
            Assert.IsNotNull(Field(Data(name), "_icon"));
            var parts = frame.GetComponentsInChildren<MeshRenderer>(true);
            var enamel = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Androids/Enamel.mat");
            var health = building.GetComponent(Script("Buildings.BuildingHealth"));
            Team(building, 0);
            var first = Panel(building).GetColor("_Livery");
            Call(health, "TakeDamage", (float)Read(health,"MaxHealth") * .5f);
            Team(building, 1);
            var second = Panel(building).GetColor("_Livery");
            Assert.AreNotEqual(first, second);
            var block = new MaterialPropertyBlock();
            foreach (var part in parts)
            {
                Assert.AreEqual(enamel, part.sharedMaterial, part.name);
                Assert.IsNotNull(part.GetComponent<MeshFilter>().sharedMesh, part.name);
                part.GetPropertyBlock(block);
                Assert.AreEqual(second, block.GetColor("_Livery"), part.name);
                Assert.AreEqual(.5f, block.GetFloat("_Damage"), .01f, part.name);
            }
        }

        [Test]
        public void CapturedRelayShowsOwnerWithoutBuildingHealth()
        {
            var relay = Spawn("Outpost");
            Assert.IsNull(relay.GetComponent(Script("Buildings.BuildingHealth")));
            var neutral = Panel(relay).GetColor("_Livery");
            var owner = Enum.ToObject(Script("Units.TeamType"), 3);
            var saved = Activator.CreateInstance(Script("Buildings.OutpostSaveState"),true,owner,false,owner,0f,false,0f);
            var capture = relay.GetComponent(Script("Buildings.Outpost"));
            capture.GetType().GetMethod("RestoreState").Invoke(capture,new[]{saved});
            Assert.AreNotEqual(neutral, Panel(relay).GetColor("_Livery"));
            Assert.AreEqual(3, relay.GetComponentsInChildren<NavMeshObstacle>(true).Length);
        }

        [TestCase("LightTank")]
        [TestCase("SelfPropelledArtillery")]
        [TestCase("MeadleTank")]
        [TestCase("Iris")]
        [TestCase("Orion")]
        [TestCase("Vega")]
        [TestCase("Atlas")]
        [TestCase("Bastion")]
        [TestCase("Lyra")]
        public void ProductHasWeaponAndSaveReferences(string name)
        {
            var unit = Spawn(name);
            var combat = unit.GetComponent(Script("Units.UnitCombat"));
            Assert.AreEqual(Data(name), Field(combat,"_unitData"));
            Assert.IsTrue(((Transform)Field(combat,"_pointPosition")).IsChildOf((Transform)Field(combat,"_gun")));
            var product = Data(name+"Production");
            Assert.AreEqual(Data(name),Field(product,"_unitData"));
            Assert.IsNotNull(Field(product,"_icon"));
            var queue = new SerializedObject(Data((Gear(unit)!=null?"Barracks":"Factory")+" Production Config")).FindProperty("_items");
            var products = Enumerable.Range(0, queue.arraySize).Select(i => queue.GetArrayElementAtIndex(i).objectReferenceValue);
            if (Gear(unit) == null) Assert.Contains(product, products.ToList());
            else
            {
                Assert.IsFalse(products.Contains(product));
                Assert.IsTrue(products.Any(p => ((Array)Field(p, "_squad").GetType().GetField("Slots").GetValue(Field(p, "_squad"))).Cast<object>()
                    .Any(role => Equals(role.GetType().GetField("Recruit").GetValue(role), product))));
            }
            foreach(string path in new[]{"Assets/Resources/","Assets/ScriptableObjects/Registries/"})
            {
                var registry = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(path+"GameAssetRegistry.asset"));
                foreach(string field in new[]{"_units","_productionItems"})
                {
                    var list = registry.FindProperty(field);
                    var asset = field=="_units"?Data(name):product;
                    Assert.AreEqual(1,Enumerable.Range(0,list.arraySize).Count(i=>
                        list.GetArrayElementAtIndex(i).FindPropertyRelative("_asset").objectReferenceValue==asset));
                }
            }
        }

        [Test]
        public void BarracksHasIndependentQueueFootprintAndRegistry()
        {
            var barracks = Spawn("Barracks");
            var grid = barracks.GetComponent(Script("Buildings.BuildingGridOccupancy"));
            Assert.AreEqual(Data("Barracks"), Field(grid,"_buildingData"));
            Assert.AreEqual(new Vector2Int(2,2), new SerializedObject(Data("Barracks")).FindProperty("_gridFootprintCells").vector2IntValue);
            var production = barracks.GetComponent(Script("Buildings.BuildingProduction"));
            var roster = (IEnumerable)Read(production,"Items");
            Assert.AreEqual(4,roster.Cast<Object>().Distinct().Count());
            Assert.IsNotNull(Field(production,"_gate"));
            Assert.IsNotNull(Field(Data("Barracks"),"_icon"));
            var registry = AssetDatabase.LoadMainAssetAtPath("Assets/Resources/GameAssetRegistry.asset");
            Assert.AreEqual(Data("Barracks"),registry.GetType().GetMethod("GetBuilding").Invoke(registry,new object[]{"barracks"}));
            Assert.IsFalse(roster.Cast<Object>().Contains(Data("MeadleTankProduction")));
        }

        [UnityTest]
        public IEnumerator SevereHitDropsWeaponAndEnemyCanCarryTwoAndSwitchByTarget()
        {
            var gunner=Spawn("Bastion");
            var scout=Spawn("Vega");
            var other=Spawn("Orion");
            Call(scout.GetComponent(Script("Units.TeamComponent")),"SetTeam",Enum.ToObject(Script("Units.TeamType"),1));
            Component launcher=(Component)Read(Gear(gunner),"Held");
            Call(Combat(gunner),"TakeDamage",34f);
            Assert.IsTrue((bool)Read(Gear(gunner),"Wounded"));
            Assert.AreEqual(0f,Read(Combat(gunner),"AttackRange"));
            Assert.IsTrue((bool)Read(launcher,"IsDropped"));
            yield return new WaitForSeconds(.56f);
            Assert.IsTrue(launcher.transform.Find("Indicator").gameObject.activeSelf);
            other.transform.position = Vector3.right * 6;
            Assert.IsFalse((bool)Call(Gear(other),"TryPickup",launcher));
            Assert.IsTrue((bool)Call(Gear(scout),"TryPickup",launcher));
            other.transform.position = Vector3.zero;
            Assert.IsFalse((bool)Call(Gear(other),"TryPickup",launcher));
            Assert.AreEqual(Data("Vega"),Read(Combat(scout),"UnitData"));
            Assert.AreEqual(Data("Vega"),Read(Combat(scout),"WeaponData"));
            Assert.AreSame(launcher,Read(Gear(scout),"Secondary"));
            Assert.IsFalse(launcher.transform.Find("Indicator").gameObject.activeSelf);
            Assert.IsFalse(Dropped().Any(item=>Equals(Data("Vega"),Read(item,"Profile"))));
            var tank=Spawn("MeadleTank");
            tank.transform.position=Vector3.forward*8f;
            var choose=Gear(scout).GetType().GetMethod("SelectForTarget",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            choose.Invoke(Gear(scout),new object[]{tank.transform});
            Assert.AreEqual(Data("Bastion"),Read(Combat(scout),"WeaponData"));
            Assert.AreEqual(24f,Read(Combat(scout),"AttackRange"));
            yield return new WaitForSeconds(.35f);
            choose.Invoke(Gear(scout),new object[]{other.transform});
            Assert.AreEqual(Data("Vega"),Read(Combat(scout),"WeaponData"));
        }

        [Test]
        public void HealthRestoreDoesNotSimulateImpact()
        {
            var unit=Spawn("Iris");
            Call(Combat(unit),"SetCurrentHealthForLoad",12f);
            Assert.IsTrue((bool)Read(Gear(unit),"Wounded"));
            Assert.AreEqual(Data("Iris"),Read(Combat(unit),"WeaponData"));
            Assert.IsFalse(unit.transform.Find("Frame/Blood/Spray").gameObject.activeSelf);
            Call(Gear(unit),"Restore",Data("Atlas"));
            Assert.AreEqual(Data("Atlas"),Read(Combat(unit),"WeaponData"));
            Assert.AreEqual(12f,Read(Combat(unit),"CurrentHealth"));
        }

        [Test]
        public void NearestWeaponHandlesCellBoundariesTiesAndRemoval()
        {
            var type = Script("Units.InfantryWeapon");
            var create = Script("Units.InfantryLoadout").GetMethod("CreateWeapon");
            var nearest = (Func<Vector3, float, Component>)type.GetMethod("Nearest")
                .CreateDelegate(typeof(Func<Vector3, float, Component>));
            var point = new Vector3(-4, 0, 4);
            Component Place(Vector3 at)
            {
                var weapon = (Component)create.Invoke(null, new[] { Data("Iris") });
                Call(weapon, "Place", at, Quaternion.identity, false);
                return weapon;
            }
            Component Find(float radius) => nearest(point, radius);

            for (int i = 0; i < 256; i++) Place(point + Vector3.right * (8 + 4 * i));
            var first = Place(point - Vector3.right * .5f);
            var last = Place(point + Vector3.right * .5f);
            var upper = Place(point + Vector3.up * 2);
            Assert.IsNull(Find(.49f));
            Assert.AreSame(last, Find(.5f));
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) Find(1.8f);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, allocated);
            Object.DestroyImmediate(last.gameObject);
            Assert.AreSame(first, Find(1.8f));
            Object.DestroyImmediate(first.gameObject);
            Assert.IsNull(Find(1.8f));
            Assert.AreSame(upper, Find(100));
        }

        [UnityTest]
        public IEnumerator RepeatedLoadRestoresIndependentTimersHealthAndOneDroppedWeapon()
        {
            var unit = Spawn("Bastion");
            var source = new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Box,
                transform = Matrix4x4.Translate(Vector3.down * .5f),
                size = new Vector3(16, 1, 16)
            };
            var road = NavMeshBuilder.BuildNavMeshData(
                NavMesh.GetSettingsByID(unit.GetComponent<NavMeshAgent>().agentTypeID),
                new List<NavMeshBuildSource> { source }, new Bounds(Vector3.zero, Vector3.one * 20),
                Vector3.zero, Quaternion.identity);
            var instance = NavMesh.AddNavMeshData(road);
            var all = (IList)Script("Units.UnitCombat").GetField("All").GetValue(null);
            var manager = _scene.AddComponent(Script("Save.SaveGameManager"));
            var snapshotType = Script("Save.SaveGameSnapshot");
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                                                         System.Reflection.BindingFlags.NonPublic;
            object Invoke(string name, params object[] args) =>
                manager.GetType().GetMethod(name, flags).Invoke(manager, args);
            try
            {
                Assert.AreEqual(1, all.Count);
                Assert.IsEmpty(Dropped());
                // Сильний удар знерухомлює, наступний перетинає поріг поранення без повторного падіння.
                Call(Combat(unit), "TakeDamage", 22f);
                Call(Combat(unit), "TakeDamage", 11f);
                yield return new WaitForSeconds(.1f);
                float recovery = (float)Read(Gear(unit), "RecoveryRemaining");
                float immobilized = (float)Read(Gear(unit), "ImmobilizationRemaining");
                Assert.That(recovery, Is.InRange(.1f, .6f));
                Assert.Greater(immobilized, recovery);
                var snapshot = Activator.CreateInstance(snapshotType);
                Invoke("CaptureUnits", snapshot);
                string json = JsonUtility.ToJson(snapshot);
                yield return new WaitForSeconds(.1f);
                for (int i = 0; i < 2; i++)
                {
                    Invoke("ClearRuntimeObjects");
                    Invoke("RestoreUnits", JsonUtility.FromJson(json, snapshotType));
                    Assert.AreEqual(1, all.Count);
                    Assert.AreEqual(1, Dropped().Length);
                }
                var combat = (Component)all[0];
                var gear = Gear(combat.gameObject);
                Assert.AreEqual(22f, Read(combat, "CurrentHealth"));
                Assert.IsNull(Read(gear, "Held"));
                Assert.AreEqual(recovery, (float)Read(gear, "RecoveryRemaining"), .001f);
                Assert.AreEqual(immobilized, (float)Read(gear, "ImmobilizationRemaining"), .001f);
                Assert.IsFalse((bool)Call(gear, "TryPickup", Dropped().Single()));
                yield return null;
                Assert.IsTrue(combat.GetComponent<NavMeshAgent>().isStopped);
                Assert.AreEqual(1, Dropped().Length);
                yield return new WaitForSeconds(immobilized + .1f);
                Assert.IsFalse(combat.GetComponent<NavMeshAgent>().isStopped);
                Assert.IsFalse((bool)Read(gear, "Staggered"));
                if (Dropped().Length > 0) Assert.IsTrue((bool)Call(gear, "TryPickup", Dropped().Single()));
                Assert.IsEmpty(Dropped());
                Assert.AreEqual(Data("Bastion"), Read(combat, "WeaponData"));
                Call(gear,"RestoreSecondary",Data("Orion"));
                var activeWeapon=(Component)Read(gear,"Held");
                var reserveWeapon=(Component)Read(gear,"Secondary");
                activeWeapon.GetType().GetMethod("TrySpendRound",flags).Invoke(activeWeapon,null);
                reserveWeapon.GetType().GetMethod("RestoreMagazine",flags).Invoke(reserveWeapon,new object[]{9,0f});
                float reload=(float)Read(activeWeapon,"ReloadRemaining");
                var secondSnapshot=Activator.CreateInstance(snapshotType);
                Invoke("CaptureUnits",secondSnapshot);
                Invoke("ClearRuntimeObjects");
                Invoke("RestoreUnits",JsonUtility.FromJson(JsonUtility.ToJson(secondSnapshot),snapshotType));
                var restoredGear=Gear(((Component)all[0]).gameObject);
                Assert.AreEqual(Data("Bastion"),Read(((Component)all[0]),"WeaponData"));
                Assert.AreEqual(Data("Orion"),Read((Component)Read(restoredGear,"Secondary"),"Profile"));
                Assert.AreEqual(8,Read((Component)Read(restoredGear,"Secondary"),"RoundsRemaining"));
                Assert.AreEqual(0,Read((Component)Read(restoredGear,"Held"),"RoundsRemaining"));
                Assert.AreEqual(reload,(float)Read((Component)Read(restoredGear,"Held"),"ReloadRemaining"),.02f);
            }
            finally
            {
                if (instance.valid) instance.Remove();
                Object.DestroyImmediate(road);
                foreach (var combat in all.Cast<Component>().ToArray())
                    if (combat != null && combat.transform.parent != _scene.transform &&
                        Equals(Read(combat, "UnitData"), Data("Bastion"))) Object.DestroyImmediate(combat.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator BladeRechecksDistanceAndCanStrikeBuildingEdge()
        {
            var unit=Spawn("Vega");
            var building=Spawn("Barracks");
            building.transform.position=Vector3.forward * 6.1f;
            Call(building.GetComponent(Script("Units.TeamComponent")),"SetTeam",Enum.ToObject(Script("Units.TeamType"),1));
            var health=building.GetComponent(Script("Buildings.BuildingHealth"));
            float initial=(float)Read(health,"CurrentHealth");
            var combat=Combat(unit);
            var fire=combat.GetType().GetMethod("FireAtTarget",System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance);
            Physics.SyncTransforms();
            var swing=(IEnumerator)fire.Invoke(combat,new object[]{building.transform});
            Assert.IsTrue(swing.MoveNext());
            Assert.AreEqual(initial,Read(health,"CurrentHealth"));
            building.transform.position=Vector3.forward*9;
            Physics.SyncTransforms();
            yield return swing.Current;
            Assert.IsFalse(swing.MoveNext());
            Assert.AreEqual(initial,Read(health,"CurrentHealth"));
            building.transform.position=Vector3.forward*6.1f;
            Physics.SyncTransforms();
            yield return (IEnumerator)fire.Invoke(combat,new object[]{building.transform});
            Assert.AreEqual(initial-17f,Read(health,"CurrentHealth"));
        }

        [Test]
        public void LauncherBonusChecksActualImpactAndResetsOnReuse()
        {
            var launcher=Spawn("Bastion");
            var tank=Spawn("MeadleTank");
            var rifle=Spawn("Orion");
            var bullet=_scene.AddComponent(Script("Units.BulletController"));
            var impact=bullet.GetType().GetMethod("ApplyImpact",System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance);
            var profile=Data("Bastion");
            float multiplier=(float)profile.GetType().GetProperty("ArmourMultiplier").GetValue(profile);
            Call(bullet,"Initialize",9f,31f,tank.transform,launcher,multiplier);
            float hp=(float)Read(Combat(tank),"CurrentHealth");
            impact.Invoke(bullet,new object[]{Combat(tank),null});
            Assert.AreEqual(hp-45,Read(Combat(tank),"CurrentHealth"));
            impact.Invoke(bullet,new object[]{Combat(rifle),null});
            Assert.AreEqual(34.35f,(float)Read(Combat(rifle),"CurrentHealth"),.001f);
            Call(bullet,"Initialize",4f,65f,tank.transform,rifle,1f);
            impact.Invoke(bullet,new object[]{Combat(tank),null});
            Assert.That((float)Read(Combat(tank),"CurrentHealth"),Is.InRange(hp-45.48f,hp-45f));
            var resolve=bullet.GetType().GetMethod("ResolveSmallArmsDamage",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            object[] heavy={4f,Data("MeadleTank"),.5f,false};
            object[] light={4f,Data("LightTank"),.5f,false};
            Assert.AreEqual(0f,resolve.Invoke(null,heavy));
            Assert.IsTrue((bool)heavy[3]);
            Assert.AreEqual(1.6f,(float)resolve.Invoke(null,light),.001f);
            Assert.IsFalse((bool)light[3]);
        }

        [UnityTest]
        public IEnumerator HeavyCoverReducesDamageAndShowsCrouchedPose()
        {
            var unit=Spawn("Iris");
            var decoration=new GameObject("Test cover"){layer=LayerMask.NameToLayer("Obstacle")};
            decoration.transform.SetParent(_scene.transform);
            decoration.transform.position=Vector3.right*1.7f;
            decoration.AddComponent<BoxCollider>().size=new Vector3(1f,1.2f,2f);
            var cover=decoration.AddComponent(Script("Buildings.BattlefieldCover"));
            var set=new SerializedObject(cover);set.FindProperty("_grade").intValue=2;set.ApplyModifiedPropertiesWithoutUndo();
            Physics.SyncTransforms();
            var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var gear=Gear(unit);
            gear.GetType().GetMethod("RefreshCover",flags).Invoke(gear,null);
            Assert.AreEqual("Heavy",Read(gear,"Cover").ToString());
            var presenter = unit.GetComponent(Script("Units.UnitHealthBarPresenter"));
            var shield = (SpriteRenderer)Field(presenter, "_coverIndicator");
            Assert.NotNull(shield, "Missing prefab cover badge");
            yield return null;
            Assert.IsTrue(shield.enabled, "Covered friendly soldier should have a shield");
            var combat=Combat(unit);
            var hit=combat.GetType().GetMethod("TakeCoverShot",flags);
            Assert.IsFalse((bool)hit.Invoke(combat,new object[]{10f,.10f}));
            Assert.AreEqual(42f,Read(combat,"CurrentHealth"));
            Assert.IsTrue((bool)hit.Invoke(combat,new object[]{10f,.95f}));
            Assert.AreEqual(37.325f,(float)Read(combat,"CurrentHealth"),.002f);
            Call(combat,"TakeDamage",10f);
            Assert.AreEqual(27.325f,(float)Read(combat,"CurrentHealth"),.002f);
            yield return new WaitForSeconds(.45f);
            var gait=unit.GetComponent(Script("Presentation.RifleGait"));
            Assert.Greater((float)gait.GetType().GetField("_coverPose",flags).GetValue(gait),.1f);
            Team(unit, 1);
            yield return null;
            Assert.IsFalse(shield.enabled, "Enemy cover state must not be exposed");
            Team(unit, 0);
            decoration.SetActive(false);
            gear.GetType().GetField("_nextCoverCheck", flags).SetValue(gear, 0f);
            gear.GetType().GetMethod("RefreshCover", flags).Invoke(gear, null);
            yield return null;
            Assert.IsFalse(shield.enabled, "Badge should hide after leaving cover");
        }

        private Component CreateTestPool()
        {
            var poolRoot = new GameObject("Test pool");
            poolRoot.transform.SetParent(_scene.transform);
            poolRoot.SetActive(false);
            var pool = poolRoot.AddComponent(Script("Units.BulletPool"));
            var config = new SerializedObject(pool);
            config.FindProperty("_poolSize").intValue = 1;
            config.FindProperty("bulletPrefab").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bullet.prefab");
            config.ApplyModifiedPropertiesWithoutUndo();
            poolRoot.SetActive(true);
            return pool;
        }

        [UnityTest]
        public IEnumerator ProneRiflemanFiresAndMeleeModelsRemainStanding()
        {
            var profiles = new[] { "Iris", "Orion", "Lyra", "Vega", "Atlas", "Bastion" };
            var soldiers = profiles.Select(Spawn).ToArray();
            var target = Spawn("LightTank");
            Team(target, 1);
            target.transform.position = Vector3.forward * 10;
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic;
            for (int i=0; i<soldiers.Length; i++)
            {
                var soldier = soldiers[i];
                Team(soldier, 0);
                soldier.transform.position = Vector3.right * i * 3;
                var gear = Gear(soldier);
                gear.GetType().GetMethod("RestorePressure",flags).Invoke(gear,new object[]{1f,1.5f});
            }
            var pool = CreateTestPool();
            var bullet = (GameObject)Call(pool, "GetBullet");
            Call(pool, "ReturnBullet", bullet);
            try
            {
                var shooter = Combat(soldiers[0]);
                Call(shooter, "SetManualAttackTarget", target.transform);
                yield return new WaitForSeconds(.55f);
                foreach (var soldier in soldiers)
                {
                    var gear = Gear(soldier);
                    var weapon = Read(Combat(soldier), "WeaponData");
                    bool melee = (bool)weapon.GetType().GetProperty("IsMelee").GetValue(weapon);
                    Assert.AreEqual(melee ? "Standing" : "Prone", Read(gear, "Posture").ToString(), soldier.name);
                    if (!melee)
                    {
                        var muzzle = (Transform)Field(gear, "_muzzle");
                        Assert.That(muzzle.position.y, Is.InRange(.03f, .98f), soldier.name);
                    }
                }
                var rifle = (Component)Read(Gear(soldiers[0]), "Held");
                var rounds = (int)Read(rifle, "RoundsRemaining");
                var shot = (IEnumerator)shooter.GetType().GetMethod("FireAtTarget",flags)
                    .Invoke(shooter, new object[]{target.transform});
                shot.MoveNext();
                Assert.AreEqual(rounds-1, Read(rifle,"RoundsRemaining"));
                Assert.AreEqual("Prone", Read(Gear(soldiers[0]),"Posture").ToString());
            }
            finally { if (bullet) Object.DestroyImmediate(bullet); }
        }

        [UnityTest]
        public IEnumerator InfantryPressureAccumulatesRecoversAndRestores()
        {
            var unit = Spawn("Iris");
            var combat = Combat(unit);
            var gear = Gear(unit);
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var hit = combat.GetType().GetMethod("TakeCoverShot", flags);
            for (int i = 0; i < 6; i++) hit.Invoke(combat, new object[]{.01f,.95f});
            Assert.IsTrue((bool)Read(gear,"Suppressed"));
            Assert.AreEqual("Prone",Read(gear,"Posture").ToString());
            float pressure = (float)Read(gear,"Suppression");
            Assert.Greater(pressure,.55f);
            Assert.Greater((float)Read(gear,"PressureMissChance"),.1f);
            var motor = unit.GetComponent(Script("Units.NavMeshVehicleMotor"));
            Assert.Less((float)Read(motor,"Mobility"),.85f);
            gear.GetType().GetMethod("RestorePressure",flags).Invoke(gear,new object[]{.8f,0f});
            Assert.AreEqual(.8f,(float)Read(gear,"Suppression"),.01f);
            yield return new WaitForSeconds(3.5f);
            Assert.Less((float)Read(gear,"Suppression"),.05f);
            // Ізольований тест не створює GameTickRunner; викликаємо той самий крок симуляції.
            gear.GetType().GetMethod("CheckPickup",flags).Invoke(gear,null);
            Assert.AreEqual("Standing",Read(gear,"Posture").ToString());
            Assert.AreEqual(1f,(float)Read(motor,"Mobility"),.05f);
        }

        [UnityTest]
        public IEnumerator FallenFirearmIsTemporaryLootForUnarmedOrMelee()
        {
            var rifle=Spawn("Iris");
            var melee=Spawn("Vega");
            var armed=Spawn("Orion");
            var original=(Component)Read(Gear(rifle),"Held");
            GameObject corpse=rifle.transform.Find("Frame").gameObject;
            GameObject secondCorpse=null;
            try
            {
                Call(Combat(rifle),"TakeDamage",200f);
                yield return null;
                Assert.IsTrue((bool)Read(original,"IsDropped"));
                Assert.IsTrue((bool)Read(original,"IsTemporaryLoot"));
                Assert.IsFalse((bool)Call(Gear(armed),"TryPickup",original));
                Assert.IsTrue((bool)Call(Gear(melee),"TryPickup",original));
                Assert.AreSame(original,Read(Gear(melee),"Secondary"));
                Assert.IsFalse((bool)Read(original,"IsTemporaryLoot"));
                Assert.AreEqual(Data("Vega"),Read(Combat(melee),"WeaponData"));

                var next=Spawn("Lyra");
                secondCorpse=next.transform.Find("Frame").gameObject;
                var expiring=(Component)Read(Gear(next),"Held");
                Call(Combat(next),"TakeDamage",200f);
                yield return new WaitForSeconds(.6f);
                Assert.IsTrue(expiring!=null && (bool)Read(expiring,"IsDropped"));
                expiring.GetType().GetMethod("BeginTemporaryLoot",System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Instance).Invoke(expiring,new object[]{.15f});
                yield return new WaitForSeconds(.25f);
                Assert.IsTrue(expiring==null,"Temporary loot expires even after settling.");
            }
            finally
            {
                if(corpse!=null) Object.DestroyImmediate(corpse);
                if(secondCorpse!=null) Object.DestroyImmediate(secondCorpse);
            }
        }

        [UnityTest]
        public IEnumerator DefenseStructuresUseGameRolesAndShelterProtection()
        {
            var mg=Spawn("DefenseInfantry");
            var ally=Spawn("Iris"); ally.transform.position=Vector3.right*3f;
            var enemy=Spawn("Orion"); enemy.transform.position=Vector3.right*5f;
            Team(mg,0);Team(ally,0);Team(enemy,1);
            var towerType=Script("Buildings.DefenseEmplacement");

            var tick=System.Activator.CreateInstance(Script("Core.GameTickContext"));
            var tower=mg.GetComponent(towerType);
            var construction=mg.GetComponent(Script("Buildings.BuildingConstructionState"));
            float hp=(float)Read(Combat(enemy),"CurrentHealth");
            float allyHp=(float)Read(Combat(ally),"CurrentHealth");
            Physics.SyncTransforms();
            Call(construction,"Begin",Data("DefenseInfantry"));
            Call(tower,"Tick",tick);
            Assert.AreEqual(hp,Read(Combat(enemy),"CurrentHealth"));
            Call(construction,"CompleteImmediately");
            Call(tower,"Tick",tick);
            Assert.Less((float)Read(Combat(enemy),"CurrentHealth"),hp);
            Assert.AreEqual(allyHp,Read(Combat(ally),"CurrentHealth"));
            Assert.Greater((float)Read(tower,"CooldownRemaining"),0f);

            var anti=Spawn("DefenseArmour");anti.transform.position=Vector3.right*40f;Team(anti,0);
            var tank=Spawn("MeadleTank");tank.transform.position=Vector3.right*46f;Team(tank,1);
            float tankHp=(float)Read(Combat(tank),"CurrentHealth");
            Physics.SyncTransforms();
            Call(anti.GetComponent(towerType),"Tick",tick);
            Assert.Less((float)Read(Combat(tank),"CurrentHealth"),tankHp);

            var area=Spawn("DefenseArea");area.transform.position=Vector3.right*80f;Team(area,0);
            var victim=Spawn("Iris");victim.transform.position=Vector3.right*86f;Team(victim,1);
            var nearbyAlly=Spawn("Orion");nearbyAlly.transform.position=Vector3.right*87f;Team(nearbyAlly,0);
            float victimHp=(float)Read(Combat(victim),"CurrentHealth"), nearbyHp=(float)Read(Combat(nearbyAlly),"CurrentHealth");
            Physics.SyncTransforms();Call(area.GetComponent(towerType),"Tick",tick);
            yield return new WaitForSeconds(1.1f);
            Assert.Less((float)Read(Combat(victim),"CurrentHealth"),victimHp);
            Assert.AreEqual(nearbyHp,Read(Combat(nearbyAlly),"CurrentHealth"));

            var bunker=Spawn("InfantryShelter");bunker.transform.position=Vector3.right*120;Team(bunker,0);
            var interior=bunker.GetComponent(Script("Buildings.BattlefieldInterior"));
            Assert.AreEqual(10,Read(interior,"Capacity"));
            Assert.IsTrue((bool)Call(interior,"CanOccupy",Enum.ToObject(Script("Units.TeamType"),0)));
            Assert.IsFalse((bool)Call(interior,"CanOccupy",Enum.ToObject(Script("Units.TeamType"),1)));
            var occupant=Spawn("Iris");occupant.transform.position=bunker.transform.position;Team(occupant,0);
            Physics.SyncTransforms();
            var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
            Gear(occupant).GetType().GetMethod("RefreshCover",flags).Invoke(Gear(occupant),null);
            Assert.AreEqual("Interior",Read(Gear(occupant),"Cover").ToString());
            var health=bunker.GetComponent(Script("Buildings.BuildingHealth"));
            float old=(float)Read(health,"CurrentHealth");
            Call(interior,"TakeDamage",20f);
            Assert.AreEqual(old-20f,Read(health,"CurrentHealth"));
            Assert.AreEqual(Read(interior,"CurrentHealth"),Read(health,"CurrentHealth"));
        }

        [Test]
        public void PaidRepairChargesOnlyRestoredHealthAndStopsOnOwnershipOrDeath()
        {
            var tower = Spawn("DefenseInfantry");
            var vehicle = Spawn("MeadleTank");
            Team(tower, 0); Team(vehicle, 0);
            vehicle.transform.position = Vector3.right * 1000f;
            var resourcesType = Script("Core.ResourceManager");
            var resources = (Component)resourcesType.GetProperty("Instance").GetValue(null);
            if (!resources)
            {
                var item = new GameObject("Repair test resources");
                item.transform.SetParent(_scene.transform);
                resources = item.AddComponent(resourcesType);
            }
            var team = Enum.ToObject(Script("Units.TeamType"), 0);
            var enemy = Enum.ToObject(Script("Units.TeamType"), 1);
            int old = (int)Call(resources, "GetResource", team);
            var health = tower.GetComponent(Script("Buildings.BuildingHealth"));
            var repairType = Script("Buildings.PaidRepair");
            var set = repairType.GetMethod("SetOrder");
            bool Order(GameObject actor, object owner, bool start) =>
                (bool)set.Invoke(null, new object[] {actor, owner, start});
            var tick = Activator.CreateInstance(Script("Core.GameTickContext"), 1L, .5f, .5f);
            try
            {
                float max = (float)Read(health, "MaxHealth");
                Call(health, "TakeDamage", max * .5f);
                float before = (float)Read(health, "CurrentHealth");
                Call(resources, "SetResource", team, 0);
                Assert.IsFalse(Order(tower, team, true));
                Assert.AreEqual(before, Read(health, "CurrentHealth"));
                Call(resources, "SetResource", team, 1);
                Assert.IsFalse(Order(tower, enemy, true));
                Assert.IsTrue(Order(tower, team, true));
                var repair = tower.GetComponent(repairType);
                Call(repair, "Tick", tick);
                int fullCost = Mathf.CeilToInt((int)Data("DefenseInfantry").GetType().GetProperty("EconomyCost").GetValue(Data("DefenseInfantry")) * .5f);
                Assert.AreEqual(before + max / fullCost, (float)Read(health, "CurrentHealth"), .01f);
                Assert.AreEqual(0, Call(resources, "GetResource", team));
                Assert.IsFalse((bool)Read(repair, "IsRepairing"));
                Call(repair, "Tick", tick);
                Assert.AreEqual(before + max / fullCost, (float)Read(health, "CurrentHealth"), .01f);
                Call(resources, "SetResource", team, 10);
                Call(Combat(vehicle), "TakeDamage", 10f);
                Assert.IsFalse(Order(vehicle, team, true), "Vehicle outside base");
                Assert.IsTrue(Order(tower, team, true));
                Team(tower, 1);
                Call(repair, "Tick", tick);
                Assert.IsFalse((bool)Read(repair, "IsRepairing"));
                Assert.AreEqual(10, Call(resources, "GetResource", team));
                Team(tower, 0);
                Call(health, "TakeDamage", max);
                Assert.IsFalse(Order(tower, team, true));
                Assert.IsTrue((bool)Read(health, "IsDead"));
                Assert.AreEqual(10, Call(resources, "GetResource", team));
            }
            finally { if (resources) Call(resources, "SetResource", team, old); }
        }

        [UnityTest]
        public IEnumerator RepairDroneDeploysAndReturnsWithoutBlockingMovement()
        {
            var tower = Spawn("DefenseInfantry");
            Team(tower, 0);
            var resourcesType = Script("Core.ResourceManager");
            var resources = (Component)resourcesType.GetProperty("Instance").GetValue(null);
            if (!resources)
            {
                var item = new GameObject("Repair resources");
                item.transform.SetParent(_scene.transform);
                resources = item.AddComponent(resourcesType);
            }
            var team = Enum.ToObject(Script("Units.TeamType"), 0);
            int old = (int)Call(resources, "GetResource", team);
            var health = tower.GetComponent(Script("Buildings.BuildingHealth"));
            var set = Script("Buildings.PaidRepair").GetMethod("SetOrder");
            try
            {
                Call(resources, "SetResource", team, 1000);
                Call(health, "TakeDamage", (float)Read(health, "MaxHealth") * .5f);
                Assert.IsTrue((bool)set.Invoke(null, new object[] { tower, team, true }));
                yield return new WaitForSeconds(.75f);
                var visual = tower.GetComponent(Script("Presentation.RepairDroneVisual"));
                Assert.IsNotNull(visual);
                Assert.IsTrue((bool)Read(visual, "IsDeployed"));
                var drone = tower.transform.Find("Repair Drone (visual only)");
                Assert.IsNotNull(drone);
                Assert.IsTrue(drone.GetComponentsInChildren<MeshRenderer>().Length >= 5);
                Assert.IsFalse(drone.GetComponentsInChildren<Collider>().Any(c => c.enabled));
                Assert.IsTrue(drone.GetComponentInChildren<ParticleSystem>().isPlaying);
                Assert.IsTrue((bool)set.Invoke(null, new object[] { tower, team, false }));
                yield return new WaitForSeconds(.75f);
                Assert.IsFalse((bool)Read(visual, "IsDeployed"));
            }
            finally { if (resources) Call(resources, "SetResource", team, old); }
        }
        [Test]
        public void SelectedDefensePrioritizesManualGameTargetAndCancelsAreaOrder()
        {
            var mg = Spawn("DefenseInfantry");
            var nearer = Spawn("Orion");
            var chosen = Spawn("Iris");
            var ally = Spawn("Vega");
            Team(mg, 0); Team(nearer, 1); Team(chosen, 1); Team(ally, 0);
            nearer.transform.position = Vector3.right * 3f;
            chosen.transform.position = Vector3.right * 6f;
            ally.transform.position = Vector3.left * 5f;
            var defense = mg.GetComponent(Script("Buildings.DefenseEmplacement"));
            var controllerObject = new GameObject("Selection probe", typeof(Camera));
            controllerObject.transform.SetParent(_scene.transform);
            var controller = controllerObject.AddComponent(Script("Units.UnitCommandController"));
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var selections = (List<GameObject>)controller.GetType().GetField("_selections", flags).GetValue(controller);
            selections.Add(mg);
            var attackSelection = (GameObject[])controller.GetType().GetMethod("SnapshotAttackSelection", flags).Invoke(controller, null);
            var movementSelection = (GameObject[])controller.GetType().GetMethod("SnapshotCommandableUnits", flags).Invoke(controller, null);
            CollectionAssert.AreEqual(new[] { mg }, attackSelection);
            Assert.AreEqual(0, movementSelection.Length);

            var command = Script("Core.PlayerCommand");
            var executor = Script("Core.PlayerCommandExecutor").GetMethod("Execute");
            var team = Enum.ToObject(Script("Units.TeamType"), 0);
            object Attack(Transform target) => command.GetMethod("AttackTarget").Invoke(null, new object[] { team, 0, attackSelection, target });
            bool Execute(object order) => (bool)executor.Invoke(null, new[] { order });
            object Order(string name, GameObject actor, Vector3 point) => command.GetMethod("Order").Invoke(null, new object[]
            {
                Enum.Parse(Script("Core.PlayerCommandType"), name), team, 0, new[] {actor}, point, null, 0
            });
            Physics.SyncTransforms();
            Assert.IsFalse(Execute(Attack(ally.transform)));
            Assert.IsTrue(Execute(Attack(chosen.transform)));
            Assert.AreSame(chosen.transform, Read(defense, "ManualTarget"));
            float nearHp = (float)Read(Combat(nearer), "CurrentHealth");
            float chosenHp = (float)Read(Combat(chosen), "CurrentHealth");
            Call(defense, "Tick", Activator.CreateInstance(Script("Core.GameTickContext")));
            Assert.AreEqual(nearHp, Read(Combat(nearer), "CurrentHealth"));
            Assert.Less((float)Read(Combat(chosen), "CurrentHealth"), chosenHp);
            Assert.IsTrue(Execute(Order("Hold", mg, Vector3.zero)));
            Assert.IsFalse((bool)Read(defense, "HasManualTarget"));
            Assert.IsFalse(Execute(Order("DefenseAttackPoint", mg, Vector3.right * 6f)));

            var area = Spawn("DefenseArea");
            Team(area, 0); area.transform.position = Vector3.right * 40f;
            var areaDefense = area.GetComponent(defense.GetType());
            var point = area.transform.position + Vector3.right * 5f;
            Assert.IsTrue(Execute(Order("DefenseAttackPoint", area, point)));
            Assert.IsTrue((bool)Read(areaDefense, "HasManualPoint"));
            Assert.IsFalse(Execute(Order("DefenseAttackPoint", area, point + Vector3.right * 1000f)));
            Assert.AreEqual(point, Read(areaDefense, "ManualPoint"));
            Assert.IsTrue(Execute(Order("Hold", area, Vector3.zero)));
            Assert.IsFalse((bool)Read(areaDefense, "HasManualPoint"));
        }
        [UnityTest]
        public IEnumerator InfantryMeshLodAndClothRemainVisualOnly()
        {
            var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            foreach(string id in new[]{"Iris","Orion","Lyra","Bastion","Vega","Atlas"})
            {
                var unit=Spawn(id);
                var type=Script("Presentation.InfantryVisualLod");
                var lod=unit.GetComponent(type);
                Assert.NotNull(lod,id);
                var apply=type.GetMethod("Apply",flags);
                var parts=(MeshFilter[])type.GetField("_parts",flags).GetValue(lod);
                Assert.GreaterOrEqual(parts.Length,12,id);
                int Triangles()=>parts.Sum(f=>(int)f.sharedMesh.GetIndexCount(0)/3);
                int high=Triangles();
                apply.Invoke(lod,new object[]{1});
                int medium=Triangles();
                apply.Invoke(lod,new object[]{2});
                int far=Triangles();
                Assert.Less(medium,high*.8f,id);
                Assert.Less(far,medium,id);
                apply.Invoke(lod,new object[]{0});
                Assert.AreEqual(high,Triangles(),id);
                var coat=unit.transform.Find("Frame/Coat");
                var weights=new List<Vector4>();
                coat.GetComponent<MeshFilter>().sharedMesh.GetUVs(3,weights);
                Assert.IsTrue(weights.Any(w=>w.x>.3f),id+" рухливий поділ");
                Assert.IsTrue(weights.Any(w=>w.x<.001f),id+" закріплена тканина");
            }

            var fighter=Spawn("Iris");
            var renderer=fighter.transform.Find("Frame/Coat").GetComponent<MeshRenderer>();
            var block=new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            int cloth=Shader.PropertyToID("_ClothMotion"), team=Shader.PropertyToID("_Livery");
            Color initialTeam=block.GetColor(team);
            float previous=Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime=1f/60f;
                for(int i=0;i<35;i++)
                {
                    fighter.transform.position+=Vector3.forward*.065f;
                    yield return null;
                }
                renderer.GetPropertyBlock(block);
                float moving=block.GetVector(cloth).y;
                Assert.Less(moving,-.012f);
                Assert.AreEqual(initialTeam,block.GetColor(team),"Ліврея не перезаписується анімацією");
                Vector3 stop=fighter.transform.position;
                yield return new WaitForSeconds(.65f);
                renderer.GetPropertyBlock(block);
                Assert.Less(Mathf.Abs(block.GetVector(cloth).y),Mathf.Abs(moving));
                Assert.AreEqual(stop,fighter.transform.position);
            }
            finally {Time.captureDeltaTime=previous;}
        }

        [UnityTest]
        public IEnumerator InfantryAnimationBlendsMotionPressureReloadAndPickup()
        {
            var unit = Spawn("Iris");
            var other = Spawn("Orion");
            other.transform.position = Vector3.right * 8f;
            var gear = Gear(unit);
            var gait = unit.GetComponent(Script("Presentation.RifleGait"));
            var secondGait = other.GetComponent(Script("Presentation.RifleGait"));
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var phase = gait.GetType().GetField("_phase", flags);
            Assert.AreNotEqual((float)phase.GetValue(gait), (float)phase.GetValue(secondGait));
            var strideField = gait.GetType().GetField("_stride", flags);
            float previousDelta = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = 1f / 60f;
                yield return null;
                Vector3 start = unit.transform.position;
                unit.transform.position += Vector3.forward * .07f;
                yield return null;
                Assert.Less((float)strideField.GetValue(gait), .3f);
                for (int i = 0; i < 35; i++)
                {
                    unit.transform.position += Vector3.forward * .07f;
                    yield return null;
                }
                Assert.Greater((float)strideField.GetValue(gait), .7f);
                Vector3 stopped = unit.transform.position;
                yield return new WaitForSeconds(.5f);
                Assert.Less((float)strideField.GetValue(gait), .1f);
                Assert.AreEqual(stopped, unit.transform.position, "Анімація не рухає ігровий корінь.");
                Assert.Greater(Vector3.Distance(start, stopped), 2f);
                var torso = unit.transform.Find("Frame/Harness");
                float rest = torso.localPosition.y;
                gear.GetType().GetMethod("RestorePressure", flags).Invoke(gear,new object[]{1f,1.5f});
                yield return new WaitForSeconds(.35f);
                Assert.Less(torso.localPosition.y, rest - .07f);
                gear.GetType().GetMethod("RestorePressure", flags).Invoke(gear,new object[]{0f,0f});
                yield return new WaitForSeconds(.4f);
                var weapon = (Component)Read(gear,"Held");
                var left = unit.transform.Find("Frame/Harness/Sleeve-1/Glove-1/Hand-1");
                var right = unit.transform.Find("Frame/Harness/Sleeve1/Glove1/Hand1");
                var gripLeft = weapon.transform.Find("Grip-1");
                var gripRight = weapon.transform.Find("Grip1");
                weapon.GetType().GetMethod("RestoreMagazine",flags).Invoke(weapon,new object[]{1,1.1f});
                yield return null;
                Assert.Greater(Vector3.Distance(left.position,gripLeft.position),.04f);
                Assert.Less(Vector3.Distance(right.position,gripRight.position),.02f);
                yield return new WaitForSeconds(1.25f);
                Assert.Less(Vector3.Distance(left.position,gripLeft.position),.012f);
                Call(gear,"Drop");
                Assert.IsTrue((bool)Call(gear,"TryPickup",weapon));
                yield return new WaitForSeconds(.23f);
                Assert.Greater(Vector3.Distance(left.position,gripLeft.position),.03f);
                yield return new WaitForSeconds(.4f);
                Assert.Less(Vector3.Distance(left.position,gripLeft.position),.012f);
                var level = Script("Presentation.InfantryAnimationDetail").GetMethod("LevelForPixels",
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                Assert.AreEqual(0,level.Invoke(null,new object[]{100f}));
                Assert.AreEqual(1,level.Invoke(null,new object[]{45f}));
                Assert.AreEqual(2,level.Invoke(null,new object[]{20f}));
            }
            finally { Time.captureDeltaTime = previousDelta; }
        }

        [UnityTest]
        public IEnumerator InfantryMagazineWaitsForReloadAndGroundWeaponKeepsItsAmmo()
        {
            var unit=Spawn("Iris");
            var gear=Gear(unit);
            var weapon=(Component)Read(gear,"Held");
            var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var spend=weapon.GetType().GetMethod("TrySpendRound",flags);
            var restore=weapon.GetType().GetMethod("RestoreMagazine",flags);
            Assert.AreEqual(40,Read(weapon,"RoundsRemaining"));
            for (int i=0;i<40;i++) Assert.IsTrue((bool)spend.Invoke(weapon,null));
            Assert.AreEqual(0,Read(weapon,"RoundsRemaining"));
            Assert.IsTrue((bool)Read(weapon,"IsReloading"));
            Assert.IsFalse((bool)spend.Invoke(weapon,null));
            restore.Invoke(weapon,new object[]{1,.2f});
            Call(gear,"Drop");
            float paused=(float)Read(weapon,"ReloadRemaining");
            yield return new WaitForSeconds(.3f);
            Assert.AreEqual(0,Read(weapon,"RoundsRemaining"));
            Assert.AreEqual(paused,(float)Read(weapon,"ReloadRemaining"),.01f);
            Assert.IsTrue((bool)Call(gear,"TryPickup",weapon));
            Assert.IsFalse((bool)spend.Invoke(weapon,null));
            yield return new WaitForSeconds(.25f);
            Assert.AreEqual(40,Read(weapon,"RoundsRemaining"));
            Assert.IsTrue((bool)spend.Invoke(weapon,null));
            Assert.AreEqual(39,Read(weapon,"RoundsRemaining"));
        }

        [Test]
        public void MeleeFightersHaveMoreHealthAndArmourButMeleeDamageBypassesIt()
        {
            var rifle=Spawn("Iris");
            var vega=Spawn("Vega");
            var atlas=Spawn("Atlas");
            var ranged=Combat(vega).GetType().GetMethod("TakeRangedDamage",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            Assert.Greater((float)Read(Combat(vega),"MaxHealth"),(float)Read(Combat(rifle),"MaxHealth"));
            Assert.Greater((float)Read(Combat(atlas),"MaxHealth"),(float)Read(Combat(vega),"MaxHealth"));
            ranged.Invoke(Combat(vega),new object[]{10f});
            Assert.AreEqual(81f,(float)Read(Combat(vega),"CurrentHealth"),.001f);
            Call(Combat(vega),"TakeDamage",10f);
            Assert.AreEqual(71f,(float)Read(Combat(vega),"CurrentHealth"),.001f);
            ranged.Invoke(Combat(atlas),new object[]{10f});
            Assert.AreEqual(104f,(float)Read(Combat(atlas),"CurrentHealth"),.001f);
        }

        [UnityTest]
        public IEnumerator TankMachineGunPausesWhenOverheatedThenResumes()
        {
            var tank=Spawn("MeadleTank");
            var target=Spawn("Iris");
            Team(tank,0);
            Team(target,1);
            target.transform.position=Vector3.forward*10f;
            Physics.SyncTransforms();
            var gun=tank.GetComponent(Script("Units.TankMachineGun"));
            var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var register=gun.GetType().GetMethod("RegisterShot",flags);
            for(int i=0;i<20;i++) register.Invoke(gun,null);
            Assert.IsTrue((bool)Read(gun,"IsOverheated"));
            Assert.AreEqual(20f,(float)Read(gun,"Heat"),.001f);
            gun.GetType().GetMethod("RestoreThermalState",flags).Invoke(gun,new object[]{20f,.25f});
            yield return new WaitForSeconds(.12f);
            Assert.AreEqual(42f,Read(Combat(target),"CurrentHealth"));
            yield return new WaitForSeconds(.65f);
            Assert.IsFalse((bool)Read(gun,"IsOverheated"));
            Assert.Less((float)Read(Combat(target),"CurrentHealth"),42f);
        }

        [UnityTest]
        public IEnumerator TankImpactDisplacesSurvivingInfantry()
        {
            var unit=Spawn("Iris");
            var agent=unit.GetComponent<NavMeshAgent>();
            var source=new NavMeshBuildSource
            {
                shape=NavMeshBuildSourceShape.Box,
                transform=Matrix4x4.Translate(Vector3.down*.5f),
                size=new Vector3(16,1,16)
            };
            var mesh=NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(agent.agentTypeID),
                new List<NavMeshBuildSource>{source},new Bounds(Vector3.zero,Vector3.one*20),Vector3.zero,Quaternion.identity);
            var instance=NavMesh.AddNavMeshData(mesh);
            try
            {
                agent.enabled=true;
                Assert.IsTrue(agent.Warp(Vector3.zero));
                var combat=Combat(unit);
                combat.GetType().GetMethod("TakeTankImpact",System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Instance).Invoke(combat,new object[]{8f,Vector3.right});
                Assert.AreEqual(35.2f,(float)Read(combat,"CurrentHealth"),.001f);
                yield return new WaitForSeconds(.4f);
                Assert.Greater(unit.transform.position.x,.5f);
                Assert.IsTrue((bool)Read(Gear(unit),"Staggered"));
            }
            finally { agent.enabled=false; instance.Remove(); Object.Destroy(mesh); }
        }

        [TestCase("Iris")]
        [TestCase("Orion")]
        [TestCase("Lyra")]
        [TestCase("Bastion")]
        [TestCase("Atlas")]
        [TestCase("Vega")]
        public void BothHandsReachAllWeaponGrips(string character)
        {
            var unit=Spawn(character);
            var gear=Gear(unit);
            var gait=unit.GetComponent(Script("Presentation.RifleGait"));
            foreach(var name in new[]{"Iris","Orion","Lyra","Bastion","Atlas","Vega"})
            {
                var profile=Data(name);
                Call(gear,"Restore",profile);
                var weapon=(Component)Read(gear,"Held");
                foreach(float ready in new[]{0f,1f})
                {
                    foreach(float attack in new[]{0f,.25f,.5f,.75f,1f})
                    {
                        gait.GetType().GetField("_attack",System.Reflection.BindingFlags.NonPublic|
                            System.Reflection.BindingFlags.Instance).SetValue(gait,attack);
                        Call(gait,"PoseForPreview",ready);
                        foreach(int side in new[]{-1,1})
                        {
                            var wrist=unit.transform.Find($"Frame/Harness/Sleeve{side}/Glove{side}/Hand{side}");
                            var grip=weapon.transform.Find("Grip"+side);
                            Assert.Less(Vector3.Distance(wrist.position,grip.position),.008f,
                                $"{character} {name} {side} {ready} {attack}");
                        }
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator FatalHitRemovesOwnersDroppedWeapon()
        {
            var unit=Spawn("Atlas");
            _wreck=unit.transform.Find("Frame").gameObject;
            var item=(Component)Read(Gear(unit),"Held");
            Call(Gear(unit),"Drop");
            Assert.IsTrue((bool)Read(item,"IsDropped"));
            Call(Combat(unit),"TakeDamage",200f);
            yield return null;
            Assert.IsTrue(unit==null);
            Assert.IsTrue(_wreck.transform.Find("Blood/Pool").gameObject.activeSelf);
            Assert.IsTrue(_wreck.transform.Cast<Transform>().Any(t=>t.name.StartsWith("Sleeve")||t.name.StartsWith("Knee")));
            Assert.IsTrue(item == null);
            Assert.IsEmpty(Dropped());
            Assert.IsEmpty(_wreck.GetComponentsInChildren<Collider>());
        }
    }
}
#endif
