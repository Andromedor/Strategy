using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Strategy.Buildings;
using Strategy.Core;
using Strategy.Weather;
using Strategy.Presentation;
using Object = UnityEngine.Object;
using static UnityEngine.Mathf;

public static partial class BattlefieldMapsBuilder
{
    [MenuItem("Strategy/Battlefield/Upgrade field graphics")]
    public static void UpgradeFields()
    {
        BattlefieldDecorKitBuilder.BuildAll();
        FieldMaterials.Prepare();
        foreach(var spec in Specs)
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.OpenScene(spec.Path);
            var root=GameObject.Find("BattlefieldGenerated").transform;
            var starts=Object.FindObjectsByType<PlayerStartPoint>(FindObjectsInactive.Include)
                .OrderBy(p=>p.SlotIndex).Select(p=>p.transform.position).ToList();
            var flags=Object.FindObjectsByType<Outpost>(FindObjectsInactive.Include)
                .Select(p=>p.transform.position).ToList();
            DressField(spec,root,starts,flags);
            Physics.SyncTransforms();
            BakeNavMesh(spec);
            SaveMap(scene);
            var marks=root.Cast<Transform>().Where(t=>!t.name.StartsWith("Road") && !t.GetComponent<Outpost>()
                && !t.GetComponent<PlayerStartPoint>()).Select(t=>t.position).ToList();
            CreatePreview(spec,starts,flags,marks);
        }
        AssetDatabase.SaveAssets();
        CheckLandscapes();
        LandscapeGallery();
    }

    static void DressField(Spec s, Transform root,List<Vector3> starts,List<Vector3> flags)
    {
        var priorRiver=root.Find("RiverLandscape");
        if(priorRiver)Object.DestroyImmediate(priorRiver.gameObject);
        var roads=ConnectRoads(s,root,starts,flags);
        var flat=new List<Rect>();
        foreach(var v in starts)flat.Add(Area(v,18,18));
        foreach(var v in flags)flat.Add(Area(v+Vector3.back*11,12.25f,13.25f));
        if(s.Test)flat.Add(Area(Vector3.zero,61,51));
        Physics.SyncTransforms();
        foreach(Transform t in root)
            if(!t.GetComponent<PlayerStartPoint>() && !t.GetComponent<Outpost>())
                flat.Add(Footprint(t.gameObject));
        var plane=GameObject.Find("Plane");
        var ground=plane.GetComponent<Renderer>().sharedMaterial;
        var mesh=FieldMesh(s,flat,roads,ground);
        plane.GetComponent<MeshFilter>().sharedMesh=mesh;
        plane.GetComponent<MeshCollider>().sharedMesh=mesh;
        foreach(Transform hill in root)
        {
            if(!hill.name.StartsWith("Ridge_"))continue;
            // На схилах продовжуємо текстуру навколишнього ґрунту в координатах карти.
            var source=hill.GetComponent<MeshCollider>().sharedMesh;
            var mapped=GetOrMake(Art+s.Scene+"_"+hill.name+".asset",()=>Object.Instantiate(source));
            EditorUtility.CopySerialized(source,mapped);
            mapped.uv=source.vertices.Select(local=>
            {
                var p=hill.TransformPoint(local);
                return new Vector2(.5f+p.x/s.Width,.5f+p.z/s.Depth);
            }).ToArray();
            mapped.RecalculateTangents();
            EditorUtility.SetDirty(mapped);
            hill.GetComponent<MeshFilter>().sharedMesh=mapped;
        }
        if(HasRiver(s))BuildRiver(s,root,roads);
        Physics.SyncTransforms();
        InstallWeather(s,roads,plane.GetComponent<Renderer>(),mesh);
    }

    static readonly Vector2Int[] Directions={Vector2Int.up,Vector2Int.right,Vector2Int.down,Vector2Int.left};
    static Vector2Int Grid(Vector3 v)=>new(RoundToInt(v.x/12),RoundToInt(v.z/12));

    static Dictionary<Vector2Int,Transform> ConnectRoads(Spec spec,Transform root,List<Vector3> starts,List<Vector3> flags)
    {
        var grid=new Dictionary<Vector2Int,Transform>();
        foreach(var t in root.Cast<Transform>().Where(t=>t.name.StartsWith("Road")).ToArray())
        {
            var continuation=t.Find("BoundaryExtension");
            if(continuation)Object.DestroyImmediate(continuation.gameObject);
            var key=Grid(t.position);
            // На полігоні бічні обрізки ізольовані, на Meridian додатковий ряд дублював сусідню вулицю.
            if(spec.Test && Abs(key.x)>2 || spec.Players==8 && key.y==0 && Abs(key.x)!=StreetAxis(spec)/12)
                Object.DestroyImmediate(t.gameObject);
            else grid.Add(key,t);
        }
        foreach(var key in grid.Keys.ToArray())
        {
            var old=grid[key];
            var exits=Directions.Where(d=>grid.ContainsKey(key+d)).ToList();
            if(exits.Count==0)throw new InvalidOperationException("Isolated road "+key);
            int facing=0;
            string name="RoadCrossing";
            float extension=0;
            if(exits.Count==1)
            {
                name="RoadEnd";facing=Array.IndexOf(Directions,exits[0]);
                Vector2Int outward=-exits[0];
                Vector3 dir=new(outward.x,0,outward.y);
                float edge=outward.x!=0?spec.Width*.5f:spec.Depth*.5f;
                extension=edge-(Vector3.Dot(old.position,dir)+6);
                if(!spec.Test && extension>=-.001f && extension<=7.1f)
                {
                    var end=old.position+dir*(6+Mathf.Max(0,extension)*.5f);
                    var area=Area(end,outward.x!=0?Mathf.Max(0,extension)*.5f:6,
                        outward.y!=0?Mathf.Max(0,extension)*.5f:6);
                    bool blocked=extension>.01f && (starts.Any(p=>Area(p,18,18).Overlaps(area)) ||
                        flags.Any(p=>Area(p+Vector3.back*11,12.25f,13.25f).Overlaps(area)) ||
                        root.Cast<Transform>().Any(t=>t!=old && !t.GetComponent<PlayerStartPoint>() &&
                            !t.GetComponent<Outpost>() && Footprint(t.gameObject).Overlaps(area)));
                    if(!blocked)name="RoadExit";
                }
            }
            if(exits.Count==2)
            {
                if(exits[0]+exits[1]!=Vector2Int.zero)throw new InvalidOperationException("Unsupported bend "+key);
                name="RoadStraight";facing=Abs(exits[0].x);
            }
            if(exits.Count==3)
            {
                name="RoadTee";
                facing=(Array.FindIndex(Directions,d=>!exits.Contains(d))+2)%4;
            }
            var at=old.position;
            var go=old.gameObject;
            if(!old.name.StartsWith(name))
            {
                Object.DestroyImmediate(go);
                go=(GameObject)PrefabUtility.InstantiatePrefab(Require<GameObject>(Kit+name+".prefab"),root);
            }
            ConfigurePlaced(go,name,at,Quaternion.Euler(0,90*facing,0),root,null);
            if(name=="RoadExit" && extension>.01f)
            {
                var segment=(GameObject)PrefabUtility.InstantiatePrefab(Require<GameObject>(Kit+"RoadStraight.prefab"),go.transform);
                segment.name="BoundaryExtension";
                segment.transform.localPosition=new Vector3(0,0,-6-extension*.5f);
                segment.transform.localRotation=Quaternion.identity;
                segment.transform.localScale=new Vector3(1,1,extension/12);
            }
            grid[key]=go.transform;
        }
        return grid;
    }

    static void CheckRoads(Transform root,List<string> errors)
    {
        var grid=root.Cast<Transform>().Where(t=>t.name.StartsWith("Road")).ToDictionary(t=>Grid(t.position));
        var reached=new HashSet<Vector2Int>();
        var queue=new Queue<Vector2Int>();
        if(grid.Count==0)return;
        queue.Enqueue(grid.Keys.First());
        while(queue.Count>0)
        {
            var key=queue.Dequeue();
            if(!reached.Add(key))continue;
            var road=grid[key];
            foreach(var d in Directions)
            {
                var local=road.InverseTransformDirection(new Vector3(d.x,0,d.y));
                bool open=road.name.StartsWith("RoadStraight")?Abs(local.z)>.9f:
                    road.name.StartsWith("RoadEnd")||road.name.StartsWith("RoadExit")?local.z>.9f:road.name.StartsWith("RoadTee")?local.z>-.5f:true;
                if(open!=grid.ContainsKey(key+d))errors.Add("Road seam "+road.name+" "+d);
                if(open && grid.ContainsKey(key+d))queue.Enqueue(key+d);
            }
            foreach(int x in new[]{-1,0,1})foreach(int z in new[]{-1,0,1})
            {
                var p=road.position+new Vector3(5.99f*x,0,5.99f*z);
                if(!Physics.Raycast(p+Vector3.up*3,Vector3.down,out var hit,5,LayerMask.GetMask("Ground")) ||
                   Abs(hit.point.y-p.y)>.03f) errors.Add("Unsupported road "+p);
            }
        }
        if(reached.Count!=grid.Count)errors.Add("Disconnected streets");
    }

    // Відстань до захищених ділянок обчислюємо один раз під час запікання.
    static Mesh FieldMesh(Spec s,List<Rect> flat,Dictionary<Vector2Int,Transform> roads,Material ground)
    {
        int w=(int)s.Width,h=(int)s.Depth,n=(w+1)*(h+1);
        var dist=Enumerable.Repeat(12f,n).ToArray();
        foreach(var rect in flat)
        {
            for(int z=Max(0,FloorToInt(rect.yMin+h/2-11));z<=Min(h,CeilToInt(rect.yMax+h/2+11));z++)
            for(int x=Max(0,FloorToInt(rect.xMin+w/2-11));x<=Min(w,CeilToInt(rect.xMax+w/2+11));x++)
            {
                float dx=Max(0,Abs(x-w/2-rect.center.x)-rect.width*.5f);
                float dz=Max(0,Abs(z-h/2-rect.center.y)-rect.height*.5f);
                int i=z*(w+1)+x;
                dist[i]=Min(dist[i],Sqrt(dx*dx+dz*dz));
            }
        }
        var v=new Vector3[n];var uv=new Vector2[n];var indices=new int[w*h*6];
        int offset=0;
        for(int z=0;z<=h;z++)for(int x=0;x<=w;x++)
        {
            int i=z*(w+1)+x;
            float crest=PerlinNoise(Abs(x-w/2)*.047f+3.2f,z*.053f+7);
            float rise=SmoothStep(0,1,InverseLerp(1.5f,10,dist[i]))*(.65f+crest*1.65f);
            if(HasRiver(s))
            {
                float bank=RiverDistance(x-w*.5f,z-h*.5f);
                rise=Lerp(-2.35f,rise,SmoothStep(0,1,InverseLerp(3.4f,6.4f,bank)));
            }
            uv[i]=new Vector2(x/(float)w,z/(float)h);
            v[i]=new Vector3(10*uv[i].x-5,rise,10*uv[i].y-5);
            if(x==0 || z==0)continue;
            indices[offset++]=i-w-2; indices[offset++]=i-1;indices[offset++]=i;
            indices[offset++]=i-w-2; indices[offset++]=i;indices[offset++]=i-w-1;
        }
        var mesh=GetOrMake(Art+s.Scene+"_Relief.asset",()=>new Mesh());
        mesh.Clear();
        mesh.indexFormat=n>65535?IndexFormat.UInt32:IndexFormat.UInt16;
        mesh.vertices=v;mesh.uv=uv;mesh.triangles=indices;mesh.RecalculateNormals();mesh.RecalculateTangents();
        EditorUtility.SetDirty(mesh);
        FieldMaterials.Soil(ground,s.Scene,s.Ground,w,h,roads.Keys.ToHashSet(),HasRiver(s));
        Debug.Log($"[Relief] {s.Scene} vertices={n} peak={mesh.bounds.max.y:F2} streets={roads.Count}");
        return mesh;
    }

    internal static T GetOrMake<T>(string path,Func<T> make) where T:Object
    {
        var asset=AssetDatabase.LoadAssetAtPath<T>(path);
        if(asset)return asset;
        asset=make();AssetDatabase.CreateAsset(asset,path);
        return asset;
    }

    static void InstallWeather(Spec spec,Dictionary<Vector2Int,Transform> roads,Renderer ground,Mesh relief)
    {
        var camera=Camera.main.GetUniversalAdditionalCameraData();
        camera.renderPostProcessing=true;
        camera.requiresDepthTexture=true;
        var volume=GameObject.Find("Global Volume").GetComponent<Volume>();
        Camera.main.allowHDR=true;
        camera.volumeLayerMask |= 1<<volume.gameObject.layer;
        camera.antialiasing=AntialiasingMode.FastApproximateAntialiasing;
        var profile=GetOrMake(Art+"Atmosphere.asset",ScriptableObject.CreateInstance<VolumeProfile>);
        T Override<T>() where T:VolumeComponent
        {
            if(profile.TryGet<T>(out var item))return item;
            var added=profile.Add<T>(); AssetDatabase.AddObjectToAsset(added,profile);return added;
        }
        var bloom=Override<Bloom>();
        bloom.threshold.Override(1.05f);bloom.intensity.Override(.38f);bloom.scatter.Override(.62f);
        Override<Tonemapping>().mode.Override(TonemappingMode.ACES);
        var color=Override<ColorAdjustments>();
        color.postExposure.Override(.48f);color.contrast.Override(3);color.saturation.Override(-5);
        Override<Vignette>().intensity.Override(.17f);
        foreach(var c in profile.components)EditorUtility.SetDirty(c);
        EditorUtility.SetDirty(profile);
        volume.sharedProfile=profile;
        volume.priority=1;
        var rain=Object.FindAnyObjectByType<Rain>(FindObjectsInactive.Include);
        var sun=GameObject.Find("Directional Light").GetComponent<Light>();
        sun.color=new Color(1,.93f,.79f);
        sun.intensity=1.46f;
        sun.shadows=LightShadows.Soft;
        sun.transform.rotation=Quaternion.Euler(43,-36,0);
        RenderSettings.fog=true;
        RenderSettings.fogMode=FogMode.ExponentialSquared;
        RenderSettings.fogDensity=.0024f;
        RenderSettings.fogColor=new Color(.63f,.70f,.74f);
        if(!rain)rain=new GameObject("Weather").AddComponent<Rain>();
        if(rain.TryGetComponent<ParticleSystem>(out var legacy))
        {
            var main=legacy.main;main.playOnAwake=false;
            var emission=legacy.emission; emission.enabled=false;
        }
        rain.gameObject.SetActive(true);rain.enabled=true;
        var lamps=new List<Vector3>();
        var lamp=BattlefieldDecorKitBuilder.StreetLamp();
        foreach(var (key,road) in roads)
        {
            if(!road.name.StartsWith("RoadStraight") || (Abs(key.x)+Abs(key.y))%2!=0) continue;
            foreach(var child in road.Cast<Transform>().Where(t=>t.name=="Lamp").ToList())Object.DestroyImmediate(child.gameObject);
            float side=key.x<0?-1:1;
            var post=new GameObject("Lamp");post.transform.SetParent(road,false);
            post.transform.localPosition=new Vector3(5.25f*side,.11f,0);
            post.transform.localRotation=Quaternion.Euler(0,side>0?0:180,0);
            post.AddComponent<MeshFilter>().sharedMesh=lamp;
            post.AddComponent<MeshRenderer>().sharedMaterial=Require<Material>(Art+"Frontier.mat");
            lamps.Add(post.transform.TransformPoint(new Vector3(-.91f,4.02f,0)));
        }
        if(!camera.TryGetComponent<FieldEffects>(out var effects))effects=camera.gameObject.AddComponent<FieldEffects>();
        var overlay=GetOrMake(Art+spec.Scene+"_FogSurface.asset",()=>new Mesh());
        var points=relief.vertices;
        int mask=LayerMask.GetMask("Ground");
        for(int i=0;i<points.Length;i++)
        {
            var p=ground.transform.TransformPoint(points[i]);
            if(Physics.Raycast(p+Vector3.up*5,Vector3.down,out var hit,6,mask))p.y=Max(p.y,hit.point.y);
            if(HasRiver(spec) && RiverDistance(p.x,p.z)<5.6f)p.y=Max(p.y,-.94f);
            points[i]=p+Vector3.up*.17f;
        }
        overlay.Clear();overlay.indexFormat=relief.indexFormat;
        overlay.vertices=points;overlay.uv=relief.uv;overlay.triangles=relief.triangles;
        EditorUtility.SetDirty(overlay);
        effects.Configure(Require<Material>(Art+"Aerosol.mat"),Require<Material>(Art+"LightShaft.mat"),
            lamps.ToArray(),roads.Keys.ToArray(),ground,rain,overlay);
        rain.Configure(sun);
    }
}
