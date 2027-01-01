using System;
using System.Collections.Generic;
using Strategy.Camera;
using Strategy.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Strategy.Editor
{
    internal static class CameraTuningSetup
    {
        [MenuItem("Strategy/Settings/Apply camera tuning")]
        public static void Apply()
        {
            var original = EditorSceneManager.GetSceneManagerSetup();
            var paths = new HashSet<string>();
            foreach (var scene in EditorBuildSettings.scenes)
                if (scene.enabled && scene.path.Contains("Battlefield_")) paths.Add(scene.path);
            const string template = "Assets/Scenes/mainScene.unity";
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(template)) paths.Add(template);
            int count = 0;
            try
            {
                foreach (var path in paths)
                {
                    var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                    var cameras = Object.FindObjectsByType<CameraController>(FindObjectsInactive.Include);
                    if (cameras.Length == 0) throw new InvalidOperationException("Missing CameraController: " + path);
                    foreach (var camera in cameras)
                    {
                        var so = new SerializedObject(camera);
                        so.FindProperty("_maxZoomHeight").floatValue = 60f;
                        so.FindProperty("_pitchDegrees").floatValue = 58f;
                        so.FindProperty("_cameraBorderMargin").floatValue = 12f;
                        so.FindProperty("_startingBaseFocusHeight").floatValue = 32f;
                        so.ApplyModifiedPropertiesWithoutUndo();
                        camera.transform.rotation = Quaternion.Euler(58f, camera.transform.eulerAngles.y, 0f);
                        if (PrefabUtility.IsPartOfPrefabInstance(camera.transform))
                            PrefabUtility.RecordPrefabInstancePropertyModifications(camera.transform);
                    }
                    var minimapView = GameObject.Find("MinimapView");
                    var minimapCamera = GameObject.Find("MinimapCamera")?.GetComponent<UnityEngine.Camera>();
                    if (!minimapView || !minimapCamera) throw new InvalidOperationException("Missing minimap: " + path);
                    var navigation = minimapView.GetComponent<MinimapNavigation>() ?? minimapView.AddComponent<MinimapNavigation>();
                    navigation.Configure(minimapCamera, cameras[0]);
                    EditorSceneManager.MarkSceneDirty(scene);
                    if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Cannot save " + path);
                    count++;
                }
                AssetDatabase.SaveAssets();
                Debug.Log("STRATEGY_CAMERA_TUNING_OK scenes=" + count);
            }
            finally
            {
                if (original != null && Array.Exists(original, scene => scene.isLoaded && scene.isActive) &&
                    Array.TrueForAll(original, scene => !string.IsNullOrEmpty(scene.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(original);
            }
        }
    }
}
