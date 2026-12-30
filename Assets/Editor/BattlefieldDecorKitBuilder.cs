using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using static UnityEngine.Mathf;

public static class BattlefieldDecorKitBuilder
{
    private const string Art = "Assets/Art/Battlefield";
    private const string Prefabs = "Assets/Prefabs/Battlefield";
    private const float Sill = .92f, Lintel = 2.4f;
    private const float Mullion = .26f, Jamb = .4f;
    private static readonly int[] Sides = { -1, 1 };

    [MenuItem("Strategy/Battlefield/Build decor kit")]
    public static void BuildAll()
    {
        int obstacle = LayerMask.NameToLayer("Obstacle");
        if (obstacle < 0) throw new InvalidOperationException("У проєкті відсутній шар Obstacle.");
        Folder("Assets/Art", "Battlefield");
        Folder("Assets/Prefabs", "Battlefield");
        Material finish = Finish();
        Scene preview = EditorSceneManager.NewPreviewScene();
        try
        {
            Build("RuinHouse", k => Building(k, true));
            Build("Warehouse", k => Building(k, false));
            Build("Clinic", k => Building(k, false, 1));
            Build("Substation", k => Building(k, false, 2));
            Build("TransitHall", k => Building(k, false, 3));
            Build("WatchTower", Tower);
            Build("CoverBarrier", Barrier);
            Build("CrateStack", Crates);
            Build("RockCluster", Rocks);
            Build("TreeCluster", Trees);
            Build("RoadStraight", k => Road(k, false), true);
            Build("RoadCrossing", k => Road(k, true), true);
            Build("RoadTee", k => Road(k, true, true), true);
            Build("RoadEnd", Terminal, true);
            Build("RoadExit", k => Road(k, false), true);
        }
        finally { EditorSceneManager.ClosePreviewScene(preview); }

        void Build(string id, Action<Model> draw, bool road = false)
        {
            string path = $"{Prefabs}/{id}.prefab";
            if (File.Exists(path))
            {
                if (road || id == "RockCluster")
                {
                    var mesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{Art}/{id}.asset");
                    var existing = new GameObject(id);
                    SceneManager.MoveGameObjectToScene(existing, preview);
                    var updated = new Model(existing);
                    draw(updated);
                    updated.Body.Write(mesh, Vector3.zero);
                    EditorUtility.SetDirty(mesh);
                }
                return;
            }
            var root = new GameObject(id) { layer = road ? 0 : obstacle };
            SceneManager.MoveGameObjectToScene(root, preview);
            var model = new Model(root);
            draw(model);
            model.Attach(finish, road);
            PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
            if (!saved) throw new IOException($"Не вдалося зберегти {path}");
        }
    }

