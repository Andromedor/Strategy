using System;
using System.Collections.Generic;
using System.Linq;
using Strategy.Buildings;
using Strategy.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

public static partial class BattlefieldMapsBuilder
{
    const string MicroRoot="BattlefieldVisualDetails";
    const string ShoulderRoot="BattlefieldRoadShoulders";

    [MenuItem("Tools/ApplyMilitaryTerrainToAllMaps")]
    public static void ApplyMilitaryTerrain()
    {
        if(!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
        var previous=EditorSceneManager.GetSceneManagerSetup();
        try
        {
            foreach(var spec in Specs)
            {
                var scene=EditorSceneManager.OpenScene(spec.Path);
                ApplyTerrainVisuals(spec,scene,true);
                EditorSceneManager.MarkSceneDirty(scene);
                if(!EditorSceneManager.SaveScene(scene))throw new InvalidOperationException("Failed to save "+spec.Scene);
            }
            AssetDatabase.SaveAssets();
        }
        finally
        {
            if(previous.Length!=0 && previous.All(entry=>!string.IsNullOrEmpty(entry.path)))
                EditorSceneManager.RestoreSceneManagerSetup(previous);
        }
    }

    [MenuItem("Tools/ScatterMilitaryDetails")]
    public static void ScatterMilitaryDetails()
    {
        var scene=SceneManager.GetActiveScene();
        var spec=Specs.FirstOrDefault(x=>x.Path==scene.path);
        if(spec==null){Debug.LogWarning("[Terrain] Open one of the generated battlefield maps first.");return;}
        ApplyTerrainVisuals(spec,scene,false);
        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
    }

    static void ApplyTerrainVisuals(Spec spec,Scene scene,bool repaint)
    {
        var map=scene.GetRootGameObjects().FirstOrDefault(g=>g.name=="BattlefieldGenerated");
        var plane=scene.GetRootGameObjects().FirstOrDefault(g=>g.name=="Plane");
        if(!map || !plane || !plane.TryGetComponent<MeshCollider>(out var ground) ||
            !plane.TryGetComponent<MeshRenderer>(out var renderer))
            throw new InvalidOperationException("Missing generated terrain in "+spec.Scene);
        var originalMesh=ground.sharedMesh;
        int originalVertexCount=originalMesh.vertexCount;
        var roads=map.transform.Cast<Transform>()
            .Where(t=>t.name.StartsWith("Road",StringComparison.Ordinal))
            .GroupBy(t=>Grid(t.position)).ToDictionary(group=>group.Key,group=>group.First());
        if(repaint)
            FieldMaterials.Soil(renderer.sharedMaterial,spec.Scene,spec.Ground,(int)spec.Width,(int)spec.Depth,
                roads.Keys.ToHashSet(),HasRiver(spec));
        AntiTilingTerrainSetup.Configure(renderer.sharedMaterial);
        if(HasRiver(spec) && !MilitaryWaterEditor.Apply(scene))
            throw new InvalidOperationException("Missing existing river surface; no new geometry created.");
        Physics.SyncTransforms();

        var footprint=new List<Rect>();
        foreach(Transform child in map.transform)
        {
            if(child.name=="RiverLandscape")continue;
            if(child.GetComponent<PlayerStartPoint>())
                footprint.Add(Area(child.position,19,19));
            else if(child.GetComponent<Outpost>())
                footprint.Add(Area(child.position+Vector3.back*11,13.25f,14.25f));
            else footprint.Add(Pad(Footprint(child.gameObject),1.2f));
        }
        // Відокремлені зони поселень і додаткових доріг не змінюємо, лише резервуємо їх.
        foreach(var root in scene.GetRootGameObjects())
            if(root.name.StartsWith("Settlement_Zone_",StringComparison.Ordinal) ||
                root.name=="RoadNetwork_Generated")
                foreach(Transform child in root.transform)
                    footprint.Add(Pad(Footprint(child.gameObject),1.4f));

        int budget=Mathf.Clamp(Mathf.RoundToInt(spec.Width*spec.Depth/420f),45,280);
        var soft=BuildRoadShoulders(spec,roads,ground);
        var details=BuildMicroDetails(spec,ground,footprint,budget,out int placed);
        SetVisualMesh(scene,MicroRoot,Art+spec.Scene+"_MilitaryDetail.asset",details,"Strategy/Military Micro Detail","MilitaryMicroDetails.mat");
        SetVisualMesh(scene,ShoulderRoot,Art+spec.Scene+"_RoadShoulders.asset",soft,"Strategy/Road Shoulder","RoadShoulders.mat");
        if(ground.sharedMesh!=originalMesh || renderer.GetComponent<MeshFilter>().sharedMesh!=originalMesh ||
            ground.sharedMesh.vertexCount!=originalVertexCount ||
            renderer.sharedMaterial.GetTexture("_BaseMap")==null)
            throw new InvalidOperationException("Military visual setup changed the terrain geometry or lost the map/crater texture.");
        foreach(var rootObject in scene.GetRootGameObjects().Where(g=>g.name==MicroRoot || g.name==ShoulderRoot))
            if(rootObject.GetComponentInChildren<Collider>(true))
                throw new InvalidOperationException("Visual terrain objects must not contain colliders.");
        Debug.Log($"[MilitaryTerrain] {spec.Scene}: details={placed}/{budget}, shoulderVertices={soft.vertices.Count}, geometry and NavMesh unchanged.");
    }

    static bool SampleGround(MeshCollider ground,Vector2 xz,out RaycastHit hit)
    {
        var box=ground.bounds;
        if(xz.x<box.min.x || xz.x>box.max.x || xz.y<box.min.z || xz.y>box.max.z)
        {hit=default;return false;}
        // Окремий запит до MeshCollider не зачіпає будівлі, декор і мостове полотно.
        var ray=new Ray(new Vector3(xz.x,box.max.y+5,xz.y),Vector3.down);
        return ground.Raycast(ray,out hit,box.size.y+10);
    }

    sealed class VisualGeometry
    {
        internal readonly List<Vector3> vertices=new();
        internal readonly List<Color32> colors=new();
        internal readonly List<int> triangles=new();

        internal int Vertex(Vector3 point,Color color)
        {int index=vertices.Count;vertices.Add(point);colors.Add(color);return index;}

        internal void Triangle(int a,int b,int c)
        {triangles.Add(a);triangles.Add(b);triangles.Add(c);}

        internal void Face(Vector3 a,Vector3 b,Vector3 c,Color color)
        {Triangle(Vertex(a,color),Vertex(b,color),Vertex(c,color));}

        internal void Write(Mesh mesh)
        {
            mesh.Clear();
            mesh.indexFormat=vertices.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16;
            mesh.SetVertices(vertices);mesh.SetColors(colors);mesh.SetTriangles(triangles,0);
            // DepthOnly/DepthNormals використовують стандартний формат вершин URP.
            mesh.SetUVs(0,Enumerable.Repeat(Vector2.zero,vertices.Count).ToList());
            mesh.RecalculateNormals();mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
        }
    }

    static VisualGeometry BuildRoadShoulders(Spec spec,Dictionary<Vector2Int,Transform> roads,MeshCollider ground)
    {
        var geometry=new VisualGeometry();
        Color dust=new Color(.32f,.27f,.19f,1);
        foreach(var pair in roads.OrderBy(item=>item.Key.x).ThenBy(item=>item.Key.y))
        {
            Vector2Int key=pair.Key;
            Vector3 center=pair.Value.position;
            foreach(var direction in Directions)
            {
                if(roads.ContainsKey(key+direction))continue; // відкриті стики не перекриваємо
                Vector3 outward=new(direction.x,0,direction.y);
                if(pair.Value.name.StartsWith("RoadExit",StringComparison.Ordinal) &&
                    pair.Value.Find("BoundaryExtension") && Vector3.Dot(outward,-pair.Value.forward)>.99f)
                    continue;
                Vector3 tangent=new(-outward.z,0,outward.x);
                // Смуга пилу вздовж узбіччя повторює колайдер землі й не змінює дорогу.
                for(int segment=0;segment<12;segment++)
                {
                    Vector3 a=center+outward*6f+tangent*(segment-6f);
                    Vector3 b=a+tangent;
                    if(!Row(a,out var rowA) || !Row(b,out var rowB))continue;
                    for(int band=0;band<2;band++)
                    {
                        int i0=geometry.Vertex(rowA[band],new Color(dust.r,dust.g,dust.b,band==0?.37f:.86f));
                        int i1=geometry.Vertex(rowB[band],new Color(dust.r,dust.g,dust.b,band==0?.37f:.86f));
                        int i2=geometry.Vertex(rowA[band+1],new Color(dust.r,dust.g,dust.b,band==0?.86f:0));
                        int i3=geometry.Vertex(rowB[band+1],new Color(dust.r,dust.g,dust.b,band==0?.86f:0));
                        geometry.Triangle(i0,i2,i1);geometry.Triangle(i1,i2,i3);
                    }
                }
                bool Row(Vector3 p,out Vector3[] row)
                {
                    row=new Vector3[3];
                    float[] offsets={-.20f,.10f,1.32f};
                    for(int j=0;j<offsets.Length;j++)
                    {
                        Vector3 v=p+outward*offsets[j];
                        if(HasRiver(spec) && RiverDistance(v.x,v.z)<6.8f)return false;
                        if(!SampleGround(ground,new Vector2(v.x,v.z),out var h) || h.point.y<-.05f)return false;
                        row[j]=h.point+Vector3.up*(j==0?.048f:.027f);
                    }
                    return true;
                }
            }
        }
        return geometry;
    }

    static VisualGeometry BuildMicroDetails(Spec spec,MeshCollider ground,List<Rect> reserved,int budget,out int placed)
    {
        var geo=new VisualGeometry();
        var accepted=new List<Vector2>();
        var random=new System.Random(40281+spec.Players*97);
        placed=0;
        float R()=> (float)random.NextDouble();
        for(int attempt=0;attempt<budget*20 && placed<budget;attempt++)
        {
            float x=(R()-.5f)*(spec.Width-8),z=(R()-.5f)*(spec.Depth-8);
            var p=new Vector2(x,z);
            if(reserved.Any(area=>area.Contains(p)) || accepted.Any(a=>(a-p).sqrMagnitude<7.6f) ||
                (HasRiver(spec) && RiverDistance(x,z)<8.5f))continue;
            if(!SampleGround(ground,p,out var hit) || hit.point.y<-.04f ||
                Vector3.Dot(hit.normal,Vector3.up)<Mathf.Cos(30*Mathf.Deg2Rad))continue;
            accepted.Add(p);placed++;
            var rotation=Quaternion.FromToRotation(Vector3.up,hit.normal)*Quaternion.Euler(0,R()*360f,0);
            float scale=Mathf.Lerp(.76f,1.25f,R());
            Vector3 origin=hit.point+hit.normal*.018f;
            Vector3 W(Vector3 local)=>origin+rotation*(local*scale);
            int kind=random.Next(10);
            if(kind<4) // каміння та осипи
            {
                Rock(new Vector3(-.27f,0,.12f),.31f,.18f,new Color(.41f,.40f,.35f));
                Rock(new Vector3(.19f,0,-.09f),.20f,.13f,new Color(.53f,.49f,.40f));
                Rock(new Vector3(.23f,0,.20f),.12f,.08f,new Color(.36f,.34f,.30f));
            }
            else if(kind<7) // сухі кущі без дорогих billboards і колайдерів
            {
                for(int blade=0;blade<7;blade++)
                {
                    float angle=R()*Mathf.PI*2f;
                    Vector3 direction=new(Mathf.Cos(angle),0,Mathf.Sin(angle));
                    var tangent=Vector3.Cross(Vector3.up,direction)*Mathf.Lerp(.025f,.044f,R());
                    var a=direction*Mathf.Lerp(.06f,.14f,R());
                    var tip=a+direction*Mathf.Lerp(.13f,.30f,R())+Vector3.up*Mathf.Lerp(.16f,.42f,R());
                    var middle=Vector3.Lerp(a,tip,.55f);
                    Color stem=Color.Lerp(new Color(.36f,.31f,.16f),new Color(.63f,.54f,.30f),R());
                    geo.Face(W(a-tangent),W(a+tangent),W(middle+tangent*.6f),stem);
                    geo.Face(W(a-tangent),W(middle+tangent*.6f),W(middle-tangent*.6f),stem);
                    geo.Face(W(middle-tangent*.6f),W(middle+tangent*.6f),W(tip),stem);
                }
            }
            else if(kind<9) // бетонний дрібний щебінь
            {
                Rock(new Vector3(-.19f,0,.11f),.26f,.12f,new Color(.58f,.57f,.52f));
                Rock(new Vector3(.18f,0,-.14f),.20f,.16f,new Color(.46f,.47f,.43f));
            }
            else // маленька стара пляма удару, не імітація ігрової воронки-укриття
            {
                const int slices=10;
                int pivot=geo.Vertex(W(Vector3.up*.008f),new Color(.24f,.21f,.18f));
                var rim=new int[slices];
                for(int i=0;i<slices;i++)
                {
                    float a=i*Mathf.PI*2/slices,r=Mathf.Lerp(.28f,.44f,R());
                    rim[i]=geo.Vertex(W(new Vector3(Mathf.Cos(a)*r,.014f,Mathf.Sin(a)*r)),new Color(.31f,.27f,.20f));
                }
                for(int i=0;i<slices;i++)geo.Triangle(pivot,rim[(i+1)%slices],rim[i]);
            }

            void Rock(Vector3 at,float radius,float height,Color tint)
            {
                const int sides=5;
                var low=new Vector3[sides];var high=new Vector3[sides];
                for(int i=0;i<sides;i++)
                {
                    float theta=i*Mathf.PI*2/sides;
                    float r=radius*Mathf.Lerp(.8f,1.15f,R());
                    Vector3 d=new(Mathf.Cos(theta)*r,0,Mathf.Sin(theta)*r);
                    low[i]=W(at+d);
                    high[i]=W(at+d*.57f+Vector3.up*(height*Mathf.Lerp(.78f,1.15f,R())));
                }
                var peak=W(at+Vector3.up*height*.94f);
                for(int i=0;i<sides;i++)
                {
                    int j=(i+1)%sides;
                    Color c=tint*Mathf.Lerp(.82f,1.16f,R());c.a=1;
                    geo.Face(low[i],high[i],low[j],c);
                    geo.Face(low[j],high[i],high[j],c);
                    geo.Face(high[i],peak,high[j],tint);
                }
            }
        }
        return geo;
    }

    static void SetVisualMesh(Scene scene,string objectName,string asset,VisualGeometry geometry,string shaderName,string materialName)
    {
        var model=scene.GetRootGameObjects().FirstOrDefault(g=>g.name==objectName);
        if(!model)
        {
            model=new GameObject(objectName);
            SceneManager.MoveGameObjectToScene(model,scene);
        }
        model.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
        model.transform.localScale=Vector3.one;
        var filter=model.GetComponent<MeshFilter>(); if(!filter) filter=model.AddComponent<MeshFilter>();
        var renderer=model.GetComponent<MeshRenderer>(); if(!renderer) renderer=model.AddComponent<MeshRenderer>();
        var mesh=GetOrMake(asset,()=>new Mesh());
        geometry.Write(mesh);filter.sharedMesh=mesh;
        var shader=Shader.Find(shaderName);
        if(!shader)throw new InvalidOperationException("Missing "+shaderName);
        var material=GetOrMake(Art+materialName,()=>new Material(shader));
        if(material.shader!=shader)material.shader=shader;
        renderer.sharedMaterial=material;
        renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=true;
        renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
        EditorUtility.SetDirty(material);
    }
}
