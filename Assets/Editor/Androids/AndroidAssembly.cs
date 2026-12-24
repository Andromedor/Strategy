using System;
using System.Linq;
using Strategy.Buildings;
using Strategy.Data;
using Strategy.Presentation;
using Strategy.Units;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;
using static Strategy.Art.Editor.Enamel;

namespace Strategy.Art.Editor
{
    public static partial class AndroidAssembly
    {
        private const string Canopus="Assets/Canopus-III_Low-Poly_Sci-Fi_Desert_Units_Set_2/prefabs_yup/";
        internal const string Tank=Canopus+"unit_Tank_Combat_B_yup.prefab";
        internal const string Quad=Canopus+"unit_Quad_B_yup.prefab";
        internal const string Factory=Canopus+"struct_Factory_Heavy_A_yup.prefab";
        internal const string HQ="Assets/CartoonMilitaryModelPack/Prefebs/Building_Prefebs/MilitaryBase_Prefeb.prefab";
        internal const string SPG="Assets/Prefabs/unit_SelfPropelledArtillery.prefab";
        internal const string Relay="Assets/Prefabs/Outpost.prefab";
        internal const string Balance="Assets/Balance/";
        internal const string PalettePath=Frame.Art+"/Humanity.asset";
        private const string MaterialPath=Frame.Art+"/Enamel.mat";

        internal static T Load<T>(string path) where T:Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException(path);

        private static T Data<T>(string path) where T:ScriptableObject
        {
            T data=AssetDatabase.LoadAssetAtPath<T>(path);
            if (data!=null) return data;
            data=ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(data,path);
            return data;
        }

