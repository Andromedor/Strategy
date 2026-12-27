using System.IO;
using System.Linq;
using Strategy.Data;
using Strategy.Presentation;
using Strategy.Units;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static Strategy.Art.Editor.AndroidAssembly;
using static Strategy.Art.Editor.Enamel;
using Object=UnityEngine.Object;

namespace Strategy.Art.Editor
{
    public static class AndroidGallery
    {
        private static UnityEngine.Camera camera;
        private static FactionPalette palette;
        private const string Icons=Frame.Art+"/Icons/";
        private static readonly string[] Paths={Tank, SPG, Quad, Factory, HQ, Relay, "Assets/Prefabs/Iris.prefab","Assets/Prefabs/Orion.prefab",Factory,
            "Assets/Prefabs/Lyra.prefab","Assets/Prefabs/Bastion.prefab","Assets/Prefabs/Vega.prefab","Assets/Prefabs/Atlas.prefab",Barracks};
        private static readonly string[] Ids={"MeadleTank","SelfPropelledArtillery","LightTank","HeavyFactory","MilitaryBase","Relay","Iris","Orion","Carrier",
            "Lyra","Bastion","Vega","Atlas","Barracks"};

        public static void Expand()
        {
            BuildBarracks();
            Render();
        }

        public static void Rebuild()
        {
            Build();
            Render();
        }

        private static void PrepareScene()
        {
            if(!Application.isBatchMode) throw new System.InvalidOperationException();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            camera=new GameObject("Camera").AddComponent<UnityEngine.Camera>();
            camera.orthographic=true;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.38f,.42f,.48f);
            camera.allowHDR=false;
            camera.nearClipPlane=.02f;
            camera.farClipPlane=200;
            var sun=new GameObject("Light").AddComponent<Light>();
            sun.type=LightType.Directional;
            sun.transform.rotation=Quaternion.Euler(47,139,0);
            sun.shadows=LightShadows.Soft;
            sun.shadowStrength=.8f;
            sun.intensity=1.42f;
            RenderSettings.sun=sun;
            RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight=new Color(.6f,.66f,.74f);
            var plane=GameObject.CreatePrimitive(PrimitiveType.Plane);
            plane.transform.localScale=Vector3.one*20;
            var mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.color=new Color(.45f,.5f,.55f);
            mat.SetFloat("_Smoothness",.1f);
            plane.GetComponent<Renderer>().sharedMaterial=mat;
            palette=Load<FactionPalette>(PalettePath);
            Directory.CreateDirectory("Logs/Gallery");
        }

