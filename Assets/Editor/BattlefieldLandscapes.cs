using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Strategy.Buildings;
using Strategy.Core;
using Strategy.Maps;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static partial class BattlefieldMapsBuilder
{
    private static IEnumerable<GameObject> Nature(Scene scene)
    {
        foreach(var root in scene.GetRootGameObjects())
        foreach(var t in root.GetComponentsInChildren<Transform>(true))
            if(PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject) &&
               PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject)
                   .StartsWith("Assets/SimpleNaturePack/Prefabs/",StringComparison.Ordinal))
                yield return t.gameObject;
    }

    private static void RemoveNature(Scene scene)
    {
        var old=Nature(scene).ToArray();
        foreach(var item in old) Object.DestroyImmediate(item);
        Debug.Log($"[Map] {scene.name} inherited nature removed={old.Length}");
    }

    private static Rect Area(Vector3 p,float x,float z) => Rect.MinMaxRect(p.x-x,p.z-z,p.x+x,p.z+z);
    private static Rect Pad(Rect r,float by) => Rect.MinMaxRect(r.xMin-by,r.yMin-by,r.xMax+by,r.yMax+by);

    private static Rect Footprint(GameObject go)
    {
        var bounds=new Bounds(go.transform.position,Vector3.zero);
        foreach(var r in go.GetComponentsInChildren<MeshRenderer>()) bounds.Encapsulate(r.bounds);
        foreach(var c in go.GetComponentsInChildren<Collider>()) if(!c.isTrigger) bounds.Encapsulate(c.bounds);
        var doors=go.transform.Find("EntryPoints");
        if(doors) foreach(Transform door in doors)
        {
            var dir=(door.position-go.transform.position).normalized;
            bounds.Encapsulate(new Bounds(door.position+dir*3.2f,new Vector3(4,1,4)));
        }
        return Area(bounds.center,bounds.extents.x,bounds.extents.z);
    }

    private sealed class Layout
    {
        readonly Rect map;
        readonly List<Rect> taken=new();
        readonly Transform parent;
        readonly List<Vector3> markers;
        readonly System.Random random;
        public Layout(Transform root,Rect limits,List<Vector3> starts,List<Vector3> points,List<Vector3> decor,int seed)
        {
            parent=root; map=limits; markers=decor;random=new System.Random(seed);
            foreach(var p in starts) Reserve(Area(p,18,18));
            foreach(var p in points) Reserve(Area(p+Vector3.back*11,12.25f,13.25f));
        }

        public void Reserve(Rect r) => taken.Add(r);
        bool Fits(Rect r) => r.xMin>=map.xMin-.01f && r.xMax<=map.xMax+.01f &&
            r.yMin>=map.yMin-.01f && r.yMax<=map.yMax+.01f && !taken.Any(o=>o.Overlaps(r));

        public void Road(float x,float z,bool vertical,bool crossing)
        {
            var p=new Vector3(x,.015f,z);
            var tile=Area(p,6,6);
            if(!Fits(Pad(tile,-.001f))) return;
            var name=crossing?"RoadCrossing":"RoadStraight";
            var go=(GameObject)PrefabUtility.InstantiatePrefab(Require<GameObject>(Kit+name+".prefab"),parent);
            ConfigurePlaced(go,name,p,Quaternion.Euler(0,vertical?0:90,0),parent,null);
            Reserve(tile);
        }

        // Спершу перевіряємо обидві половини пари, і лише тоді додаємо укриття та вирізи NavMesh.
        public bool Pair(string name,float scale,float yaw,float spacing,Vector2? preferred=null)
        {
            var prefab=Require<GameObject>(Kit+name+".prefab");
            var right=(GameObject)PrefabUtility.InstantiatePrefab(prefab,parent);
            var left=(GameObject)PrefabUtility.InstantiatePrefab(prefab,parent);
            right.transform.localScale=left.transform.localScale=Vector3.one*scale;
            right.transform.rotation=Quaternion.Euler(0,yaw,0);
            left.transform.rotation=Quaternion.Euler(0,-yaw,0);
            right.transform.position=left.transform.position=Vector3.zero;
            Physics.SyncTransforms();
            var ra=Pad(Footprint(right),spacing);
            var rb=Pad(Footprint(left),spacing);
            for(int i=0;i<160;i++)
            {
                Vector2 pt=preferred.HasValue && i==0 ? preferred.Value :
                    new Vector2(random.Next(4,(int)map.xMax),random.Next((int)map.yMin,(int)map.yMax));
                right.transform.position=new Vector3(pt.x,0,pt.y);
                left.transform.position=new Vector3(-pt.x,0,pt.y);
                var a=ra; a.position+=pt;
                var b=rb; b.position+=new Vector2(-pt.x,pt.y);
                if(a.Overlaps(b)||!Fits(a)||!Fits(b))continue;
                Reserve(a);Reserve(b);
                foreach(var go in new[]{right,left})
                    ConfigurePlaced(go,name,go.transform.position,go.transform.rotation,parent,markers);
                return true;
            }
            Object.DestroyImmediate(left); Object.DestroyImmediate(right);
            return false;
        }

        public bool Ridge(Material ground,int variant)
        {
            var mesh=HillMesh(variant);
            for(int i=0;i<240;i++)
            {
                var p=new Vector3(random.Next(10,(int)map.xMax),0,random.Next((int)map.yMin,(int)map.yMax));
                var other=new Vector3(-p.x,0,p.z);
                var size=mesh.bounds.extents;
                var a=Area(p,size.x+1,size.z+1);
                var b=Area(other,size.x+1,size.z+1);
                if(!Fits(a)||!Fits(b)||a.Overlaps(b))continue;
                Reserve(a);Reserve(b);
                foreach(var at in new[]{p,other})
                {
                    var go=new GameObject("Ridge_"+parent.childCount){layer=LayerMask.NameToLayer("Ground")};
                    go.transform.SetParent(parent,false);
                    go.transform.position=at;
                    go.AddComponent<MeshFilter>().sharedMesh=mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterial=ground;
                    go.AddComponent<MeshCollider>().sharedMesh=mesh;
                    // Поверхня придатна для руху, невеликий земляний бруствер дає легке укриття.
                    var crest=new GameObject("Crest"){layer=LayerMask.NameToLayer("Obstacle")};
                    crest.transform.SetParent(go.transform,false);
                    crest.transform.localPosition=new Vector3(0,mesh.bounds.max.y-.12f,0);
                    var box=crest.AddComponent<BoxCollider>();
                    box.size=new Vector3(4,.7f,1.4f);
                    ConfigureCover(crest,"Crest");
                    var strip=(GameObject)PrefabUtility.InstantiatePrefab(Require<GameObject>(Kit+"CoverBarrier.prefab"),crest.transform);
                    strip.transform.localScale=Vector3.one*.65f;
                    foreach(var c in strip.GetComponentsInChildren<Collider>())c.enabled=false;
                    var carve=crest.AddComponent<NavMeshObstacle>();
                    carve.shape=NavMeshObstacleShape.Box;carve.size=box.size;carve.carving=true;
                    markers.Add(at);
                }
                return true;
            }
            return false;
        }
    }

    private static Mesh HillMesh(int variant)
    {
        string path=Art+"Ridge"+variant+".asset";
        var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(mesh)return mesh;
        const int n=24;
        var verts=new List<Vector3>();
        var uv=new List<Vector2>();
        var tris=new List<int>();
        for(int j=0;j<=n;j++)
        for(int i=0;i<=n;i++)
        {
            float x=i*2f/n-1, z=j*2f/n-1;
            float r=Mathf.Clamp01(1-x*x-z*z);
            float h=r*r*(1.55f+.28f*variant+.17f*Mathf.Cos(5*x)*Mathf.Cos(6*z))-.055f;
            verts.Add(new Vector3(x*(9+variant*1.7f),h,z*(7+variant*.8f)));
            uv.Add(new Vector2(.5f-x*.23f,.5f-z*.18f));
            if(i==0||j==0) continue;
            int k=verts.Count-1;
            tris.AddRange(new[]{k-n-2,k-1,k,k-n-2,k,k-n-1});
        }
        mesh=new Mesh{name="Ridge"+variant};
        mesh.SetVertices(verts);mesh.SetUVs(0,uv);mesh.SetTriangles(tris,0);mesh.RecalculateNormals();mesh.RecalculateTangents();
        AssetDatabase.CreateAsset(mesh,path);
        return mesh;
    }

    private static void Surface(Material ground,Spec s)
    {
        const int n=512;
        string path=Art+"Meadow.png";
        if(!File.Exists(path))
        {
            var texture=new Texture2D(n,n,TextureFormat.RGB24,false);
            var colors=new Color32[n*n];
            var rng=new System.Random(571);
            for(int i=0;i<n*n;i++)
            {
                float u=i%n/(float)n,v=i/n/(float)n;
                float Noise(float f) => Mathf.Lerp(
                    Mathf.Lerp(Mathf.PerlinNoise(u*f,v*f),Mathf.PerlinNoise((u-1)*f,v*f),u),
                    Mathf.Lerp(Mathf.PerlinNoise(u*f,(v-1)*f),Mathf.PerlinNoise((u-1)*f,(v-1)*f),u),v);
                float a=Noise(4)*.48f+Noise(14)*.3f+Noise(45)*.22f;
                var tint=Color.Lerp(new Color(.52f,.61f,.57f),new Color(1,.93f,.76f),Mathf.InverseLerp(.26f,.76f,a));
                colors[i]=tint*(.91f+.14f*(float)rng.NextDouble());
            }
            texture.SetPixels32(colors);texture.Apply();
            File.WriteAllBytes(path,texture.EncodeToPNG());Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
        }
        ground.SetTexture("_BaseMap",Require<Texture2D>(path));
        ground.SetTextureScale("_BaseMap",new Vector2(s.Width/54,s.Depth/54));
        ground.SetColor("_BaseColor",s.Ground*1.33f);
        EditorUtility.SetDirty(ground);
    }

    private static int StreetAxis(Spec s) => s.Test ? 120 : s.Players == 4 ? 36 : 48;

    private static int DenseCount(Spec s, int count) => s.Test ? count : Mathf.CeilToInt(count * 2.1f);

    private static void Populate(Spec s,Transform root,List<Vector3> starts,List<Vector3> points,List<Vector3> decor)
    {
        var ground=GameObject.Find("Plane").GetComponent<Renderer>().sharedMaterial;
        Surface(ground,s);
        var layout=new Layout(root,Area(Vector3.zero,s.Width/2,s.Depth/2),starts,points,decor,s.Players*187);
        if(s.Test)
        {
            foreach(var side in new[]{-1,1})
            {
                layout.Reserve(Area(new Vector3(49*side,0,0),11,50));
                layout.Reserve(Area(new Vector3(25*side,0,0),7,29));
                layout.Reserve(Area(new Vector3(21*side,0,-48),15,5));
            }
        }
        int axis=StreetAxis(s);
        var rows=starts.Select(p=>Mathf.RoundToInt(p.z)+12).Distinct().ToList();
        if(s.Test) rows.Add(48);
        if(s.Players==8) rows.Add(0);
        foreach(int z in rows)
            for(int x=0;x<=s.Width/2-6;x+=12)
            {
                layout.Road(x,z,false,x==axis);
                if(x!=0)layout.Road(-x,z,false,x==axis);
            }
        for(int z=0;!s.Test && z<=s.Depth/2-6;z+=12)
            foreach(int side in new[]{-1,1})
            {
                layout.Road(side*axis,z,true,false);
                if(z>0)layout.Road(side*axis,-z,true,false);
            }
        // Залишаємо смуги підходу від баз до прапорів і прохід у центрі.
        if(HasRiver(s))layout.Reserve(Rect.MinMaxRect(12.3f,-s.Depth*.5f,26f,s.Depth*.5f));
        foreach(var start in starts)layout.Reserve(Area(new Vector3(0,0,start.z),s.Width/2,3.5f));
        layout.Reserve(Area(Vector3.zero,3.5f,s.Depth/2));
        int ridges=0;
        if(layout.Ridge(ground,0))ridges++;
        string[] types=s.Test?new[]{"Warehouse","RuinHouse","Clinic"}:
            new[]{"TransitHall","Clinic","Substation","Warehouse","RuinHouse"};
        for(int i=0;i<DenseCount(s,s.Test?3:s.Players+1);i++)
        {
            var name=types[i%types.Length];
            if(!layout.Pair(name,1,(i%2)*90,1.1f))
                layout.Pair(name,1,(1-i%2)*90,1.1f);
        }
        for(int i=1;i<DenseCount(s,s.Players/2+1);i++)
            if(layout.Ridge(ground,(s.Players+i)%3))ridges++;
        for(int i=0;i<DenseCount(s,s.Players);i++)
            layout.Pair(i%4==0?"WatchTower":i%3==0?"CrateStack":"CoverBarrier",1,90*(i%2),1.55f);
        for(int i=0;i<DenseCount(s,s.Players*8);i++)
        {
            bool rock=(i+s.Players)%3==0 || s.Players==6 && i%2==0;
            layout.Pair(rock?"RockCluster":"TreeCluster", (rock?.55f:.64f)+.06f*(i%5),37*i,1.65f);
        }
        FieldMaterials.Prepare();
        DressField(s,root,starts,points);
        Debug.Log($"[Map] {s.Scene} ridge pairs={ridges} objects={decor.Count}");
    }

    [MenuItem("Strategy/Battlefield/Refresh landscapes")]
    public static void RefreshLandscapes()
    {
        BattlefieldDecorKitBuilder.BuildAll();
        foreach(var spec in Specs)
        {
            var scene=EditorSceneManager.OpenScene(spec.Path);
            RemoveNature(scene);
            var plane=GameObject.Find("Plane").transform;
            var size=new Vector3(spec.Width/10f,1,spec.Depth/10f);
            if(plane.localScale!=size)
            {
                plane.localScale=size;
                Physics.SyncTransforms();
                GameplayPresentationSetupBuilder.RefreshOpenSceneMapView();
            }
            var root=GameObject.Find("BattlefieldGenerated").transform;
            foreach(var t in root.Cast<Transform>().ToArray())
                if(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject)?.StartsWith(Kit,StringComparison.Ordinal)==true ||
                   t.name.StartsWith("Ridge_",StringComparison.Ordinal) || t.name=="RiverLandscape")Object.DestroyImmediate(t.gameObject);
            var starts=Object.FindObjectsByType<PlayerStartPoint>(FindObjectsInactive.Include)
                .OrderBy(p=>p.SlotIndex).Select(p=>p.transform.position).ToList();
            var points=Object.FindObjectsByType<Outpost>(FindObjectsInactive.Include)
                .Select(p=>p.transform.position).ToList();
            if(starts.Count!=spec.Players)throw new InvalidOperationException(spec.Scene+" slots");
            var markers=new List<Vector3>();
            Populate(spec,root,starts,points,markers);
            Physics.SyncTransforms();
            BakeNavMesh(spec);
            SaveMap(scene);
            CreatePreview(spec,starts,points,markers);
        }
        AssetDatabase.SaveAssets();
        RegisterExistingMaps();
        LandscapeGallery();
        CheckLandscapes();
    }

    private static void SaveMap(Scene scene)
    {
        EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene)) throw new IOException(scene.path);
    }

    [MenuItem("Strategy/Battlefield/Validate landscapes")]
    public static void CheckLandscapes()
    {
        var errors=new List<string>();
        foreach(var spec in Specs)
        {
            string id=spec.Scene;
            var scene=EditorSceneManager.OpenScene(spec.Path);
            if(Nature(scene).Any())errors.Add(id+" legacy prefabs");
            var names=new HashSet<string>();
            var parent=GameObject.Find("BattlefieldGenerated");
            if(!parent){errors.Add(id+" missing root");continue;}
            Physics.SyncTransforms();
            CheckRoads(parent.transform,errors);
            var starts=Object.FindObjectsByType<PlayerStartPoint>(FindObjectsInactive.Include);
            var zones=Object.FindObjectsByType<OutpostCaptureZone>(FindObjectsInactive.Include);
            if(starts.Select(p=>p.SlotIndex).Distinct().Count()!=spec.Players || starts.Length!=spec.Players || zones.Length!=spec.RelayCount)
                errors.Add(id+" invalid slots or flags");
            var used=new List<(string label,Rect bounds)>();
            foreach(var spawn in starts)used.Add((spawn.name,Area(spawn.transform.position,17.95f,17.95f)));
            var ground=GameObject.Find("Plane").GetComponent<Renderer>().bounds;
            if(Mathf.Abs(ground.size.x-spec.Width)>.1f || Mathf.Abs(ground.size.z-spec.Depth)>.1f)
                errors.Add(id+" wrong terrain dimensions "+ground.size);
            if(!spec.Test && zones.Length>1)
            {
                var map=Require<MapDefinition>(MapDir+spec.Scene+".asset");
                foreach(var start in starts)
                {
                    var p=start.transform.position;
                    var uv=new Vector2(p.x/spec.Width+.5f,p.z/spec.Depth+.5f);
                    if(start.SlotIndex>=map.PreviewStartPositions.Count || map.PreviewStartPositions[start.SlotIndex]!=uv)
                        errors.Add(id+" preview mismatch for "+start.name);
                }
                float minimum=zones.Min(a=>zones.Where(b=>b!=a).Min(b=>Vector3.Distance(a.Flag,b.Flag)));
                if(minimum<spec.Depth*.10f)
                    errors.Add(id+" capture spacing too small "+minimum.ToString("F1"));
                Debug.Log($"[Audit] {id} dimensions {ground.size.x:F0}x{ground.size.z:F0}; nearest relay distance={minimum:F1}");
            }
            foreach(var zone in zones)
            {
                var b=zone.GetComponent<BoxCollider>().bounds;
                if(b.min.x<ground.min.x-.01f || b.min.z<ground.min.z-.01f ||
                   b.max.x>ground.max.x+.01f || b.max.z>ground.max.z+.01f)
                    errors.Add(id+" zone outside map "+zone.name);
                used.Add((zone.name,Area(b.center,b.extents.x,b.extents.z)));
                used.Add((zone.name,Area(zone.transform.position,2,2)));
            }
            int houses=0,ridges=0,roads=0,paths=0;
            var path=new NavMeshPath();
            void Route(Vector3 a,Vector3 b,string tag)
            {
                if(!NavMesh.SamplePosition(a,out var start,1.5f,NavMesh.AllAreas) ||
                   !NavMesh.SamplePosition(b,out var dest,1.5f,NavMesh.AllAreas) ||
                   !NavMesh.CalculatePath(start.position,dest.position,NavMesh.AllAreas,path) ||
                   path.status!=NavMeshPathStatus.PathComplete) errors.Add(id+" path "+tag+" "+a+" -> "+b);
                paths++;
            }
            foreach(var start in starts)foreach(var zone in zones)
                Route(start.transform.position,zone.Flag,zone.name);
            foreach(Transform child in parent.transform)
            {
                if(child.GetComponent<Outpost>() || child.GetComponent<PlayerStartPoint>() || child.name=="RiverLandscape")continue;
                bool road=child.name.StartsWith("Road",StringComparison.Ordinal);
                var rect=Pad(Footprint(child.gameObject),-.01f);
                if(road)roads++;
                foreach(var u in used)if(rect.Overlaps(u.bounds))errors.Add(id+" overlap "+child.name+" with "+u.label);
                used.Add((child.name,rect));
                if(child.GetComponent<BattlefieldInterior>() is {} interior)
                {
                    houses++;
                    if(!names.Add(child.name))errors.Add(id+" duplicate "+child.name);
                    foreach(Transform entry in child.Find("EntryPoints"))
                        for(int i=0;i<interior.Capacity;i++)Route(entry.position,interior.Slot(i),child.name);
                }
                if(child.name.StartsWith("Ridge_",StringComparison.Ordinal))
                {
                    ridges++;
                    var pos=child.position;
                    Route(pos+Vector3.left*8,pos+Vector3.right*8,child.name);
                    if(!NavMesh.SamplePosition(pos+Vector3.up*2,out var peak,1.5f,NavMesh.AllAreas)||peak.position.y<1)
                        errors.Add(id+" flat hill "+child.name);
                }
            }
            if(HasRiver(spec))CheckRiver(parent.transform,errors);
            Debug.Log($"[Audit] {id} legacy={Nature(scene).Count()} starts={starts.Length} flags={zones.Length} roads={roads} houses={houses} hills={ridges} paths={paths} checked={used.Count}");
            if(ridges==0 || houses<2 || roads==0) errors.Add(id+" incomplete");
        }
        foreach(string error in errors.Take(30))Debug.LogWarning("[Audit] "+error);
        if(errors.Count!=0)throw new InvalidOperationException($"Map validation: {errors.Count} issues");
        Debug.Log("[Audit] PASS");
    }
}
