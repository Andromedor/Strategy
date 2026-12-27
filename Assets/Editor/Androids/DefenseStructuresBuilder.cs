using System;
using System.IO;
using System.Linq;
using Strategy.Buildings;
using Strategy.Data;
using Strategy.Presentation;
using Strategy.Units;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using static Strategy.Art.Editor.Enamel;
using Object=UnityEngine.Object;

namespace Strategy.Art.Editor
{
    public static partial class AndroidAssembly
    {
        [MenuItem("Strategy/Art/Build defense structures")]
        public static void BuildDefenses()
        {
            if(Application.isBatchMode) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            PrepareMaterials();
            BakeDefense("DefenseInfantry","Кулеметна турель",110,8f,160f,DefenseRole.Infantry,15f,.5f,8f,0f);
            BakeDefense("DefenseArmour","Протитанкова турель",175,12f,220f,DefenseRole.Armour,21f,3.5f,42f,0f);
            BakeDefense("DefenseArea","Артилерійська турель",300,16f,190f,DefenseRole.Area,30f,5.5f,38f,3.4f);
            BakeDefense("InfantryShelter","Бліндаж",100,9f,320f,null,0f,0f,0f,0f);
            AssetDatabase.SaveAssets();
        }

        private static void BakeDefense(string id,string title,int cost,float seconds,float hp,DefenseRole? role,
            float range,float interval,float damage,float area)
        {
            bool shelter=!role.HasValue;
            var data=Data<BuildingData>(Balance+id+".asset");
            Set(data,"_buildingName",title);
            Set(data,"_economyCost",cost);
            Set(data,"_buildTime",seconds);
            Set(data,"_maxHealth",hp);
            Vector3 size=shelter?V(8f,2.7f,8f):V(4.4f,2.8f,4.4f);
            Set(data,"_checkBoxSize",size);
            Set(data,"_checkBoxOffset",V(0,size.y*.5f,0));
            Set(data,"_gridFootprintCells",shelter?new Vector2Int(2,2):Vector2Int.one);
            Set(data,"_panelType",(int)Strategy.UI.PanelType.Construction);
            var root=new GameObject(id);
            root.layer=LayerMask.NameToLayer("Building");
            try
            {
                var team=root.AddComponent<TeamComponent>();
                team.SetTeam(TeamType.Neutral);
                var health=root.AddComponent<BuildingHealth>();
                Set(health,"_maxHealth",hp);
                var state=root.AddComponent<BuildingConstructionState>();
                Set(state,"_fallbackBuildTime",seconds);
                root.AddComponent<BuildingSelectionState>();
                var grid=root.AddComponent<BuildingGridOccupancy>();
                Set(grid,"_buildingData",data);
                Set(grid,"_gridConfig",Load<BuildingPlacementGridConfig>(Balance+"BuildingPlacementGridConfig.asset"));
                Set(grid,"_reserveOnEnable",false);
                Set(grid,"_snapTransformToGridOnEnable",false);
                var hit=root.AddComponent<BoxCollider>();
                hit.center=data.CheckBoxOffset;
                hit.size=size;
                hit.isTrigger=shelter;
                var frame=new Frame(root.transform,id,Load<Material>(MaterialPath));
                if(shelter) BuildShelter(root,frame);
                else
                {
                    var obstacle=root.AddComponent<NavMeshObstacle>();
                    obstacle.shape=NavMeshObstacleShape.Box;
                    obstacle.center=V(0,1f,0);
                    obstacle.size=V(3.8f,2f,3.8f);
                    obstacle.carving=true;
                    var profile=Data<DefenseProfile>(Balance+id+"Profile.asset");
                    Set(profile,"_role",(int)role.Value);
                    Set(profile,"_range",range);
                    Set(profile,"_interval",interval);
                    Set(profile,"_damage",damage);
                    Set(profile,"_area",area);
                    BuildTower(root,frame,role.Value,profile);
                }
                var livery=root.AddComponent<TeamLivery>();
                Set(livery,"_team",team);
                Set(livery,"_palette",Load<FactionPalette>(PalettePath));
                Set(livery,"_panels",frame.Root.GetComponentsInChildren<MeshRenderer>(true));
                AddDefenseHealthBar(root,health,state,shelter?3.2f:3.6f);
                var visual=root.AddComponent<BuildingConstructionVisual>();
                Set(visual,"_construction",state);
                Set(visual,"_visualRoot",frame.Root);
                Set(visual,"_assemblyRenderers",frame.Root.GetComponentsInChildren<Renderer>(true).Where(r=>r is MeshRenderer).ToArray());
                var prefab=PrefabUtility.SaveAsPrefabAsset(root,"Assets/Prefabs/"+id+".prefab",out bool ok);
                if(!ok)throw new InvalidOperationException(id);
                Set(data,"_prefab",prefab);
                Set(data,"_icon",DefenseIcon(id,role));
                foreach(var folder in Registries)
                {
                    var registry=new SerializedObject(Load<GameAssetRegistry>(folder+"GameAssetRegistry.asset"));
                    Register(registry.FindProperty("_buildings"),id,data);
                    registry.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            finally {Object.DestroyImmediate(root);}
        }

        public static void RebuildDefensePodsAndRender()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Запускайте у пакетному режимі Unity.");
            Refresh("DefenseInfantry", DefenseRole.Infantry);
            Refresh("DefenseArmour", DefenseRole.Armour);
            Refresh("DefenseArea", DefenseRole.Area);
            AndroidGallery.RenderDefenses();

            static void Refresh(string id, DefenseRole role)
            {
                string key = id + "_Pod";
                var original = Load<Mesh>($"{Frame.Art}/Meshes/{key}.asset");
                var prefab = Load<GameObject>($"Assets/Prefabs/{id}.prefab");
                var filter = prefab.transform.Find("Frame/Turret/Pod").GetComponent<MeshFilter>();
                if (filter.sharedMesh != original) throw new InvalidOperationException(key);
                var updated = DefensePod(role).Finish(key);
                try
                {
                    EditorUtility.CopySerialized(updated, original);
                    EditorUtility.SetDirty(original);
                    AssetDatabase.SaveAssetIfDirty(original);
                    original.UploadMeshData(false);
                }
                finally { Object.DestroyImmediate(updated); }
            }
        }

        private static void RecessedEnd(PanelMesh mesh, Vector3 start, Vector3 face,
            float radius, int facets, Color32 body, Color32 rim, float backRadius = -1)
        {
            var axis = (face-start).normalized;
            float tilt = Vector3.Angle(Vector3.up, axis);
            Vector3 At(float inset) => face - axis * (radius*inset);
            mesh.Beam(body,start,At(.42f),backRadius > 0 ? backRadius : radius,radius,facets);
            mesh.Arc(body,At(.26f),radius,.25f*radius,.32f*radius,tilt:tilt,count:facets);
            mesh.Arc(rim,At(.05f),radius,.25f*radius,.1f*radius,tilt:tilt,count:facets);

            // Окрема темна вкладка закриває дно заглиблення. Альфа 90 вимикає
            // декоративні подряпини шейдера на внутрішніх гранях.
            var lining = new Color32(24,29,33,90);
            var recess = new Color32(3,5,7,90);
            mesh.Arc(lining,At(.23f),.76f*radius,.078f*radius,.36f*radius,tilt:tilt,count:facets);
            mesh.Beam(recess,At(.42f),At(.38f),.72f*radius,sides:facets);
        }

        private static void BuildTower(GameObject root,Frame frame,DefenseRole role,DefenseProfile profile)
        {
            var baseMesh=new PanelMesh();
            baseMesh.Plate(Ink,V(0,.15f,0),V(4f,.3f,4f),.35f);
            baseMesh.Plate(Slate,V(0,.49f,0),V(3.35f,.72f,3.35f),.58f,.9f);
            baseMesh.Arc(Bronze,V(0,.91f,0),1.36f,.16f,.1f,0,360,0,24);
            foreach(int s in Sides)
            {
                baseMesh.Plate(Team,V(s*1.8f,.42f,0),V(.13f,.27f,1.4f),.06f);
                baseMesh.Plate(Black,V(0,.56f,s*1.52f),V(1.4f,.38f,.28f),.11f);
            }
            frame.Part("Foundation",Vector3.zero,baseMesh);
            var pivot=Frame.Child(frame.Root,"Turret",V(0,1.18f,0));
            frame.Part("Pod",Vector3.zero,DefensePod(role),pivot);
            var effect=Frame.Child(pivot,"EffectOrigin",role==DefenseRole.Area?V(0,1.25f,1.7f):V(0,.5f,2.05f));
            var defense=root.AddComponent<DefenseEmplacement>();
            Set(defense,"_profile",profile);
            Set(defense,"_visualPivot",pivot);
            Set(defense,"_effectPoint",effect);
            if(role!=DefenseRole.Area)
            {
                var streak=Frame.Child(frame.Root,"GameEffect",Vector3.zero).gameObject.AddComponent<LineRenderer>();
                streak.useWorldSpace=true;
                streak.positionCount=2;
                streak.startWidth=role==DefenseRole.Infantry?.05f:.12f;
                streak.endWidth=.02f;
                var material=AssetDatabase.LoadAssetAtPath<Material>(Frame.Art+"/DefenseStreak.mat");
                if(!material)
                {
                    material=new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                    material.color=new Color(1f,.76f,.36f,1f);
                    AssetDatabase.CreateAsset(material,Frame.Art+"/DefenseStreak.mat");
                }
                streak.sharedMaterial=material;
                streak.enabled=false;
                Set(defense,"_streak",streak);
            }
        }

        private static PanelMesh DefensePod(DefenseRole role)
        {
            var pod=new PanelMesh();
            Color32 accent=role==DefenseRole.Infantry?Ice:role==DefenseRole.Armour?Amber:Gold;
            pod.Plate(Slate,V(0,.36f,0),V(2.22f,.73f,2.05f),.38f,.85f);
            pod.Plate(Team,V(0,.75f,-.14f),V(1.62f,.15f,1.15f),.19f);
            pod.Plate(Black,V(0,.44f,.94f),V(1.48f,.45f,.38f),.14f);
            pod.Plate(accent,V(0,.79f,.51f),V(.68f,.08f,.15f),.04f);
            if(role==DefenseRole.Infantry)
            {
                foreach(int s in Sides)
                    RecessedEnd(pod,V(s*.26f,.46f,.92f),V(s*.26f,.46f,1.83f),.14f,12,Slate,Silver);
                pod.Plate(Bronze,V(0,.44f,1.57f),V(.88f,.30f,.36f),.12f);
            }
            else if(role==DefenseRole.Armour)
            {
                pod.Plate(Ink,V(0,.53f,1.27f),V(.67f,.48f,1.32f),.14f);
                RecessedEnd(pod,V(0,.53f,1.12f),V(0,.53f,2.06f),.23f,12,Slate,Silver);
                pod.Arc(Amber,V(0,.53f,1.90f),.25f,.08f,.10f,0,360,90,12);
            }
            else
            {
                pod.Plate(Slate,V(0,.64f,-.53f),V(1.75f,1f,1.42f),.33f);
                pod.Beam(Ink,V(0,.62f,.5f),V(0,1.19f,1.46f),.35f,.28f,16);
                RecessedEnd(pod,V(0,1.16f,1.41f),V(0,1.28f,1.62f),.3f,16,Gold,Gold,.33f);
            }
            return pod;
        }

        private static void BuildShelter(GameObject root,Frame frame)
        {
            var floor=new PanelMesh();
            floor.Plate(Ink,V(0,.08f,0),V(7.8f,.16f,7.8f),.35f);
            floor.Plate(Slate,V(0,.17f,0),V(6.7f,.12f,6.7f),.35f);
            frame.Part("Foundation",Vector3.zero,floor);
            int wallIndex=0;
            void Wall(Vector3 center,Vector3 size)
            {
                var mesh=new PanelMesh();
                mesh.Plate(Slate,Vector3.zero,size,.13f);
                mesh.Plate(Team,V(0,size.y*.36f,0),V(size.x*.96f,.14f,size.z*.96f),.07f);
                var part=frame.Part("Barrier"+wallIndex++,center,mesh);
                part.gameObject.layer=LayerMask.NameToLayer("Obstacle");
                var collider=part.gameObject.AddComponent<BoxCollider>();
                collider.size=size;
                var obstacle=part.gameObject.AddComponent<NavMeshObstacle>();
                obstacle.shape=NavMeshObstacleShape.Box;obstacle.size=size;obstacle.carving=true;
            }
            foreach(int s in Sides)
            {
                Wall(V(s*3.65f,.55f,0),V(.45f,1.1f,7.5f));
                Wall(V(-2.35f,.55f,s*3.65f),V(2.75f,1.1f,.45f));
                Wall(V(2.35f,.55f,s*3.65f),V(2.75f,1.1f,.45f));
            }
            var roofMesh=new PanelMesh();
            roofMesh.Plate(Ink,V(0,0,0),V(8f,.23f,7.8f),.42f);
            roofMesh.Plate(Team,V(0,.16f,0),V(6.7f,.12f,6.4f),.34f);
            foreach(int s in Sides)roofMesh.Plate(Slate,V(s*2.65f,.3f,0),V(.6f,.14f,6.3f),.14f);
            var roof=frame.Part("Roof",V(0,2.55f,0),roofMesh);
            var slots=Frame.Child(root.transform,"Slots",Vector3.zero);
            int index=0;
            foreach(int s in Sides)
                for(int i=0;i<5;i++)
                    Frame.Child(slots,"Slot"+index++,V((i-2)*1.3f,0,s*1.8f));
            var entries=Frame.Child(root.transform,"EntryPoints",Vector3.zero);
            foreach(int s in Sides)Frame.Child(entries,"Entry"+s,V(0,0,s*4.3f));
            var interior=root.AddComponent<BattlefieldInterior>();
            Set(interior,"_roof",roof);
            Set(interior,"_slots",slots);
            Set(interior,"_volumeCenter",V(0,1.2f,0));
            Set(interior,"_volumeSize",V(6.8f,2.7f,6.8f));
        }

        private static void AddDefenseHealthBar(GameObject root,BuildingHealth health,BuildingConstructionState state,float height)
        {
            var source=Load<GameObject>("Assets/Prefabs/MedicalCenter.prefab").transform.Find("BuildingHealthBar");
            if(!source)return;
            var bar=Object.Instantiate(source.gameObject,root.transform);
            bar.name="BuildingHealthBar";
            bar.transform.localPosition=V(0,height,0);
            var presenter=root.AddComponent<BuildingHealthBarPresenter>();
            Set(presenter,"_health",health);
            Set(presenter,"_construction",state);
            Set(presenter,"_barRoot",bar.transform);
            var fill=bar.transform.Find("Fill");
            var track=bar.transform.Find("Track");
            if(fill){Set(presenter,"_fill",fill);Set(presenter,"_fillRenderer",fill.GetComponent<Renderer>());}
            if(track)Set(presenter,"_trackRenderer",track.GetComponent<Renderer>());
        }

        private static Sprite DefenseIcon(string id,DefenseRole? role)
        {
            const int n=64;
            var tex=new Texture2D(n,n,TextureFormat.RGBA32,false);
            var pixels=new Color32[n*n];
            Color32 outline=new(35,50,61,255), body=new(113,137,145,255), accent=new(87,211,179,255);
            void Rect(int x,int y,int w,int h,Color32 color)
            {
                for(int j=y;j<y+h;j++)for(int i=x;i<x+w;i++) if(i>=0&&i<n&&j>=0&&j<n)pixels[j*n+i]=color;
            }
            Rect(8,9,48,12,outline);Rect(12,12,40,7,body);
            if(!role.HasValue){Rect(12,21,40,24,body);Rect(5,44,54,7,accent);Rect(20,25,24,9,outline);}
            else
            {
                Rect(18,21,28,23,body);Rect(22,44,20,5,accent);
                if(role==DefenseRole.Infantry){Rect(14,33,34,5,outline);Rect(14,24,34,5,outline);Rect(46,24,11,5,accent);Rect(46,33,11,5,accent);}
                else if(role==DefenseRole.Armour){Rect(32,31,26,7,body);Rect(54,30,5,9,accent);}
                else{Rect(31,35,17,18,outline);Rect(38,49,15,10,body);Rect(47,55,9,5,accent);}
            }
            tex.SetPixels32(pixels);tex.Apply();
            string path=Frame.Art+"/Icons/"+id+".png";
            File.WriteAllBytes(path,tex.EncodeToPNG());Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType=TextureImporterType.Sprite;
            importer.alphaIsTransparency=true;importer.mipmapEnabled=false;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
    }
}
