using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Strategy.Buildings;
using Strategy.Core;
using Strategy.Maps;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Strategy.Editor
{
    public enum SettlementPreset { City, Village, Industrial }

    /// <summary>Детермінований редакторський генератор: окремий корінь, без зміни доріг та рельєфу.</summary>
    public static class BattlefieldSettlements
    {
        const string ArtKit = "Assets/Prefabs/Battlefield/Settlement/";
        const string Kit = "Assets/Prefabs/Battlefield/";
        const string Ready = "Assets/Prefabs/Battlefield/SettlementConfigured";
        static readonly string[] Variants = {
            "CityApartment", "CityShop", "VillageHouse", "VillageShed",
            "IndustrialWarehouse", "IndustrialTank", "SettlementFence", "SettlementTree",
            "SettlementConcrete", "SettlementBarrels"
        };
        static readonly string[] Fallbacks = {
            "TransitHall", "Clinic", "RuinHouse", "Warehouse",
            "Warehouse", "Substation", "CoverBarrier", "TreeCluster", "CoverBarrier", "CrateStack"
        };

        public static void GenerateTestPrefabs()
        {
            // Арт-модуль незалежний; якщо його ще немає, працюємо з наявним безкоштовним набором.
            if (Variants.Take(7).Any(name => !AssetDatabase.LoadAssetAtPath<GameObject>(ArtKit + name + ".prefab")))
            {
                var builder = typeof(BattlefieldSettlements).Assembly.GetTypes().FirstOrDefault(x => x.Name == "SettlementArtBuilder");
                var build = builder?.GetMethod("Build", BindingFlags.Public | BindingFlags.Static) ?? builder?.GetMethod("BuildAll", BindingFlags.Public | BindingFlags.Static);
                if (build != null) build.Invoke(null, null);
            }
            if (!AssetDatabase.IsValidFolder(Ready)) AssetDatabase.CreateFolder("Assets/Prefabs/Battlefield", "SettlementConfigured");
            var preview = EditorSceneManager.NewPreviewScene();
            int count = 0;
            try
            {
                for (int i = 0; i < Variants.Length; i++)
                {
                    string id = Variants[i];
                    var source = LoadSource(i);
                    if (!source) { Debug.LogWarning("[Settlement] No source model for " + id); continue; }
                    if (!AssetDatabase.LoadAssetAtPath<GameObject>(ArtKit + id + ".prefab")) Debug.LogWarning("[Settlement] Missing new art: " + id + "; using " + source.name + ".");
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(source, preview);
                    instance.name = id;
                    if (i < 7)
                    {
                        if (i < 5 && (!instance.transform.Find("InteriorSlots") || !instance.transform.Find("EntryPoints") || !instance.transform.Find("Roof")))
                            Debug.LogWarning("[Settlement] " + id + ": missing roof/slots/doors; using non-garrisonable structure.");
                        ConfigureDestructible(instance, i == 6 ? 100f : 1000f, i == 6);
                    }
                    else ConfigureClutter(instance);
                    PrefabUtility.SaveAsPrefabAsset(instance, Ready + "/" + id + ".prefab", out bool saved);
                    Object.DestroyImmediate(instance);
                    if (!saved) throw new IOException(id + " prefab save failed.");
                    count++;
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
            AssetDatabase.SaveAssets();
            Debug.Log("[Settlement] Configured test prefabs: " + count + ". Source models unchanged.");
        }

        private static GameObject LoadSource(int index)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ArtKit + Variants[index] + ".prefab");
            return model ? model : AssetDatabase.LoadAssetAtPath<GameObject>(Kit + Fallbacks[index] + ".prefab");
        }

        private static GameObject LoadReady(int index)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Ready + "/" + Variants[index] + ".prefab");
            return model ? model : LoadSource(index);
        }

        public static bool TryGround(Vector3 point, out RaycastHit hit) =>
            TryGround(new Ray(point + Vector3.up * 100f, Vector3.down), 250f, out hit);

        internal static bool TryGround(Ray ray, float distance, out RaycastHit hit)
        {
            int mask = LayerMask.GetMask("Ground");
            if (!Physics.Raycast(ray, out hit, distance, mask, QueryTriggerInteraction.Ignore)) return false;
            var scene = SceneManager.GetActiveScene();
            if (hit.collider.gameObject.scene == scene) return true;
            // Адитивно відкриті карти можуть лежати одна над одною в спільній фізичній сцені.
            float closest = float.PositiveInfinity;
            foreach (var candidate in Physics.RaycastAll(ray, distance, mask, QueryTriggerInteraction.Ignore))
                if (candidate.collider.gameObject.scene == scene && candidate.distance < closest)
                {
                    hit = candidate;
                    closest = hit.distance;
                }
            return !float.IsPositiveInfinity(closest);
        }

        private static bool Occupied(Vector3 center, Vector3 half, Quaternion rotation, int mask)
        {
            if (SceneManager.sceneCount == 1)
                return Physics.CheckBox(center, half, rotation, mask, QueryTriggerInteraction.Ignore);
            var scene = SceneManager.GetActiveScene();
            return Physics.OverlapBox(center, half, rotation, mask, QueryTriggerInteraction.Ignore)
                .Any(collider => collider.gameObject.scene == scene);
        }

        public static GameObject Generate(SettlementPreset preset, Vector3 center, float radius, int seed, bool clutter)
        {
            if (Application.isPlaying || !SceneManager.GetActiveScene().IsValid())
                throw new InvalidOperationException("Generate settlements only in an editable scene.");
            radius = Mathf.Clamp(radius, 18f, 110f);
            Physics.SyncTransforms();
            if (!TryGround(center, out var ground))
            {
                Debug.LogWarning("[Settlement] No Ground collider at the selected center."); return null;
            }
            center = ground.point;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Generate RTS settlement");
            try
            {
                return PlaceSettlement(preset, center, radius, seed, clutter, group);
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                throw;
            }
        }

        private static GameObject PlaceSettlement(SettlementPreset preset, Vector3 center, float radius, int seed,
            bool clutter, int group)
        {
            var random = new System.Random(seed);
            var occupied = CollectReservations();
            var root = new GameObject("Settlement_Zone_" + preset + "_" + Mathf.RoundToInt(center.x) + "_" +
                Mathf.RoundToInt(center.z) + "_" + seed);
            root.name = GameObjectUtility.GetUniqueNameForSibling(null, root.name);
            root.transform.position = center;
            Undo.RegisterCreatedObjectUndo(root, "Create settlement");
            int placed = 0, details = 0;
            var footprints = new List<Bounds>();
            // Розмір кварталу враховує місце перед дверима і ширину центральної вулиці.
            int first = preset == SettlementPreset.City ? 0 : preset == SettlementPreset.Village ? 2 : 4;
            float reach = 1f;
            const float structurePadding = 2.2f;
            float lane = preset == SettlementPreset.Industrial ? 3.5f : 3f;
            for (int i=first; i<first+2; i++)
            {
                var asset=LoadReady(i);
                if(!asset)continue;
                var b=LocalBounds(asset,true);
                float rx=Mathf.Max(Mathf.Abs(b.min.x),Mathf.Abs(b.max.x))+structurePadding;
                float rz=Mathf.Max(Mathf.Abs(b.min.z),Mathf.Abs(b.max.z))+structurePadding;
                // Для села потрібен запас під поворот до 15 градусів.
                float footprint=preset==SettlementPreset.Village
                    ? Mathf.Max(rx+rz*Mathf.Sin(15f*Mathf.Deg2Rad), rz+rx*Mathf.Sin(15f*Mathf.Deg2Rad))
                    : Mathf.Max(rx,rz);
                reach=Mathf.Max(reach,footprint);
            }
            float roadside=reach+lane+.5f;
            float step=Mathf.Max(preset==SettlementPreset.City?20f:preset==SettlementPreset.Village?24f:28f,
                2f*roadside);
            int max = preset == SettlementPreset.City ? 42 : preset == SettlementPreset.Village ? 22 : 26;
            var cells = new List<Vector2>();
            if (preset == SettlementPreset.Village)
            {
                for (int i = -Mathf.CeilToInt(radius / step); i <= Mathf.CeilToInt(radius / step); i++)
                {
                    cells.Add(new Vector2((i + .5f) * step, roadside));
                    cells.Add(new Vector2(i * step, -roadside));
                    if (radius > 42) { cells.Add(new Vector2(i * step, roadside + step)); cells.Add(new Vector2((i + .5f) * step, -roadside - step)); }
                }
            }
            else
            {
                int count = Mathf.CeilToInt(radius / step);
                for (int z = -count; z < count; z++)
                for (int x = -count; x < count; x++)
                    cells.Add(new Vector2((x + .5f) * step, (z + .5f) * step));
            }
            // Початок від центру, тож часткове заповнення не відрізає далекі сектори.
            cells.Sort((a, b) => a.sqrMagnitude.CompareTo(b.sqrMagnitude));
            foreach (var cell in cells)
            {
                if (placed >= max || cell.sqrMagnitude > radius * radius) break;
                int variant = first + random.Next(2);
                var source = LoadReady(variant);
                if (!source) continue;
                float yaw = preset == SettlementPreset.Village
                    ? (cell.y > 0 ? 180f : 0f) + Mathf.Lerp(-15, 15, (float)random.NextDouble())
                    : 90f * random.Next(4);
                var at = center + new Vector3(cell.x, 0, cell.y);
                if (!TryPlace(source, root.transform, at, yaw, 1, structurePadding, center, radius, preset,
                        occupied, out var obj, out var bounds)) continue;
                obj.name = root.name + "_" + Variants[variant] + "_" + placed;
                PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
                ConfigureDestructible(obj, 1000, false);
                footprints.Add(bounds);
                placed++;
            }
            if (clutter)
            {
                // Локальні деталі збоку, а не біля входів або центральної вулиці.
                foreach (var b in footprints)
                {
                    int n = preset == SettlementPreset.Village ? 4 : 3;
                    for (int j = 0; j < n; j++)
                    {
                        int detail = preset == SettlementPreset.Village ? (j % 2 == 0 ? 6 : 7)
                            : preset == SettlementPreset.Industrial ? (j == 0 ? 6 : 8 + random.Next(2))
                            : 7 + random.Next(3);
                        var prefab = LoadReady(detail);
                        if (!prefab) continue;
                        var pos = b.center + Vector3.right * ((j % 2 == 0 ? -1f : 1f) * (b.extents.x + 3f)) +
                            Vector3.forward * (j < 2 ? -b.extents.z * .35f : b.extents.z * .35f);
                        float size = Mathf.Lerp(.9f,1.1f,(float)random.NextDouble());
                        if (!TryPlace(prefab, root.transform, pos, (float)random.NextDouble()*360, size, .45f,
                                center, radius, preset, occupied, out var go, out _)) continue;
                        go.name = root.name + "_" + Variants[detail] + "_" + details++;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(go);
                        if (detail == 6) ConfigureDestructible(go, 100, true); else ConfigureClutter(go);
                    }
                }
            }
            if (placed == 0)
            {
                Undo.DestroyObjectImmediate(root);
                Undo.CollapseUndoOperations(group);
                Debug.LogWarning("[Settlement] Empty: selected area is too small, sloped, or occupied.");
                return null;
            }
            // Маркер для мережі доріг: вибираємо відкритий край центральної вулиці.
            var anchor = new GameObject("RoadAnchor");
            anchor.transform.SetParent(root.transform, false);
            Vector3 road = center;
            Vector3[] directions=preset==SettlementPreset.Village?new[]{Vector3.right,Vector3.left}:
                new[]{Vector3.right,Vector3.left,Vector3.forward,Vector3.back};
            foreach(var direction in directions)
            {
                var candidate=center+direction*Mathf.Max(3,radius-3);
                if(!PlayableMapBounds.ContainsXZ(candidate,2,2)||!TryGround(candidate,out var surface)||
                    Occupied(surface.point+Vector3.up,new Vector3(1.5f,1,1.5f),Quaternion.identity,
                        LayerMask.GetMask("Building","Obstacle")))continue;
                road=surface.point;break;
            }
            anchor.transform.position = road;
            Undo.RegisterCreatedObjectUndo(anchor, "Add road anchor");
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(root.scene);
            Selection.activeGameObject = root;
            Debug.Log($"[Settlement] {preset}: buildings={placed} details={details}; seed={seed}. Roadways and old map preserved.");
            return root;
        }

        private static List<Bounds> CollectReservations()
        {
            var result = new List<Bounds>();
            var roots = SceneManager.GetActiveScene().GetRootGameObjects();
            IEnumerable<T> Components<T>() where T : Component =>
                roots.SelectMany(root => root.GetComponentsInChildren<T>(true));
            bool bounded=PlayableMapBounds.TryGetBounds(out var mapBounds);
            foreach (var spawn in Components<PlayerStartPoint>())
            {
                result.Add(new Bounds(spawn.transform.position,new Vector3(36,10,36)));
                if(bounded)result.Add(new Bounds(new Vector3(mapBounds.center.x,spawn.transform.position.y,spawn.transform.position.z),
                    new Vector3(mapBounds.size.x,10,7)));
            }
            if(bounded)result.Add(new Bounds(new Vector3(0,0,mapBounds.center.z),new Vector3(7,10,mapBounds.size.z)));
            if(SceneManager.GetActiveScene().name=="Battlefield_MechanicsRange")
                foreach(int side in new[]{-1,1})
                {
                    result.Add(new Bounds(new Vector3(49*side,0,0),new Vector3(22,10,100)));
                    result.Add(new Bounds(new Vector3(25*side,0,0),new Vector3(14,10,58)));
                    result.Add(new Bounds(new Vector3(21*side,0,-48),new Vector3(30,10,10)));
                }
            foreach(var interior in Components<BattlefieldInterior>())
            {
                if(!TryWorldBounds(interior.gameObject,out var b))continue;
                var entries=interior.transform.Find("EntryPoints");
                if(entries)foreach(Transform door in entries)
                {
                    var direction=door.position-interior.transform.position;direction.y=0;
                    b.Encapsulate(new Bounds(door.position+direction.normalized*3,new Vector3(3,2,3)));
                }
                b.Expand(1);result.Add(b);
            }
            foreach (var point in Components<OutpostCaptureZone>())
            {
                var box = point.GetComponent<BoxCollider>();
                var b = box ? box.bounds : new Bounds(point.transform.position,new Vector3(22,8,22));
                b.Expand(3); result.Add(b);
            }
            foreach (var root in roots)
            {
                if (!root.activeInHierarchy) continue;
                // Загальна рамка вигнутої мережі перекрила б і вільні ділянки між дорогами.
                if (root.TryGetComponent<RoadNetworkNavigation>(out var network) && network.Corridors.Count > 0)
                {
                    // Після видалення дороги декор повернеться, а великі групи дерев
                    // можуть виступати за межі самого дорожнього полотна.
                    foreach (var hidden in network.ClearedClutter)
                        if (hidden && hidden.scene == root.scene && RoadNetworkSurface.TryBounds(hidden, out var footprint))
                            result.Add(footprint);
                    foreach (var segment in network.Corridors)
                    {
                        var bounds = new Bounds(segment.A, Vector3.zero);
                        bounds.Encapsulate(segment.B);
                        bounds.Expand(2f * (segment.HalfWidth + 1f));
                        result.Add(bounds);
                    }
                    continue;
                }
                foreach (var t in root.GetComponentsInChildren<Transform>())
                {
                    if (t.name.StartsWith("Road", StringComparison.Ordinal) && t.name != "RoadAnchor" ||
                        t.name == "RiverLandscape" || t.name.StartsWith("Settlement_Zone_",StringComparison.Ordinal) ||
                        t.name.StartsWith("Ridge_",StringComparison.Ordinal))
                    {
                        if (TryWorldBounds(t.gameObject,out var b)) { b.Expand(2); result.Add(b); }
                    }
                }
            }
            return result;
        }

        private static bool TryWorldBounds(GameObject go, out Bounds b)
        {
            b = default; bool found=false;
            foreach (var r in go.GetComponentsInChildren<Renderer>(false))
            {
                if (!found) { b=r.bounds; found=true; } else b.Encapsulate(r.bounds);
            }
            return found;
        }

        private static Bounds LocalBounds(GameObject prefab, bool reserveDoors)
        {
            bool found=false; var b = new Bounds(Vector3.zero, Vector3.zero);
            var ruins = prefab.transform.Find("DestroyedVisual");
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!filter.sharedMesh || (ruins && filter.transform.IsChildOf(ruins))) continue;
                var mesh = filter.sharedMesh.bounds;
                for (int x=-1;x<=1;x+=2) for (int y=-1;y<=1;y+=2) for (int z=-1;z<=1;z+=2)
                {
                    var p=mesh.center+Vector3.Scale(mesh.extents,new Vector3(x,y,z));
                    p=prefab.transform.InverseTransformPoint(filter.transform.TransformPoint(p));
                    if (!found) { b=new Bounds(p,Vector3.zero);found=true; } else b.Encapsulate(p);
                }
            }
            if (reserveDoors && prefab.transform.Find("EntryPoints") is { } entries)
                foreach (Transform door in entries)
                {
                    var p = prefab.transform.InverseTransformPoint(door.position);
                    var direction = new Vector3(p.x,0,p.z).normalized;
                    b.Encapsulate(new Bounds(p + direction*2.5f,new Vector3(3,1,3)));
                }
            return found ? b : new Bounds(Vector3.up,Vector3.one*2);
        }

        private static bool OverlapXZ(Bounds a,Bounds b) => a.min.x < b.max.x && a.max.x > b.min.x &&
            a.min.z < b.max.z && a.max.z > b.min.z;

        private static bool TryPlace(GameObject prefab, Transform parent, Vector3 point, float yaw, float scale,
            float padding, Vector3 center, float radius, SettlementPreset preset, List<Bounds> occupied,
            out GameObject go, out Bounds world)
        {
            go = null; world = default;
            var local = LocalBounds(prefab, true);
            var extents = local.extents * scale;
            var rotation = Quaternion.Euler(0,yaw,0);
            Vector3 offset = rotation*(local.center*scale);
            float low=float.PositiveInfinity, high=float.NegativeInfinity;
            for (int i=0;i<5;i++)
            {
                int x=i==4 ? 0 : (i%2==0 ? -1 : 1), z=i==4 ? 0 : (i/2==0 ? -1 : 1);
                var p = point + rotation*(Vector3.Scale(local.center,new Vector3(scale,0,scale)) +
                    new Vector3(x*extents.x,0,z*extents.z));
                if (!TryGround(p,out var surface) || Vector3.Angle(surface.normal,Vector3.up)>=10f) return false;
                low=Mathf.Min(low,surface.point.y); high=Mathf.Max(high,surface.point.y);
            }
            if (high-low > 1.1f) return false;
            point.y = low - local.min.y*scale - .04f;
            var half = extents + new Vector3(padding,.12f,padding);
            var hx = rotation * Vector3.right; var hz=rotation * Vector3.forward;
            float wx=Mathf.Abs(hx.x)*half.x+Mathf.Abs(hz.x)*half.z;
            float wz=Mathf.Abs(hx.z)*half.x+Mathf.Abs(hz.z)*half.z;
            world=new Bounds(point+offset,new Vector3(wx*2,Mathf.Max(.25f,half.y*2),wz*2));
            if (!PlayableMapBounds.ContainsXZ(world.center, wx, wz)) return false;
            var far = new Vector2(Mathf.Abs(world.center.x-center.x)+wx,Mathf.Abs(world.center.z-center.z)+wz);
            if (far.sqrMagnitude>radius*radius) return false;
            float lane = preset==SettlementPreset.Industrial ? 3.5f : 3f;
            if (Mathf.Abs(world.center.z-center.z)<lane+wz ||
                (preset!=SettlementPreset.Village && Mathf.Abs(world.center.x-center.x)<lane+wx)) return false;
            foreach(var other in occupied) if(OverlapXZ(world,other)) return false;
            var mask=~LayerMask.GetMask("Ground","Ignore Raycast");
            if(Occupied(point+offset,half,rotation,mask)) return false;
            go=(GameObject)PrefabUtility.InstantiatePrefab(prefab,parent);
            go.transform.SetPositionAndRotation(point,rotation);
            go.transform.localScale=Vector3.one*scale;
            PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
            Undo.RegisterCreatedObjectUndo(go,"Place settlement object");
            occupied.Add(world);
            Physics.SyncTransforms();
            return true;
        }

        private static void ConfigureDestructible(GameObject go,float hp,bool fence)
        {
            var ruins=go.transform.Find("DestroyedVisual");
            Bounds b=LocalBounds(go,false);
            if (!ruins)
            {
                var rubble = new GameObject("DestroyedVisual");
                rubble.transform.SetParent(go.transform,false);
                // Простий низький завал для fallback перешкоди; використовує той самий матеріал.
                var piece=GameObject.CreatePrimitive(PrimitiveType.Cube);
                piece.name="Rubble"; piece.transform.SetParent(rubble.transform,false);
                piece.transform.localPosition=new Vector3(b.center.x,.12f,b.center.z);
                piece.transform.localScale=new Vector3(Mathf.Max(.7f,b.size.x*.55f),.24f,Mathf.Max(.55f,b.size.z*.35f));
                piece.transform.localRotation=Quaternion.Euler(0,8,7);
                Object.DestroyImmediate(piece.GetComponent<Collider>());
                var material=go.GetComponentInChildren<MeshRenderer>()?.sharedMaterial;
                if(material)piece.GetComponent<MeshRenderer>().sharedMaterial=material;
                rubble.SetActive(false); ruins=rubble.transform;
            }
            var interior=go.GetComponent<BattlefieldInterior>(); if(!interior) interior=go.AddComponent<BattlefieldInterior>();
            var so=new SerializedObject(interior);
            var roof=go.transform.Find("Roof");
            var slots=go.transform.Find("InteriorSlots");
            var entries=go.transform.Find("EntryPoints");
            bool garrisonable=!fence&&roof&&slots&&slots.childCount>0&&entries&&entries.childCount>0;
            so.FindProperty("_roof").objectReferenceValue=garrisonable?roof:null;
            so.FindProperty("_slots").objectReferenceValue=garrisonable?slots:null;
            so.FindProperty("_destroyedVisual").objectReferenceValue=ruins.gameObject;
            var size=new Vector3(Mathf.Max(1,b.size.x-1),Mathf.Clamp(b.size.y,1,3),Mathf.Max(.6f,b.size.z-1));
            // Внутрішня зона не повинна включати зовнішні декорації; точні розміри стін мають перевагу.
            if(!fence && go.transform.Find("Walls/East") is { } east &&
                go.transform.Find("Walls/NorthEast") is { } north)
            {
                size.x=Mathf.Abs(east.localPosition.x)*2; size.z=Mathf.Abs(north.localPosition.z)*2;
            }
            so.FindProperty("_volumeCenter").vector3Value=new Vector3(b.center.x,size.y*.5f,b.center.z);
            so.FindProperty("_volumeSize").vector3Value=size;
            so.FindProperty("_maxHealth").floatValue=hp;
            so.ApplyModifiedPropertiesWithoutUndo();

            if(!go.GetComponent<DestructibleBuilding>()) go.AddComponent<DestructibleBuilding>();
            SetCover(go,fence?CoverGrade.Light:CoverGrade.Heavy);
            var selector=go.transform.Find("InteriorSelection");
            if(!selector)
            {
                selector=new GameObject("InteriorSelection").transform; selector.SetParent(go.transform,false);
                selector.gameObject.layer=LayerMask.NameToLayer("Building");
                var trigger=selector.gameObject.AddComponent<BoxCollider>(); trigger.isTrigger=true;
                trigger.center=new Vector3(b.center.x, size.y*.5f,b.center.z);trigger.size=new Vector3(Mathf.Max(.5f,b.size.x),size.y,Mathf.Max(.5f,b.size.z));
            }
            Carve(go,ruins);
            EnsureRuinCover(ruins,b.size);
            ruins.gameObject.SetActive(false);
        }

        private static void ConfigureClutter(GameObject go)
        {
            if(!go.GetComponent<BattlefieldCover>()) SetCover(go,CoverGrade.Light);
            Carve(go,go.transform.Find("DestroyedVisual"));
        }

        private static void SetCover(GameObject go,CoverGrade grade)
        {
            var cover=go.GetComponent<BattlefieldCover>(); if(!cover) cover=go.AddComponent<BattlefieldCover>();
            var so=new SerializedObject(cover);
            so.FindProperty("_grade").intValue=(int)grade;so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Carve(GameObject go,Transform ruins)
        {
            foreach(var collider in go.GetComponentsInChildren<Collider>(false))
            {
                if(collider.isTrigger|| (ruins&&collider.transform.IsChildOf(ruins)))continue;
                string name="SettlementNavCarve_"+Array.IndexOf(collider.GetComponents<Collider>(),collider);
                if(collider.transform.Find(name)||collider.transform.Find("NavCarve")||collider.transform.Find("Trunk")) continue;
                if(collider is not BoxCollider && collider is not CapsuleCollider) continue;
                var at=new GameObject(name);
                at.transform.SetParent(collider.transform,false);
                var obstacle=at.AddComponent<NavMeshObstacle>();
                if(collider is BoxCollider box)
                {
                    obstacle.shape=NavMeshObstacleShape.Box; obstacle.size=box.size; obstacle.center=box.center;
                }
                else if(collider is CapsuleCollider capsule)
                {
                    obstacle.shape=NavMeshObstacleShape.Capsule; obstacle.radius=capsule.radius;
                    obstacle.height=capsule.height; obstacle.center=capsule.center;
                }
                obstacle.carving=true;obstacle.carveOnlyStationary=true;
            }
        }

        private static void EnsureRuinCover(Transform ruins,Vector3 size)
        {
            if(!ruins||ruins.Find("RubbleCover"))return;
            var cover=new GameObject("RubbleCover"){layer=LayerMask.NameToLayer("Obstacle")};
            cover.transform.SetParent(ruins,false);cover.transform.localPosition=new Vector3(size.x*.32f,.2f,-size.z*.24f);
            var box=cover.AddComponent<BoxCollider>();box.size=new Vector3(Mathf.Clamp(size.x*.18f,.25f,1.35f),.4f,Mathf.Clamp(size.z*.13f,.2f,.9f));
            SetCover(cover,CoverGrade.Light);
            // Не створюємо NavMeshObstacle: малий уламок на краю лишає основний прохід.
        }

        [MenuItem("Tools/Validate RTS Settlement Generator")]
        public static void ValidateEditorGeneration()
        {
            var previous=SceneManager.GetActiveScene();
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                var ground=GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.name="TestGround";ground.layer=LayerMask.NameToLayer("Ground");
                ground.transform.position=new Vector3(1030,0,1000);
                ground.transform.localScale=Vector3.one*36;
                var roads = new GameObject(RoadNetworkNavigation.RootName).AddComponent<RoadNetworkNavigation>();
                var corridors = new RoadNetworkNavigation.Corridor[2];
                for (int i = 0; i < corridors.Length; i++)
                {
                    var strip = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    strip.transform.SetParent(roads.transform, false);
                    strip.name = "Road_" + i;
                    strip.transform.position = ground.transform.position + Vector3.forward * (i == 0 ? -70f : 70f);
                    strip.transform.localScale = new Vector3(350f, .02f, 6f);
                    Object.DestroyImmediate(strip.GetComponent<Collider>());
                    var offset = Vector3.right * 175f;
                    corridors[i] = new RoadNetworkNavigation.Corridor(strip.transform.position - offset,
                        strip.transform.position + offset, 3f, true);
                }
                var cluster = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cluster.transform.position = ground.transform.position + Vector3.forward * 77f;
                cluster.transform.localScale = new Vector3(4f, 2f, 12f);
                cluster.SetActive(false);
                roads.Configure(corridors, new[] { cluster }, false, 1f);
                Physics.SyncTransforms();
                var reserved = CollectReservations();
                if (!reserved.Any(b => OverlapXZ(b, new Bounds(cluster.transform.position, Vector3.one))))
                    throw new InvalidOperationException("Не зарезервовано місце для відновлення прихованого декору.");
                if (!reserved.Any(b => OverlapXZ(b, new Bounds(ground.transform.position + Vector3.forward * 70f, Vector3.one))) ||
                    reserved.Any(b => OverlapXZ(b, new Bounds(ground.transform.position, Vector3.one))))
                    throw new InvalidOperationException("Межі двох доріг мають залишити вільну ділянку між ними.");
                GameObject latest=null;
                int existing=0;
                foreach(SettlementPreset preset in Enum.GetValues(typeof(SettlementPreset)))
                {
                    Vector3 center=new Vector3(920+110*(int)preset,0,1000);
                    // Візуальна дорога без колайдера: саме footprint-резервація має її захищати.
                    var road=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    road.name="RoadEditorProbe_"+preset;
                    road.transform.position=center+Vector3.right*14+Vector3.forward*14;
                    road.transform.localScale=new Vector3(8,.02f,8);
                    Object.DestroyImmediate(road.GetComponent<Collider>());
                    Physics.SyncTransforms();
                    latest=Generate(preset,center,45,128+(int)preset,true);
                    if(!latest||!latest.transform.Find("RoadAnchor"))
                        throw new InvalidOperationException("No valid settlement: "+preset);
                    var buildings=latest.GetComponentsInChildren<BattlefieldInterior>();
                    if(buildings.Length==0)throw new InvalidOperationException("Missing damage authority: "+preset);
                    foreach(var b in buildings)
                    {
                        if(!b.GetComponent<DestructibleBuilding>())
                            throw new InvalidOperationException("Missing destruction presentation: "+b.name);
                        if(TryWorldBounds(b.gameObject,out var bounds)&&OverlapXZ(bounds,road.GetComponent<Renderer>().bounds))
                            throw new InvalidOperationException("Road overlap: "+b.name);
                    }
                    existing+=buildings.Length;
                }
                Undo.PerformUndo();
                if(latest)throw new InvalidOperationException("Settlement Undo did not remove the group.");
                Debug.Log("[Settlement] PASS presets=3 destructible="+existing+" road-reservations=3 undo=1");
            }
            finally
            {
                if(previous.IsValid()&&previous.isLoaded) SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene,true);
            }
        }

        /// <summary>Безпечна інтеграція з чинними картами: лише VFX і мале укриття, без нової забудови.</summary>
        public static void ApplyExistingMaps()
        {
            int changed=0;
            foreach (var path in global::BattlefieldMapsBuilder.ExistingScenePaths())
            {
                var scene=EditorSceneManager.OpenScene(path,OpenSceneMode.Single);
                foreach (var building in Object.FindObjectsByType<BattlefieldInterior>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                {
                    if(building.GetComponent<BuildingHealth>())continue;
                    var ruins=building.transform.Find("DestroyedVisual");
                    if(!ruins)continue;
                    if(!building.GetComponent<DestructibleBuilding>()) { building.gameObject.AddComponent<DestructibleBuilding>();changed++; }
                    var b=LocalBounds(building.gameObject,false);
                    EnsureRuinCover(ruins,b.size);
                }
                EditorSceneManager.MarkSceneDirty(scene);
                if(!EditorSceneManager.SaveScene(scene))throw new IOException(path);
            }
            Debug.Log("[Settlement] Integrated collapse on existing neutral structures=" + changed);
        }
    }
}
