using UnityEditor;
using UnityEngine;
using System;

/// <summary>CC0 фотофактури для наявних матеріалів, без зміни UV, міток фракцій чи мешів.</summary>
public static class HQTextureSetup
{
    const string Folder = "Assets/Art/Battlefield/HQTextures/";
    static readonly string[] Names = { "GroundDetail", "GroundNormal", "GroundMask", "GroundColorAtlas", "MetalCoating", "MetalNormal", "MetalMask", "FrontierAlbedo", "FrontierMask", "FrontierNormal", "SettlementAlbedo", "SettlementMask", "SettlementNormal" };

    [MenuItem("Tools/ApplyHQTextures")]
    public static void Apply()
    {
        foreach (var name in Names) ConfigureImport(name);
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[]{"Assets/Art/Battlefield"}))
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (mat && mat.shader && mat.shader.name == "Strategy/Military Ground") AntiTilingTerrainSetup.Configure(mat);
        }
        ApplyMetal(AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Androids/Enamel.mat"));
        ApplyAtlas(AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Battlefield/Frontier.mat"), "Frontier");
        ApplyAtlas(AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Battlefield/Settlement/Settlement.mat"), "Settlement");
        AssetDatabase.SaveAssets();
        Debug.Log("STRATEGY_HQ_TEXTURES_OK: 13 CC0-derived PBR textures, 4 ground materials, shared prop/vehicle atlases; 4K surface atlases; Android ASTC 1024; anisotropic 8–16.");
    }

    static string Path(string name) => Folder+name+".png";
    static Texture2D Load(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>(Path(name));

    static void ConfigureImport(string name)
    {
        var importer=AssetImporter.GetAtPath(Path(name)) as TextureImporter;
        if (!importer) throw new InvalidOperationException("Missing HQ texture: "+name);
        bool normal=name=="FrontierNormal"||name=="SettlementNormal";
        bool atlas=name.StartsWith("Frontier",StringComparison.Ordinal)||name.StartsWith("Settlement",StringComparison.Ordinal)||name=="GroundColorAtlas";
        importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
        importer.sRGBTexture=name.EndsWith("Albedo",StringComparison.Ordinal)||name=="GroundColorAtlas";
        importer.mipmapEnabled=true;
        importer.isReadable=false;
        importer.alphaSource=name.EndsWith("Mask",StringComparison.Ordinal)&&name!="GroundMask"||name=="GroundDetail"?TextureImporterAlphaSource.FromInput:TextureImporterAlphaSource.None;
        importer.wrapMode=atlas?TextureWrapMode.Clamp:TextureWrapMode.Repeat;
        importer.filterMode=FilterMode.Trilinear;
        importer.anisoLevel=name.StartsWith("Metal",StringComparison.Ordinal)?8:16;
        importer.maxTextureSize=atlas?4096:2048;
        importer.textureCompression=TextureImporterCompression.CompressedHQ;
        importer.compressionQuality=90;
        var android=importer.GetPlatformTextureSettings("Android");
        android.overridden=true; android.maxTextureSize=1024; android.format=TextureImporterFormat.ASTC_6x6; android.compressionQuality=80;
        importer.SetPlatformTextureSettings(android);
        importer.SaveAndReimport();
    }

    internal static bool TryApplyGround(Material mat)
    {
        var d=Load("GroundDetail");var n=Load("GroundNormal");var m=Load("GroundMask");
        if (!mat||!d||!n||!m) return false;
        mat.SetTexture("_SurfaceDetail",d);mat.SetTexture("_SurfaceNormal",n);mat.SetTexture("_SurfaceMask",m);
        var photo=Load("GroundColorAtlas"); if(photo && mat.HasProperty("_GroundColorAtlas")){mat.SetTexture("_GroundColorAtlas",photo);mat.SetFloat("_PhotoDetail",.72f);}
        mat.SetFloat("_DetailScale",.6f);mat.SetFloat("_DetailAmount",.82f);mat.SetFloat("_NormalStrength",.6f);
        EditorUtility.SetDirty(mat);return true;
    }

    internal static bool ApplyMetal(Material mat)
    {
        var d=Load("MetalCoating");var n=Load("MetalNormal");var m=Load("MetalMask");
        if(!mat||!d||!n||!m)return false;
        mat.SetTexture("_Coating",d);mat.SetTexture("_Relief",n);mat.SetTexture("_Finish",m);
        EditorUtility.SetDirty(mat);return true;
    }

    internal static void ApplyAtlas(Material mat,string atlas)
    {
        var d=Load(atlas+"Albedo");var n=Load(atlas+"Normal");var m=Load(atlas+"Mask");
        if(!mat||!d||!n||!m)return;
        mat.SetTexture("_BaseMap",d);mat.SetTexture("_MetallicGlossMap",m);mat.SetTexture("_BumpMap",n);
        mat.SetFloat("_BumpScale",.65f);mat.EnableKeyword("_NORMALMAP");mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        // Existing glass/lamp trim and _EmissionMap remain intact.
        EditorUtility.SetDirty(mat);
    }
}
