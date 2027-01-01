using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Strategy.Editor
{
    internal static class FieldMarkSetup
    {
        private const string Folder = "Assets/Resources/FieldMarks";
        private const string DecalShader = "Packages/com.unity.render-pipelines.universal/Shaders/Decal.shadergraph";

        [MenuItem("Tools/GenerateCraterDecal")]
        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder("Assets/Resources", "FieldMarks");
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(DecalShader);
            if (!shader) shader = Shader.Find("Shader Graphs/Decal");
            if (!shader) throw new System.InvalidOperationException("URP Decal shader missing");
            foreach (string kind in new[] { "Crater", "Track", "Wheel" })
                CreateMark(kind, shader);
            ConfigureRenderer("Assets/Settings/PC_Renderer.asset", true);
            ConfigureRenderer("Assets/Settings/Mobile_Renderer.asset", false);
            AssetDatabase.SaveAssets();
            Debug.Log("STRATEGY_FIELD_MARKS_OK");
        }

        [MenuItem("Tools/Strategy/Decals/PC Compatibility (Screen Space)")]
        public static void UsePcScreenSpace()
        {
            ConfigureRenderer("Assets/Settings/PC_Renderer.asset", false);
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Tools/Strategy/Decals/PC High Quality (DBuffer)")]
        public static void UsePcDBuffer()
        {
            ConfigureRenderer("Assets/Settings/PC_Renderer.asset", true);
            AssetDatabase.SaveAssets();
        }

        private static void ConfigureRenderer(string path, bool highQuality)
        {
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
            if (!renderer) throw new System.InvalidOperationException("Renderer missing: " + path);
            var feature = renderer.rendererFeatures.OfType<DecalRendererFeature>().FirstOrDefault();
            if (!feature)
            {
                feature = ScriptableObject.CreateInstance<DecalRendererFeature>();
                feature.name = "Battlefield surface decals";
                AssetDatabase.AddObjectToAsset(feature, renderer);
                renderer.rendererFeatures.Add(feature);
            }
            var featureData = new SerializedObject(feature);
            void SetInt(string relative, int value)
            {
                var property = featureData.FindProperty("m_Settings." + relative);
                if (property == null) throw new System.InvalidOperationException("Missing URP decal property " + relative);
                if (property.propertyType == SerializedPropertyType.Enum) property.enumValueIndex = value; else property.intValue = value;
            }
            SetInt("technique", highQuality ? 1 : 2); // DBuffer for PC quality; Screen Space for mobile or compatibility.
            SetInt("dBufferSettings.surfaceData", 1); // Albedo + Normal.
            SetInt("screenSpaceSettings.normalBlend", 0);
            featureData.FindProperty("m_Settings.maxDrawDistance").floatValue = Strategy.Presentation.CraterPoolManager.DrawDistance;
            featureData.FindProperty("m_Settings.decalLayers").boolValue = true;
            featureData.ApplyModifiedPropertiesWithoutUndo();
            feature.SetActive(true);
            feature.Create();
            EditorUtility.SetDirty(feature);

            // URP зберігає локальні GUID підресурсів для відновлення зв'язків RendererData.
            var rendererData = new SerializedObject(renderer);
            var map = rendererData.FindProperty("m_RendererFeatureMap");
            map.arraySize = renderer.rendererFeatures.Count;
            for (int i = 0; i < renderer.rendererFeatures.Count; i++)
            {
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(renderer.rendererFeatures[i], out string _, out long localId);
                map.GetArrayElementAtIndex(i).longValue = localId;
            }
            rendererData.ApplyModifiedPropertiesWithoutUndo();
            renderer.SetDirty();
            EditorUtility.SetDirty(renderer);
        }

        private static void CreateMark(string kind, Shader shader)
        {
            bool crater = kind == "Crater", wheel = kind == "Wheel";
            const int n = 128;
            var colors = new Color[n*n];
            var heights = new float[n*n];
            var normals = new Color[n*n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int i = y*n+x;
                var p = new Vector2((x+.5f)/n, (y+.5f)/n)*2f-Vector2.one;
                float noise = Mathf.PerlinNoise(x*.14f+3f,y*.14f+7f);
                float grain = Mathf.PerlinNoise(x*.61f+19,y*.62f+4f);
                if (crater)
                {
                    float r = p.magnitude + .14f*(noise-.5f);
                    float alpha = 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.72f,1.02f,r));
                    float rim = Mathf.Exp(-Mathf.Pow((r-.77f)/.13f,2));
                    float dark = Mathf.Clamp01(r/.9f);
                    var tone = Color.Lerp(new Color(.065f,.047f,.036f),new Color(.34f,.22f,.12f),dark);
                    tone *= .7f + .6f*grain;
                    tone.a = alpha*(.58f + .35f*noise);
                    colors[i] = tone;
                    heights[i] = (-.28f*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.18f,.82f,r)))+.14f*rim + .035f*grain)*alpha;
                }
                else
                {
                    float side = Mathf.Abs(p.x);
                    float edge = (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.68f,1f,side)))*
                        (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.82f,1f,Mathf.Abs(p.y))));
                    float zig = Mathf.Abs(Mathf.Repeat((p.y+1f)*(wheel?7f:5f)+Mathf.Abs(p.x)*(wheel?1.5f:.7f),1)-.5f);
                    float bar = 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.26f,.44f,zig));
                    if (wheel && Mathf.Abs(p.x)<.13f) bar *= .35f;
                    float alpha = edge*bar*(.52f+.48f*noise);
                    var tone = Color.Lerp(new Color(.115f,.078f,.046f),new Color(.26f,.17f,.105f),grain);
                    tone.a = alpha*.85f;
                    colors[i] = tone;
                    heights[i] = -alpha*.09f;
                }
            }
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float left=heights[y*n+Mathf.Max(0,x-1)], right=heights[y*n+Mathf.Min(n-1,x+1)];
                float down=heights[Mathf.Max(0,y-1)*n+x], up=heights[Mathf.Min(n-1,y+1)*n+x];
                Vector3 normal = new Vector3((left-right)*10f,(down-up)*10f,1f).normalized;
                normals[y*n+x] = new Color(normal.x*.5f+.5f,normal.y*.5f+.5f,normal.z*.5f+.5f,1);
            }
            var diffuse = Write(kind+"Albedo",colors,false,n);
            var normalMap = Write(kind+"Normal",normals,true,n);
            var mat = MaterialAsset(kind,shader);
            mat.SetTexture("Base_Map",diffuse);
            mat.SetTexture("Normal_Map",normalMap);
            mat.SetFloat("Normal_Blend",crater?.8f:.45f);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            var fallback = MaterialAsset(kind+"Fallback",Shader.Find("Universal Render Pipeline/Lit"));
            fallback.SetTexture("_BaseMap", diffuse);
            fallback.SetTexture("_BumpMap", normalMap);
            fallback.SetFloat("_BumpScale", crater?.8f:.45f);
            fallback.SetFloat("_Surface",1);
            fallback.SetFloat("_Blend",0);
            fallback.SetFloat("_SrcBlend",(int)BlendMode.SrcAlpha);
            fallback.SetFloat("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
            fallback.SetFloat("_ZWrite",0);
            fallback.SetFloat("_Cull",0);
            fallback.SetColor("_BaseColor",Color.white);
            fallback.SetFloat("_Smoothness",.1f);
            fallback.SetFloat("_Metallic",0f);
            fallback.SetOverrideTag("RenderType","Transparent");
            fallback.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            fallback.EnableKeyword("_NORMALMAP");
            fallback.renderQueue = (int)RenderQueue.Transparent-10;
            EditorUtility.SetDirty(fallback);
        }

        private static Material MaterialAsset(string id,Shader shader)
        {
            if (!shader) throw new System.InvalidOperationException("Missing shader for " + id);
            string path=Folder+"/"+id+".mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material=new Material(shader) { name=id };
                AssetDatabase.CreateAsset(material,path);
            }
            else material.shader=shader;
            return material;
        }

        private static Texture2D Write(string id,Color[] pixels,bool normal,int n)
        {
            string path=Folder+"/"+id+".png";
            var texture=new Texture2D(n,n,TextureFormat.RGBA32,false,normal);
            texture.SetPixels(pixels); texture.Apply(false);
            var bytes=texture.EncodeToPNG();
            Object.DestroyImmediate(texture);
            if(!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(bytes))
            {
                File.WriteAllBytes(path,bytes);
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            }
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
            importer.sRGBTexture=!normal;
            importer.alphaIsTransparency=!normal;
            importer.wrapMode=TextureWrapMode.Clamp;
            importer.mipmapEnabled=true;
            importer.maxTextureSize=128;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
