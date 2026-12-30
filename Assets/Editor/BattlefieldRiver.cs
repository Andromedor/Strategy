using System;
using System.Collections.Generic;
using System.Linq;
using Strategy.Buildings;
using Strategy.Core;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

public static partial class BattlefieldMapsBuilder
{
    static bool HasRiver(Spec s)=>s.Id=="iron_basin";
    static float RiverCenter(float z)=>19f+.8f*Mathf.Sin(z*.057f)+.28f*Mathf.Sin(z*.133f);
    internal static float RiverDistance(float x,float z)=>Mathf.Abs(x-RiverCenter(z));

    [MenuItem("Strategy/Battlefield/Refresh roads and river")]
    public static void RefreshRoadsAndRiver()
    {
        BattlefieldDecorKitBuilder.BuildAll();
        FieldMaterials.Prepare();
        foreach(var spec in Specs)
        {
            var scene=EditorSceneManager.OpenScene(spec.Path);
            var root=GameObject.Find("BattlefieldGenerated").transform;
            var starts=Object.FindObjectsByType<PlayerStartPoint>(FindObjectsInactive.Include)
                .OrderBy(p=>p.SlotIndex).Select(p=>p.transform.position).ToList();
            var flags=Object.FindObjectsByType<Outpost>(FindObjectsInactive.Include)
                .Select(p=>p.transform.position).ToList();
            var marks=new List<Vector3>();
            if(HasRiver(spec))
            {
                // Reserve the channel before placing the symmetric decor. Keep starts and relay objects untouched.
                foreach(var t in root.Cast<Transform>().ToArray())
                    if(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject)?.StartsWith(Kit,StringComparison.Ordinal)==true ||
                       t.name.StartsWith("Ridge_",StringComparison.Ordinal) || t.name=="RiverLandscape")
                        Object.DestroyImmediate(t.gameObject);
                Populate(spec,root,starts,flags,marks);
            }
            else
            {
                DressField(spec,root,starts,flags);
                marks=root.Cast<Transform>().Where(t=>!t.name.StartsWith("Road") && !t.GetComponent<Outpost>()
                    && !t.GetComponent<PlayerStartPoint>()).Select(t=>t.position).ToList();
            }
            Physics.SyncTransforms();
            BakeNavMesh(spec);
            SaveMap(scene);
            CreatePreview(spec,starts,flags,marks);
        }
        AssetDatabase.SaveAssets();
        CheckLandscapes();
    }

    static Material RiverMaterial(string id,Color color,float roughness)
    {
        var material=GetOrMake(Art+id+".mat",()=>new Material(Shader.Find("Universal Render Pipeline/Lit")));
        material.SetColor("_BaseColor",color);
        material.SetFloat("_Smoothness",roughness);
        EditorUtility.SetDirty(material);
        return material;
    }

    static void BuildRiver(Spec s,Transform root,Dictionary<Vector2Int,Transform> roads)
    {
        var river=new GameObject("RiverLandscape");
        river.transform.SetParent(root,false);
        var parent=river.transform;
        int ground=LayerMask.NameToLayer("Ground");
        var water=RiverMaterial("IronBasin_Water",new Color(.25f,.46f,.51f),.82f);
        var concrete=RiverMaterial("BridgeConcrete",new Color(.39f,.40f,.39f),.22f);
        var steel=RiverMaterial("BridgeSteel",new Color(.22f,.26f,.28f),.45f);

        // Procedural water texture: long, soft ripples, low contrast, no costly transparency.
        const int textureSize=128;
        var ripples=GetOrMake(Art+"IronBasin_WaterRipples.asset",()=>new Texture2D(textureSize,textureSize,TextureFormat.RGBA32,false,true));
        var colors=new Color32[textureSize*textureSize];
        for(int j=0;j<textureSize;j++)for(int i=0;i<textureSize;i++)
        {
            float u=i/(float)textureSize,v=j/(float)textureSize;
            float a=.5f+.5f*Mathf.Sin((v*13+Mathf.Sin(u*6.283f))*6.283f);
            float b=.5f+.5f*Mathf.Sin((v*7-u*2)*6.283f);
            float shade=.75f+.18f*a+.07f*b;
            colors[j*textureSize+i]=new Color(shade,shade,shade,1);
        }
        ripples.SetPixels32(colors);ripples.wrapMode=TextureWrapMode.Repeat;ripples.Apply();
        EditorUtility.SetDirty(ripples);
        water.SetTexture("_BaseMap",ripples);
        var vertices=new List<Vector3>();var uv=new List<Vector2>();var triangles=new List<int>();
        for(int i=0;i<=(int)s.Depth;i++)
        {
            float z=i-s.Depth*.5f;
            float center=RiverCenter(z);
            vertices.Add(new Vector3(center-5.6f,-.94f,z));
            vertices.Add(new Vector3(center+5.6f,-.94f,z));
            uv.Add(new Vector2(0,i*.08f));uv.Add(new Vector2(1,i*.08f));
            if(i==0)continue;
            int a=2*i-2;
            triangles.AddRange(new[]{a,a+2,a+1,a+1,a+2,a+3});
        }
        var mesh=GetOrMake(Art+"IronBasin_River.asset",()=>new Mesh());
        mesh.Clear();mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);
        mesh.RecalculateNormals();mesh.RecalculateTangents();EditorUtility.SetDirty(mesh);
        var surface=new GameObject("WaterSurface");
        surface.transform.SetParent(parent,false);
        surface.AddComponent<MeshFilter>().sharedMesh=mesh;
        surface.AddComponent<MeshRenderer>().sharedMaterial=water;

        var crossingRows=roads.Keys.Where(k=>k.x==1&&roads.ContainsKey(k+Vector2Int.right))
            .Select(k=>k.y*12f).OrderBy(z=>z).ToArray();
        if(crossingRows.Length!=3)throw new InvalidOperationException("Iron Basin needs three bridge crossings.");
        // Nonwalkable channel between bridges; road decks are separately baked ground geometry.
        float cursor=-s.Depth*.5f;
        for(int i=0;i<=crossingRows.Length;i++)
        {
            float end=i<crossingRows.Length?crossingRows[i]-6.05f:s.Depth*.5f;
            if(end>cursor)
            {
                var blocker=new GameObject("DeepWater_"+i){layer=ground};
                blocker.transform.SetParent(parent,false);
                blocker.transform.localPosition=new Vector3(19,-1,(end+cursor)*.5f);
                var volume=blocker.AddComponent<NavMeshModifierVolume>();
                volume.area=NavMesh.GetAreaFromName("Not Walkable");volume.size=new Vector3(11,6,end-cursor);
            }
            if(i<crossingRows.Length)cursor=crossingRows[i]+6.05f;
        }
        for(int i=0;i<crossingRows.Length;i++)
        {
            float z=crossingRows[i];
            var bridge=new GameObject("Bridge_"+(i+1));
            bridge.transform.SetParent(parent,false);
            bridge.transform.localPosition=new Vector3(19,0,z);
            Box(bridge.transform,"Deck",new Vector3(0,-.27f,0),new Vector3(17.6f,.54f,12),concrete,true);
            foreach(int side in new[]{-1,1})
            {
                Box(bridge.transform,"Abutment",new Vector3(side*6.5f,-1.2f,0),new Vector3(1.1f,2,11.7f),concrete,false);
                Box(bridge.transform,"Pier",new Vector3(side*2.5f,-1.75f,0),new Vector3(.75f,2,6),concrete,false);
                Box(bridge.transform,"Rail",new Vector3(0,.78f,side*5.63f),new Vector3(15.2f,.17f,.18f),steel,false);
                for(int x=-7;x<=7;x+=2)
                    Box(bridge.transform,"RailPost",new Vector3(x,.39f,side*5.63f),new Vector3(.16f,.78f,.16f),steel,false);
            }
        }

        void Box(Transform holder,string name,Vector3 position,Vector3 size,Material material,bool walkable)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name=name;go.transform.SetParent(holder,false);
            go.transform.localPosition=position;go.transform.localScale=size;
            go.GetComponent<MeshRenderer>().sharedMaterial=material;
            if(walkable)go.layer=ground;
            else Object.DestroyImmediate(go.GetComponent<Collider>());
        }
    }

    static void CheckRiver(Transform root,List<string> errors)
    {
        var river=root.Find("RiverLandscape");
        if(!river){errors.Add("Iron Basin missing river");return;}
        var bridges=river.Cast<Transform>().Where(t=>t.name.StartsWith("Bridge_")).ToArray();
        if(bridges.Length!=3)errors.Add("Iron Basin bridge count "+bridges.Length);
        foreach(var bridge in bridges)
        {
            Vector3 a=bridge.position+Vector3.left*10,b=bridge.position+Vector3.right*10;
            var path=new NavMeshPath();
            if(!NavMesh.SamplePosition(a,out var left,1.5f,NavMesh.AllAreas) ||
               !NavMesh.SamplePosition(b,out var right,1.5f,NavMesh.AllAreas) ||
               !NavMesh.CalculatePath(left.position,right.position,NavMesh.AllAreas,path) ||
               path.status!=NavMeshPathStatus.PathComplete ||
               !NavMesh.SamplePosition(bridge.position,out _,1,NavMesh.AllAreas))
                errors.Add("Iron Basin bridge not traversable "+bridge.name);
        }
        foreach(float z in new[]{-70f,-18f,42f})
            if(NavMesh.SamplePosition(new Vector3(RiverCenter(z),-2.1f,z),out _,1.2f,NavMesh.AllAreas))
                errors.Add("Iron Basin deep river is walkable at "+z);
    }
}