        internal static void Set(Object target,string key,object value)
        {
            var serialized=new SerializedObject(target);
            var field=serialized.FindProperty(key) ?? throw new InvalidOperationException(target.name+"."+key);
            switch(value)
            {
                case float number: field.floatValue=number; break;
                case int integer: field.intValue=integer; break;
                case string text: field.stringValue=text; break;
                case bool flag: field.boolValue=flag; break;
                case Vector2Int cells: field.vector2IntValue=cells; break;
                case Vector3 vector: field.vector3Value=vector; break;
                case Color[] colors:
                    field.arraySize=colors.Length;
                    for(int i=0;i<colors.Length;i++) field.GetArrayElementAtIndex(i).colorValue=colors[i];
                    break;
                case Object[] list:
                    field.arraySize=list.Length;
                    for(int i=0;i<list.Length;i++) field.GetArrayElementAtIndex(i).objectReferenceValue=list[i];
                    break;
                default: field.objectReferenceValue=(Object)value; break;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void PrepareMaterials()
        {
            if(!AssetDatabase.IsValidFolder(Frame.Art+"/Meshes")) AssetDatabase.CreateFolder(Frame.Art,"Meshes");
            if(AssetDatabase.LoadAssetAtPath<Material>(MaterialPath)==null)
                AssetDatabase.CreateAsset(new Material(Load<Shader>(Frame.Art+"/Porcelain.shader")) { enableInstancing = true },MaterialPath);
            if(AssetDatabase.LoadAssetAtPath<FactionPalette>(PalettePath)!=null) return;
            var palette=Data<FactionPalette>(PalettePath);
            Set(palette,"_factionName","Андроїди людства");
            Set(palette,"_colors",new[]{"49836B","A44039","787A78","B39B4F","725C95","3D80A2","BB6C38","9F5977","495997"}
                .Select(hex=>{ColorUtility.TryParseHtmlString("#"+hex,out Color c);return c;}).ToArray());
        }

        public static void Build()
        {
            PrepareMaterials();
            BuildOne(Tank,"Vesper",f=>ArmouredVehicles.GunCarriage(f,false));
            BuildOne(SPG,"Meridian",f=>ArmouredVehicles.GunCarriage(f,true));
            BuildOne(Quad,"Kite",ArmouredVehicles.Scout);
            BuildOne(Factory,"Forge",Installations.Factory);
            BuildOne(HQ,"Citadel",Installations.Citadel);
            BuildOne(Relay,"Relay",Installations.Relay);
            BuildBarracks();
            AssetDatabase.SaveAssets();
        }

        public static void RebuildArtillery()
        {
            PrepareMaterials();
            BuildOne(SPG,"Meridian",f=>ArmouredVehicles.GunCarriage(f,true));
            AssetDatabase.SaveAssets();
        }

        private static void Remove(Transform child)
        {
            if(child!=null) Object.DestroyImmediate(child.gameObject);
        }

        private static void StripGeometry(GameObject target)
        {
            Object.DestroyImmediate(target.GetComponent<MeshRenderer>());
            Object.DestroyImmediate(target.GetComponent<MeshFilter>());
        }

        private static void Retire(Transform root,string source)
        {
            if(root.Find("Frame")!=null)
            {
                Remove(root.Find("Frame"));
                Remove(root.Find("Carrier"));
                return;
            }
            if(source==Tank || source==Quad || source==Factory) StripGeometry(root.gameObject);
            if(source==Tank) Remove(root.Find("unit_Tank_Combat_B_Turret_yup"));
            if(source==SPG) Remove(root.Find("SelfPropelledArtillery_Model"));
            if(source==Quad)
            {
                Remove(root.Find("unit_Quad_B_Wheel_Rear_yup"));
                Remove(root.Find("unit_Quad_B_Wheel_Front_yup"));
                Remove(root.Find("unit_Quad_B_Gun_Turret_yup"));
            }
            if(source==Factory) Remove(root.Find("struct_Factory_Heavy_A_Mid_yup"));
            if(source==HQ)
            {
                Remove(root.Find("MilitaryBase/Antena"));
                foreach(var renderer in root.Find("MilitaryBase").GetComponentsInChildren<MeshRenderer>(true))
                    StripGeometry(renderer.gameObject);
            }
            if(source==Relay)
            {
                int i=0;
                foreach(var obstacle in root.GetComponentsInChildren<NavMeshObstacle>(true))
                {
                    var old=obstacle.transform;
                    Transform pivot=Frame.Child(root,"Obstacle"+i++,root.InverseTransformPoint(old.position));
                    pivot.rotation=old.rotation;
                    pivot.localScale=old.lossyScale;
                    pivot.gameObject.layer=old.gameObject.layer;
                    EditorUtility.CopySerialized(obstacle,pivot.gameObject.AddComponent<NavMeshObstacle>());
                }
                Remove(root.Find("OilTank_Prefeb"));
                Remove(root.Find("OilTank_Prefeb (1)"));
                Remove(root.Find("ControlTower_Prefeb"));
            }
        }

        private static T Ensure<T>(GameObject root) where T:Component =>
            root.TryGetComponent(out T component)?component:root.AddComponent<T>();

        private static GameObject BuildOne(string source,string id,Action<Frame> build,string output=null,UnitData rifle=null)
        {
            GameObject root=PrefabUtility.LoadPrefabContents(source);
            try
            {
                Retire(root.transform,source);
                var frame=new Frame(root.transform,id,Load<Material>(MaterialPath));
                build(frame);
                if(rifle!=null)
                {
                    Object.DestroyImmediate(root.GetComponent<ArmourDamage>());
                    FitRifle(root,frame.Root,rifle);
                }
                if(root.TryGetComponent(out UnitCombat combat)) FitWeapon(combat,frame.Root,rifle!=null);
                if(source==Factory || source==HQ) FitDelivery(root,frame,source==Factory);
                if(output==Barracks) FitQuarters(root);
                if(source!=Relay && rifle==null)
                {
                    var wreck=frame.Root.gameObject.AddComponent<WreckMotion>();
                    wreck.enabled=false;
                    Set(wreck,"_impulse",rifle!=null?2.3f:combat!=null?4.7f:7f);
                    var damage=Ensure<ArmourDamage>(root);
                    Set(damage,"_unit",combat);
                    Set(damage,"_building",root.GetComponent<BuildingHealth>());
                    Set(damage,"_frame",wreck);
                    Set(damage,"_parts",frame.Root.GetComponentsInChildren<MeshRenderer>(true));
                }
                var palette=Load<FactionPalette>(PalettePath);
                var livery=Ensure<TeamLivery>(root);
                Set(livery,"_team",root.GetComponent<TeamComponent>());
                Set(livery,"_outpost",root.GetComponent<Outpost>());
                Set(livery,"_palette",palette);
                if(source==Relay) Set(root.GetComponent<Outpost>(),"_palette",palette);
                var material=Load<Material>(MaterialPath);
                Set(livery,"_panels",root.GetComponentsInChildren<MeshRenderer>(true)
                    .Where(r=>r.sharedMaterial==material && r.GetComponentInParent<InfantryWeapon>()==null).ToArray());
                if(output!=null) root.name=id;
                var result=PrefabUtility.SaveAsPrefabAsset(root,output??source,out bool ok);
                if(!ok) throw new InvalidOperationException(source);
                return result;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        internal static void ConfigureScoutMotor(NavMeshVehicleMotor motor)
        {
            Set(motor, "_reverseSpeedRatio", 0f);
            Set(motor, "_alignmentStopAngle", 72f);
            Set(motor, "_alignmentResumeAngle", 26f);
            Set(motor, "_minimumForwardSpeed", .74f);
        }

        private static void FitWeapon(UnitCombat combat,Transform frame,bool rifle)
        {
            Transform yaw=frame.Find(rifle?"Harness":"Mantle");
            Transform pitch=yaw.Find(rifle?"Rifle":"Breech");
            Transform muzzle=pitch.Find("Muzzle");
            Set(combat,"_turret",yaw);
            Set(combat,"_gun",pitch);
            Set(combat,"_pointPosition",muzzle);
            if(combat is QuadAutocannonCombat)
            {
                ConfigureScoutMotor(combat.GetComponent<NavMeshVehicleMotor>());
                var muzzles=new[]{pitch.Find("Muzzle-1"),pitch.Find("Muzzle1")};
                Set(combat,"_muzzlePoints",muzzles);
                var effect=combat.GetComponent<AutocannonVisualEffects>();
                Set(effect,"_gun",pitch);
                Set(effect,"_muzzles",muzzles);
                var wheels=combat.GetComponent<WheeledVehicleAnimator>();
                var tyres=new[]{frame.Find("Aft-1"),frame.Find("Aft1"),frame.Find("Fore-1"),frame.Find("Fore1")};
                Set(wheels,"_driveWheels",tyres);
                FitSuspension(frame,tyres);
                Set(wheels,"_steeringWheels",new[]{frame.Find("Fore-1"),frame.Find("Fore1")});
                Set(wheels,"_wheelRadius",.52f);
                Set(wheels,"_spinDirection",1f);
                Set(wheels,"_spinMultiplier",1f);
                return;
            }
            var cannon=combat.GetComponent<TankCannonEffects>();
            Set(cannon,"_gun",pitch);
            Set(cannon,"_muzzle",muzzle);
            if(rifle) return;
            bool spg=combat is ArtilleryWeapon;
            var tracks=combat.GetComponent<TankTrackAnimator>();
            Set(tracks,"_trackHalfWidth",spg?1.55f:1.22f);
            Set(tracks,"_trackLength",spg?4.76f:4f);
            Set(tracks,"_trackCenterY",.438f);
            Set(tracks,"_trackVerticalSpacing",.79f);
            Set(tracks,"_segmentsPerRun",spg?18:15);
            Set(tracks,"_endSegmentsPerLoop",5);
            Set(tracks,"_segmentScale",V(.68f,.085f,.239f));
            Set(tracks,"_scrollSpeedMultiplier",1f);
            Set(tracks,"_moveThreshold",.001f);
            var left=frame.Find("Suspension-1").Cast<Transform>().ToArray();
            var right=frame.Find("Suspension1").Cast<Transform>().ToArray();
            Set(tracks,"_leftRollers",left);
            Set(tracks,"_rightRollers",right);
            FitSuspension(frame,left.Concat(right).ToArray());
            if(!spg) FitCupola(combat,yaw.Find("Cupola"));
        }

        private static void FitSuspension(Transform frame,Transform[] wheels)
        {
            var suspension=Ensure<VehicleSuspension>(frame.parent.gameObject);
            Set(suspension,"_frame",frame);
            Set(suspension,"_ground",LayerMask.GetMask("Ground"));
            Set(suspension,"_profile",Data<SuspensionProfile>(Balance+"Suspension.asset"));
            Set(suspension,"_wheels",wheels);
        }

        private static void FitCupola(UnitCombat combat,Transform ring)
        {
            Transform barrel=ring.Find("MachineGun");
            Transform muzzle=barrel.Find("SecondaryMuzzle");
            var gun=Ensure<TankMachineGun>(combat.gameObject);
            Set(gun,"_owner",combat);
            Set(gun,"_ring",ring);
            Set(gun,"_barrel",barrel);
            Set(gun,"_muzzle",muzzle);
            Set(gun,"_cover",LayerMask.GetMask("Ground","Building","Obstacle","Default"));
            Set(gun,"_profile",Data<MachineGunProfile>(Balance+"TankMachineGun.asset"));
            var line=muzzle.gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace=true;
            line.sharedMaterial=Load<Material>("Assets/Resources/WeaponFX/Tracer.mat");
            line.positionCount=2;
            line.startWidth=.054f;
            line.endWidth=.014f;
            line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            line.enabled=false;
            var tracer=muzzle.gameObject.AddComponent<CupolaTracer>();
            Set(tracer,"_weapon",gun);
            Set(tracer,"_line",line);
        }

        private static void FitDelivery(GameObject root,Frame frame,bool factory)
        {
            if(factory)
            {
                Transform pivot=frame.Root.Find("BlastDoor");
                var gate=pivot.gameObject.AddComponent<FactoryGate>();
                Set(gate,"_gatePivot",pivot);
                Set(root.GetComponent<BuildingProduction>(),"_gate",gate);
            }
            root.transform.Find("BuildingHealthBar").localPosition=V(0,factory?8.32f:13.4f,0);
            var vessel=new Frame(root.transform,"Carrier",Load<Material>(MaterialPath),"Carrier");
            Carrier.Build(vessel);
            var flight=vessel.Root.gameObject.AddComponent<CargoFlight>();
            Set(flight,"_airframe",Data<AirframeProfile>(Balance+"CargoAirframe.asset"));
            Set(flight,"_clamps",new[]{vessel.Root.Find("Jaw-1"),vessel.Root.Find("Jaw1")});
            Set(flight,"_fans",vessel.Root.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("Fan")).ToArray());
            Set(flight,"_flaps",Sides.Select(s=>vessel.Root.Find("Flap"+s)).ToArray());
            Set(flight,"_altitude",factory?12f:16f);
            flight.Hide();
            var assembly=root.GetComponent<BuildingConstructionVisual>();
            Set(assembly,"_flight",flight);
            Set(assembly,"_visualRoot",frame.Root);
            Set(assembly,"_assemblyRenderers",frame.Root.GetComponentsInChildren<MeshRenderer>());
            Set(assembly,"_partStartScale",.35f);
            Set(assembly,"_partRevealStageSpan",1.48f);
        }

        private static void FitRifle(GameObject root,Transform frame,UnitData data)
        {
            Object.DestroyImmediate(root.GetComponent<TankMachineGun>());
            Object.DestroyImmediate(root.GetComponent<VehicleSuspension>());
            Object.DestroyImmediate(root.GetComponent<TankTrackAnimator>());
            Object.DestroyImmediate(root.GetComponent<TrackedVehicleMotor>());
            var agent=root.GetComponent<NavMeshAgent>();
            agent.radius=.42f;
            agent.height=1.95f;
            agent.baseOffset=0;
            var motor=root.AddComponent<NavMeshVehicleMotor>();
            Set(motor,"_agent",agent);
            Set(motor,"_cruiseSpeed",data.IsMelee?6.8f:4.6f);
            Set(motor,"_bodyTurnSpeed",510f);
            Set(motor,"_stoppingDistance",.24f);
            Set(motor,"_acceleration",17f);
            var box=root.GetComponent<BoxCollider>();
            box.size=V(.65f,1.94f,.56f);
            box.center=V(0,.97f,0);
            root.transform.Find("Plane").localScale=V(.137f,1,.137f);
            root.transform.Find("UnitHealthBar").localPosition=V(0,2.22f,0);
            Set(root.GetComponent<UnitCombat>(),"_unitData",data);
            var effects=root.GetComponent<TankCannonEffects>();
            Set(effects,"_recoilDistance",.055f);
            Set(effects,"_flashParticles",3);
            Set(effects,"_smokeParticles",2);
            var gait=root.AddComponent<RifleGait>();
            Set(gait,"_torso",frame.Find("Harness"));
            Set(gait,"_sleeves",Sides.Select(s=>frame.Find("Harness/Sleeve"+s)).ToArray());
            Set(gait,"_gloves",Sides.Select(s=>frame.Find("Harness/Sleeve"+s+"/Glove"+s)).ToArray());
            FitInfantry(root,frame,gait,motor);
            Set(gait,"_hips",Sides.Select(s=>frame.Find("Hip"+s)).ToArray());
            Set(gait,"_knees",Sides.Select(s=>frame.Find("Hip"+s+"/Knee"+s)).ToArray());
            Set(gait,"_feet",Sides.Select(s=>frame.Find($"Hip{s}/Knee{s}/Ankle{s}")).ToArray());
            Set(gait,"_hands",Sides.Select(s=>frame.Find($"Harness/Sleeve{s}/Glove{s}/Hand{s}")).ToArray());
            Set(gait,"_ties",frame.Find("Harness/Optics/Ties"));
            gait.PoseForPreview(data.IsMelee?.72f:.12f);
        }

        private static void Register(SerializedProperty list,string key,Object data)
        {
            for(int i=0;i<list.arraySize;i++)
                if(list.GetArrayElementAtIndex(i).FindPropertyRelative("_id").stringValue==key) return;
            list.arraySize++;
            var entry=list.GetArrayElementAtIndex(list.arraySize-1);
            entry.FindPropertyRelative("_id").stringValue=key;
            entry.FindPropertyRelative("_asset").objectReferenceValue=data;
        }
    }
}
