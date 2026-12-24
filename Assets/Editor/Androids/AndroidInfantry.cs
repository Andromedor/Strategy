using System.Linq;
using Strategy.Buildings;
using Strategy.Data;
using Strategy.Presentation;
using Strategy.Units;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using static Strategy.Art.Editor.Enamel;

namespace Strategy.Art.Editor
{
    public static partial class AndroidAssembly
    {
        internal const string Barracks="Assets/Prefabs/Barracks.prefab";
        private const string Roster=Balance+"Barracks Production Config.asset";
        private const string MotionPath=Frame.Art+"/InfantryMotions.asset";
        private static readonly string[] Registries={"Assets/Resources/","Assets/ScriptableObjects/Registries/"};

        public static void BuildBarracks()
        {
            PrepareMaterials();
            Data<InfantryMotions>(MotionPath);
            var items=new[]
            {
                Recruit("Iris",true,"Стрільчиня Ірис",InfantryArm.Rifle,"Карабін",42,4,65,16,.46f,20,2),
                Recruit("Orion",false,"Стрілець Оріон",InfantryArm.Rifle,"Штурмова гвинтівка",42,4,65,16,.46f,20,2),
                Recruit("Lyra",true,"Снайперка Ліра",InfantryArm.Marksman,"Снайперська гвинтівка",36,26,90,31,2.15f,45,4),
                Recruit("Bastion",false,"Протитанкіст Бастіон",InfantryArm.Launcher,"Протитанкова пускова",55,12,31,24,3.2f,55,5),
                Recruit("Vega",true,"Фехтувальниця Вега",InfantryArm.Sabre,"Шабля",74,21,0,1.61f,.51f,35,3),
                Recruit("Atlas",false,"Гвардієць Атлас",InfantryArm.Glaive,"Глефа",95,32,0,2.12f,.88f,48,4)
            };
            Set(Data<ProductionConfig>(Roster),"_items",items);
            var factory=Load<ProductionConfig>(Balance+"Factory Production Config.asset");
            Set(factory,"_items",factory.Items.Except(items).ToArray());
            var building=Data<BuildingData>(Balance+"Barracks.asset");
            if(building.Prefab==null)
            {
                Set(building,"_buildingName","Казарма");
                Set(building,"_economyCost",150);
                Set(building,"_buildTime",8f);
                Set(building,"_maxHealth",1200f);
                Set(building,"_checkBoxSize",V(10,6,10));
                Set(building,"_checkBoxOffset",V(0,3,0));
                Set(building,"_gridFootprintCells",new Vector2Int(2,2));
                Set(building,"_panelType",1);
            }
            Set(building,"_prefab",BuildOne(Factory,"Barracks",Quarters.Build,Barracks));
            foreach(string folder in Registries)
            {
                var registry=new SerializedObject(Load<GameAssetRegistry>(folder+"GameAssetRegistry.asset"));
                Register(registry.FindProperty("_buildings"),"barracks",building);
                registry.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.SaveAssets();
        }

        private static ProductionItemData Recruit(string id,bool female,string title,InfantryArm arm,string weapon,
            float hp,float damage,float speed,float range,float delay,int price,float time)
        {
            var data=Data<UnitData>(Balance+id+".asset");
            var item=Data<ProductionItemData>(Balance+id+"Production.asset");
            if(!data.IsInfantry)
            {
                Set(data,"_infantry",true);
                Set(data,"_weapon",(int)arm);
                Set(data,"_weaponName",weapon);
                Set(data,"_armourMultiplier",arm==InfantryArm.Launcher?4f:1f);
                Set(data,"_impactDelay",arm==InfantryArm.Sabre?.23f:arm==InfantryArm.Glaive?.32f:0f);
                Set(data,"_displayName",title);
                Set(data,"_selectionFallbackText",id.Substring(0,2).ToUpperInvariant());
                Set(data,"_maxHealth",hp);
                Set(data,"_damage",damage);
                Set(data,"_speed",speed);
                Set(data,"_attackRange",range);
                Set(data,"_attackDelay",delay);
                Set(data,"_formationSpacing",1.56f);
                Set(data,"_turretRotationSpeed",480f);
                Set(data,"_idleScanYawRange",22f);
                Set(item,"_unitData",data);
                Set(item,"_itemName",title);
                Set(item,"_cost",price);
                Set(item,"_productionTime",time);
            }
            Set(data,"_prefab",BuildOne(Tank,id,f=>RifleModels.Build(f,female,data),"Assets/Prefabs/"+id+".prefab",data));
            foreach(string path in Registries)
            {
                var registry=new SerializedObject(Load<GameAssetRegistry>(path+"GameAssetRegistry.asset"));
                string key="rifle_"+id.ToLowerInvariant();
                Register(registry.FindProperty("_units"),key,data);
                Register(registry.FindProperty("_productionItems"),key+"_production",item);
                registry.ApplyModifiedPropertiesWithoutUndo();
            }
            return item;
        }

        private static void FitQuarters(GameObject root)
        {
            var data=Load<BuildingData>(Balance+"Barracks.asset");
            var box=root.GetComponent<BoxCollider>();
            box.size=data.CheckBoxSize;
            box.center=data.CheckBoxOffset;
            var obstacle=root.GetComponent<NavMeshObstacle>();
            obstacle.size=box.size;
            obstacle.center=box.center;
            var queue=root.GetComponent<BuildingProduction>();
            Set(root.GetComponent<BuildingGridOccupancy>(),"_buildingData",data);
            Set(root.GetComponent<BuildingHealth>(),"_maxHealth",data.MaxHealth);
            Set(root.GetComponent<BuildingConstructionState>(),"_fallbackBuildTime",data.BuildTime);
            Set(queue,"_productionConfig",Load<ProductionConfig>(Roster));
            Set(queue,"_rallySlotSpacing",1.86f);
            Set(queue,"_rallyClearancePadding",.26f);
            Set(queue,"_factoryExitClearDistance",9f);
            root.transform.Find("SpawnPoint").localPosition=V(0,.36f,-2.12f);
            root.transform.Find("UnitExitPoint").localPosition=V(0,0,9.6f);
            root.transform.Find("FactoryProductionStatusBar").localPosition=V(0,0,5.17f);
            root.transform.Find("BuildingHealthBar").localPosition=V(0,6.54f,0);
        }

        private static void FitInfantry(GameObject root,Transform frame,RifleGait gait,NavMeshVehicleMotor motor)
        {
            var combat=root.GetComponent<UnitCombat>();
            var gear=root.AddComponent<InfantryLoadout>();
            Transform pivot=frame.Find("Harness/Rifle");
            Set(gear,"_held",pivot.Find("Weapon").GetComponent<InfantryWeapon>());
            Set(gear,"_muzzle",pivot.Find("Muzzle"));
            Set(gear,"_pivot",pivot);
            Set(gear,"_combat",combat);
            Set(gear,"_motor",motor);
            var marker=new PanelMesh();
            for(int j=0;j<4;j++)
                marker.Arc(Amber,Vector3.zero,.58f,.039f,.023f,j*90+9,64,0,10);
            var icon=new Frame(pivot.Find("Weapon"),"Pickup",Load<Material>(MaterialPath),"Indicator");
            icon.Part("Ring",Vector3.zero,marker);
            icon.Root.gameObject.SetActive(false);
            Set(pivot.Find("Weapon").GetComponent<InfantryWeapon>(),"_marker",icon.Root);
            Set(gait,"_gear",gear);
            Set(gait,"_combat",combat);
            Set(gait,"_head",frame.Find("Harness/Optics"));
            Set(gait,"_coat",frame.Find("Coat"));
            var motions=Load<InfantryMotions>(MotionPath);
            Set(gait,"_motions",motions);
            var casualty=frame.gameObject.AddComponent<InfantryCasualty>();
            Set(casualty,"_combat",combat);
            Set(casualty,"_motions",motions);
            Set(casualty,"_clothing",frame.GetComponentsInChildren<MeshRenderer>()
                .Where(p=>!p.TryGetComponent<InfantryWeapon>(out _)).ToArray());
            Set(casualty,"_limbs",new[]{frame.Find("Harness/Sleeve-1"),frame.Find("Harness/Sleeve1"),
                frame.Find("Hip-1/Knee-1"),frame.Find("Hip1/Knee1")});
            var fx=new Frame(frame,"Fluid",Load<Material>(MaterialPath),"Blood");
            var spray=new PanelMesh();
            var pool=new PanelMesh();
            Color32 red=new(140,11,20,255),dark=new(78,5,11,255);
            pool.Beam(dark,Vector3.zero,V(0,.006f,0),.33f,sides:24);
            for(int i=0;i<32;i++)
            {
                float a=i*2.4f;
                Vector3 v=V(Mathf.Cos(a),Mathf.Sin(3*a)*.6f,Mathf.Sin(a));
                spray.Beam(i%3==0?dark:red,v*(.21f+i*.019f),v*(.28f+i*.024f),.009f+i*.0009f,.004f,6);
                Vector3 spot=V(v.x,0,v.z)*(.23f+.014f*i);
                pool.Beam(dark,spot,spot+Vector3.up*(.004f+i*.00016f),.15f/(1+i*.16f),sides:10);
            }
            var burst=fx.Part("Spray",Vector3.zero,spray);
            var stain=fx.Part("Pool",Vector3.zero,pool);
            burst.gameObject.SetActive(false);
            stain.gameObject.SetActive(false);
            Set(casualty,"_spray",burst);
            Set(casualty,"_pool",stain);
        }
    }
}
