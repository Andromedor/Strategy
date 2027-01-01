using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Strategy.Editor
{
    public static class SettlementArtGallery
    {
        private const string Folder = "Assets/Prefabs/Battlefield/Settlement/";
        private static readonly string[] Models = { "CityApartment", "CityShop", "VillageHouse", "VillageShed",
            "IndustrialWarehouse", "IndustrialTank", "SettlementFence", "SettlementTree" };

        [MenuItem("Tools/RTS Render Settlement Gallery")]
        public static void Render()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var old = EditorSceneManager.GetSceneManagerSetup();
            var activeTexture = RenderTexture.active;
            const int width = 640, height = 480, columns = 4;
            var sheet = new Texture2D(width * columns, height * 2, TextureFormat.RGB24, false)
                { hideFlags = HideFlags.HideAndDontSave };
            RenderTexture render = null;
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var sun = new GameObject("Gallery Sun").AddComponent<Light>();
                sun.type = LightType.Directional; sun.intensity = 1.35f;
                sun.color = new Color(1f, .95f, .88f); sun.transform.rotation = Quaternion.Euler(48, -36, 0);
                sun.shadows = LightShadows.Soft;
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(.66f, .70f, .75f);
                var camera = new GameObject("Gallery Camera").AddComponent<UnityEngine.Camera>();
                camera.enabled = false; camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.43f, .47f, .52f);
                camera.orthographic = true; camera.aspect = width / (float)height;
                camera.nearClipPlane = .05f; camera.farClipPlane = 150f;
                render = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32,
                    RenderTextureReadWrite.sRGB, 2);
                camera.targetTexture = render;
                camera.transform.rotation = Quaternion.Euler(36, -36, 0);
                for (int i = 0; i < Models.Length; i++)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + Models[i] + ".prefab");
                    if (!prefab) throw new InvalidOperationException("Art prefab missing: " + Models[i]);
                    var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    var renderers = model.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
                    if (renderers.Length == 0) throw new InvalidOperationException("No visible model: " + Models[i]);
                    var bounds = renderers[0].bounds;
                    foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                    if (bounds.size.sqrMagnitude < .01f) throw new InvalidOperationException("Empty model: " + Models[i]);
                    camera.orthographicSize = Mathf.Max(1.3f, Mathf.Max(bounds.extents.x, bounds.extents.z, bounds.extents.y) * 1.65f);
                    camera.transform.position = bounds.center - camera.transform.forward * 40f;
                    camera.Render();
                    RenderTexture.active = render;
                    sheet.ReadPixels(new Rect(0, 0, width, height), (i % columns) * width,
                        (1 - i / columns) * height, false);
                    Debug.Log($"SETTLEMENT_GALLERY {Models[i]} {bounds.size} renderers={renderers.Length}");
                    Object.DestroyImmediate(model);
                }
                sheet.Apply();
                Directory.CreateDirectory("Logs");
                File.WriteAllBytes("Logs/SettlementGallery.png", sheet.EncodeToPNG());
                Debug.Log("STRATEGY_SETTLEMENT_GALLERY_OK models=" + Models.Length);
            }
            finally
            {
                RenderTexture.active = activeTexture;
                if (render) RenderTexture.ReleaseTemporary(render);
                Object.DestroyImmediate(sheet);
                if (old.Length > 0 && old.All(x => !string.IsNullOrEmpty(x.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(old);
            }
        }
    }
}