    [MenuItem("Strategy/Battlefield/Rebuild window buildings")]
    public static void RebuildWindowBuildings()
    {
        foreach (string id in new[] { "RuinHouse", "Warehouse" })
        {
            string path = $"{Prefabs}/{id}.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var kit = new Model(root, true);
                Building(kit, id == "RuinHouse");
                kit.UpdateWalls();
                PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                if (!saved) throw new IOException($"Не вдалося оновити {path}");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }

    private static void Folder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name) &&
            string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, name)))
            throw new IOException($"Не вдалося створити {parent}/{name}");
    }

    private static GameObject Child(GameObject parent, string name)
    {
        var obj = new GameObject(name) { layer = parent.layer };
        obj.transform.SetParent(parent.transform, false);
        return obj;
    }

    // Повторний виклик доповнює комплект і не перезаписує відредаговані вручну ресурси.
    private static T Asset<T>(string file, Func<T> create) where T : UnityEngine.Object
    {
        string path = Art + "/" + file;
        var existing = AssetDatabase.LoadAssetAtPath<T>(path);
        if (existing) return existing;
        if (File.Exists(path)) throw new IOException($"Файл уже зайнятий: {path}");
        T value = create();
        value.name = Path.GetFileNameWithoutExtension(file);
        AssetDatabase.CreateAsset(value, path);
        return value;
    }

    private enum Paint
    {
        Void, Iron, Steel, Alloy, Slate, Porcelain, Ivory, Teal,
        Bronze, Copper, Glass, Sky, Amber, Rust, Ash, Plaster,
        Asphalt, Patch, Line, Paving, Cement, Dust, Coal, Shale,
        Granite, Sandstone, Bark, Twig, Pine, Fern, Sage, Grass
    }

    private static readonly uint[] Colors =
    {
        0x191f23, 0x30393e, 0x535f61, 0x929d99, 0x465458, 0x999b8d, 0xd8d3b9, 0x376962,
        0x977e55, 0xac7149, 0x20363f, 0x76b9bf, 0xe2a34b, 0x814936, 0x46433f, 0xb1a999,
        0x414748, 0x363d3f, 0xc4c2af, 0x717977, 0x85857a, 0x9c9078, 0x424542, 0x656964,
        0x85877e, 0xa4a08b, 0x54463a, 0x846c50, 0x304c43, 0x47654a, 0x698255, 0x93a061
    };

    private static Material Finish() => Asset("Frontier.mat", () =>
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!shader) throw new InvalidOperationException("Не знайдено шейдер URP Lit.");
        var material = new Material(shader) { enableInstancing = true };
        material.SetTexture("_BaseMap", Asset("Patina.asset", () => Atlas(false)));
        material.SetTexture("_MetallicGlossMap", Asset("Surface.asset", () => Atlas(true)));
        material.SetFloat("_Smoothness", 1);
        material.EnableKeyword("_METALLICSPECGLOSSMAP");
        return material;
    });

    // Спільний атлас дає один матеріал на сітку. Відступи UV і чотири рівні деталізації
    // не дають сусіднім зразкам фарби потрапити на грані при віддаленні камери.
    private static Texture2D Atlas(bool mask)
    {
        const int size = 64, width = size * 8, height = size * 4;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, 4, mask)
        {
            wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear
        };
        var pixels = new Color32[width * height];
        var rng = new System.Random(413);
        for (int i = 0; i < Colors.Length; i++)
        {
            uint rgb = Colors[i];
            var paint = (Paint)i;
            bool metal = i < 10 && paint != Paint.Porcelain;
            float polish = paint == Paint.Glass ? .83f : metal ? .39f : .14f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float grain = (float)rng.NextDouble() - .5f;
                float stain = PerlinNoise(i * 9 + x * .094f, y * .075f) - .5f;
                float tone = 1 + stain * .28f + grain * .15f;
                if (metal && grain > .37f && stain > .15f) tone += .36f;
                if (paint == Paint.Glass) tone = .77f + .65f * y / size + .16f * Sin((x + y) * .17f);
                int index = (y + i / 8 * size) * width + x + i % 8 * size;
                pixels[index] = mask
                    ? new Color(metal ? .38f : .02f, 0, 0, polish - stain * .15f)
                    : new Color((rgb >> 16) * tone / 255f, ((rgb >> 8) & 255) * tone / 255f,
                        (rgb & 255) * tone / 255f, 1);
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply();
        return texture;
    }

    private static Vector3 V(float x, float y, float z) => new(x, y, z);

    private sealed class Model
    {
        public readonly GameObject Root;
        public readonly Geometry Body = new();
        private readonly List<(GameObject target, Geometry mesh)> parts = new();
        public bool Updating { get; }
        public Model(GameObject root, bool reuse = false)
        {
            Root = root;
            Updating = reuse;
        }

        public GameObject Node(GameObject parent, string name)
        {
            if (!Updating) return Child(parent, name);
            var node = parent.transform.Find(name);
            if (!node) throw new InvalidOperationException($"Відсутній вузол {parent.name}/{name}");
            return node.gameObject;
        }

        public Geometry Part(string name, Vector3 pivot, Vector3 size = default, GameObject group = null)
        {
            var obj = Node(group ? group : Root, name);
            if (!Updating) obj.transform.localPosition = pivot;
            if (!Updating && size != Vector3.zero)
            {
                var collider = obj.AddComponent<BoxCollider>();
                collider.center = Vector3.up * (size.y * .5f);
                collider.size = size;
            }
            var mesh = new Geometry();
            parts.Add((obj, mesh));
            return mesh;
        }

        public void Attach(Material material, bool road)
        {
            Body.Attach(Root, Root.name, material, road);
            foreach (var part in parts)
                part.mesh.Attach(part.target, Root.name + "_" + part.target.name, material, false);
        }

        public void UpdateWalls()
        {
            // Зберігаємо самі вузли й ресурси, щоб посилання зі сцен та їх перевизначення лишились чинними.
            var walls = Root.transform.Find("Walls");
            foreach (var (target, geometry) in parts)
            {
                if (target.transform.parent != walls && target.name != "Details") continue;
                string path = $"{Art}/{Root.name}_{target.name}.asset";
                var mesh = target.GetComponent<MeshFilter>().sharedMesh;
                if (!mesh || AssetDatabase.GetAssetPath(mesh) != path)
                    throw new InvalidOperationException($"Неочікувана сітка для {path}");
                geometry.Write(mesh, target.transform.localPosition);
                EditorUtility.SetDirty(mesh);
                AssetDatabase.SaveAssetIfDirty(mesh);
                mesh.UploadMeshData(false);
            }
        }

        public void Solid(float x, float z, float width, float height, float depth)
        {
            var box = Root.AddComponent<BoxCollider>();
            box.center = V(x, height * .5f, z);
            box.size = V(width, height, depth);
        }
    }

    private sealed class Geometry
    {
        private readonly List<Vector3> points = new();
        private readonly List<Vector2> uv = new();
        private readonly List<int> faces = new();

        public void Attach(GameObject target, string id, Material material, bool road)
        {
            if (points.Count == 0) return;
            var mesh = Asset(id + ".asset", () =>
            {
                var surface = new Mesh();
                Write(surface, target.transform.localPosition);
                return surface;
            });
            target.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = target.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (road) renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        public void Write(Mesh surface, Vector3 pivot)
        {
            // Геометрія записана в просторі всієї споруди, а кожна секція має власну опору.
            var local = new Vector3[points.Count];
            for (int i = 0; i < local.Length; i++) local[i] = points[i] - pivot;
            surface.Clear();
            surface.SetVertices(local);
            surface.SetUVs(0, uv);
            surface.SetTriangles(faces, 0);
            surface.RecalculateNormals();
            surface.RecalculateTangents();
            surface.RecalculateBounds();
        }

        public void Face(Paint paint, Vector3 a, Vector3 b, Vector3 c, Vector3? d = null)
        {
            int start = points.Count, slot = (int)paint;
            Vector2 Sample(float u, float v) => new((slot % 8 + u) / 8, (slot / 8 + v) / 4);
            points.Add(a); points.Add(b); points.Add(c);
            uv.Add(Sample(.12f, .12f)); uv.Add(Sample(.12f, .88f)); uv.Add(Sample(.88f, .88f));
            faces.Add(start); faces.Add(start + 1); faces.Add(start + 2);
            if (!d.HasValue) return;
            points.Add(d.Value); uv.Add(Sample(.88f, .12f));
            faces.Add(start); faces.Add(start + 2); faces.Add(start + 3);
        }

        // Кільця перерізів обходяться від +X до +Z. Окремі вершини зберігають гострі грані.
        public void Band(Paint paint, Vector3[] low, Vector3[] high)
        {
            for (int i = 0; i < low.Length; i++)
            {
                int j = (i + 1) % low.Length;
                Face(paint, low[i], high[i], high[j], low[j]);
            }
        }

        public void Cap(Paint paint, Vector3[] ring, bool top)
        {
            for (int i = 1; i < ring.Length - 1; i++)
                Face(paint, ring[0], ring[top ? i + 1 : i], ring[top ? i : i + 1]);
        }

        public void Box(Paint paint, float x, float bottom, float z, float w, float h, float d,
            float cut = 0, float yaw = 0, float taper = 1, float roll = 0, float pitch = 0)
        {
            var rotation = Quaternion.Euler(pitch, yaw, roll);
            var center = V(x, bottom + h * .5f, z);
            Vector3[] Ring(float height, float scale)
            {
                float a = w * .5f, b = d * .5f, r = Min(cut, Min(a, b) * .92f);
                Vector3 P(float u, float v) => center + rotation * V(u * scale, height, v * scale);
                if (r <= 0) return new[] { P(-a,-b), P(a,-b), P(a,b), P(-a,b) };
                return new[] { P(-a+r,-b), P(a-r,-b), P(a,-b+r), P(a,b-r),
                    P(a-r,b), P(-a+r,b), P(-a,b-r), P(-a,-b+r) };
            }
            var low = Ring(-h * .5f, 1);
            var high = Ring(h * .5f, taper);
            Band(paint, low, high);
            Cap(paint, low, false);
            Cap(paint, high, true);
        }

        public void Rod(Paint paint, Vector3 a, Vector3 b, float radius, float end = -1, int sides = 6)
        {
            var q = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
            var low = new Vector3[sides];
            var high = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float angle = 2 * PI * i / sides;
                var axis = q * V(Cos(angle), 0, Sin(angle));
                low[i] = a + axis * radius;
                high[i] = b + axis * (end > 0 ? end : radius);
            }
            Band(paint, low, high);
            Cap(paint, low, false);
            Cap(paint, high, true);
        }
    }

    private static void Building(Model kit, bool ruin, int variant = 0)
    {
        var walls = kit.Node(kit.Root, "Walls");
        float x = ruin ? 3.68f : 5.1f;
        float z = ruin ? 3.05f : 3.8f;
        float gap = ruin ? 1.62f : 2.01f;
        float wall = ruin ? 3.42f : 4.18f;
        int rows = ruin ? 3 : 4;
        if (variant == 1) (x,z,wall,rows) = (4.25f,3.5f,3.45f,3);
        if (variant == 2) (x,z,wall,rows) = (3.8f,4.15f,3.9f,4);
        if (variant == 3) (x,z,wall,rows) = (5.55f,3.1f,3.6f,3);
        if (!kit.Updating) FloorAndEntries(kit, x, z, gap, ruin);
        var slots = kit.Node(kit.Root, "InteriorSlots");
        int index = 0;
        foreach (int side in Sides)
        {
            // Шість окремих стін залишають наскрізний прохід. Підлога й дах суто візуальні.
            string flank = side < 0 ? "West" : "East";
            var panel = kit.Part(flank, V(side*x,0,0), group: walls);
            WindowColliders(walls.transform.Find(flank), true, 2*z, wall, rows);
            SideWall(panel, side, x, z, wall, ruin, rows);
            float mid = (x + gap) * .5f;
            foreach (int end in Sides)
            {
                string name = (end < 0 ? "South" : "North") + flank;
                var p = kit.Part(name, V(side*mid,0,end*z), group: walls);
                WindowColliders(walls.transform.Find(name), false, x-gap, wall, 1);
                Facade(p, side, end, mid, x-gap, z, wall, ruin);
                p.Box(Paint.Iron, side*x, 0, end*z, .56f, wall+.06f, .56f, .09f);
                p.Box(ruin ? Paint.Ash : Paint.Teal, side*x, .18f, end*z, .61f, .62f, .61f, .095f);
                p.Box(Paint.Alloy, side*x, .79f, end*z, .6f, .066f, .6f, .08f);
                p.Box(Paint.Steel, side*(gap+.09f), .02f, end*z, .23f, wall-.02f, .51f, .038f);
                for (int k = 0; k < 3; k++)
                    p.Box(Paint.Amber, side*(gap+.09f), .25f+k*.24f, end*(z+.27f),
                        .18f, .098f, .031f, roll: side*end*24);
            }
            for (int k = 0; k < rows; k++)
            {
                var spot = kit.Node(slots, $"Slot{++index:00}").transform;
                spot.localPosition = V(side*(x-1.04f), 0, WindowAxis(z,rows,k));
                spot.localRotation = Quaternion.LookRotation(Vector3.right*side);
            }
        }
        var roof = kit.Updating ? new Geometry() : kit.Part("Roof", V(0,wall,0));
        var details = kit.Part("Details", Vector3.zero);
        if (variant != 0) DistrictRoof(roof, x, z, wall, variant);
        else if (ruin) BrokenShell(details, roof, x, z, wall);
        else Hangar(details, roof, x, z, wall);
        if (!kit.Updating) Rubble(kit, x, z);
    }

    private static void DistrictRoof(Geometry roof, float x, float z, float h, int variant)
    {
        var trim = variant == 1 ? Paint.Ivory : variant == 2 ? Paint.Copper : Paint.Teal;
        roof.Box(Paint.Iron,0,h-.12f,0,2*x+.8f,.22f,2*z+.9f,.46f);
        roof.Box(trim,0,h+.1f,0,2*x+.6f,.16f,2*z+.6f,.46f);
        roof.Box(Paint.Steel,0,h+.26f,0,2*x,.08f,2*z,.3f);
        foreach (int sign in Sides)
        {
            roof.Box(trim,0,h-.62f,sign*z,4.6f,.54f,.55f,.09f);
            roof.Box(Paint.Iron,0,h-.7f,sign*(z+.62f),4.9f,.13f,1.35f,.13f);
            roof.Box(Paint.Sky,0,h-.65f,sign*(z+1.3f),2.7f,.07f,.04f);
        }
        float y = h+.34f;
        if (variant == 1)
        {
            roof.Rod(Paint.Iron,V(0,y,0),V(0,y+.4f,0),2.83f,2.65f,16);
            roof.Rod(Paint.Ivory,V(0,y+.4f,0),V(0,y+.52f,0),2.53f,2.53f,16);
            roof.Box(Paint.Teal,0,y+.52f,0,3.6f,.04f,1);
            roof.Box(Paint.Teal,0,y+.52f,0,1,.05f,3.6f);
            foreach (int sign in Sides)
                for (int i=-4;i<=4;i++) roof.Box(Paint.Alloy,sign*3.45f,y,i*.65f,.77f,.26f,.52f,.04f);
        }
        else if (variant == 2)
        {
            foreach (int sign in Sides)
            {
                float sx = sign*1.63f;
                roof.Box(Paint.Iron,sx,y,0,2.7f,.44f,7,.32f);
                for(int i=-1;i<=1;i++)
                {
                    float cz = i*2.28f, cap = y+1.2f+(i+1)*.42f;
                    roof.Rod(Paint.Slate,V(sx,y+.4f,cz),V(sx,cap,cz),1.06f,.9f,12);
                    roof.Rod(Paint.Copper,V(sx,cap,cz),V(sx,cap+.2f,cz),.94f,.94f,12);
                    roof.Rod(Paint.Void,V(sx,cap+.2f,cz),V(sx,cap+.24f,cz),.78f,.78f,12);
                    for (int k=-2;k<=2;k++) roof.Box(Paint.Steel,sx,cap+.24f,cz+.23f*k,1.39f,.06f,.08f);
                }
            }
        }
        else
        {
            for (int i=-1;i<=1;i++)
            {
                float cx=3.6f*i;
                roof.Box(Paint.Iron,cx,y,0,3.5f,.89f,5.8f,.09f);
                roof.Box(Paint.Glass,cx,y+.78f,0,3.55f,.14f,5.86f,roll:16);
                for (int j=-3;j<=3;j++) roof.Box(Paint.Alloy,cx,y+.93f,j*.92f,3.65f,.08f,.075f,roll:16);
                roof.Box(Paint.Amber,cx+1.77f,y+1.34f,0,.11f,.07f,5.9f);
            }
        }
    }

    private static void FloorAndEntries(Model kit, float x, float z, float gap, bool ruin)
    {
        var floor = kit.Part("Floor", Vector3.zero);
        floor.Box(Paint.Iron, 0, 0, 0, x*2, .035f, z*2, .16f);
        for (int i = 0; i < 4; i++)
        for (int j = 0; j < 4; j++)
            floor.Box(ruin ? Paint.Cement : Paint.Paving, (i-1.5f)*x*.5f, .035f, (j-1.5f)*z*.5f,
                x*.5f-.035f, .018f, z*.5f-.035f);
        var entries = Child(kit.Root, "EntryPoints");
        foreach (int side in Sides)
        {
            var entry = Child(entries, side < 0 ? "South" : "North").transform;
            entry.localPosition = V(0, 0, side*(z+.96f));
            entry.localRotation = Quaternion.Euler(0, side < 0 ? 0 : 180, 0);
            floor.Box(Paint.Iron, 0, .035f, side*z, 2*gap, .035f, .47f, .05f);
            for (int i = -3; i <= 3; i++)
                floor.Box(Paint.Bronze, i*gap*.245f, .07f, side*z, gap*.132f, .012f, .31f, yaw: 26);
            floor.Box(Paint.Line, side*(gap-.31f), .054f, 0, .066f, .012f, z*2-.58f);
        }
    }

    private static float WindowAxis(float z, int count, int index) => -z + 2*z*(index+.5f)/count;

    private static void WindowColliders(Transform wall, bool lateral, float span, float height, int bays)
    {
        var boxes = wall.GetComponents<BoxCollider>();
        int next = 0;
        void Section(float axis, float bottom, float length, float top, float depth)
        {
            var box = next < boxes.Length ? boxes[next] : wall.gameObject.AddComponent<BoxCollider>();
            next++;
            float y = (bottom+top)*.5f;
            box.center = lateral ? V(0,y,axis) : V(axis,y,0);
            box.size = lateral ? V(depth,top-bottom,length) : V(length,top-bottom,depth);
        }

        // Перший BoxCollider початкової стіни стає підвіконною частиною. При повторній
        // генерації використовуємо ті самі компоненти, не додаючи дублікати рам.
        Section(0,0,span,Sill,.46f);
        Section(0,Lintel,span,height,.42f);
        float edge = lateral ? .28f : Jamb;
        foreach (int sign in Sides)
            Section(sign*(span-edge)*.5f,Sill,edge,Lintel,lateral ? .56f : .38f);
        for (int k=1;k<bays;k++)
            Section(-span*.5f+k*span/bays,Sill,Mullion,Lintel,.54f);
    }

    private static void SideWall(Geometry p, int side, float x, float z, float h, bool ruin, int count)
    {
        float span = 2*z;
        float sx = x*side;
        p.Box(Paint.Steel, sx, 0, 0, .42f, .51f, span);
        p.Box(ruin ? Paint.Plaster : Paint.Slate, sx, .51f, 0, .38f, Sill-.62f, span);
        p.Box(Paint.Alloy, sx, Sill-.11f, 0, .52f, .11f, span);
        p.Box(Paint.Iron, sx, Lintel, 0, .54f, .14f, span);
        p.Box(ruin ? Paint.Cement : Paint.Teal, sx, Lintel+.14f, 0, .38f, h-Lintel-.14f, span);
        p.Box(Paint.Iron, sx, h-.24f, 0, .46f, .22f, span);
        float step = span/count;
        for (int k = 0; k < count; k++)
        {
            float lane = WindowAxis(z,count,k);
            p.Box(ruin ? Paint.Ash : Paint.Alloy,sx+side*.22f,Lintel+.09f,lane,.41f,.08f,step-.22f,.026f);
            p.Box(ruin ? Paint.Rust : Paint.Sky,sx+side*.28f,Lintel+.024f,lane,.032f,.045f,step*.43f);
            if (!ruin)
            {
                p.Box(Paint.Porcelain, sx, 2.82f, lane, .42f, .9f, step-.12f);
                p.Box(Paint.Iron, sx+side*.23f, 2.92f, lane, .08f, .63f, step*.64f);
                for (int l=0; l<4; l++)
                    p.Box(Paint.Steel, sx+side*.29f, 3+l*.14f, lane, .12f, .063f, step*.59f, roll: 18*side);
            }
            if (k == 0) continue;
            p.Box(Paint.Steel, sx, .03f, lane-step*.5f, .54f, h, Mullion);
            p.Box(ruin ? Paint.Ash : Paint.Alloy, sx+side*.29f, .04f, lane-step*.5f, .19f, .86f, .41f, .036f, taper: .65f);
            p.Box(Paint.Bronze,sx+side*.28f,1.02f,lane-step*.5f,.04f,.42f,.094f);
        }
    }

    private static void Facade(Geometry p, int side, int end, float mid, float w, float z, float h, bool ruin)
    {
        float sx = side*mid, front = end*z;
        p.Box(Paint.Steel, sx, 0, front, w, .46f, .48f);
        Paint finish = ruin ? Paint.Plaster : Paint.Porcelain;
        p.Box(finish, sx, .46f, front, w, Sill-.56f, .38f);
        p.Box(Paint.Steel, sx, Sill-.1f, front, w, .1f, .47f);
        p.Box(finish, sx, Lintel, front, w, h-Lintel, .38f);
        foreach (int sign in Sides)
        {
            float jamb = sx+sign*(w-Jamb)*.5f;
            p.Box(finish,jamb,Sill,front,Jamb,Lintel-Sill,.38f);
            p.Box(Paint.Steel,jamb-sign*(Jamb-.067f)*.5f,Sill,front,.067f,Lintel-Sill,.43f);
        }
        p.Box(Paint.Iron, sx, h-.24f, front, w, .22f, .5f);
        p.Box(ruin ? Paint.Rust : Paint.Teal, sx, .64f, front, w, .24f, .402f);
        float outZ = end*(z+.213f);
        p.Box(ruin ? Paint.Ash : Paint.Alloy, sx, Lintel, outZ, w-.5f, .115f, .38f, .045f);
        if (!ruin)
        {
            p.Box(Paint.Iron, sx, 2.94f, outZ, w*.49f, .45f, .11f);
            for (int i=-1; i<=1; i++)
                p.Box(i==0 ? Paint.Amber : Paint.Ivory, sx+i*.26f, 3.02f, outZ+end*.069f, .15f, .27f, .045f, roll: 26*end);
        }
    }

    private static void BrokenShell(Geometry p, Geometry roof, float x, float z, float h)
    {
        // Рваний край обваленого перекриття та оголена арматура уздовж уцілілої стіни.
        float[] depths = { 3.62f, 3.39f, 2.97f, 2.18f, 2.45f, 1.21f, 1.56f, .83f };
        for (int i=0; i<depths.Length; i++)
        {
            float d = depths[i];
            float at = -z + (i+.5f)*z*.25f;
            roof.Box(Paint.Ash, -x+d*.5f-.17f, h, at, d, .23f, z*.25f+.012f);
            roof.Box(Paint.Cement, -x+d*.5f-.17f, h+.22f, at, d-.08f, .068f, z*.25f-.056f);
            roof.Rod(Paint.Rust, V(-x+d-.32f,h+.08f,at), V(-x+d+.42f,h+.06f-.17f*(i%3),at+.08f), .031f);
            float height = i < 4 ? .86f+i*.25f : 1.5f-(i-4)*.39f;
            roof.Box(i%2==0 ? Paint.Cement : Paint.Plaster,-x,h+.23f,at,.36f,height,z*.25f,taper:.94f);
            if (i%2==0)
                roof.Rod(Paint.Iron,V(-x,h+height,at),V(-x+.12f,h+height+.68f,at+.12f),.037f);
        }
        roof.Box(Paint.Iron,-.1f,h+.06f,-z,2*x,.26f,.27f);
        roof.Box(Paint.Copper,1.32f,h+.12f,-z,1.86f,.32f,.33f,roll:6);
        roof.Box(Paint.Steel,x-.18f,h-.05f,-1.2f,.32f,.21f,3.91f,pitch:7);
        roof.Rod(Paint.Copper,V(-x,h+.44f,z-.3f),V(-x*.51f,h+.11f,z-.15f),.069f);
        foreach (int side in Sides)
        {
            p.Box(Paint.Ash, side*(x-.38f), .08f, side*.54f, .37f, .69f, .43f, .045f, roll: side*7);
            for (int i=0;i<11;i++)
            {
                float scale = .19f+.093f*(i%4);
                float loc = Sin(i*32.21f+side)*1.9f;
                p.Box(i%3==0 ? Paint.Rust : i%2==0 ? Paint.Dust : Paint.Shale,
                    side*(x-.36f-.04f*Cos(i*4)), .07f+(i%3)*.04f, loc, scale*.91f, scale*.58f, scale,
                    .066f, yaw:i*31, roll:8*side, pitch:9);
            }
        }
        p.Rod(Paint.Iron,V(x-.48f,.21f,-z+.37f),V(x-.34f,.74f,-z+2.28f),.13f);
    }

    private static void Hangar(Geometry p, Geometry roof, float x, float z, float h)
    {
        foreach (int end in Sides)
        {
            roof.Box(Paint.Iron, 0,h-.75f,end*z,4.3f,.78f,.4f);
            for (int k=0; k<4; k++)
                roof.Box(Paint.Steel,0,h-.73f+k*.18f,end*(z+.21f),3.8f,.126f,.07f);
            roof.Box(Paint.Teal,0,h-.17f,end*(z+.28f),4.82f,.235f,1.13f,.17f);
            roof.Box(Paint.Sky,0,h-.205f,end*(z+.79f),2.9f,.052f,.071f);
            foreach (int side in Sides)
                p.Box(Paint.Steel,side*3.41f,.31f,end*(z-.3f),2.21f,.5f,.29f,.038f);
        }
        foreach (int side in Sides)
        {
            float sx = side*(x*.5f+.11f);
            float slope = -side*11;
            roof.Box(Paint.Iron,sx,h+.375f,0,x+.34f,.29f,z*2+.64f,roll:slope);
            for (int i=0; i<7; i++)
            {
                float lane = (i-3)*(2*z+.58f)/7;
                roof.Box(i==0 || i==6 ? Paint.Teal : Paint.Slate,sx,h+.64f,lane,x+.31f,.127f,1.116f,
                    .04f,roll:slope);
                roof.Box(Paint.Alloy,sx,h+.752f,lane+.557f,x+.29f,.078f,.061f,roll:slope);
            }
            roof.Box(Paint.Steel,side*(x+.17f),h-.086f,0,.26f,.43f,2*z+.71f,.05f);
            foreach (int end in Sides)
            {
                float zz = end*(z+.225f);
                roof.Box(Paint.Porcelain,sx,h+.39f,zz,x+.37f,.34f,.21f,roll:slope);
                float width = x+.03f;
                Vector3 a = V(0,h,end*z), b = V(side*width,h,end*z), c = V(0,h+1.055f,end*z);
                roof.Face(Paint.Slate,a,b,c);
                roof.Face(Paint.Slate,a,c,b);
            }
            for(int j=-1;j<=1;j++)
            {
                float at = j*1.49f;
                roof.Box(Paint.Void,side*2.14f,h+.86f,at,2.58f,.115f,1.34f,.07f,roll:slope);
                for(int k=-1;k<=1;k++)
                    roof.Box(Paint.Glass,side*2.14f,h+.98f,at+k*.39f,2.35f,.052f,.338f,.02f,roll:slope);
                roof.Box(Paint.Alloy,side*2.14f,h+1.029f,at,.058f,.043f,1.22f,roll:slope);
            }
        }
        roof.Box(Paint.Steel,0,h+.98f,0,.66f,.39f,z*2+.66f,.11f);
        roof.Box(Paint.Porcelain,0,h+1.35f,0,.43f,.073f,z*2+.4f,.056f);
        for(int i=-1;i<=1;i++)
            roof.Box(Paint.Teal,0,h+1.422f,i*2.6f,.33f,.031f,1.89f);
    }

    private static void Rubble(Model kit, float x, float z)
    {
        var debris = kit.Part("DestroyedVisual", Vector3.zero);
        kit.Root.transform.Find("DestroyedVisual").gameObject.SetActive(false);
        debris.Box(Paint.Ash,0,0,0,2*x,.13f,2*z,.54f);
        foreach (int s in Sides)
        {
            debris.Box(Paint.Cement,s*(x-.19f),.09f,0,.48f,.44f,1.94f*z,.1f);
            debris.Box(Paint.Iron,s*(x-.27f),.11f,s*(z-.36f),.38f,1.13f,.37f,.036f,roll:9*s);
            debris.Rod(Paint.Rust,V(s*x,.31f,-s*z),V(s*(x-.68f),1.35f,-s*(z-.65f)),.073f);
        }
        var random = new System.Random(318);
        for (int i=0; i<28; i++)
        {
            float a = (float)random.NextDouble()*2-1, b = (float)random.NextDouble()*2-1;
            var color = i%5 == 0 ? Paint.Teal : i%3 == 0 ? Paint.Plaster : Paint.Shale;
            debris.Box(color,a*x*.81f,.13f+.11f*(i%3),b*z*.79f,
                x*(.24f+.075f*(i%4)),.21f,.51f+.13f*(i%4),.11f,i*27,.8f,(i%5-2)*8);
        }
        debris.Box(Paint.Iron,0,.32f,0,x*1.4f,.26f,.31f,.03f,yaw:32,roll:-7);
    }

    private static void Tower(Model kit)
    {
        var frame = kit.Part("Frame", Vector3.zero, V(3.64f,4.29f,3.64f));
        var pod = kit.Part("Cabin",V(0,4.29f,0),V(3.91f,2.21f,3.91f));
        var cap = kit.Part("Roof",V(0,6.5f,0));
        var trim = kit.Part("Details",Vector3.zero);
        frame.Box(Paint.Cement,0,0,0,3.94f,.52f,3.94f,.43f,taper:.92f);
        frame.Box(Paint.Iron,0,.52f,0,2.02f,3.65f,2.02f,.38f,taper:.72f);
        frame.Box(Paint.Steel,0,3.89f,0,4.41f,.41f,4.41f,.38f);
        foreach(int side in Sides)
        {
            foreach(int end in Sides)
            {
                var foot = V(1.55f*side,.39f,1.55f*end);
                var shoulder = V(1.27f*side,4.1f,1.27f*end);
                frame.Rod(Paint.Steel,foot,shoulder,.28f,.18f,8);
                frame.Rod(Paint.Teal,foot,Vector3.Lerp(foot,shoulder,.21f),.32f,.29f,8);
                frame.Rod(Paint.Alloy,V(1.51f*side,.92f,1.51f*end),V(-1.34f*side,3.84f,1.28f*end),.067f);
                frame.Rod(Paint.Iron,V(1.51f*side,.92f,1.51f*end),V(1.28f*side,3.84f,-1.34f*end),.094f);
                pod.Rod(Paint.Iron,V(side*1.69f,4.89f,end*1.69f),V(side*1.87f,6.46f,end*1.87f),.151f);
                trim.Box(Paint.Amber,side*1.83f,4.11f,end*2.2f,.34f,.113f,.041f);
            }
            frame.Box(Paint.Teal,side*.91f,1.02f,0,.16f,1.91f,1.18f,.045f);
            trim.Box(Paint.Iron,side*.38f,.24f,1.93f,.079f,4.18f,.114f);
            trim.Box(Paint.Steel,0,5.17f,side*1.935f,.098f,1.17f,.17f,pitch:side*7);
            trim.Box(Paint.Steel,side*1.935f,5.17f,0,.17f,1.17f,.098f,roll:-side*7);
            trim.Box(Paint.Void,0,4.65f,side*1.967f,1.83f,.25f,.105f);
            trim.Box(Paint.Sky,0,4.72f,side*2.035f,1.41f,.09f,.04f);
        }
        for(int i=0;i<12;i++)
            trim.Rod(Paint.Alloy,V(-.39f,.36f+i*.32f,1.96f),V(.39f,.36f+i*.32f,1.96f),.042f);
        pod.Box(Paint.Porcelain,0,4.29f,0,3.93f,.88f,3.93f,.43f);
        pod.Box(Paint.Iron,0,5.13f,0,4.04f,.17f,4.04f,.43f);
        pod.Box(Paint.Glass,0,5.3f,0,3.76f,.99f,3.76f,.41f,taper:1.09f);
        pod.Box(Paint.Teal,0,6.29f,0,4.32f,.21f,4.32f,.39f);
        cap.Box(Paint.Iron,0,6.5f,0,4.73f,.19f,4.73f,.47f);
        cap.Box(Paint.Porcelain,0,6.69f,0,4.58f,.29f,4.58f,.41f,taper:.9f);
        cap.Box(Paint.Steel,.5f,6.98f,.31f,2.04f,.29f,1.69f,.17f);
        for(int i=0;i<6;i++) cap.Box(Paint.Void,.5f,7.27f,-.27f+i*.223f,1.61f,.048f,.129f);
        cap.Rod(Paint.Iron,V(-1.25f,6.94f,-1.15f),V(-1.25f,9.23f,-1.15f),.098f,.043f);
        cap.Rod(Paint.Amber,V(-1.25f,9.2f,-1.15f),V(-1.25f,9.4f,-1.15f),.078f);
        cap.Box(Paint.Alloy,-1.1f,7.72f,-1.08f,.91f,.69f,.14f,.042f,yaw:-18);
        Rubble(kit,1.91f,1.91f);
    }

    private static void Barrier(Model kit)
    {
        var p = kit.Body;
        kit.Solid(0,0,5.85f,1.43f,1.16f);
        for (int i=-1;i<=1;i++)
        {
            float x = i*1.99f;
            p.Box(Paint.Shale,x,0,0,1.97f,.18f,1.29f,.11f);
            p.Box(Paint.Cement,x,.18f,0,1.95f,.54f,1.25f,.095f,taper:.79f);
            p.Box(Paint.Porcelain,x,.69f,0,1.61f,.68f,.73f,.082f);
            p.Box(Paint.Iron,x,1.37f,0,1.81f,.12f,.82f,.09f);
            p.Box(Paint.Teal,x,1.49f,0,1.63f,.046f,.66f,.055f);
            foreach (int side in Sides)
            {
                p.Box(Paint.Steel,x+.89f*side,.11f,0,.19f,1.35f,.93f,.044f);
                p.Box(Paint.Void,x,.91f,.37f*side,1.43f,.29f,.044f);
                for (int k=-2;k<=2;k++)
                    p.Box(Paint.Amber,x+k*.253f,.93f,.402f*side,.14f,.24f,.027f,roll:side*29);
                p.Box(Paint.Ash,x,.22f,.607f*side,.65f,.091f,.042f);
            }
        }
    }

    private static void Crates(Model kit)
    {
        var p = kit.Body;
        kit.Solid(0,0,4.61f,1.48f,3.33f);
        kit.Solid(0,0,2.21f,2.76f,1.64f);
        foreach(int s in Sides)
            p.Box(Paint.Iron,0,0,s*1.03f,4.68f,.19f,.26f,.041f);
        p.Box(Paint.Steel,0,.19f,0,4.72f,.12f,3.48f,.12f);
        foreach(int side in Sides)
        foreach(int end in Sides)
            Case(p,1.154f*side,.31f,.848f*end,side==end ? Paint.Slate : Paint.Teal);
        Case(p,0,1.54f,0,Paint.Dust);
    }

    private static void Case(Geometry p, float x, float y, float z, Paint paint)
    {
        p.Box(Paint.Iron,x,y,z,2.21f,1.23f,1.6f,.14f);
        p.Box(paint,x,y+.091f,z,2.23f,.97f,1.62f,.16f);
        p.Box(paint,x,y+1.23f,z,1.68f,.049f,1.11f,.092f);
        foreach (int s in Sides)
        {
            p.Box(Paint.Iron,x+s*.77f,y+.06f,z,.119f,1.24f,1.67f,.035f);
            p.Box(Paint.Alloy,x+s*.77f,y+1.298f,z,.129f,.023f,.51f);
            p.Box(Paint.Void,x,y+.48f,z+.811f*s,.89f,.39f,.047f);
            p.Box(Paint.Amber,x-.24f,y+.567f,z+.848f*s,.24f,.191f,.035f);
            p.Box(Paint.Ivory,x+.137f,y+.61f,z+.844f*s,.36f,.103f,.028f);
            for(int i=-1;i<=1;i++)
                p.Box(Paint.Steel,x+s*1.124f,y+.29f,z+i*.313f,.064f,.55f,.14f,.012f);
        }
    }

    private static void Rocks(Model kit)
    {
        var p = kit.Body;
        kit.Solid(-.98f,.08f,3.05f,2.12f,3.22f);
        kit.Solid(1.43f,-.14f,1.87f,1.23f,2.48f);
        // Кілька нахилених пластів з осипом замість гладкої брили.
        for (int i=0;i<6;i++)
        {
            float h=2.65f-i*.32f;
            float x=-1.68f+i*.29f;
            p.Box(i%2==0?Paint.Shale:Paint.Coal,x,-.07f,.15f,.65f,h,2.67f-i*.12f,.22f,
                yaw:9+i*3,taper:.81f,roll:-9,pitch:8);
            p.Box(i%2==0?Paint.Granite:Paint.Sandstone,x+.08f*h,h-.21f,.33f,.61f,.23f,2.19f-i*.1f,.19f,
                yaw:9+i*3,taper:.78f,roll:-9,pitch:8);
        }
        Boulder(p,V(1.29f,0,-.51f),V(1.68f,1.85f,1.39f),13);
        Boulder(p,V(1.17f,0,1.09f),V(1.16f,1.04f,.97f),20);
        for (int i=0; i<11; i++)
        {
            float a = i*2*PI/11, r = .18f+.09f*(i%4);
            Boulder(p,V(2.61f*Cos(a),0,1.79f*Sin(a)),V(r*1.52f,r*1.24f,r),i+31);
        }
    }

    private static void Boulder(Geometry p, Vector3 origin, Vector3 extent, int seed)
    {
        var foot = Outline(origin,extent,0,.89f,seed);
        var belt = Outline(origin,extent,.37f,1,seed+1);
        var shoulder = Outline(origin,extent,.79f,.73f,seed+2);
        var crown = Outline(origin,extent,1,.38f,seed+3);
        p.Band(Paint.Coal,foot,belt);
        p.Band(Paint.Shale,belt,shoulder);
        p.Band(Paint.Granite,shoulder,crown);
        p.Cap(seed%3==0 ? Paint.Sandstone : Paint.Granite,crown,true);
        p.Cap(Paint.Coal,foot,false);
    }

    private static Vector3[] Outline(Vector3 center, Vector3 size, float level, float radius, int seed)
    {
        var points = new Vector3[7];
        for (int i=0; i<points.Length; i++)
        {
            float a = 2*PI*i/points.Length + seed*.092f;
            float r = radius*(1+.1f*Sin(1.41f*seed+4.71f*i));
            float dz = r*Sin(a);
            points[i] = center + V(size.x*(r*Cos(a)+level*.14f),size.y*level*(1+.16f*dz),size.z*dz);
        }
        return points;
    }

    private static void Trees(Model kit)
    {
        var p = kit.Body;
        Tree(kit,V(-1.56f,0,-.72f),5.96f,3);
        Tree(kit,V(1.39f,0,-.65f),4.58f,8);
        Tree(kit,V(.12f,0,1.29f),3.48f,12);
        for (int i=0; i<19; i++)
        {
            float a = i*2.4f;
            var at = V(2.13f*Cos(a),0,1.63f*Sin(a));
            if (i%4==0) Boulder(p,at,V(.42f,.34f,.38f),i);
            for (int j=-1;j<=1;j++)
                p.Rod(j==0 ? Paint.Grass : Paint.Fern,at+Vector3.up*.036f,
                    at+V(j*.18f,.33f+.086f*Cos(a+j),Sin(a)*.18f),.074f,.009f,4);
        }
    }

    private static void Tree(Model kit, Vector3 at, float h, int seed)
    {
        var p = kit.Body;
        var trunk = kit.Root.AddComponent<CapsuleCollider>();
        trunk.radius = .39f;
        trunk.height = h*.72f;
        trunk.center = at+Vector3.up*(trunk.height*.5f);
        var fork = at + V(.12f,h*.41f,-.12f);
        p.Rod(Paint.Bark,at,fork,.34f,.177f,7);
        p.Rod(Paint.Twig,fork,at+V(.21f,h*.86f,.06f),.187f,.057f);
        for (int i=0;i<5;i++)
        {
            float a = 2*PI*i/5+seed;
            var axis = V(Cos(a),0,Sin(a));
            p.Rod(Paint.Bark,at+Vector3.up*.62f,at+axis*.74f+Vector3.up*.073f,.18f,.063f,5);
            var crown = at+axis*(h*.163f)+Vector3.up*(h*(.54f+i*.035f));
            p.Rod(Paint.Twig,fork,crown+Vector3.up*.12f,.127f,.054f,5);
            var size = V(h*.163f,h*.282f,h*.169f);
            Foliage(p,crown,size,seed+i);
        }
        Foliage(p,at+V(.12f,h*.69f,0),V(h*.22f,h*.35f,h*.216f),seed);
    }

    private static void Foliage(Geometry p, Vector3 at, Vector3 size, int seed)
    {
        var baseRing = Outline(at,size,0,.53f,seed);
        var middle = Outline(at,size,.36f,1,seed+1);
        var crown = Outline(at,size,.81f,.73f,seed+2);
        p.Cap(Paint.Pine,baseRing,false);
        p.Band(Paint.Pine,baseRing,middle);
        p.Band(Paint.Fern,middle,crown);
        for (int i=0;i<crown.Length;i++)
            p.Face(seed%3==0 ? Paint.Grass : Paint.Sage,crown[i],at+Vector3.up*size.y,crown[(i+1)%crown.Length]);
    }

    // Проїзна частина завширшки 8 м, узбіччя по 2 м. Стики обох типів плит збігаються.
    private static void Road(Model kit, bool crossing, bool tee=false, bool endCap=false)
    {
        var p = kit.Body;
        p.Box(Paint.Asphalt,0,0,0,12,.036f,12);
        foreach (int side in Sides)
        {
            if (!crossing)
            {
                p.Box(Paint.Line,side*3.67f,.036f,0,.095f,.013f,12);
                for (int i=0;i<6;i++) Pavement(p,side,2*i-5);
                for (int i=0;i<2;i++)
                    p.Box(Paint.Amber,0,.036f,side*(1.5f+i*3),.108f,.013f,1.64f);
                p.Box(Paint.Patch,side*2.34f,.036f,side*2.41f,1.72f,.007f,2.41f,.23f,yaw:side*3);
                if (endCap)
                {
                    p.Box(Paint.Line,side*1.85f,.037f,-4.61f,3.43f,.009f,.21f);
                    p.Box(Paint.Iron,side*5,.105f,-4.7f,.76f,.07f,.85f,.07f);
                }
                for (int i=0;i<5;i++)
                    p.Box(Paint.Coal,side*3.94f,.041f,side*3+(i-2)*.126f,.113f,.012f,.069f);
            }
            else
            {
                foreach (int end in Sides)
                {
                    Pavement(p,side,5*end);
                    p.Box(Paint.Line,side*3.67f,.036f,end*5,.095f,.013f,2);
                    p.Box(Paint.Line,side*5,.036f,end*3.67f,2,.013f,.095f);
                }
                if (!tee || side>0)
                    p.Box(Paint.Line,side*1.81f,.036f,side*5.31f,3.24f,.013f,.158f);
                p.Box(Paint.Line,-side*5.31f,.036f,side*1.81f,.158f,.013f,3.24f);
                for (int i=-4;i<=4;i++)
                {
                    if (!tee || side>0) p.Box(Paint.Line,i*.788f,.036f,side*4.49f,.36f,.013f,.86f);
                    p.Box(Paint.Line,side*4.49f,.036f,i*.788f,.86f,.013f,.36f);
                }
            }
        }
        if (tee)
        {
            for (int j=-3;j<=3;j+=2)
            {
                p.Box(Paint.Paving,j,.036f,-5,1.97f,.066f,1.97f,.04f);
                p.Box(Paint.Cement,j,.102f,-4.14f,1.96f,.047f,.23f);
            }
            p.Box(Paint.Line,0,.036f,-3.67f,8,.013f,.095f);
        }
        var rng=new System.Random(crossing ? 708 : 81);
        float cx=-2.95f,cz=.6f;
        for(int i=0;i<11;i++)
        {
            float a=(float)rng.NextDouble()*1.42f-.7f;
            float dx=.32f*Cos(a), dz=.32f*Sin(a);
            p.Box(Paint.Void,cx+dx*.5f,.044f,cz+dz*.5f,.36f,.003f,.032f,yaw:-a*Rad2Deg);
            if(i%3==1) p.Box(Paint.Void,cx,.044f,cz+.16f,.025f,.003f,.37f,yaw:23);
            cx+=dx;cz+=dz;
        }
        if (!crossing) return;
        p.Rod(Paint.Iron,V(0,.036f,0),V(0,.055f,0),.62f,sides:12);
        p.Rod(Paint.Steel,V(0,.055f,0),V(0,.069f,0),.51f,sides:12);
        for (int i=-2; i<=2; i++)
            p.Box(Paint.Iron,0,.069f,.139f*i,.72f,.011f,.056f);
    }

    // A real paved turning head, with curbs along the rounded back.
    private static void Terminal(Model kit)
    {
        var p=kit.Body;
        p.Box(Paint.Asphalt,0,0,2.7f,12,.036f,6.6f);
        p.Box(Paint.Asphalt,0,0,-2.7f,10.4f,.036f,5.5f,1.3f);
        foreach(int side in Sides)
        {
            p.Box(Paint.Line,side*3.67f,.036f,2.7f,.095f,.013f,6.6f);
            for(int i=0;i<3;i++)Pavement(p,side,i*2+1);
            p.Box(Paint.Amber,0,.036f,side>0?4.7f:1.7f,.108f,.013f,1.6f);
            p.Box(Paint.Cement,side*5.19f,.036f,-2.0f,.23f,.12f,3.8f);
            p.Box(Paint.Cement,side*4.55f,.036f,-4.51f,.23f,.12f,1.65f,.025f,yaw:side*46);
            p.Box(Paint.Amber,side*2.12f,.046f,-4.1f,.16f,.012f,1.5f,yaw:side*40);
            p.Box(Paint.Iron,side*2.85f,.045f,-4.96f,.19f,.72f,.19f,.035f);
            p.Box(Paint.Amber,side*2.85f,.57f,-4.96f,.21f,.12f,.21f,.04f);
        }
        p.Box(Paint.Cement,0,.036f,-5.38f,7.75f,.12f,.24f,.04f);
        p.Box(Paint.Line,0,.042f,-.42f,7.45f,.012f,.19f);
        p.Box(Paint.Patch,-1.8f,.037f,-2.82f,2.7f,.006f,1.25f,.22f,yaw:11);
    }

    internal static Mesh StreetLamp()
    {
        return Asset("StreetLamp.asset",()=>
        {
            var g=new Geometry();
            g.Box(Paint.Iron,0,0,0,.45f,.68f,.45f,.09f,taper:.74f);
            g.Box(Paint.Amber,0,.42f,0,.39f,.09f,.39f,.08f);
            g.Box(Paint.Steel,0,.64f,0,.21f,3.51f,.22f,.03f,taper:.65f);
            g.Box(Paint.Slate,-.56f,4.11f,0,1.43f,.19f,.37f,.07f);
            g.Box(Paint.Sky,-.91f,4.02f,0,.7f,.1f,.31f,.05f);
            g.Box(Paint.Iron,-.31f,3.79f,0,.79f,.09f,.12f,roll:-45);
            var mesh=new Mesh();g.Write(mesh,Vector3.zero);return mesh;
        });
    }

    private static void Pavement(Geometry p, int side, float z)
    {
        p.Box(Paint.Paving,side*5,.036f,z,1.97f,.066f,1.967f,.04f);
        p.Box(Paint.Cement,side*4.14f,.102f,z,.235f,.047f,1.95f,.022f);
        p.Box(Paint.Slate,side*5.67f,.102f,z,.087f,.009f,1.93f);
        p.Box(Paint.Bronze,side*4.14f,.149f,z,.226f,.009f,.32f);
    }
}
