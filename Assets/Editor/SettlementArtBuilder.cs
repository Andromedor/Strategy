using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using static UnityEngine.Mathf;
using static Strategy.Editor.SettlementArtBuilder.Finish;

namespace Strategy.Editor
{
    public static class SettlementArtBuilder
    {
        private const string Art = "Assets/Art/Battlefield/Settlement";
        private const string Prefabs = "Assets/Prefabs/Battlefield/Settlement";
        private static readonly int[] Signs = { -1, 1 };

        [MenuItem("Tools/RTS Settlement Art")]
        public static void Build()
        {
            int obstacle = LayerMask.NameToLayer("Obstacle");
            if (obstacle < 0) throw new InvalidOperationException("У проєкті відсутній шар Obstacle.");
            EnsureFolder(Art);
            EnsureFolder(Prefabs);
            Material finish = MakeMaterial();
            Scene preview = EditorSceneManager.NewPreviewScene();
            try
            {
                Create("CityApartment", m => Building(m, 5, 5, 3.4f, 1.75f, 4, Limestone, Teal, Apartment));
                Create("CityShop", m => Building(m, 5, 4.6f, 3.25f, 1.9f, 4, Tile, Copper, Shop));
                Create("VillageHouse", m => Building(m, 4, 4, 2.95f, 1.62f, 3, Plaster, Clay, House));
                Create("VillageShed", m => Building(m, 3, 3.5f, 2.8f, 1.62f, 3, Timber, Sage, Shed));
                Create("IndustrialWarehouse", m => Building(m, 6, 4.5f, 3.65f, 2.1f, 5, Ribbed, Ochre, Warehouse));
                Create("IndustrialTank", m => Building(m, 3, 3, 3.05f, 1.62f, 3, Concrete, Petrol, Tank));
                Create("SettlementFence", Fence);
                Create("SettlementTree", Tree);
                Create("SettlementConcrete", ConcreteBlock);
                Create("SettlementBarrels", Barrels);
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
            Debug.Log($"Створено 6 будівель та 4 об’єкти декору в {Prefabs}.");

            void Create(string id, Action<Model> draw)
            {
                string path = $"{Prefabs}/{id}.prefab";
                bool exists = File.Exists(path);
                var root = exists ? PrefabUtility.LoadPrefabContents(path) : new GameObject(id);
                if (!exists) SceneManager.MoveGameObjectToScene(root, preview);
                try
                {
                    root.layer = obstacle;
                    var model = new Model(root.transform);
                    draw(model);
                    model.Save(finish);
                    PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                    if (!saved) throw new IOException($"Не вдалося зберегти {path}");
                }
                finally
                {
                    if (exists) PrefabUtility.UnloadPrefabContents(root);
                    else UnityEngine.Object.DestroyImmediate(root);
                }
            }
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int split = path.LastIndexOf('/');
            string parent = path.Substring(0, split);
            EnsureFolder(parent);
            if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, path.Substring(split + 1))))
                throw new IOException($"Не вдалося створити каталог {path}");
        }

        private static T Asset<T>(string file, Func<T> create) where T : UnityEngine.Object
        {
            string path = $"{Art}/{file}";
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset) return asset;
            if (File.Exists(path)) throw new IOException($"Файл уже зайнятий: {path}");
            asset = create();
            asset.name = Path.GetFileNameWithoutExtension(file);
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static void Save(UnityEngine.Object asset)
        {
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
        }

        internal enum Finish
        {
            Ink, Iron, Steel, Zinc, Ivory, Copper, Clay, Teal,
            Petrol, Ochre, Sage, Ribbed, Glass, Sky, Solar, Shutter,
            Concrete, Limestone, Plaster, Tile, Timber, Paving, Charcoal, Rust,
            Bark, Moss, Leaf, Bud, Amber, Ice, Lit, Chalk
        }

        private static readonly int[] Palette =
        {
            0x1c242a, 0x303c42, 0x586267, 0x9ba7a4, 0xdbd7c7, 0xb9653e, 0x914833, 0x386968,
            0x305164, 0xdb913b, 0x728478, 0x839397, 0x213944, 0x48727e, 0x293f58, 0x50595b,
            0x898982, 0xb7b6a7, 0xd1bc9e, 0x596d69, 0x886544, 0x696e69, 0x48413c, 0x84513a,
            0x574536, 0x354f3a, 0x5b7545, 0x879858, 0xffb459, 0x9fe7e7, 0xf3cc8a, 0xe1dfd4
        };

        // На всіх моделях один атлас URP Lit. Поля навколо плиток захищають
        // від підмішування сусідніх кольорів на останньому рівні mipmap.
        private static Material MakeMaterial()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) throw new InvalidOperationException("Не знайдено URP Lit.");
            const int tile = 128, width = 8 * tile, height = 4 * tile;
            var albedo = new Color32[width * height];
            var surface = new Color32[albedo.Length];
            var emission = new Color32[albedo.Length];
            var random = new System.Random(8327);
            for (int slot = 0; slot < Palette.Length; slot++)
            {
                int rgb = Palette[slot];
                Color paint = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
                var kind = (Finish)slot;
                bool metal = slot <= (int)Ribbed || kind == Shutter;
                bool glass = kind is Glass or Sky or Solar or Lit;
                bool luminous = kind is Ice or Amber or Lit;
                for (int y = 0; y < tile; y++)
                for (int x = 0; x < tile; x++)
                {
                    float u = (x - 16f) / 96f, v = (y - 16f) / 96f;
                    float grain = (float)random.NextDouble() - .5f;
                    float patch = PerlinNoise(slot * 17 + x * .046f, y * .062f) - .5f;
                    float drip = PerlinNoise(x * .21f, slot + y * .026f) - .5f;
                    float edge = Min(Min(u, 1 - u), Min(v, 1 - v));
                    float tone = 1 + .23f * patch + .16f * grain + .13f * drip;
                    float polish = metal ? .43f : .18f;
                    if (glass)
                    {
                        float glint = SmoothStep(0, 1, InverseLerp(.44f, .51f, v - .24f * u));
                        tone = .68f + .45f * v + .21f * glint + .075f * Sin(23 * (v - .24f * u));
                        if (kind == Solar && (Repeat(u * 6, 1) < .07f || Repeat(v * 4, 1) < .055f))
                            tone = 2.5f;
                        polish = .84f;
                    }
                    else
                    {
                        if (kind == Timber) tone += .47f * drip - (Repeat(u * 7, 1) < .06f ? .35f : 0);
                        if (kind == Tile && (Repeat(u * 8, 1) < .06f || Repeat(v * 4, 1) < .05f)) tone *= .68f;
                        if (kind == Ribbed) tone += .15f * Sin(u * 20 * PI);
                        if (kind == Shutter) tone -= Repeat(v * 11, 1) < .19f ? .26f : 0;
                        if (edge < .064f + patch * .15f && grain + 1.3f * drip > .32f)
                        {
                            tone *= metal ? 1.39f : .58f;
                            polish = metal ? .62f : .07f;
                        }
                        tone *= .87f + .13f * SmoothStep(0, 1, Clamp01(edge * 16));
                    }
                    int index = (y + slot / 8 * tile) * width + x + slot % 8 * tile;
                    albedo[index] = new Color(paint.r * tone, paint.g * tone, paint.b * tone);
                    surface[index] = new Color(metal ? .44f : .02f, 0, 0, polish - .14f * patch);
                    if (luminous) emission[index] = paint * (kind == Lit ? .48f : .92f);
                }
            }

            var material = Asset("Settlement.mat", () => new Material(shader));
            material.shader = shader;
            material.enableInstancing = true;
            material.SetTexture("_BaseMap", Write("Facades", albedo));
            material.SetTexture("_MetallicGlossMap", Write("Surfaces", surface, true));
            material.SetTexture("_EmissionMap", Write("Lights", emission));
            material.SetColor("_EmissionColor", Color.white * 1.6f);
            material.SetFloat("_Smoothness", 1);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeDirectEmission;
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            material.EnableKeyword("_EMISSION");
            HQTextureSetup.ApplyAtlas(material,"Settlement");
            Save(material);
            return material;

            Texture2D Write(string name, Color32[] pixels, bool linear = false)
            {
                var map = Asset(name + ".asset", () => new Texture2D(width, height, TextureFormat.RGBA32, 5, linear));
                map.wrapMode = TextureWrapMode.Clamp;
                map.filterMode = FilterMode.Trilinear;
                map.SetPixels32(pixels);
                map.Apply();
                Save(map);
                return map;
            }
        }

        private static Vector3 V(float x, float y, float z) => new(x, y, z);

        private static Transform Node(Transform parent, string id, Vector3 position = default)
        {
            var child = parent.Find(id);
            if (!child)
            {
                child = new GameObject(id).transform;
                child.SetParent(parent, false);
            }
            child.gameObject.layer = parent.gameObject.layer;
            child.localPosition = position;
            child.localRotation = Quaternion.identity;
            return child;
        }

        private static T GetOrAdd<T>(Transform node) where T : Component =>
            node.TryGetComponent(out T value) ? value : node.gameObject.AddComponent<T>();

        private sealed class Model
        {
            public readonly Transform Root;
            private readonly List<(Transform node, Geometry shape)> parts = new();

            public Model(Transform root) => Root = root;

            public Geometry Part(string id)
            {
                Transform node = Node(Root, id);
                node.gameObject.SetActive(id != "DestroyedVisual");
                var shape = new Geometry();
                parts.Add((node, shape));
                return shape;
            }

            public void Save(Material material)
            {
                foreach (var (node, shape) in parts)
                {
                    var mesh = Asset($"{Root.name}_{node.name}.asset", () => new Mesh());
                    shape.Write(mesh);
                    GetOrAdd<MeshFilter>(node).sharedMesh = mesh;
                    GetOrAdd<MeshRenderer>(node).sharedMaterial = material;
                }
            }
        }

        // Поворот системи координат дозволяє описувати фасад відносно його зовнішнього боку (+Z).
        private sealed class Geometry
        {
            private readonly List<Vector3> vertices = new();
            private readonly List<Vector2> uv = new();
            private readonly List<int> indices = new();
            private Quaternion rotation = Quaternion.identity;
            private Vector3 origin;

            public void Frame(Vector3 at = default, float yaw = 0)
            {
                origin = at;
                rotation = Quaternion.Euler(0, yaw, 0);
            }

            public void Write(Mesh mesh)
            {
                if (vertices.Count == 0 || vertices.Count > 65535)
                    throw new InvalidOperationException($"{mesh.name}: {vertices.Count} вершин.");
                mesh.Clear();
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(indices, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateTangents();
                Save(mesh);
            }

            public void Face(Finish paint, Vector3 a, Vector3 b, Vector3 c, Vector3? d = null)
            {
                int start = vertices.Count, slot = (int)paint;
                void Vertex(Vector3 point, float u, float v)
                {
                    vertices.Add(origin + rotation * point);
                    uv.Add(new Vector2((slot % 8 + u) / 8, (slot / 8 + v) / 4));
                }
                Vertex(a, .125f, .125f);
                Vertex(b, .875f, .125f);
                Vertex(c, .875f, .875f);
                indices.Add(start); indices.Add(start + 1); indices.Add(start + 2);
                if (!d.HasValue) return;
                Vertex(d.Value, .125f, .875f);
                indices.Add(start); indices.Add(start + 2); indices.Add(start + 3);
            }

            public void Band(Finish paint, Vector3[] low, Vector3[] high)
            {
                for (int i = 0; i < low.Length; i++)
                {
                    int j = (i + 1) % low.Length;
                    Face(paint, low[j], low[i], high[i], high[j]);
                }
            }

            public void Cap(Finish paint, Vector3[] ring, bool top)
            {
                if (ring.Length == 4)
                {
                    if (top) Face(paint, ring[3], ring[2], ring[1], ring[0]);
                    else Face(paint, ring[0], ring[1], ring[2], ring[3]);
                    return;
                }
                for (int i = 1; i < ring.Length - 1; i++)
                    Face(paint, ring[0], ring[top ? i + 1 : i], ring[top ? i : i + 1]);
            }

            public void Box(Finish paint, float x, float y, float z, float w, float h, float d,
                float cut = 0, float yaw = 0, float roll = 0, float pitch = 0, float taper = 1)
            {
                var q = Quaternion.Euler(pitch, yaw, roll);
                var center = V(x, y + h * .5f, z);
                Vector3[] Ring(float level, float scale)
                {
                    float a = w * .5f, b = d * .5f, r = Min(cut, .9f * Min(a, b));
                    Vector3 P(float u, float v) => center + q * V(scale * u, level, scale * v);
                    if (r <= 0) return new[] { P(-a,-b), P(a,-b), P(a,b), P(-a,b) };
                    return new[] { P(-a+r,-b), P(a-r,-b), P(a,-b+r), P(a,b-r),
                        P(a-r,b), P(-a+r,b), P(-a,b-r), P(-a,-b+r) };
                }
                var bottom = Ring(-h * .5f, 1);
                var top = Ring(h * .5f, taper);
                Band(paint, bottom, top);
                Cap(paint, bottom, false);
                Cap(paint, top, true);
            }

            public void Rod(Finish paint, Vector3 a, Vector3 b, float radius, float tip = -1, int sides = 6)
            {
                var q = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
                var low = new Vector3[sides];
                var high = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float angle = 2 * PI * i / sides;
                    Vector3 axis = q * V(Cos(angle), 0, Sin(angle));
                    low[i] = a + axis * radius;
                    high[i] = b + axis * (tip > 0 ? tip : radius);
                }
                Band(paint, low, high);
                Cap(paint, low, false);
                Cap(paint, high, true);
            }
        }

        private delegate void Architecture(Geometry roof, Geometry details, float x, float z, float h);

        private static void Building(Model model, float x, float z, float h, float gap, int bays,
            Finish cladding, Finish trim, Architecture draw)
        {
            var floor = model.Part("Floor");
            var walls = model.Part("Walls");
            var details = model.Part("Details");
            var roof = model.Part("Roof");
            var entries = Node(model.Root, "EntryPoints");
            var slots = Node(model.Root, "InteriorSlots");
            Transform sections = model.Root.Find("Walls");
            floor.Box(Iron, 0, 0, 0, 2*x, .03f, 2*z, .16f);
            for (int i = 0; i < 4; i++)
            for (int j = 0; j < 4; j++)
                floor.Box(Paving, x * (i - 1.5f) / 2, .03f, z * (j - 1.5f) / 2,
                    .5f*x - .032f, .02f, .5f*z - .032f);

            int slot = 0;
            foreach (int side in Signs)
            {
                var entry = Node(entries, side < 0 ? "South" : "North", V(0, 0, side * (z + .96f)));
                entry.localRotation = Quaternion.LookRotation(Vector3.back * side);
                floor.Box(Steel, 0, .03f, side*z, 2*gap, .035f, .55f);
                floor.Box(trim, side*(gap-.24f), .052f, 0, .085f, .008f, 2*z-.75f);
                for (int k = -3; k <= 3; k++)
                    floor.Box(Ochre, k*gap*.25f, .065f, side*z, gap*.115f, .01f, .38f, yaw: 28);

                string flank = side > 0 ? "East" : "West";
                Wall(Node(sections, flank, V(side*x, 0, 0)), 2*z, bays, side * 90, true);
                for (int i = 0; i < bays; i++)
                {
                    var pos = V(side * (x - 1.05f), .05f, WindowAxis(i, 2*z, bays));
                    var spot = Node(slots, $"Slot{++slot:00}", pos);
                    spot.localRotation = Quaternion.LookRotation(Vector3.right * side);
                }

                foreach (int end in Signs)
                {
                    var center = V(side*(x+gap)*.5f, 0, end*z);
                    Wall(Node(sections, (end > 0 ? "North" : "South") + flank, center),
                        x - gap, 1, end > 0 ? 0 : 180, false);
                    details.Box(Iron, side*x, 0, end*z, .48f, h, .48f, .09f);
                    details.Box(trim, side*x, .18f, end*z, .56f, .57f, .56f, .1f);
                    details.Box(Zinc, side*x, .75f, end*z, .54f, .07f, .54f, .08f);
                    details.Box(Iron, side*(gap+.1f), 0, end*z, .2f, h, .52f, .04f);
                    details.Box(trim, side*(gap+.11f), .13f, end*(z+.27f), .18f, h-.31f, .065f);
                    details.Box(Amber, side*(gap+.11f), 1.37f, end*(z+.31f), .095f, .36f, .026f);
                }
                details.Box(Iron, 0, h-.31f, side*z, 2*gap+.08f, .31f, .48f);
                details.Box(Ice, 0, h-.23f, side*(z+.245f), 1.5f, .068f, .04f);
            }
            draw(roof, details, x, z, h);
            Rubble(model.Part("DestroyedVisual"), x, z, trim, model.Root.name);

            // Обидві половини кожного торця мають окремі набори колайдерів.
            // Карвінг об'єднує колайдери секції, тому не можна з'єднувати їх над дверима.
            void Wall(Transform node, float span, int count, float yaw, bool lateral)
            {
                const float sill = .92f, lintel = 2.4f;
                float step = span / count, post = Min(.46f, step * .27f);
                var existing = node.GetComponents<BoxCollider>();
                int next = 0;
                walls.Frame(node.localPosition, yaw);
                Segment(0, 0, span, sill, .42f, Concrete);
                Segment(0, lintel, span, h-lintel, .39f, cladding);
                walls.Box(Charcoal, 0, .02f, .04f, span, .22f, .45f);
                walls.Box(cladding, 0, .24f, .225f, span-.03f, .58f, .06f);
                walls.Box(trim, 0, h-.145f, .195f, span, .145f, .12f);
                for (int i = 0; i <= count; i++)
                {
                    float width = i == 0 || i == count ? post*.5f : post;
                    float at = Clamp(i*step - span*.5f, (width-span)*.5f, (span-width)*.5f);
                    Segment(at, sill, width, lintel-sill, .42f, cladding);
                    if (i == 0 || i == count) continue;
                    walls.Box(Iron, at, .22f, .23f, post*.61f, h-.22f, .14f);
                    walls.Box(trim, at, .27f, .30f, post*.37f, h-.52f, .055f);
                }
                for (int i = 0; i < count; i++)
                {
                    float center = WindowAxis(i, span, count), opening = step - post;
                    walls.Box(Zinc, center, .83f, .04f, opening+.19f, .09f, .58f);
                    walls.Box(Iron, center, lintel, .02f, opening+.14f, .125f, .52f);
                    foreach (int sign in Signs)
                        walls.Box(Iron, center+sign*(opening+.06f)*.5f, sill, .03f, .065f, lintel-sill, .46f);
                }

                void Segment(float at, float y, float w, float height, float d, Finish paint)
                {
                    var box = next < existing.Length ? existing[next] : node.gameObject.AddComponent<BoxCollider>();
                    next++;
                    box.isTrigger = false;
                    box.size = lateral ? V(d, height, w) : V(w, height, d);
                    box.center = lateral ? V(0, y+height*.5f, at) : V(at, y+height*.5f, 0);
                    walls.Box(paint, at, y, 0, w, height, d);
                }
            }
        }

        private static float WindowAxis(int index, float span, int count) =>
            span * ((index + .5f) / count - .5f);

        private static void Fan(Geometry roof, float x, float y, float z, float r)
        {
            roof.Box(Steel, x, y, z, 2.48f*r, .74f*r, 2.48f*r, .17f);
            roof.Rod(Zinc, V(x,y+.72f*r,z), V(x,y+.89f*r,z), r, sides: 12);
            roof.Rod(Ink, V(x,y+.88f*r,z), V(x,y+.92f*r,z), .89f*r, sides: 12);
            for (int i = -2; i <= 2; i++)
                roof.Box(Steel, x+i*.31f*r, y+.92f*r, z, .09f*r, .06f*r, (1.76f-.16f*i*i)*r);
        }

        private static void SolarRack(Geometry p, float x, float y, float z, int count)
        {
            foreach (int s in Signs)
                p.Box(Iron, x, y, z+s*.69f, count*1.34f-.08f, .34f-s*.15f, .1f);
            for (int i = 0; i < count; i++)
            {
                float at = x + (i - (count-1)*.5f)*1.34f;
                p.Box(Zinc, at, y+.32f, z, 1.31f, .1f, 1.97f, pitch: 12);
                p.Box(Solar, at, y+.415f, z+.02f, 1.23f, .024f, 1.89f, pitch: 12);
            }
        }

        private static void Apartment(Geometry roof, Geometry details, float x, float z, float h)
        {
            const float storey = 2.88f;
            roof.Box(Iron, 0, h, 0, 2*x+.62f, .23f, 2*z+.62f, .38f);
            roof.Box(Ivory, 0, h+.23f, 0, 2*x+.78f, .21f, 2*z+.78f, .47f);
            float baseY = h + .44f, top = baseY + storey*3;
            roof.Box(Limestone, 0, baseY, 0, 2*x-.58f, top-baseY, 2*z-.58f, .37f);
            for (int level = 0; level < 3; level++)
            {
                float y = baseY + level*storey;
                roof.Box(Steel, 0, y, 0, 2*x-.24f, .16f, 2*z-.24f, .42f);
                roof.Box(Chalk, 0, y+.16f, 0, 2*x-.12f, .11f, 2*z-.12f, .5f);
            }
            for (int side = 0; side < 4; side++)
            {
                roof.Frame(V(0,baseY,0), side*90);
                float face = x - .29f;
                for (int level = 0; level < 3; level++)
                {
                    float y = level*storey;
                    for (int i = -1; i <= 1; i++)
                    {
                        float at = i*2.81f;
                        bool balcony = i == ((level+side)%2 == 0 ? -1 : 1);
                        float sill = y + (balcony ? .29f : .81f);
                        roof.Box(Iron, at, sill, face, 2.35f, y+2.52f-sill, .18f);
                        for (int j = -1; j <= 1; j++)
                        {
                            int seed = 7*side + 3*level + i*5 + j + 8;
                            Finish window = seed%11 == 0 ? Lit : seed%3 == 0 ? Sky : Glass;
                            roof.Box(window, at+j*.74f, sill+.09f, face+.091f, .673f, y+2.34f-sill, .043f);
                        }
                        roof.Box(Chalk, at, y+2.52f, face+.095f, 2.51f, .105f, .42f);
                        if (!balcony) continue;
                        roof.Box(Ivory, at, y+.12f, face+.51f, 2.73f, .17f, 1.28f, .13f);
                        roof.Box(Teal, at, y+.29f, face+1.07f, 2.59f, .55f, .13f);
                        roof.Box(Zinc, at, y+1.16f, face+1.07f, 2.65f, .07f, .12f);
                        foreach (int s in Signs)
                        {
                            roof.Box(Iron, at+s*1.24f, y+.29f, face+1.06f, .09f, .9f, .16f);
                            roof.Box(Teal, at+s*1.24f, y+.29f, face+.57f, .1f, .79f, .98f);
                        }
                    }
                }
                roof.Box(Teal, 1.41f, 0, face+.08f, .39f, top-baseY+.37f, .49f, .05f);
                roof.Box(Ivory, -4.28f, 0, face+.04f, .22f, top-baseY+.37f, .42f);
            }
            roof.Frame();
            roof.Box(Iron, 0, top, 0, 2*x+.04f, .22f, 2*z+.04f, .42f);
            roof.Box(Ivory, 0, top+.22f, 0, 2*x+.21f, .2f, 2*z+.21f, .46f);
            roof.Box(Steel, 0, top+.42f, 0, 2*x-.59f, .06f, 2*z-.59f, .24f);
            float deck = top + .48f;
            roof.Box(Teal, -1.84f, deck, -1.5f, 4.52f, 1.88f, 4.44f, .45f);
            roof.Box(Shutter, -1.84f, deck+.6f, .74f, 3.14f, .79f, .14f);
            roof.Box(Chalk, -1.84f, deck+1.88f, -1.5f, 4.92f, .23f, 4.82f, .49f);
            roof.Rod(Iron, V(-3,deck+2,-2), V(-3,deck+4.46f,-2), .14f, .053f);
            roof.Rod(Amber, V(-3,deck+4.46f,-2), V(-3,deck+4.66f,-2), .069f);
            SolarRack(roof, -.74f, deck, 2.74f, 5);
            foreach (int s in Signs)
            {
                Fan(roof, 2.84f, deck, -1.52f+s*1.24f, .91f);
                details.Box(Teal, 0, h-.52f, s*(z+.71f), 4.8f, .21f, 1.64f, .17f);
                details.Box(Chalk, 0, h-.37f, s*(z+.73f), 4.86f, .095f, 1.7f, .19f);
            }
        }

        private static void Shop(Geometry roof, Geometry details, float x, float z, float h)
        {
            roof.Box(Iron, 0, h, 0, 2*x+1, .26f, 2*z+1, .6f);
            roof.Box(Copper, 0, h+.26f, 0, 2*x+1.12f, .49f, 2*z+1.12f, .61f);
            roof.Box(Chalk, 0, h+.75f, 0, 2*x+1.22f, .13f, 2*z+1.22f, .64f);
            roof.Box(Steel, 0, h+.88f, 0, 2*x+.53f, .07f, 2*z+.53f, .48f);
            float deck = h+.95f;
            roof.Box(Teal, -.75f, deck, -.7f, 7.48f, 1.56f, 5.65f, .48f);
            roof.Box(Ivory, -.75f, deck+1.56f, -.7f, 7.91f, .21f, 6.1f, .56f);
            roof.Box(Petrol, -.75f, deck+1.77f, -.7f, 7.55f, .085f, 5.74f, .5f);
            for (int i = -2; i <= 2; i++)
                roof.Box(i == -2 ? Lit : Sky, -.75f+i*1.3f, deck+.26f, 2.15f, 1.17f, 1.06f, .11f);
            SolarRack(roof, -.69f, deck+1.85f, -.72f, 4);
            Fan(roof, 4, deck, -2.34f, .62f);
            foreach (int s in Signs)
            {
                details.Frame(Vector3.zero, s > 0 ? 0 : 180);
                for (int i = -5; i <= 5; i++)
                    details.Box(i%2 == 0 ? Copper : Ivory, i*.856f, h-.39f, z+.82f,
                        .85f, .16f, 1.49f, pitch: 12);
                details.Box(Iron, 0, h-.63f, z+1.53f, 9.43f, .21f, .12f);
                details.Box(Amber, 0, h-.58f, z+1.6f, 8.82f, .063f, .05f);
                roof.Frame(Vector3.zero, s > 0 ? 0 : 180);
                roof.Box(Ink, 0, h+.04f, z+.57f, 4.63f, 1.44f, .32f, .12f);
                foreach (int sign in Signs)
                {
                    roof.Box(Ice, sign*1.46f, h+.65f, z+.75f, 1.14f, .12f, .082f);
                    roof.Box(Amber, sign*.37f, h+.24f, z+.75f, .19f, 1.05f, .084f, roll: -sign*21);
                }
                roof.Box(Ice, 0, h+.62f, z+.75f, .26f, .26f, .1f, roll: 45);
            }
            roof.Frame();
            roof.Box(Iron, 4.06f, deck, 2.67f, 1.08f, 2.63f, 1.08f, .2f);
            for (int i = 0; i < 3; i++)
                roof.Box(i == 2 ? Ice : Copper, 4.06f, deck+1.53f+i*.4f, 2.67f, 1.32f, .28f, 1.32f, .22f);
        }

        private static void House(Geometry roof, Geometry details, float x, float z, float h)
        {
            const float slope = 28;
            float ridge = h+x*Tan(slope*Deg2Rad);
            float extent = x+.53f, eave = ridge-extent*Tan(slope*Deg2Rad);
            foreach (int s in Signs)
            {
                roof.Frame(Vector3.zero, s > 0 ? 0 : 180);
                roof.Face(Plaster, V(-x,h,z), V(x,h,z), V(0,ridge,z));
                roof.Box(Timber, 0, h-.06f, z+.03f, 2*x+.45f, .2f, .28f);
                roof.Box(Bark, 0, h+.14f, z+.036f, 1.42f, .99f, .19f);
                roof.Box(Shutter, 0, h+.26f, z+.145f, 1.18f, .72f, .06f);
                roof.Box(Clay, extent*.5f, (ridge+eave)*.5f-.08f, 0, extent/Cos(slope*Deg2Rad)+.07f,
                    .23f, 2*z+1.04f, roll: -slope);
                for (int i = -5; i <= 5; i++)
                    roof.Box(i%5 == 0 ? Zinc : Copper, extent*.5f, (ridge+eave)*.5f+.135f, i*.88f,
                        extent/Cos(slope*Deg2Rad)+.03f, .073f, .072f, roll: -slope);
                roof.Box(Iron, extent, eave-.12f, 0, .21f, .2f, 2*z+1, .045f);
                details.Frame(Vector3.zero, s > 0 ? 0 : 180);
                details.Rod(Zinc, V(x+.28f,.12f,z-.4f), V(x+.46f,eave,z-.4f), .081f);
                details.Box(Sage, 0, h-.37f, z+.63f, 4.25f, .145f, 1.51f, pitch: 10);
                foreach (int sign in Signs)
                    details.Rod(Bark, V(sign*1.83f,1.86f,z+.2f), V(sign*1.83f,h-.39f,z+1.13f), .09f);
            }
            roof.Frame();
            roof.Rod(Copper, V(0,ridge+.06f,-z-.59f), V(0,ridge+.06f,z+.59f), .185f, sides: 8);
            roof.Box(Concrete, -1.64f, h+.42f, -2.51f, .96f, 2.77f, .94f, .065f);
            roof.Box(Copper, -1.64f, h+3.19f, -2.51f, 1.16f, .19f, 1.13f, .075f);
            roof.Box(Charcoal, -1.64f, h+3.38f, -2.51f, .68f, .04f, .67f);
            for (int i = -1; i <= 1; i++)
            {
                roof.Box(Zinc, 2.17f, ridge-.93f, i*1.25f+.75f, 2.64f, .1f, 1.22f, roll: -slope);
                roof.Box(Solar, 2.21f, ridge-.845f, i*1.25f+.75f, 2.55f, .045f, 1.14f, roll: -slope);
            }
        }

        private static void Shed(Geometry roof, Geometry details, float x, float z, float h)
        {
            float angle = Atan(1.4f/(2*x))*Rad2Deg;
            roof.Box(Iron, -x, h, 0, .35f, 1.4f, 2*z+.48f);
            for (int i = -2; i <= 2; i++)
                roof.Box(i == -1 ? Lit : Sky, -x-.18f, h+.13f, i*1.34f, .1f, 1.08f, 1.17f);
            foreach (int s in Signs)
            {
                var low = V(x,h,s*z);
                var high = V(-x,h+1.4f,s*z);
                roof.Face(Timber, V(-x,h,s*z), s > 0 ? low : high, s > 0 ? high : low);
                roof.Box(Bark, 0, h-.08f, s*(z+.07f), 2*x+.53f, .2f, .27f);
                roof.Rod(Iron, V(-x,h,s*(z+.19f)), V(.51f,h+.53f,s*(z+.19f)), .08f);
                details.Box(Timber, 0, h-.26f, s*(z+.25f), 2*x-.26f, .26f, .19f);
                details.Box(Iron, 0, h-.06f, s*(z+.36f), 2*x+.43f, .1f, .12f);
                details.Box(Amber, 0, h-.21f, s*(z+.36f), .71f, .113f, .065f);
            }
            roof.Box(Sage, 0, h+.63f, 0, 2*x+1.41f, .23f, 2*z+1, roll: -angle);
            for (int i = -6; i <= 6; i++)
                roof.Box(Zinc, 0, h+.85f, i*.64f, 2*x+1.44f, .08f, .076f, roll: -angle);
            roof.Box(Iron, .88f, h+.49f, -1.73f, 1.03f, .52f, 1.12f, .11f);
            roof.Rod(Steel, V(.88f,h+1,-1.73f), V(.88f,h+1.67f,-1.73f), .31f, sides: 10);
            roof.Rod(Zinc, V(.88f,h+1.67f,-1.73f), V(.88f,h+1.87f,-1.73f), .5f, .23f, 10);
        }

        private static void Warehouse(Geometry roof, Geometry details, float x, float z, float h)
        {
            const int steps = 14;
            float end = z+.34f;
            Vector3 Vault(int i, float at) => V((x+.3f)*Cos(i*PI/steps), h+2.82f*Sin(i*PI/steps), at);
            for (int i = 0; i < steps; i++)
            {
                for (int section = 0; section < 4; section++)
                {
                    float a = end*(section*.5f-1), b = a+.5f*end;
                    Finish panel = (i is 4 or 9) && (section is 1 or 2) ? Sky : i%2 == 0 ? Steel : Petrol;
                    roof.Face(panel, Vault(i,a), Vault(i+1,a), Vault(i+1,b), Vault(i,b));
                }
                for (int j = -2; j <= 2; j++)
                {
                    float at = j*end*.5f;
                    roof.Rod(j == 0 ? Ochre : Zinc, Vault(i,at), Vault(i+1,at), .097f, sides: 5);
                }
                foreach (int s in Signs)
                    roof.Face(Ribbed, V(0,h,s*z), Vault(i+(s<0 ? 1 : 0),s*z), Vault(i+(s<0 ? 0 : 1),s*z));
            }
            roof.Box(Steel, 0, h+2.6f, 0, 2.24f, .84f, 2*z-.7f, .22f);
            roof.Box(Zinc, 0, h+3.44f, 0, 2.56f, .18f, 2*z-.44f, .28f);
            foreach (int s in Signs)
            {
                roof.Box(Shutter, s*1.13f, h+2.9f, 0, .075f, .46f, 2*z-1.42f);
                roof.Box(Iron, s*x, h-.03f, 0, .59f, .26f, 2*z+.86f);
                roof.Box(Iron, 0, h, s*(z+.13f), 7.43f, 1.36f, .32f);
                for (int i = -3; i <= 3; i++)
                    roof.Box(i == s ? Lit : Glass, i, h+.21f, s*(z+.31f), .89f, .99f, .08f);
                roof.Box(Ochre, 0, h+1.36f, s*(z+.18f), 7.7f, .16f, .46f);
                details.Box(Shutter, 0, h-.94f, s*z, 4.24f, .94f, .29f);
                details.Box(Ochre, 0, h-.19f, s*(z+.57f), 5.52f, .19f, 1.62f, .18f);
                details.Box(Iron, 0, h-.99f, s*z, 4.3f, .13f, .44f);
                for (int i = -2; i <= 2; i++)
                    details.Box(Ochre, i*.82f, h-1, s*(z+.23f), .38f, .138f, .044f, roll: 12);
                foreach (int sign in Signs)
                {
                    details.Rod(Steel, V(sign*2.42f,2.55f,s*(z+.24f)), V(sign*2.42f,h-.18f,s*(z+1.18f)), .091f);
                    details.Box(Ochre, s*(x+.22f), .08f, sign*(z-.16f), .28f, h-.08f, .34f, .04f);
                }
            }
        }

        private static void Tank(Geometry roof, Geometry details, float x, float z, float h)
        {
            const int sections = 24;
            void Course(Finish paint, float y, float height, float radius, float top = -1) =>
                roof.Rod(paint, V(0,h+y,0), V(0,h+y+height,0), radius, top, sections);

            roof.Box(Iron, 0, h, 0, x*2+.58f, .32f, z*2+.58f, .49f);
            roof.Box(Zinc, 0, h+.32f, 0, x*2+.41f, .13f, z*2+.41f, .47f);
            Course(Petrol, .45f, .53f, 2.86f, 2.57f);
            Course(Ivory, .98f, 4.29f, 2.57f);
            Course(Petrol, 2.48f, 1.34f, 2.585f);
            Course(Ochre, 3.69f, .13f, 2.602f);
            foreach (float height in new[] { .95f, 1.32f, 2.43f, 3.82f, 5.01f })
                Course(Steel, height, .09f, 2.636f);
            Course(Iron, 5.21f, .18f, 2.91f);
            Course(Zinc, 5.39f, .49f, 2.45f, 1.71f);
            Course(Sage, 5.88f, .24f, 1.71f, .69f);
            Course(Iron, 6.12f, .51f, .5f);
            Course(Copper, 6.63f, .2f, .76f, .42f);
            Vector3 Rim(int i, float y) => V(2.79f*Cos(i*PI/8), h+y, 2.79f*Sin(i*PI/8));
            for (int i = 0; i < 16; i++)
            {
                roof.Rod(Ochre, Rim(i,5.38f), Rim(i,6.18f), .044f, sides: 5);
                roof.Rod(Ochre, Rim(i,6.18f), Rim(i+1,6.18f), .046f, sides: 5);
            }
            foreach (int s in Signs)
            {
                roof.Rod(Iron, V(s*.36f,h+.45f,2.94f), V(s*.36f,h+6.21f,2.94f), .059f);
                roof.Rod(Copper, V(s*2.17f,h+.45f,-1.98f), V(s*2.17f,h+4.6f,-1.98f), .19f, sides: 8);
                roof.Rod(Copper, V(s*2.17f,h+4.6f,-1.98f), V(s*1.68f,h+4.6f,-1.53f), .19f, sides: 8);
                roof.Rod(Iron, V(s*2.17f,h+1.23f,-1.98f), V(s*2.17f,h+1.41f,-1.98f), .26f, sides: 8);
                details.Box(Petrol, 0, h-.39f, s*(z+.25f), 4.11f, .22f, .67f, .11f);
                details.Box(Ochre, 0, h-.34f, s*(z+.59f), 3.58f, .112f, .04f);
            }
            for (int i = 0; i < 15; i++)
                roof.Box(Zinc, 0, h+.74f+i*.365f, 2.94f, .77f, .06f, .065f);
        }

        private static void Rubble(Geometry ruin, float x, float z, Finish trim, string building)
        {
            ruin.Box(Charcoal, 0, 0, 0, 2*x, .065f, 2*z, .53f);
            foreach (int s in Signs)
            {
                ruin.Box(Concrete, s*(x-.28f), .05f, 0, .56f, .29f, z*1.89f, .09f);
                ruin.Box(Concrete, s*(x-.31f), .12f, s*(z-.59f), .64f, 1.17f, 1.24f,
                    .11f, roll: s*9, taper: .7f);
                ruin.Rod(Rust, V(s*(x-.5f),.61f,s*(z-.6f)), V(s*(x-.95f),1.67f,s*(z-.82f)), .059f);
                ruin.Rod(Iron, V(s*(x-.39f),.13f,-s*(z-.55f)), V(s*(x-1.32f),.92f,-s*(z-1.53f)), .15f);
                ruin.Box(trim, s*(x-1.22f), .18f, s*(z-.62f), 1.91f, .22f, .49f,
                    .053f, yaw: s*14, roll: s*17);
            }
            var random = new System.Random(265 + (int)trim);
            float RandomSign() => 2*(float)random.NextDouble()-1;
            for (int i = 0; i < 34; i++)
            {
                float a = RandomSign(), b = RandomSign();
                float size = .25f+(i%5)*.21f;
                var finish = i%7 == 0 ? trim : i%3 == 0 ? Concrete : i%2 == 0 ? Steel : Charcoal;
                ruin.Box(finish, a*(x-.59f), .04f, b*(z-.69f), size, size*.51f, size*.83f,
                    .13f, yaw: i*49, roll: RandomSign()*27, pitch: RandomSign()*21, taper: .68f);
            }
            if (building == "IndustrialTank")
            {
                Vector3 Scrap(int i, float y) => V(2.35f*Cos(i*.34f),y,2.35f*Sin(i*.34f));
                for (int i = 0; i < 8; i++)
                {
                    float a = .73f + .2f*Sin(i*7), b = .73f + .2f*Sin((i+1)*7);
                    Vector3 u = Scrap(i,.04f), v = Scrap(i+1,.04f), p = Scrap(i,a), q = Scrap(i+1,b);
                    ruin.Face(Ivory, u, p, q, v);
                    ruin.Face(Rust, v, q, p, u);
                    ruin.Rod(Petrol, p, q, .089f);
                }
            }
            else if (building is "VillageHouse" or "VillageShed")
            {
                ruin.Box(trim, -x*.28f, .18f, -.22f, 2.37f, .13f, 3.5f, yaw: 23, roll: -18);
                for (int i = -1; i <= 1; i++)
                    ruin.Box(Bark, .62f+i*.74f, .17f, -.63f, .25f, .27f, z*1.27f, yaw: 38+i*19, pitch: i*12);
            }
            else
            {
                ruin.Box(Iron, -.23f, .22f, .51f, 1.52f*x, .42f, .5f, .05f, yaw: 28, roll: -7);
                ruin.Box(trim, -.89f, .21f, -1.47f, x*.92f, .19f, 1.44f, .07f, yaw: -18, roll: 14);
                if (building == "CityApartment")
                    ruin.Box(Limestone, x-1.12f, .065f, z*.45f, 1.17f, 1.54f, 2.18f, .24f, roll: -11, taper: .6f);
                if (building == "CityShop")
                    ruin.Box(Ink, .64f, .19f, z-.86f, 4.39f, .34f, 1.32f, yaw: 9, pitch: 24);
                if (building == "IndustrialWarehouse")
                    ruin.Box(Ribbed, .68f, .16f, -1.64f, 3.41f, .16f, 2.64f, yaw: 21, pitch: -17);
            }
        }

        private static void Fence(Model model)
        {
            var intact = model.Part("IntactVisual");
            var box = GetOrAdd<BoxCollider>(model.Root.Find("IntactVisual"));
            box.center = V(0,.81f,0);
            box.size = V(4,1.62f,.38f);
            box.isTrigger = false;
            intact.Box(Concrete, 0, 0, 0, 4, .38f, .39f, .05f);
            intact.Box(Ribbed, 0, .38f, 0, 3.72f, 1.09f, .12f);
            intact.Box(Iron, 0, 1.47f, 0, 3.83f, .14f, .22f);
            var broken = model.Part("DestroyedVisual");
            broken.Box(Charcoal, 0, 0, 0, 3.8f, .11f, .41f);
            foreach (int s in Signs)
            {
                intact.Box(Iron, s*1.83f, .32f, 0, .25f, 1.43f, .29f, .05f);
                intact.Box(Ochre, s*1.83f, 1.58f, 0, .26f, .085f, .31f, .04f);
                intact.Box(Steel, 0, .38f, s*.085f, .13f, 1.09f, .098f);
                foreach (int sign in Signs)
                    intact.Rod(Steel, V(sign*1.73f,1.47f,s*.08f), V(0,.38f,s*.08f), .071f, sides: 4);
                broken.Box(Concrete, s*1.56f, .04f, 0, .83f, .21f, .43f, .06f, yaw: 12);
                broken.Box(Ribbed, s*.86f, .13f, s*.29f, 1.74f, .12f, 1.11f, yaw: -13, pitch: 14, roll: -s*9);
                broken.Box(Rust, s*1.81f, .12f, 0, .18f, .64f, .22f, roll: s*22);
            }
        }

        private static void Tree(Model model)
        {
            var tree = model.Part("IntactVisual");
            var trunk = GetOrAdd<CapsuleCollider>(model.Root.Find("IntactVisual"));
            trunk.center = V(0,1.28f,0);
            trunk.height = 2.56f;
            trunk.radius = .29f;
            trunk.isTrigger = false;
            Vector3 fork = V(.13f,2.11f,-.05f);
            tree.Rod(Bark, Vector3.zero, fork, .33f, .17f, 8);
            tree.Rod(Bark, fork, V(-.13f,4.62f,.09f), .17f, .066f);
            for (int i = 0; i < 7; i++)
            {
                float angle = i*2.4f;
                Vector3 radial = V(Cos(angle),0,Sin(angle));
                Vector3 at = V(0,2.88f+i*.31f,0) + radial*(1.41f-i*.079f);
                tree.Rod(Bark, fork+Vector3.up*(i*.19f), at, .116f, .032f);
                tree.Rod(Bark, radial*.61f, V(0,.49f,0), .096f, .13f, 5);
                Crown(at, 1.07f+(i%3)*.15f, i);
                Crown(at+radial*.55f+Vector3.up*.57f, .74f, i+11);
            }
            Crown(V(-.11f,5.32f,.11f), 1.39f, 23);

            void Crown(Vector3 center, float size, int seed)
            {
                var random = new System.Random(seed+449);
                Vector3[] Ring(float height, float radius)
                {
                    var ring = new Vector3[7];
                    for (int j = 0; j < ring.Length; j++)
                    {
                        float angle = j*2*PI/ring.Length+seed;
                        float r = radius*(.72f+.41f*(float)random.NextDouble());
                        ring[j] = center + size*V(r*Cos(angle), height+.16f*(float)random.NextDouble(), r*Sin(angle));
                    }
                    return ring;
                }
                var lower = Ring(-.54f,.61f);
                var middle = Ring(-.09f,1);
                var upper = Ring(.58f,.59f);
                tree.Cap(Moss, lower, false);
                tree.Band(Moss, lower, middle);
                tree.Band(seed%3 == 1 ? Bud : Leaf, middle, upper);
                tree.Cap(seed%3 == 0 ? Leaf : Bud, upper, true);
            }
        }

        private static void ConcreteBlock(Model model)
        {
            var block = model.Part("Details");
            block.Box(Concrete, 0, 0, 0, 2.36f, .18f, .83f, .065f);
            block.Box(Concrete, 0, .18f, 0, 2.29f, .39f, .72f, .071f, taper: .72f);
            block.Box(Limestone, 0, .57f, 0, 1.65f, .37f, .5f, .062f);
            foreach (int s in Signs)
            {
                block.Box(Iron, 0, .62f, s*.252f, 1.41f, .24f, .022f);
                for (int i = -2; i <= 2; i++)
                    block.Box(Ochre, i*.27f, .625f, s*.268f, .13f, .23f, .022f, roll: 23);
            }
        }

        private static void Barrels(Model model)
        {
            var drums = model.Part("Details");
            for (int i = 0; i < 3; i++)
            {
                float x = (i-1)*.39f, z = i == 1 ? .36f : -.32f;
                drums.Rod(i == 1 ? Copper : Petrol, V(x,0,z), V(x,1.06f,z), .36f, sides: 12);
                foreach (float h in new[] { .02f, .31f, .74f, 1.02f })
                    drums.Rod(Iron, V(x,h,z), V(x,h+.049f,z), .377f, sides: 12);
                drums.Rod(Ivory, V(x,.42f,z), V(x,.63f,z), .364f, sides: 12);
                drums.Rod(Zinc, V(x+.15f,1.069f,z), V(x+.15f,1.11f,z), .065f, sides: 8);
            }
        }
    }
}
