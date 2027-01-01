using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public static class MilitaryWaterEditor
{
    const string Art="Assets/Art/Battlefield/";

    [MenuItem("Tools/CreateMilitaryWater")]
    public static void ApplyActiveScene()
    {
        var scene=SceneManager.GetActiveScene();
        if(Apply(scene,true))
            EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
    }

    internal static Material Configure(Material material)
    {
        var shader=Shader.Find("Strategy/Military Water");
        if(!shader)throw new InvalidOperationException("Military water shader could not be loaded.");
        if(!material)throw new ArgumentNullException(nameof(material));
        if(material.shader!=shader)material.shader=shader;
        const int n=128;
        float ripple(float u,float v)
        {
            float f=MilitaryTerrainTextures.TileNoise(u,v,5,515);
            float a=Mathf.Sin((v*11f+u*2f+f*.8f)*Mathf.PI*2f);
            float b=Mathf.Sin((v*7f-u*3f)*Mathf.PI*2f);
            return .5f+.24f*a+.15f*b+.15f*(f-.5f);
        }
        var normal=MilitaryTerrainTextures.Normal("MilitaryWaterNormal",n,ripple,2.7f);
        var noise=MilitaryTerrainTextures.Texture("MilitaryWaterNoise",n,(x,y)=>
        {
            float u=(x+.5f)/n,v=(y+.5f)/n;
            float f=MilitaryTerrainTextures.TileNoise(u,v,8,63)*.7f+MilitaryTerrainTextures.TileNoise(u,v,23,39)*.3f;
            return new Color(f,f,f,1);
        });
        material.SetTexture("_WaterNormal",normal);
        material.SetTexture("_WaterNoise",noise);
        material.SetColor("_ShallowColor",new Color(.46f,.35f,.21f,.56f));
        material.SetColor("_DeepColor",new Color(.085f,.20f,.15f,.94f));
        material.SetColor("_FoamColor",new Color(.76f,.78f,.72f,.79f));
        material.SetFloat("_DepthFalloff",1.1f);
        material.SetFloat("_FoamWidth",.34f);
        material.SetFloat("_WaveStrength",.36f);
        material.SetFloat("_Roughness",.23f);
        material.renderQueue=-1;
        material.DisableKeyword("_EMISSION");
        EditorUtility.SetDirty(material);
        return material;
    }

    internal static bool Apply(Scene scene,bool createPreview=false)
    {
        MeshRenderer renderer=null;
        foreach(var root in scene.GetRootGameObjects())
        {
            foreach(var candidate in root.GetComponentsInChildren<MeshRenderer>(true))
                if(candidate.name=="WaterSurface" || candidate.name=="MilitaryWaterPreview")
                {renderer=candidate;break;}
            if(renderer)break;
        }
        if(!renderer && createPreview)
        {
            // Для попереднього перегляду не створюємо колайдер, який змінить навігацію.
            var water=new GameObject("MilitaryWaterPreview");
            SceneManager.MoveGameObjectToScene(water,scene);
            var mesh=BattlefieldMapsBuilder.GetOrMake(Art+"MilitaryWaterPreview.asset",()=>new Mesh());
            mesh.vertices=new[]{new Vector3(-5,0,-5),new Vector3(5,0,-5),new Vector3(-5,0,5),new Vector3(5,0,5)};
            mesh.uv=new[]{Vector2.zero,Vector2.right,Vector2.up,Vector2.one};
            mesh.triangles=new[]{0,2,1,1,2,3};mesh.RecalculateNormals();mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            water.AddComponent<MeshFilter>().sharedMesh=mesh;
            renderer=water.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=BattlefieldMapsBuilder.GetOrMake(Art+"MilitaryWaterPreview.mat",
                ()=>new Material(Shader.Find("Strategy/Military Water")));
            if(Selection.activeTransform)water.transform.position=Selection.activeTransform.position;
            else water.transform.position=Vector3.up*.1f;
        }
        if(!renderer)return false;
        Configure(renderer.sharedMaterial);
        renderer.shadowCastingMode=ShadowCastingMode.Off;
        foreach(var root in scene.GetRootGameObjects())
        foreach(var camera in root.GetComponentsInChildren<Camera>(true))
        {
            if(camera.CompareTag("MainCamera"))
            {
                var data=camera.GetUniversalAdditionalCameraData();
                if(!data.requiresDepthTexture)
                {
                    data.requiresDepthTexture=true;
                    EditorUtility.SetDirty(data);
                }
            }
        }
        return true;
    }
}
