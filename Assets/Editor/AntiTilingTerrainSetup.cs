using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class MilitaryTerrainTextures
{
    const string Art = "Assets/Art/Battlefield/";

    // Змішуємо копії шуму зі зсувом на період, щоб краї збігалися до генерації mip-рівнів.
    internal static float TileNoise(float u,float v,float frequency,float seed)
    {
        float x=u-Mathf.Floor(u),y=v-Mathf.Floor(v);
        float a=Mathf.PerlinNoise(seed+x*frequency,seed*.37f+y*frequency);
        float b=Mathf.PerlinNoise(seed+(x-1)*frequency,seed*.37f+y*frequency);
        float c=Mathf.PerlinNoise(seed+x*frequency,seed*.37f+(y-1)*frequency);
        float d=Mathf.PerlinNoise(seed+(x-1)*frequency,seed*.37f+(y-1)*frequency);
        return Mathf.Lerp(Mathf.Lerp(a,b,Mathf.SmoothStep(0,1,x)),
            Mathf.Lerp(c,d,Mathf.SmoothStep(0,1,x)),Mathf.SmoothStep(0,1,y));
    }

    internal static Texture2D Texture(string id,int size,Func<int,int,Color> pixel)
    {
        string path=Art+id+".asset";
        var existing=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (existing) return existing;
        var texture=new Texture2D(size,size,TextureFormat.RGBA32,true,true)
        {
            name=id,wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear,anisoLevel=2
        };
        var colors=new Color32[size*size];
        for(int y=0;y<size;y++)for(int x=0;x<size;x++)colors[y*size+x]=pixel(x,y);
        texture.SetPixels32(colors);texture.Apply(true,false);
        AssetDatabase.CreateAsset(texture,path);
        return texture;
    }

    internal static float Grain(int x,int y,int size)
    {
        unchecked
        {
            uint a=(uint)(((x%size+size)%size)*73856093)^((uint)(((y%size+size)%size)*19349663));
            a^=a>>13;a*=1274126177u;
            return (a&0xffffu)/65535f;
        }
    }

    internal static Texture2D Normal(string id,int size,Func<float,float,float> height,float strength)
    {
        return Texture(id,size,(x,y)=>
        {
            float u=(x+.5f)/size,v=(y+.5f)/size,d=1f/size;
            float dx=(height(u+d,v)-height(u-d,v))*strength;
            float dy=(height(u,v+d)-height(u,v-d))*strength;
            var n=new Vector3(-dx,-dy,1).normalized;
            return new Color(n.x*.5f+.5f,n.y*.5f+.5f,n.z*.5f+.5f,1);
        });
    }
}

/// <summary>
/// Рельєф використовує редаговану сітку з метровим кроком.
/// Для відбитків воронок потрібно зберегти UV0 і базову текстуру карти.
/// </summary>
public static class AntiTilingTerrainSetup
{
    static Texture2D detail,normal,mask,macro;

    [MenuItem("Tools/ApplyAntiTilingTerrain")]
    public static void ApplyActiveScene()
    {
        int count=Apply(SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log($"[Terrain] Anti-tiling applied to {count} ground materials.");
    }

    internal static void Prepare()
    {
        const int n=128;
        if(!detail)
            detail=MilitaryTerrainTextures.Texture("MilitarySurfaceDetail",n,(x,y)=>
            {
                float u=(x+.5f)/n,v=(y+.5f)/n,g=MilitaryTerrainTextures.Grain(x,y,n);
                float f(float freq,float seed)=>MilitaryTerrainTextures.TileNoise(u,v,freq,seed);
                float grass=Mathf.Clamp01(.15f+f(23,7)*.48f+.28f*g+.15f*f(5,30));
                float soil=Mathf.Clamp01(.16f+.49f*f(13,77)+.33f*g);
                float stone=Mathf.Clamp01(.12f+.63f*f(7,91)+.30f*f(33,51)+.13f*g);
                return new Color(grass,soil,stone,f(17,43));
            });
        float height(float u,float v)=>MilitaryTerrainTextures.TileNoise(u,v,17,43)*.6f+
            MilitaryTerrainTextures.TileNoise(u,v,38,59)*.4f;
        if(!normal)normal=MilitaryTerrainTextures.Normal("MilitarySurfaceNormal",n,height,2.9f);
        if(!mask)
            mask=MilitaryTerrainTextures.Texture("MilitarySurfaceMask",n,(x,y)=>
            {
                float u=(x+.5f)/n,v=(y+.5f)/n,h=height(u,v);
                return new Color(Mathf.Lerp(.52f,1f,h),Mathf.Lerp(.38f,.82f,MilitaryTerrainTextures.TileNoise(u,v,11,11)),0,1);
            });
        if(!macro)
            macro=MilitaryTerrainTextures.Texture("MilitaryMacroVariation",n,(x,y)=>
            {
                float u=(x+.5f)/n,v=(y+.5f)/n;
                return new Color(MilitaryTerrainTextures.TileNoise(u,v,3,13)*.72f+
                    MilitaryTerrainTextures.TileNoise(u,v,8,41)*.28f,
                    MilitaryTerrainTextures.TileNoise(u,v,5,89),.5f,1);
            });
    }

    internal static void Configure(Material ground)
    {
        if(!ground)return;
        Prepare();
        var shader=Shader.Find("Strategy/Military Ground");
        if(!shader)throw new InvalidOperationException("Military ground shader could not be loaded.");
        Texture map=ground.HasProperty("_BaseMap")?ground.GetTexture("_BaseMap"):null;
        Color tint=ground.HasProperty("_BaseColor")?ground.GetColor("_BaseColor"):Color.white;
        if(ground.shader!=shader)ground.shader=shader;
        if(map)ground.SetTexture("_BaseMap",map);
        ground.SetColor("_BaseColor",tint);
        ground.SetTextureScale("_BaseMap",Vector2.one);
        ground.SetTextureOffset("_BaseMap",Vector2.zero);
        ground.SetTexture("_SurfaceDetail",detail);
        ground.SetTexture("_SurfaceNormal",normal);
        ground.SetTexture("_SurfaceMask",mask);
        ground.SetTexture("_MacroNoise",macro);
        ground.SetFloat("_DetailScale",1.25f);
        ground.SetFloat("_DetailAmount",.48f);
        ground.SetFloat("_MacroAmount",.19f);
        ground.SetFloat("_NormalStrength",.42f);
        ground.SetFloat("_Smoothness",.12f);
        ground.SetFloat("_RockSlope",30f);
        ground.SetFloat("_WetHeight",.05f);
        HQTextureSetup.TryApplyGround(ground);
        ground.renderQueue=-1;
        EditorUtility.SetDirty(ground);
    }

    internal static int Apply(Scene scene)
    {
        GameObject plane=null;
        foreach(var target in scene.GetRootGameObjects())
        {
            var mesh=target.GetComponent<MeshFilter>();
            if(target.name=="Plane" && mesh && mesh.sharedMesh){plane=target;break;}
        }
        if(!plane || !plane.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.sharedMaterial)
        {
            Debug.LogWarning("[Terrain] Active scene has no Strategy mesh ground named Plane.");
            return 0;
        }
        Configure(renderer.sharedMaterial);
        return 1; // Схили використовують той самий матеріал.
    }
}
