using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class BattleDebugPanelRemoval
{
    private const string MainMenu = "Assets/Scenes/MainMenu.unity";
    private const string Template = "Assets/Scenes/mainScene.unity";
    private const string LegacyPrefab = "Assets/Prefabs/UI/AiDebugPanel.prefab";
    private const string LegacyScript = "Assets/Scripts/UI/AiDebugPanelUI.cs";

    [MenuItem("Tools/RTS/UI/Remove obsolete battle debug panel")]
    public static void ApplyProject()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play Mode before editing battle scenes.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
                throw new InvalidOperationException("Save open scene edits before removing the battle debug panel.");

        var paths = new HashSet<string> { Template };
        foreach (string guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (System.IO.Path.GetFileName(path).StartsWith("Battlefield_", StringComparison.Ordinal))
                paths.Add(path);
        }

        int removed = 0;
        try
        {
            foreach (string path in paths)
            {
                Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                int before = removed;
                foreach (GameObject root in scene.GetRootGameObjects())
                    removed += RemoveFromCanvas(root.transform);

                if (removed != before)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    if (!EditorSceneManager.SaveScene(scene))
                        throw new InvalidOperationException($"Could not save {path}.");
                }
            }

            DeleteLegacyAsset(LegacyPrefab);
            DeleteLegacyAsset(LegacyScript);
            AssetDatabase.SaveAssets();
            Debug.Log($"STRATEGY_BATTLE_DEBUG_REMOVED panels={removed} scenes={paths.Count}");
        }
        finally
        {
            EditorSceneManager.OpenScene(MainMenu, OpenSceneMode.Single);
        }
    }

    internal static int RemoveFromCanvas(Transform root)
    {
        int removed = 0;
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (!child || child.name != "AiDebugPanel") continue;
            Object.DestroyImmediate(child.gameObject);
            removed++;
        }
        return removed;
    }

    private static void DeleteLegacyAsset(string path)
    {
        if (AssetDatabase.LoadMainAssetAtPath(path) != null && !AssetDatabase.DeleteAsset(path))
            throw new InvalidOperationException($"Could not delete {path}.");
    }
}