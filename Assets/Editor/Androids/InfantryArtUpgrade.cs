using System;
using System.Collections.Generic;
using Strategy.Data;
using Strategy.Presentation;
using Strategy.Units;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Strategy.Art.Editor
{
    public static class InfantryArtUpgrade
    {
        private static readonly string[] Ids={"Iris","Orion","Lyra","Bastion","Vega","Atlas"};

        [MenuItem("Strategy/Art/Rebuild infantry visuals and LOD")]
        public static void Rebuild()
        {
            if(Application.isBatchMode) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var material=AssetDatabase.LoadAssetAtPath<Material>(Frame.Art+"/Enamel.mat");
            if(!material) throw new InvalidOperationException("Missing infantry material");
            foreach(string id in Ids)
            {
                var data=AssetDatabase.LoadAssetAtPath<UnitData>("Assets/Balance/"+id+".asset");
                if(!data || !data.IsInfantry) throw new InvalidOperationException(id);
                bool female=id=="Iris" || id=="Lyra" || id=="Vega";
                for(int level=0;level<3;level++)
                {
                    var root=new GameObject("InfantryArtBake");
                    try
                    {
                        PanelMesh.BuildDetail=level;
                        string key=level==0?id:id+"_LOD"+level;
                        RifleModels.Build(new Frame(key,material,root.transform),female,data);
                    }
                    finally
                    {
                        PanelMesh.BuildDetail=0;
                        Object.DestroyImmediate(root);
                    }
                }
                Bind(id);
                AssetDatabase.SaveAssets();
                Debug.Log("Infantry visuals completed: "+id);
            }
        }

        private static void Bind(string id)
        {
            string path="Assets/Prefabs/"+id+".prefab";
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                var parts=new List<MeshFilter>();
                var high=new List<Mesh>();
                var medium=new List<Mesh>();
                var far=new List<Mesh>();
                foreach(var part in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    Mesh mesh=part.sharedMesh;
                    if(!mesh || !mesh.name.StartsWith(id+"_",StringComparison.Ordinal) ||
                        part.GetComponentInParent<InfantryWeapon>()!=null) continue;
                    string suffix=mesh.name.Substring(id.Length);
                    var m=AssetDatabase.LoadAssetAtPath<Mesh>(Frame.Art+"/Meshes/"+id+"_LOD1"+suffix+".asset");
                    var f=AssetDatabase.LoadAssetAtPath<Mesh>(Frame.Art+"/Meshes/"+id+"_LOD2"+suffix+".asset");
                    if(!m || !f) continue; // Візуальні ефекти та індикатори не змінюємо.
                    parts.Add(part); high.Add(mesh); medium.Add(m); far.Add(f);
                }
                if(parts.Count<12) throw new InvalidOperationException(id+" LOD not complete");
                var lod=root.GetComponent<InfantryVisualLod>() ?? root.AddComponent<InfantryVisualLod>();
                AndroidAssembly.Set(lod,"_parts",parts.ToArray());
                AndroidAssembly.Set(lod,"_high",high.ToArray());
                AndroidAssembly.Set(lod,"_medium",medium.ToArray());
                AndroidAssembly.Set(lod,"_far",far.ToArray());
                PrefabUtility.SaveAsPrefabAsset(root,path,out bool success);
                if(!success) throw new InvalidOperationException(path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }
}