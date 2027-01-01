using System;
using System.Collections.Generic;
using System.Linq;
using Strategy.Maps;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Strategy.Editor
{
    public sealed class RoadNetworkGeneratorWindow : EditorWindow
    {
        internal enum SurfaceType { Auto, Asphalt, Dirt }
        [SerializeField] private bool _includeSettlements = true;
        [SerializeField] private List<Vector3> _points = new();
        [SerializeField] private float _roadWidth = 7f, _cellSize = 3f, _curveResolution = 1f;
        [SerializeField] private float _maxSlope = 28f, _slopePenalty = 18f, _snapRadius = 25f;
        [SerializeField] private int _extraLinks = 1;
        [SerializeField] private SurfaceType _surfaceType = SurfaceType.Auto;
        [SerializeField] private bool _clearClutter = true, _preferRoads = true, _bakeNavMesh = true, _paintTerrain;
        [SerializeField] private float _offRoadCost = 1.35f;
        [SerializeField] private TerrainLayer _roadLayer;
        private bool _picking;
        private Vector2 _scroll;
        private string _status = "";

        [MenuItem("Tools/RTS Road Network Generator")]
        public static void ShowWindow() => GetWindow<RoadNetworkGeneratorWindow>("RTS Roads");

        private void OnEnable() => SceneView.duringSceneGui += SceneGui;
        private void OnDisable() => SceneView.duringSceneGui -= SceneGui;

        private void OnGUI()
        {
            var scene = SceneManager.GetActiveScene();
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.HelpBox("Прокладає мережу між Settlement_Zone та власними точками. A* обминає круті схили, будівлі, резерви та непрохідну воду, MST гарантує зв'язність.", MessageType.Info);
            _includeSettlements = EditorGUILayout.ToggleLeft("Знайти Settlement_Zone / RoadAnchor", _includeSettlements);
            EditorGUILayout.LabelField("Власні точки", EditorStyles.boldLabel);
            for (int i = 0; i < _points.Count; i++)
            {
                EditorGUILayout.BeginHorizontal();
                _points[i] = EditorGUILayout.Vector3Field($"Точка {i + 1}", _points[i]);
                if (GUILayout.Button("×", GUILayout.Width(28))) { _points.RemoveAt(i); i--; }
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Додати точку")) _points.Add(Vector3.zero);
            _picking = GUILayout.Toggle(_picking, "Вибір у Scene View", "Button");
            EditorGUILayout.EndHorizontal();
            _roadWidth = EditorGUILayout.Slider("Ширина (м)", _roadWidth, 6f, 14f);
            _cellSize = EditorGUILayout.Slider("Крок A* (м)", _cellSize, 1.5f, 6f);
            _curveResolution = EditorGUILayout.Slider("Крок сплайну (м)", _curveResolution, .5f, 2f);
            _maxSlope = EditorGUILayout.Slider("Макс. нахил", _maxSlope, 12f, 40f);
            _slopePenalty = EditorGUILayout.Slider("Штраф схилу", _slopePenalty, 0f, 40f);
            _snapRadius = EditorGUILayout.Slider("Радіус пошуку виїзду", _snapRadius, 4f, 50f);
            _extraLinks = EditorGUILayout.IntSlider("Додаткові перемички", _extraLinks, 0, 8);
            _surfaceType = (SurfaceType)EditorGUILayout.EnumPopup("Покриття", _surfaceType);
            _clearClutter = EditorGUILayout.ToggleLeft("Приховати тільки згенеровану рослинність/каміння на трасі", _clearClutter);
            _preferRoads = EditorGUILayout.ToggleLeft("Позначити площу RTSRoad (локальний пріоритет техніки)", _preferRoads);
            using (new EditorGUI.DisabledScope(!_preferRoads))
                _offRoadCost = EditorGUILayout.Slider("Вартість руху поза дорогою", _offRoadCost, 1.05f, 2f);
            _bakeNavMesh = EditorGUILayout.ToggleLeft("Перебудувати NavMesh цієї сцени після генерації", _bakeNavMesh);

            bool hasTerrain = scene.IsValid() && scene.GetRootGameObjects().Any(r => r.GetComponentInChildren<Terrain>());
            using (new EditorGUI.DisabledScope(!hasTerrain))
            {
                _paintTerrain = EditorGUILayout.ToggleLeft("Додатково намалювати шар дороги на TerrainData", _paintTerrain);
                if (_paintTerrain) _roadLayer = (TerrainLayer)EditorGUILayout.ObjectField("Terrain Layer", _roadLayer, typeof(TerrainLayer), false);
            }
            if (!hasTerrain)
                EditorGUILayout.HelpBox("У картах Strategy рельєф — деформована сітка MeshCollider, тому застосовується URP mesh-стрічка з м'якими краями; TerrainData не потрібен.", MessageType.None);
            else if (_paintTerrain)
                EditorGUILayout.HelpBox("Фарбування змінює TerrainData. Якщо ресурс спільний між сценами, зміни будуть на всіх його екземплярах.", MessageType.Warning);

            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || !scene.IsValid() || !scene.isLoaded))
            {
                if (GUILayout.Button("Згенерувати або оновити дороги", GUILayout.Height(32))) Run(Generate);
                if (GUILayout.Button("Прибрати мережу й відновити декор (Undo)"))
                    Run(() => Clear(scene));
            }
            if (!string.IsNullOrEmpty(_status)) EditorGUILayout.HelpBox(_status, MessageType.Info);
            EditorGUILayout.HelpBox("Ctrl+Z відновлює сцену, попередню мережу, декор і посилання NavMesh. Збережіть сцену після огляду. Якщо вже розміщено візуальні мікродеталі, використайте повторне їх розміщення з меню розфарбування рельєфу.", MessageType.None);
            EditorGUILayout.EndScrollView();
        }

        private void Run(Action action)
        {
            try { action(); }
            catch (OperationCanceledException) { _status = "Генерація скасована. Сцену не змінено."; }
            catch (Exception e) { _status = e.Message; Debug.LogWarning("[RoadNetwork] " + e.Message); }
            finally { EditorUtility.ClearProgressBar(); Repaint(); }
        }

        private void SceneGui(SceneView view)
        {
            if (!_picking || EditorApplication.isPlayingOrWillChangePlaymode) return;
            Handles.color = new Color(.95f, .7f, .16f);
            foreach (var p in _points)
                Handles.SphereHandleCap(0, p, Quaternion.identity, HandleUtility.GetHandleSize(p) * .12f, EventType.Repaint);
            Event e = Event.current;
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt)
            {
                var ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
                RaycastHit[] hits = Physics.RaycastAll(ray, 2000f, ~0, QueryTriggerInteraction.Ignore);
                float closest = float.PositiveInfinity;
                Vector3 p = default;
                int ground = LayerMask.NameToLayer("Ground");
                foreach (var hit in hits)
                {
                    if (!hit.collider || hit.distance >= closest || hit.collider.gameObject.scene != SceneManager.GetActiveScene()) continue;
                    if (hit.collider.gameObject.layer != ground && hit.collider is not TerrainCollider) continue;
                    closest = hit.distance; p = hit.point;
                }
                if (!float.IsPositiveInfinity(closest))
                {
                    _points.Add(p); e.Use(); Repaint(); SceneView.RepaintAll();
                }
            }
        }

        private static void CollectSettlementAnchors(Scene scene, List<Vector3> anchors, List<bool> villages)
        {
            foreach (var go in scene.GetRootGameObjects().OrderBy(t => t.name, StringComparer.Ordinal))
            {
                if (!go.activeInHierarchy || !go.name.StartsWith("Settlement_Zone", StringComparison.Ordinal)) continue;
                var anchor = go.transform.Find("RoadAnchor");
                anchors.Add(anchor ? anchor.position : go.transform.position);
                villages.Add(go.name.IndexOf("_Village_", StringComparison.OrdinalIgnoreCase) >= 0);
            }
        }

        private void Generate()
        {
            var scene = SceneManager.GetActiveScene();
            var anchors = new List<Vector3>();
            var villages = new List<bool>();
            if (_includeSettlements) CollectSettlementAnchors(scene, anchors, villages);
            foreach (var point in _points)
            {
                anchors.Add(point); villages.Add(false);
            }
            if (anchors.Count < 2) throw new InvalidOperationException("Оберіть щонайменше два поселення або власні точки.");
            Physics.SyncTransforms();
            var surface = new RoadNetworkSurface(scene, _clearClutter, _maxSlope);
            if (_paintTerrain && surface.Terrain && !_roadLayer) throw new InvalidOperationException("Виберіть TerrainLayer для фарбування дороги.");
            float half = _roadWidth * .5f;
            RoadNetworkPlanner.Plan plan = RoadNetworkPlanner.Build(surface.BoundsXZ, anchors, surface.TryRoadCenter,
                _cellSize, half + .15f, _maxSlope, _slopePenalty, _curveResolution, _extraLinks, _snapRadius,
                (done, total) =>
                {
                    if (EditorUtility.DisplayCancelableProgressBar("Road Network", $"Пошук маршрутів {done}/{total}", (float)done / Mathf.Max(1, total)))
                        throw new OperationCanceledException();
                });

            Undo.IncrementCurrentGroup();
            int undo = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Generate RTS road network");
            try
            {
                var prior = scene.GetRootGameObjects().FirstOrDefault(go => go.name == RoadNetworkNavigation.RootName);
                if (prior && !prior.GetComponent<RoadNetworkNavigation>())
                    throw new InvalidOperationException("Контейнер з таким ім'ям створено вручну; перейменуйте його перед генерацією.");
                RestorePrior(prior);

                var folder = AssetsFolder(scene);
                var asphalt = GetMaterial(folder, true);
                var dirt = GetMaterial(folder, false);
                var root = new GameObject(RoadNetworkNavigation.RootName);
                SceneManager.MoveGameObjectToScene(root, scene);
                root.layer = GroundLayer();
                Undo.RegisterCreatedObjectUndo(root, "Create road network");
                var network = Undo.AddComponent<RoadNetworkNavigation>(root);
                var corridors = new List<RoadNetworkNavigation.Corridor>();
                int area = _preferRoads ? EnsureRoadArea() : -1;
                int index = 0;
                foreach (var edge in plan.Links)
                {
                    bool paved = _surfaceType == SurfaceType.Asphalt ||
                        (_surfaceType == SurfaceType.Auto && !villages[edge.A] && !villages[edge.B]);
                    var road = new GameObject($"Road_{++index:00}_{(paved ? "Asphalt" : "Dirt")}");
                    road.layer = GroundLayer();
                    road.transform.SetParent(root.transform, false);
                    Undo.RegisterCreatedObjectUndo(road, "Create road mesh");
                    var mesh = BuildRibbon(edge.Path, half, surface);
                    var filter = Undo.AddComponent<MeshFilter>(road);
                    filter.sharedMesh = PersistMesh(folder, mesh);
                    var renderer = Undo.AddComponent<MeshRenderer>(road);
                    renderer.sharedMaterial = paved ? asphalt : dirt;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = true;
                    renderer.renderingLayerMask |= 1u << 7;
                    renderer.lightProbeUsage = LightProbeUsage.Off;
                    for (int i = 0; i < edge.Path.Count - 1; i++)
                        corridors.Add(new RoadNetworkNavigation.Corridor(edge.Path[i], edge.Path[i + 1], half, paved));
                    if (area >= 0) AddModifiers(road.transform, edge.Path, half, area, surface);
                }

                var cleared = new List<GameObject>();
                if (_clearClutter)
                {
                    foreach (var go in surface.RemovableClutter)
                    {
                        if (!go || go.scene != scene || !go.activeSelf || !RoadNetworkSurface.TryBounds(go, out var footprint)) continue;
                        float extra = new Vector2(footprint.extents.x, footprint.extents.z).magnitude;
                        foreach (var segment in corridors)
                        {
                            float radius = segment.HalfWidth + extra;
                            if (RoadNetworkNavigation.DistanceSquaredXZ(footprint.center, segment.A, segment.B) > radius * radius) continue;
                            Undo.RecordObject(go, "Clear generated road clutter");
                            go.SetActive(false);
                            if (PrefabUtility.IsPartOfPrefabInstance(go)) PrefabUtility.RecordPrefabInstancePropertyModifications(go);
                            cleared.Add(go);
                            break;
                        }
                    }
                }

                Undo.RecordObject(network, "Configure road settings");
                network.Configure(corridors.ToArray(), cleared.ToArray(), _preferRoads && area >= 0, _offRoadCost);

                if (_paintTerrain && surface.Terrain) PaintTerrain(surface.Terrain, _roadLayer, corridors);
                if (_bakeNavMesh) BakeNavMesh(scene, folder);
                EditorSceneManager.MarkSceneDirty(scene);
                AssetDatabase.SaveAssets();
                Undo.CollapseUndoOperations(undo);
                Selection.activeGameObject = root;
                _status = $"Поселень/точок: {plan.Anchors.Length}; MST: {plan.TreeLinks}; додаткових доріг: {plan.Links.Count - plan.TreeLinks}; прихованих груп декору: {cleared.Count}.";
                Debug.Log($"[RoadNetwork] {_status}");
            }
            catch
            {
                Undo.RevertAllDownToGroup(undo);
                throw;
            }
        }

        private void Clear(Scene scene)
        {
            Undo.IncrementCurrentGroup();
            int undo = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Clear RTS road network");
            var prior = scene.GetRootGameObjects().FirstOrDefault(go => go.name == RoadNetworkNavigation.RootName);
            if (!prior || !prior.GetComponent<RoadNetworkNavigation>())
            {
                _status = "Згенерованої мережі немає.";
                return;
            }
            RestorePrior(prior);
            if (_bakeNavMesh) BakeNavMesh(scene, AssetsFolder(scene));
            EditorSceneManager.MarkSceneDirty(scene);
            Undo.CollapseUndoOperations(undo);
            _status = "Мережу прибрано, декор відновлено. TerrainData, намальований під час генерації, можна повернути через Undo.";
        }

        private static void RestorePrior(GameObject prior)
        {
            if (!prior) return;
            var old = prior.GetComponent<RoadNetworkNavigation>();
            if (!old) return;
            foreach (var clutter in old.ClearedClutter)
            {
                if (!clutter || clutter.scene != prior.scene) continue;
                Undo.RecordObject(clutter, "Restore road clutter");
                clutter.SetActive(true);
                if (PrefabUtility.IsPartOfPrefabInstance(clutter)) PrefabUtility.RecordPrefabInstancePropertyModifications(clutter);
            }
            Undo.DestroyObjectImmediate(prior);
        }

        private static int GroundLayer()
        {
            int ground = LayerMask.NameToLayer("Ground");
            return ground >= 0 ? ground : 0;
        }

        private static Material GetMaterial(string folder, bool paved)
        {
            string path = folder + (paved ? "/RTSRoad_Asphalt.mat" : "/RTSRoad_Dirt.mat");
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material) return material;
            var shader = Shader.Find("Strategy/RoadRibbon");
            if (!shader) throw new InvalidOperationException("Не знайдено шейдер Strategy/RoadRibbon (перевірте імпорт).");
            material = new Material(shader) { name = paved ? "RTS Asphalt" : "RTS Dirt", enableInstancing = true };
            material.SetColor("_BaseColor", paved ? new Color(.27f, .28f, .28f, 1f) : new Color(.56f, .45f, .34f, 1f));
            material.SetColor("_ShoulderColor", new Color(.45f, .37f, .29f, 1f));
            material.SetFloat("_Asphalt", paved ? 1f : 0f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        internal delegate bool GroundProbe(Vector2 p, out Vector3 point, out Vector3 normal);

        private static Mesh BuildRibbon(List<Vector3> path, float halfWidth, RoadNetworkSurface surface) =>
            BuildRibbon(path, halfWidth, surface.TryRaw, surface.OldRoadAlpha);

        internal static Mesh BuildRibbon(List<Vector3> path, float halfWidth, GroundProbe sample, Func<Vector3, float> oldRoadAlpha)
        {
            float[] offsets = { -1f, -.72f, 0, .72f, 1f };
            int across = offsets.Length;
            int vertexCount = path.Count * across;
            var vertices = new Vector3[vertexCount];
            var colors = new Color[vertexCount];
            var uv = new Vector2[vertexCount];
            var triangles = new int[(path.Count - 1) * (across - 1) * 6];
            var right = new Vector3[path.Count];
            var leftWidth = new float[path.Count];
            var rightWidth = new float[path.Count];

            for (int i = 0; i < path.Count; i++)
            {
                var center = path[i];
                Vector3 before = center - path[Mathf.Max(0, i - 1)];
                Vector3 after = path[Mathf.Min(path.Count - 1, i + 1)] - center;
                before.y = after.y = 0;
                if (before.sqrMagnitude < .0001f) before = after;
                if (after.sqrMagnitude < .0001f) after = before;
                Vector3 direction = (before.normalized + after.normalized).normalized;
                if (direction.sqrMagnitude < .001f) direction = after.normalized;
                right[i] = Vector3.Cross(Vector3.up, direction).normalized;
                leftWidth[i] = rightWidth[i] = halfWidth;
            }

            Vector3 Row(int i, int j) => path[i] + right[i] * offsets[j] *
                (offsets[j] < 0f ? leftWidth[i] : rightWidth[i]);
            float Upward(Vector3 a, Vector3 b, Vector3 c) => Vector3.Cross(b - a, c - a).y;

            // Inside road edges may fold over the previous cross-section on a turn
            // tighter than the requested width. Narrow only the offending side,
            // retaining full outside width and the original validated centerline.
            // Never "fix" a folded strip by simply reversing its triangles.
            bool fitted = false;
            for (int pass = 0; pass < 24; pass++)
            {
                fitted = true;
                for (int i = 1; i < path.Count; i++)
                {
                    for (int side = 0; side < 2; side++)
                    {
                        int begin = side * 2;
                        bool folded = false;
                        for (int j = begin; j < begin + 2; j++)
                        {
                            Vector3 a = Row(i-1, j), b = Row(i, j), c = Row(i-1, j+1), d = Row(i, j+1);
                            if (Upward(a,b,c) <= .0000001f || Upward(c,b,d) <= .0000001f)
                            { folded = true; break; }
                        }
                        if (!folded) continue;
                        fitted = false;
                        float[] widths = side == 0 ? leftWidth : rightWidth;
                        widths[i-1] *= .82f;
                        widths[i] *= .82f;
                    }
                }
                if (fitted) break;
            }
            if (!fitted)
                throw new InvalidOperationException("Road curve reverses or is too tight for a non-overlapping ribbon.");

            float traveled = 0;
            for (int i = 0; i < path.Count; i++)
            {
                if (i > 0) traveled += Vector3.Distance(path[i - 1], path[i]);
                for (int j = 0; j < across; j++)
                {
                    Vector3 p = Row(i,j);
                    if (!sample(new Vector2(p.x, p.z), out var ground, out _))
                        throw new InvalidOperationException("Road edge falls outside the sampled ground.");
                    int vertex = i * across + j;
                    vertices[vertex] = ground + Vector3.up * .03f;
                    float alpha = j == 0 || j == across - 1 ? 0f : 1f;
                    colors[vertex] = new Color(1, 1, 1, alpha * oldRoadAlpha(ground));
                    uv[vertex] = new Vector2((offsets[j] + 1f) * .5f, traveled * .25f);
                }
            }

            // All vertices must exist before testing triangle orientation.
            int index = 0;
            void AddTriangle(int a, int b, int c)
            {
                if (Upward(vertices[a], vertices[b], vertices[c]) <= 0f)
                    throw new InvalidOperationException("Road surface sampling inverted a ribbon face.");
                triangles[index++] = a;
                triangles[index++] = b;
                triangles[index++] = c;
            }
            for (int i = 1; i < path.Count; i++)
            for (int j = 0; j < across-1; j++)
            {
                int a = (i - 1) * across + j;
                AddTriangle(a, a + across, a + 1);
                AddTriangle(a + 1, a + across, a + across + 1);
            }

            var mesh = new Mesh { name = "Road Ribbon" };
            if (vertexCount > ushort.MaxValue) mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = vertices; mesh.colors = colors; mesh.uv = uv; mesh.triangles = triangles;
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddModifiers(Transform parent, List<Vector3> path, float halfWidth, int area, RoadNetworkSurface surface, bool undoable = true)
        {
            int start = 0;
            while (start < path.Count - 1)
            {
                int end = start + 1;
                Vector3 direct = path[end] - path[start];
                direct.y = 0;
                while (end + 1 < path.Count)
                {
                    Vector3 next = path[end + 1] - path[start];
                    next.y = 0;
                    if (next.magnitude > 7f || Vector3.Angle(direct, next) > 12f) break;
                    bool fits = true;
                    for (int i = start + 1; i <= end; i++)
                        if (RoadNetworkNavigation.DistanceSquaredXZ(path[i], path[start], path[end + 1]) > .3f * .3f) { fits = false; break; }
                    if (!fits) break;
                    end++;
                }

                Vector3 a = path[start], b = path[end], center = (a + b) * .5f;
                Vector3 heading = b - a; heading.y = 0;
                if (heading.sqrMagnitude > .01f && surface.TryRoadCenter(new Vector2(center.x, center.z), halfWidth, out _))
                {
                    var child = new GameObject("RoadArea") { layer = GroundLayer() };
                    child.transform.SetParent(parent, false);
                    child.transform.SetPositionAndRotation(center, Quaternion.LookRotation(heading.normalized));
                    if (undoable) Undo.RegisterCreatedObjectUndo(child, "Create navigable road area");
                    var volume = undoable ? Undo.AddComponent<NavMeshModifierVolume>(child) : child.AddComponent<NavMeshModifierVolume>();
                    volume.center = Vector3.zero;
                    volume.size = new Vector3(Mathf.Max(.5f, halfWidth * 1.6f), Mathf.Abs(b.y - a.y) + 1.5f, heading.magnitude + .1f);
                    volume.area = area;
                }
                start = end;
            }
        }

        private static int EnsureRoadArea()
        {
            int present = NavMesh.GetAreaFromName(RoadNetworkNavigation.AreaName);
            if (present >= 0) return present;
            // Unity дозволяє лише cost >= 1. Створюється нова назва площі, але
            // глобальна вартість Walkable не змінюється: NavMeshVehicleMotor задає її локально.
            var settings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/NavMeshAreas.asset").FirstOrDefault();
            if (!settings)
            {
                Debug.LogWarning("[RoadNetwork] Не вдалося прочитати налаштування площ NavMesh. Дороги працюватимуть без пріоритету; створіть RTSRoad cost 1 вручну.");
                return -1;
            }
            var serialized = new SerializedObject(settings);
            var areas = serialized.FindProperty("areas");
            if (areas != null && areas.isArray)
                for (int i = 4; i < areas.arraySize; i++)
                {
                    var area = areas.GetArrayElementAtIndex(i);
                    var name = area.FindPropertyRelative("name");
                    var cost = area.FindPropertyRelative("cost");
                    if (name == null || cost == null || !string.IsNullOrEmpty(name.stringValue)) continue;
                    Undo.RecordObject(settings, "Register RTSRoad navigation area");
                    name.stringValue = RoadNetworkNavigation.AreaName;
                    cost.floatValue = 1f;
                    serialized.ApplyModifiedProperties();
                    EditorUtility.SetDirty(settings);
                    int registered = NavMesh.GetAreaFromName(RoadNetworkNavigation.AreaName);
                    return registered >= 0 ? registered : i;
                }
            Debug.LogWarning("[RoadNetwork] Немає вільної площі NavMesh. Додайте RTSRoad вручну та згенеруйте мережу повторно.");
            return -1;
        }

        private static Mesh PersistMesh(string folder, Mesh mesh)
        {
            // Повторна генерація того самого полотна не створює нових копій ресурсів.
            ulong hash = 1469598103934665603;
            void Hash(uint v) { hash = unchecked((hash ^ v) * 1099511628211); }
            foreach (var p in mesh.vertices)
            {
                Hash((uint)BitConverter.SingleToInt32Bits(p.x)); Hash((uint)BitConverter.SingleToInt32Bits(p.y));
                Hash((uint)BitConverter.SingleToInt32Bits(p.z));
            }
            foreach (var c in mesh.colors32) Hash(c.a);
            foreach (int index in mesh.triangles) Hash((uint)index);
            string path = $"{folder}/Ribbon_{hash:X16}.asset";
            var previous = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (previous)
            {
                Object.DestroyImmediate(mesh);
                return previous;
            }
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static string AssetsFolder(Scene scene)
        {
            const string root = "Assets/Art/Battlefield/RoadNetwork";
            if (!AssetDatabase.IsValidFolder(root)) AssetDatabase.CreateFolder("Assets/Art/Battlefield", "RoadNetwork");
            string id = string.IsNullOrEmpty(scene.path) ? "UnsavedScene" : AssetDatabase.AssetPathToGUID(scene.path);
            if (string.IsNullOrEmpty(id)) id = "UnsavedScene";
            if (!AssetDatabase.IsValidFolder(root + "/" + id)) AssetDatabase.CreateFolder(root, id);
            return root + "/" + id;
        }

        private static void BakeNavMesh(Scene scene, string folder)
        {
            Physics.SyncTransforms();
            int count = 0;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var surface in root.GetComponentsInChildren<NavMeshSurface>())
            {
                if (!surface.enabled || !surface.gameObject.activeInHierarchy) continue;
                Undo.RecordObject(surface, "Bake roads to NavMesh");
                surface.BuildNavMesh();
                if (!surface.navMeshData) continue;
                if (!AssetDatabase.Contains(surface.navMeshData))
                    AssetDatabase.CreateAsset(surface.navMeshData, AssetDatabase.GenerateUniqueAssetPath(folder + $"/Navigation_{count}.asset"));
                EditorUtility.SetDirty(surface);
                count++;
            }
            if (count == 0) Debug.LogWarning("[RoadNetwork] NavMeshSurface не знайдено в активній сцені. Додайте й запечіть навігацію.");
        }

        private static void PaintTerrain(Terrain terrain, TerrainLayer layer, List<RoadNetworkNavigation.Corridor> roads)
        {
            TerrainData data = terrain.terrainData;
            int w = data.alphamapWidth, h = data.alphamapHeight;
            if (w > 4096 || h > 4096) throw new InvalidOperationException("TerrainData надто великий для одноразового Undo фарбування; зменште роздільну здатність alphamap.");
            var terrainLayers = data.terrainLayers.ToList();
            int roadLayer = terrainLayers.IndexOf(layer);
            if (roadLayer < 0)
            {
                roadLayer = terrainLayers.Count;
                terrainLayers.Add(layer);
                data.SetTerrainLayersRegisterUndo(terrainLayers.ToArray(), "Add road layer");
            }
            // Пікселі ваг живуть в окремих текстурах, які Undo самого TerrainData не відновлює.
            Undo.RegisterCompleteObjectUndo(data.alphamapTextures, "Paint road layer");
            var alpha = data.GetAlphamaps(0, 0, w, h);
            var coverage = new float[h, w];
            Vector3 origin = terrain.transform.position, size = data.size;
            foreach (var road in roads)
            {
                float minX = Mathf.Min(road.A.x, road.B.x) - road.HalfWidth, maxX = Mathf.Max(road.A.x, road.B.x) + road.HalfWidth;
                float minZ = Mathf.Min(road.A.z, road.B.z) - road.HalfWidth, maxZ = Mathf.Max(road.A.z, road.B.z) + road.HalfWidth;
                int xmin = Mathf.Clamp(Mathf.FloorToInt((minX - origin.x) / size.x * (w - 1)), 0, w - 1);
                int xmax = Mathf.Clamp(Mathf.CeilToInt((maxX - origin.x) / size.x * (w - 1)), 0, w - 1);
                int zmin = Mathf.Clamp(Mathf.FloorToInt((minZ - origin.z) / size.z * (h - 1)), 0, h - 1);
                int zmax = Mathf.Clamp(Mathf.CeilToInt((maxZ - origin.z) / size.z * (h - 1)), 0, h - 1);
                for (int z = zmin; z <= zmax; z++)
                for (int x = xmin; x <= xmax; x++)
                {
                    var p = new Vector3(origin.x + x * size.x / Mathf.Max(1, w - 1), 0, origin.z + z * size.z / Mathf.Max(1, h - 1));
                    float normalized = Mathf.Sqrt(RoadNetworkNavigation.DistanceSquaredXZ(p, road.A, road.B)) / Mathf.Max(.1f, road.HalfWidth);
                    float blend = 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.72f, 1f, normalized));
                    coverage[z, x] = Mathf.Max(coverage[z, x], blend);
                }
            }
            for (int z = 0; z < h; z++)
            for (int x = 0; x < w; x++)
            {
                float blend = coverage[z, x], previous = alpha[z, x, roadLayer];
                if (blend <= previous || previous >= .9999f) continue;
                float factor = (1f - blend) / Mathf.Max(.0001f, 1f - previous);
                for (int l = 0; l < alpha.GetLength(2); l++)
                    alpha[z, x, l] = l == roadLayer ? blend : alpha[z, x, l] * factor;
            }
            data.SetAlphamaps(0, 0, alpha);
            EditorUtility.SetDirty(data);
        }

        // Незалежна перевірка маршрутизації/геометрії без зміни робочих карт.
        public static void ValidateRoadNetwork()
        {
            var bounds = Rect.MinMaxRect(-25, -25, 25, 25);
            var obstacle = Rect.MinMaxRect(-4, -8, 4, 8);
            bool Sample(Vector2 p, float clearance, out Vector3 result)
            {
                float dx = p.x - Mathf.Clamp(p.x, obstacle.xMin, obstacle.xMax);
                float dz = p.y - Mathf.Clamp(p.y, obstacle.yMin, obstacle.yMax);
                result = new Vector3(p.x, .015f * p.x, p.y);
                return p.x - clearance > bounds.xMin && p.x + clearance < bounds.xMax &&
                    p.y - clearance > bounds.yMin && p.y + clearance < bounds.yMax &&
                    dx * dx + dz * dz > clearance * clearance;
            }
            bool Probe(Vector2 p, out Vector3 point, out Vector3 normal)
            {
                normal = Vector3.up;
                point = new Vector3(p.x, p.x * .015f, p.y);
                return true;
            }
            var anchors = new[] { new Vector3(-18, 0, 0), new Vector3(18, 0, 0), new Vector3(0, 0, 19) };
            var straight = RoadNetworkPlanner.Build(bounds, new[] { new Vector3(-17, 0, 18), new Vector3(17, 0, 18) },
                Sample, 2f, 2.8f, 25f, 18f, .75f, 0, 7f).Links[0].Path;
            for (int i = 1; i < straight.Count; i++)
                if (straight[i].x <= straight[i - 1].x)
                    throw new InvalidOperationException("Пряма дорога розвернулася біля якоря між вузлами сітки.");
            var plan = RoadNetworkPlanner.Build(bounds, anchors, Sample, 2f, 2.8f, 25f, 18f, .75f, 1, 7f);
            if (plan.TreeLinks != 2 || plan.Links.Count != 3) throw new InvalidOperationException("MST/додатковий зв'язок не сформовано.");
            foreach (var link in plan.Links)
            {
                foreach (var p in link.Path)
                    if (!Sample(new Vector2(p.x, p.z), 2.8f, out _))
                        throw new InvalidOperationException("Згладжений шлях перетинає перешкоду.");
                Mesh ribbon = BuildRibbon(link.Path, 2.65f, Probe, _ => 1);
                try
                {
                    if (ribbon.vertexCount != link.Path.Count * 5 || ribbon.triangles.Length != (link.Path.Count - 1) * 24)
                        throw new InvalidOperationException("Некоректні індекси mesh дороги.");
                    var indices = ribbon.triangles;
                    var vertices = ribbon.vertices;
                    for (int i = 0; i < indices.Length; i += 3)
                    {
                        Vector3 a = vertices[indices[i]], b = vertices[indices[i + 1]], c = vertices[indices[i + 2]];
                        if (Vector3.Cross(b - a, c - a).y < 0f)
                            throw new InvalidOperationException("Перевернута грань на повороті дороги.");
                    }
                    foreach (var p in ribbon.vertices)
                        if (Mathf.Abs(p.y - p.x * .015f - .03f) > .0001f) throw new InvalidOperationException("Mesh дороги не повторює висоту рельєфу.");
                    var uv = ribbon.uv;
                    if (uv[^1].y <= uv[0].y || ribbon.colors[0].a != 0 || ribbon.colors[2].a < .99f)
                        throw new InvalidOperationException("UV/м'які краї не сформовано.");
                }
                finally { Object.DestroyImmediate(ribbon); }
            }
            Debug.Log("[RoadNetwork] VALIDATED MST, additional link, obstacle avoidance, spline/clearance, mesh/UV and feather edges.");
            ValidateTemporaryScene();
        }
        private static void ValidateTemporaryScene()
        {
            // Валідація реального MeshCollider, Settlement_Zone і NavMesh у тимчасовій
            // сцені (поза координатами робочих карт); без створення ресурсів і без Undo.
            if (EditorApplication.isPlaying) return;
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            Vector3 origin = new Vector3(12000, 0, 12000);
            NavMeshSurface nav = null;
            NavMeshData baked = null;
            try
            {
                var plane = GameObject.CreatePrimitive(PrimitiveType.Cube);
                plane.name = "Plane"; plane.layer = GroundLayer();
                plane.transform.position = origin + Vector3.down * .25f;
                plane.transform.localScale = new Vector3(56, .5f, 56);
                var barrier = GameObject.CreatePrimitive(PrimitiveType.Cube);
                barrier.name = "ValidationObstacle";
                int solid = LayerMask.NameToLayer("Obstacle");
                barrier.layer = solid >= 0 ? solid : 0;
                barrier.transform.position = origin + Vector3.up;
                barrier.transform.localScale = new Vector3(8, 2, 16);
                var blocked = new GameObject("ValidationNoWalk") { layer = GroundLayer() };
                blocked.transform.position = barrier.transform.position;
                var obstruction = blocked.AddComponent<NavMeshModifierVolume>();
                obstruction.area = NavMesh.GetAreaFromName("Not Walkable");
                obstruction.size = barrier.transform.localScale;

                var seeds = new[] { new Vector3(-19, 0, 0), new Vector3(19, 0, 0), new Vector3(0, 0, 19) };
                for (int i = 0; i < seeds.Length; i++)
                {
                    var settlement = new GameObject($"Settlement_Zone_City_Validation_{i}");
                    settlement.transform.position = origin + seeds[i];
                    var entry = new GameObject("RoadAnchor");
                    entry.transform.SetParent(settlement.transform, false);
                }
                var anchors = new List<Vector3>();
                var villages = new List<bool>();
                CollectSettlementAnchors(scene, anchors, villages);
                if (anchors.Count != 3) throw new InvalidOperationException("Не знайдено усі RoadAnchor поселень.");
                Physics.SyncTransforms();

                // Регенерація з вимкненим очищенням повинна врахувати навіть
                // однокомпонентний камінь, який попередня дорога приховала.
                var clutterRoot = new GameObject("MilitaryMicroDetails_Generated");
                var rock = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rock.name = "Rock_HiddenValidation";
                rock.layer = solid >= 0 ? solid : 0;
                rock.transform.SetParent(clutterRoot.transform, false);
                rock.transform.position = origin + new Vector3(-10, .6f, 18);
                rock.transform.localScale = new Vector3(3, 1.2f, 3);
                var oldRoot = new GameObject(RoadNetworkNavigation.RootName);
                var oldNetwork = oldRoot.AddComponent<RoadNetworkNavigation>();
                oldNetwork.Configure(Array.Empty<RoadNetworkNavigation.Corridor>(), new[] { rock }, false, 1f);
                rock.SetActive(false);
                var barrels = GameObject.CreatePrimitive(PrimitiveType.Cube);
                var settlementRoot = scene.GetRootGameObjects().First(go => go.name.StartsWith("Settlement_Zone_", StringComparison.Ordinal));
                barrels.name = settlementRoot.name + "_SettlementBarrels_0";
                barrels.transform.SetParent(settlementRoot.transform, false);
                barrels.transform.position = origin + new Vector3(10, .5f, 18);
                Object.DestroyImmediate(barrels.GetComponent<Collider>());
                Physics.SyncTransforms();
                Vector2 rockPosition = new Vector2(rock.transform.position.x, rock.transform.position.z);
                var withClearing = new RoadNetworkSurface(scene, true, 28f);
                if (withClearing.TryRoadCenter(new Vector2(barrels.transform.position.x, barrels.transform.position.z), .6f, out _))
                    throw new InvalidOperationException("Дорога перетинає декор поселення без колайдера.");
                if (!RoadNetworkSurface.TryBounds(rock, out var restoredFootprint) ||
                    restoredFootprint.size.x < 2.9f ||
                    new RoadNetworkSurface(scene, false, 28f).TryRoadCenter(rockPosition, .6f, out _) ||
                    !withClearing.TryRoadCenter(rockPosition, .6f, out _))
                    throw new InvalidOperationException("Прихований декор не зарезервовано під час регенерації дороги.");
                rock.SetActive(true);
                Physics.SyncTransforms();
                if (new RoadNetworkSurface(scene, false, 28f).TryRoadCenter(rockPosition, .6f, out _))
                    throw new InvalidOperationException("Відновлений декор не захищений.");
                Object.DestroyImmediate(oldRoot);
                Object.DestroyImmediate(clutterRoot);
                Object.DestroyImmediate(barrels);
                Physics.SyncTransforms();

                var surface = new RoadNetworkSurface(scene, false, 28f);
                var plan = RoadNetworkPlanner.Build(surface.BoundsXZ, anchors, surface.TryRoadCenter, 2f,
                    2.8f, 28f, 18f, .8f, 1, 6f);
                if (plan.TreeLinks != 2 || plan.Links.Count != 3)
                    throw new InvalidOperationException("Невірна зв'язність реальних точок поселень.");

                var root = new GameObject(RoadNetworkNavigation.RootName) { layer = GroundLayer() };
                var network = root.AddComponent<RoadNetworkNavigation>();
                int area = NavMesh.GetAreaFromName(RoadNetworkNavigation.AreaName);
                // Якщо проєкт ще не має RTSRoad, тест навмисно не змінює ProjectSettings,
                // а перевіряє самі модифікатори з існуючою площею Walkable.
                if (area < 0) area = NavMesh.GetAreaFromName("Walkable");
                var corridors = new List<RoadNetworkNavigation.Corridor>();
                foreach (var edge in plan.Links)
                {
                    foreach (var point in edge.Path)
                        if (!surface.TryRoadCenter(new Vector2(point.x, point.z), 2.8f, out _))
                            throw new InvalidOperationException("Шлях перетинає реальну перешкоду сцени.");
                    var mesh = BuildRibbon(edge.Path, 2.65f, surface);
                    try
                    {
                        foreach (var point in mesh.vertices)
                            if (Mathf.Abs(point.y - .03f) > .001f) throw new InvalidOperationException("Mesh не повторює площину.");
                    }
                    finally { Object.DestroyImmediate(mesh); }
                    for (int i = 0; i < edge.Path.Count - 1; i++)
                        corridors.Add(new RoadNetworkNavigation.Corridor(edge.Path[i], edge.Path[i + 1], 2.65f, true));
                    AddModifiers(root.transform, edge.Path, 2.65f, area, surface, false);
                }
                network.Configure(corridors.ToArray(), Array.Empty<GameObject>(), true, 1.35f);
                var modifiers = root.GetComponentsInChildren<NavMeshModifierVolume>();
                if (network.Corridors.Count == 0 || modifiers.Length == 0 ||
                    modifiers.Any(m => m.area != area || m.gameObject.layer != GroundLayer()))
                    throw new InvalidOperationException("Не створено дорожні площі NavMesh.");

                var navObject = new GameObject("ValidationNavigation");
                navObject.transform.position = origin;
                nav = navObject.AddComponent<NavMeshSurface>();
                nav.collectObjects = CollectObjects.Volume;
                nav.center = Vector3.zero;
                nav.size = new Vector3(58, 12, 58);
                nav.layerMask = LayerMask.GetMask("Ground");
                nav.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
                nav.BuildNavMesh(); baked = nav.navMeshData;
                if (!baked) throw new InvalidOperationException("NavMesh для перевірки доріг не сформовано.");
                var navigationPath = new NavMeshPath();
                if (!NavMesh.SamplePosition(anchors[0], out var a, 2f, NavMesh.AllAreas) ||
                    !NavMesh.SamplePosition(anchors[1], out var b, 2f, NavMesh.AllAreas) ||
                    !NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, navigationPath) ||
                    navigationPath.status != NavMeshPathStatus.PathComplete)
                    throw new InvalidOperationException("Не вдалося прокласти маршрут між поселеннями на NavMesh.");
                Debug.Log("[RoadNetwork] SCENE VALIDATED: three RoadAnchor objects, obstacle clearance, ribbons and NavMesh path.");
            }
            finally
            {
                if (nav) nav.RemoveData();
                if (baked) Object.DestroyImmediate(baked);
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

    }
}