        public static void Render()
        {
            PrepareScene();
            if(!AssetDatabase.IsValidFolder(Frame.Art+"/Icons")) AssetDatabase.CreateFolder(Frame.Art,"Icons");
            const int size=512;
            var atlas=new Texture2D(size*3,size*3,TextureFormat.RGB24,false);
            for(int i=0;i<Paths.Length;i++)
            {
                var obj=Model(i,Vector3.zero,(TeamType)new[]{5,1,3,0,4,6,5,1,7,5,1,0,6,1}[i]);
                bool soldier=i==6 || i==7 || (i>=9 && i<=12);
                if(i==8) obj.transform.position=V(0,3,0);
                camera.transform.rotation=Quaternion.LookRotation(soldier?V(i==6?.75f:i==11?-.22f:-.8f,-.12f,-1):V(-1.21f,-.94f,-1));
                Focus(obj);
                if(i==0) Object.DestroyImmediate(Capture(256,256));
                var tex=Capture(size,size);
                if(i<9) atlas.SetPixels32(size*(i%3),size*(2-i/3),size,size,tex.GetPixels32());
                File.WriteAllBytes("Logs/Gallery/"+Ids[i]+".png",tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                if(i!=5 && i!=8)
                {
                    Tint(obj,TeamType.Neutral,0);
                    if(soldier)
                    {
                        camera.orthographicSize=.57f;
                        camera.transform.position=V(0,1.48f,.17f)-camera.transform.forward*26;
                    }
                    Icon(i,Capture(256,256));
                }
                Object.DestroyImmediate(obj);
            }
            File.WriteAllBytes("Logs/Gallery/Androids.png",atlas.EncodeToPNG());
            Object.DestroyImmediate(atlas);
            var orion=Model(7,Vector3.zero,TeamType.Team5);
            var poses=new Texture2D(1740,960,TextureFormat.RGB24,false);
            for(int i=0;i<3;i++)
            {
                camera.transform.rotation=Quaternion.LookRotation(V(i==0?.22f:i==1?-.5f:1.1f,-.09f,i==2?.8f:-1));
                camera.orthographicSize=i==1?.45f:1.02f;
                camera.transform.position=V(0,i==1?1.46f:.92f,.075f)-camera.transform.forward*26;
                var pose=Capture(580,960);
                poses.SetPixels32(i*580,0,580,960,pose.GetPixels32());
                Object.DestroyImmediate(pose);
            }
            File.WriteAllBytes("Logs/Gallery/OrionStudy.png",poses.EncodeToPNG());
            Object.DestroyImmediate(poses);
            Object.DestroyImmediate(orion);
            var details=new Texture2D(1920,1440,TextureFormat.RGB24,false);
            int slot=0;
            foreach(int i in new[]{11,10,12,6,7,9})
            {
                var person=Model(i,Vector3.zero,TeamType.Team5);
                camera.transform.rotation=Quaternion.LookRotation(V(i==11?-.26f:i==12?-.44f:.85f,-.15f,-1));
                camera.orthographicSize=.78f;
                camera.transform.position=V(0,1.17f,.104f)-camera.transform.forward*26;
                var detail=Capture(640,720);
                details.SetPixels32(640*(slot%3),720*(1-slot/3),640,720,detail.GetPixels32());
                Object.DestroyImmediate(detail);
                Object.DestroyImmediate(person);
                slot++;
            }
            File.WriteAllBytes("Logs/Gallery/Portraits.png",details.EncodeToPNG());
            Object.DestroyImmediate(details);
            slot=0;
            foreach(int i in new[]{6,7,9,10,11,12})
            {
                var soldier=Model(i,V((slot++-2.5f)*1.58f,0,0),TeamType.Player);
                soldier.transform.localRotation=Quaternion.Euler(0,i==11?12:i==12||i==10?34:-20,0);
            }
            camera.transform.rotation=Quaternion.LookRotation(V(0,-.17f,-1));
            camera.orthographicSize=1.53f;
            camera.transform.position=V(.26f,.91f,0)-camera.transform.forward*26;
            var squad=Capture(2304,680);
            File.WriteAllBytes("Logs/Gallery/Squad.png",squad.EncodeToPNG());
            Object.DestroyImmediate(squad);
            for(int i=0;i<3;i++)
            {
                var tank=Model(0,V((i-1)*5.8f,0,30),i==0?TeamType.Player:i==1?TeamType.Enemy:TeamType.Team5);
                if(i==2) Tint(tank,TeamType.Team5,.83f);
            }
            camera.transform.rotation=Quaternion.LookRotation(V(.22f,-1,-1));
            camera.orthographicSize=4.75f;
            camera.transform.position=V(0,1,30.53f)-camera.transform.forward*26;
            var lineup=Capture(1600,760);
            File.WriteAllBytes("Logs/Gallery/Livery.png",lineup.EncodeToPNG());
            Object.DestroyImmediate(lineup);
            AssetDatabase.SaveAssets();
            if(ShaderUtil.ShaderHasError(Load<Shader>(Frame.Art+"/Porcelain.shader")))
                throw new System.Exception("Porcelain shader error");
        }

        public static void RenderDefenses()
        {
            PrepareScene();
            Directory.CreateDirectory("Logs/DefenseGallery");
            var contact=new Texture2D(1440,1440,TextureFormat.RGB24,false);
            string[] ids={"DefenseInfantry","DefenseArmour","DefenseArea","InfantryShelter"};
            for(int i=0;i<ids.Length;i++)
            {
                var prefab=Load<GameObject>("Assets/Prefabs/"+ids[i]+".prefab");
                var obj=Object.Instantiate(prefab.transform.Find("Frame").gameObject);
                Tint(obj,TeamType.Player,0);
                if(i==3) obj.transform.Find("Roof").gameObject.SetActive(false);
                camera.transform.rotation=Quaternion.LookRotation(V(-.65f,-.67f,-1f));
                Focus(obj);
                if(i==0)Object.DestroyImmediate(Capture(256,256));
                var image=Capture(720,720);
                contact.SetPixels32((i%2)*720,(1-i/2)*720,720,720,image.GetPixels32());
                Object.DestroyImmediate(image);
                Object.DestroyImmediate(obj);
            }
            File.WriteAllBytes("Logs/DefenseGallery/Structures.png",contact.EncodeToPNG());
            Object.DestroyImmediate(contact);
        }

        public static void RebuildAndRenderInfantry()
        {
            InfantryArtUpgrade.Rebuild();
            RenderInfantryDetail();
        }

        public static void RenderInfantryDetail()
        {
            PrepareScene();
            const string output="Logs/InfantryArtUpgrade";
            Directory.CreateDirectory(output);
            int[] ids={12,11,10,9,7,6};
            var lineup=new GameObject[ids.Length];
            for(int i=0;i<ids.Length;i++)
                lineup[i]=Model(ids[i],new Vector3((i-2.5f)*1.75f,0,0),TeamType.Player);
            void Save(string name,int width,int height)
            {
                var tex=Capture(width,height);
                File.WriteAllBytes(output+"/"+name+".png",tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            camera.transform.rotation=Quaternion.LookRotation(V(0,-.16f,-1));
            camera.orthographicSize=1.48f;
            camera.transform.position=V(0,.91f,0)-camera.transform.forward*26;
            Save("Lineup",2400,680);
            camera.transform.rotation=Quaternion.LookRotation(V(0,-.85f,-1));
            foreach(var unit in lineup)
                foreach(var part in unit.GetComponentsInChildren<MeshFilter>())
                {
                    if(part.sharedMesh==null || part.sharedMesh.name.EndsWith("_Rifle")) continue;
                    string name=part.sharedMesh.name;
                    int split=name.IndexOf('_');
                    if(split<0) continue;
                    var far=AssetDatabase.LoadAssetAtPath<Mesh>(Frame.Art+"/Meshes/"+name.Insert(split,"_LOD2")+".asset");
                    if(far) part.sharedMesh=far;
                }
            camera.orthographicSize=11.5f;
            camera.transform.position=V(0,.75f,0)-camera.transform.forward*26;
            Save("StrategyFar",1440,900);
            foreach(var unit in lineup) Object.DestroyImmediate(unit);
            var atlas=new Texture2D(1800,1240,TextureFormat.RGB24,false);
            for(int i=0;i<ids.Length;i++)
            {
                var person=Model(ids[i],Vector3.zero,TeamType.Player);
                camera.transform.rotation=Quaternion.LookRotation(V(.45f,-.1f,-1));
                camera.orthographicSize=.60f;
                camera.transform.position=V(0,1.42f,.11f)-camera.transform.forward*26;
                var portrait=Capture(600,620);
                atlas.SetPixels32(600*(i%3),620*(1-i/3),600,620,portrait.GetPixels32());
                Object.DestroyImmediate(portrait);
                Object.DestroyImmediate(person);
            }
            File.WriteAllBytes(output+"/Portraits.png",atlas.EncodeToPNG());
            Object.DestroyImmediate(atlas);
            if(ShaderUtil.ShaderHasError(Load<Shader>(Frame.Art+"/Porcelain.shader")))
                throw new System.Exception("Porcelain shader error");
        }

        public static void Ventilation()
        {
            PrepareScene();
            var enamel = Load<Material>(Frame.Art + "/Enamel.mat");
            void Bake(string id, System.Action<Frame> build)
            {
                var root = new GameObject(id);
                try
                {
                    var frame = new Frame(id, enamel, root.transform) { FansOnly = true };
                    build(frame);
                    foreach (var part in root.GetComponentsInChildren<MeshFilter>())
                        AssetDatabase.SaveAssetIfDirty(part.sharedMesh);
                }
                finally { Object.DestroyImmediate(root); }
            }
            Bake("Barracks", Quarters.Build);
            Bake("Citadel", Installations.Citadel);
            Bake("Forge", Installations.Factory);
            Bake("Relay", Installations.Relay);
            Bake("MedicalCenter", SupportFacilities.Wards);
        }

        public static void Facilities()
        {
            PrepareScene();
            SupportFacilities.RebuildFacilityArt();
            foreach(string id in new[]{"MedicalCenter","ResearchCenter"})
            {
                var prefab=Load<GameObject>("Assets/Prefabs/"+id+".prefab");
                var model=Object.Instantiate(prefab.transform.Find("Frame").gameObject);
                camera.transform.rotation=Quaternion.LookRotation(V(-1.21f,-.94f,-1));
                Focus(model);
                Tint(model,TeamType.Player,0);
                var image=Capture(800,800);
                File.WriteAllBytes("Logs/Gallery/"+id+".png",image.EncodeToPNG());
                Object.DestroyImmediate(image);
                Tint(model,TeamType.Neutral,0);
                string path="Assets/Picture/"+id+".png";
                var icon=Capture(256,256);
                File.WriteAllBytes(path,icon.EncodeToPNG());
                Object.DestroyImmediate(icon);
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
                Object.DestroyImmediate(model);
            }
            int slot=0;
            foreach(string id in new[]{"ResearchCenter","MedicalCenter","Barracks"})
            {
                var prefab=Load<GameObject>("Assets/Prefabs/"+id+".prefab");
                var model=Object.Instantiate(prefab.transform.Find("Frame").gameObject);
                model.transform.position=V((slot++-1)*11.7f,0,0);
                Tint(model,TeamType.Player,0);
            }
            camera.transform.rotation=Quaternion.LookRotation(V(.06f,-1.17f,-1));
            camera.transform.position=V(0,3.62f,0)-camera.transform.forward*40;
            camera.orthographicSize=8.95f;
            var view=Capture(1920,864);
            File.WriteAllBytes("Logs/Gallery/Facilities.png",view.EncodeToPNG());
            Object.DestroyImmediate(view);
        }

        private static void Icon(int index,Texture2D tex)
        {
            string id=Ids[index], path=Icons+id+".png";
            File.WriteAllBytes(path,tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType=TextureImporterType.Sprite;
            importer.spriteImportMode=SpriteImportMode.Single;
            importer.mipmapEnabled=false;
            importer.SaveAndReimport();
            var sprite=Load<Sprite>(path);
            if(index==3 || index==4 || index==13) Set(Load<BuildingData>(Balance+id+".asset"),"_icon",sprite);
            else
            {
                Set(Load<UnitData>(Balance+id+".asset"),"_selectionIcon",sprite);
                Set(Load<ProductionItemData>(Balance+id+"Production.asset"),"_icon",sprite);
            }
        }

        private static GameObject Model(int index,Vector3 position,TeamType team)
        {
            GameObject prefab=Load<GameObject>(Paths[index]);
            GameObject obj=Object.Instantiate(prefab.transform.Find(index==8?"Carrier":"Frame").gameObject);
            obj.transform.position=position;
            obj.SetActive(true);
            Tint(obj,team,0);
            if(prefab.TryGetComponent(out TankTrackAnimator tracks))
            {
                var animator=obj.AddComponent<TankTrackAnimator>();
                EditorUtility.CopySerialized(tracks,animator);
                typeof(TankTrackAnimator).GetMethod("BuildSegments",System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).Invoke(animator,null);
            }
            return obj;
        }

        private static void Tint(GameObject obj,TeamType team,float damage)
        {
            var block=new MaterialPropertyBlock();
            block.SetColor("_Livery",palette.For(team));
            block.SetFloat("_Damage",damage);
            foreach(var renderer in obj.GetComponentsInChildren<MeshRenderer>()) renderer.SetPropertyBlock(block);
        }

        private static void Focus(GameObject obj)
        {
            var bounds=new Bounds();
            bool first=true;
            foreach(var filter in obj.GetComponentsInChildren<MeshFilter>())
            foreach(var point in filter.sharedMesh.vertices)
            {
                var p=Quaternion.Inverse(camera.transform.rotation)*filter.transform.TransformPoint(point);
                if(first) bounds=new Bounds(p,Vector3.zero);
                first=false;
                bounds.Encapsulate(p);
            }
            camera.transform.position=camera.transform.rotation*(bounds.center-Vector3.forward*26);
            camera.orthographicSize=Mathf.Max(bounds.extents.x,bounds.extents.y)*1.14f;
        }

        private static Texture2D Capture(int width,int height)
        {
            var rt=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB,4);
            camera.targetTexture=rt;
            camera.aspect=width/(float)height;
            var last=RenderTexture.active;
            camera.Render();
            RenderTexture.active=rt;
            var tex=new Texture2D(width,height,TextureFormat.RGB24,false);
            tex.ReadPixels(new Rect(0,0,width,height),0,0);
            tex.Apply();
            RenderTexture.active=last;
            camera.targetTexture=null;
            RenderTexture.ReleaseTemporary(rt);
            return tex;
        }
    }
}
