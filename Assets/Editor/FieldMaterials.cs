using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using static UnityEngine.Mathf;
using static BattlefieldMapsBuilder;

internal static class FieldMaterials
{
    const string Folder="Assets/Art/Battlefield/";

    internal static void Prepare()
    {
        foreach(string id in new[]{"Aerosol","LightShaft"})
            GetOrMake(Folder+id+".mat",()=>new Material(Shader.Find("Strategy/"+id)));
        var enamel=AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Androids/Enamel.mat");
        var kit=AssetDatabase.LoadAssetAtPath<Material>(Folder+"Frontier.mat");
        const int n=512;
        var albedo=new Color32[n*n];var packed=new Color32[n*n];var bump=new Color32[n*n];
        var random=new System.Random(338);
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            int i=y*n+x;
            float patch=PerlinNoise(x*.032f,y*.032f);
            float grain=(float)random.NextDouble();
            float cut=SmoothStep(0,1,InverseLerp(.72f,.84f,PerlinNoise(.015f*x,.62f*y+.038f*x)));
            float pit=InverseLerp(.64f,.86f,PerlinNoise(x*.18f,y*.18f));
            float wear=Clamp01(cut+.55f*pit+.22f*grain);
            float tone=.76f+.22f*patch+.12f*grain-.24f*pit;
            albedo[i]=new Color(tone,tone*(1-.065f*wear),tone*(1-.16f*wear),1);
            packed[i]=new Color(.88f-.4f*wear,1-.45f*pit,.4f*cut,.37f+.31f*patch-.27f*wear);
            bump[i]=new Color(.5f+.18f*(grain-.5f),.5f+.25f*(pit-cut),1,1);
        }
        enamel.SetTexture("_Coating",Write("FieldPaint",n,n,albedo));
        enamel.SetTexture("_Relief",Write("FieldNormal",n,n,bump,true));
        enamel.SetTexture("_Finish",Write("FieldMask",n,n,packed,true));
        HQTextureSetup.ApplyMetal(enamel);
        EditorUtility.SetDirty(enamel);
        var lamps=new Color32[512*256];
        for(int y=64;y<128;y++)for(int x=192;x<256;x++)lamps[y*512+x]=new Color(1,.86f,.61f);
        kit.SetTexture("_EmissionMap",Write("FieldLights",512,256,lamps));
        kit.SetColor("_EmissionColor",new Color(4.5f,3.8f,2.9f));
        kit.globalIlluminationFlags=MaterialGlobalIlluminationFlags.RealtimeDirectEmission;
        kit.EnableKeyword("_EMISSION");
        HQTextureSetup.ApplyAtlas(kit,"Frontier");
        EditorUtility.SetDirty(kit);
    }

    internal static void Soil(Material material,string name,Color tint,int w,int h,HashSet<Vector2Int> roads,bool river=false)
    {
        const int n=768;
        var pixels=new Color32[n*n];
        var rng=new System.Random(52+w);
        for(int j=0;j<n;j++)for(int i=0;i<n;i++)
        {
            float x=w*((i+.5f)/n-.5f),z=h*((j+.5f)/n-.5f);
            float N(float f)=>PerlinNoise((x+187)*f,(z+305)*f);
            float noise=N(.062f)*.52f+N(.23f)*.28f+N(1.05f)*.2f;
            float grain=(float)rng.NextDouble();
            var cell=new Vector2Int(RoundToInt(x/12),RoundToInt(z/12));
            float edge=9;
            for(int a=-1;a<=1;a++)for(int b=-1;b<=1;b++)
            {
                var k=cell+new Vector2Int(a,b);
                if(!roads.Contains(k))continue;
                float dx=Max(0,Abs(x-k.x*12)-6),dz=Max(0,Abs(z-k.y*12)-6);
                edge=Min(edge,Sqrt(dx*dx+dz*dz));
            }
            var loam=new Color(.48f,.395f,.275f);
            var grass=Color.Lerp(tint*.94f,tint*1.35f,InverseLerp(.27f,.72f,noise));
            // Безперервна облямівка доріг у світових координатах, без швів між тайлами.
            float shoulder=1-SmoothStep(0,1,InverseLerp(.20f,3.35f,edge+(noise-.5f)*1.8f));
            float margin=Clamp01(.87f*shoulder+.13f*(1-SmoothStep(0,1,InverseLerp(.1f,1.15f,edge))));
            var c=Color.Lerp(grass,loam,Max(.78f*margin,InverseLerp(.39f,.18f,noise)));
            if(river)
            {
                float distance=BattlefieldMapsBuilder.RiverDistance(x,z);
                var gravel=Color.Lerp(new Color(.24f,.26f,.22f),new Color(.49f,.45f,.34f),InverseLerp(.2f,.75f,noise));
                c=Color.Lerp(c,gravel,1-SmoothStep(0,1,InverseLerp(5,7.5f,distance)));
            }
            c*= (.91f+.18f*grain)*(1-.19f*(1-SmoothStep(0,1,InverseLerp(.10f,1.4f,edge))));
            c.a=1;
            pixels[j*n+i]=c;
        }
        material.SetColor("_BaseColor",Color.white);
        material.SetTextureScale("_BaseMap",Vector2.one);
        material.SetTexture("_BaseMap",Write(name+"_Soil",n,n,pixels));
        material.SetFloat("_Smoothness",.12f);
        AntiTilingTerrainSetup.Configure(material);
        EditorUtility.SetDirty(material);
    }

    static Texture2D Write(string id,int w,int h,Color32[] pixels,bool linear=false)
    {
        string path=Folder+id+".png";
        var map=new Texture2D(w,h,TextureFormat.RGBA32,false,linear);
        map.SetPixels32(pixels);map.Apply();
        var bytes=map.EncodeToPNG();
        Object.DestroyImmediate(map);
        if(!File.Exists(path) || !System.MemoryExtensions.SequenceEqual<byte>(File.ReadAllBytes(path),bytes))
        {
            File.WriteAllBytes(path,bytes);
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var settings=(TextureImporter)AssetImporter.GetAtPath(path);
            settings.sRGBTexture=!linear;
            settings.npotScale=TextureImporterNPOTScale.None;
            settings.wrapMode=id.EndsWith("_Soil")?TextureWrapMode.Clamp:TextureWrapMode.Repeat;
            settings.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
