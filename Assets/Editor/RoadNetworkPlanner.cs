using System;
using System.Collections.Generic;
using UnityEngine;

namespace Strategy.Editor
{
    /// <summary>Незалежний від сцени планувальник доріг: A*, MST, додаткові зв'язки та безпечне згладжування.</summary>
    internal static class RoadNetworkPlanner
    {
        public delegate bool SurfaceSampler(Vector2 point, float clearance, out Vector3 surfacePoint);

        internal sealed class Link
        {
            public int A, B;
            public float Cost;
            public List<Vector3> Path;
        }

        internal sealed class Plan
        {
            public Vector3[] Anchors;
            public List<Link> Links;
            public int TreeLinks;
        }

        private static readonly int[] Dx = { 1, -1, 0, 0, 1, -1, 1, -1 };
        private static readonly int[] Dz = { 0, 0, 1, -1, 1, 1, -1, -1 };

        internal static Plan Build(Rect bounds, IReadOnlyList<Vector3> anchors, SurfaceSampler sampler,
            float cellSize, float clearance, float maxSlope, float heightPenalty, float resolution,
            int extraLinks, float snapDistance, Action<int, int> progress = null)
        {
            if (anchors.Count < 2 || anchors.Count > 24)
                throw new InvalidOperationException("Потрібно від 2 до 24 точок для мережі доріг.");

            var grid = new Grid(bounds, sampler, cellSize, clearance, maxSlope, heightPenalty);
            var selected = new int[anchors.Count];
            var resolved = new Vector3[anchors.Count];
            var unique = new HashSet<int>();
            for (int i = 0; i < anchors.Count; i++)
            {
                selected[i] = grid.FindNearest(anchors[i], snapDistance, unique);
                if (selected[i] < 0)
                    throw new InvalidOperationException($"Немає доступної дорожньої клітинки біля точки {i + 1}.");
                unique.Add(selected[i]);
                resolved[i] = grid.Points[selected[i]];
                var target = new Vector2(anchors[i].x, anchors[i].z);
                if (sampler(target, clearance, out var exact) && grid.ValidSegment(exact, resolved[i], resolution))
                    resolved[i] = exact;
                for (int j = 0; j < i; j++)
                    if ((resolved[i] - resolved[j]).sqrMagnitude < .001f)
                        throw new InvalidOperationException($"Точки {j + 1} і {i + 1} збігаються. Залиште одну з них.");
            }

            var options = new List<Link>();
            var total = anchors.Count * (anchors.Count - 1) / 2;
            int done = 0;
            for (int a = 0; a < anchors.Count; a++)
            for (int b = a + 1; b < anchors.Count; b++)
            {
                progress?.Invoke(done++, total);
                if (!grid.Search(selected[a], selected[b], out var raw)) continue;
                // Найближчий вузол може лежати позаду якоря. Якщо наступний вузол
                // досяжний напряму, уникаємо розвороту стрічки на першому метрі.
                if ((raw[0] - resolved[a]).sqrMagnitude > .001f)
                {
                    if (grid.ValidSegment(resolved[a], raw[1], resolution)) raw[0] = resolved[a];
                    else raw.Insert(0, resolved[a]);
                }
                if ((raw[^1] - resolved[b]).sqrMagnitude > .001f)
                {
                    if (grid.ValidSegment(raw[^2], resolved[b], resolution)) raw[^1] = resolved[b];
                    else raw.Add(resolved[b]);
                }
                var path = grid.Smooth(raw, resolution);
                if (path == null || path.Count < 2) continue;
                float cost = 0;
                for (int i = 1; i < raw.Count; i++) cost += grid.StepCost(raw[i - 1], raw[i]);
                options.Add(new Link { A = a, B = b, Cost = cost, Path = path });
            }

            options.Sort((x, y) =>
            {
                int byCost = x.Cost.CompareTo(y.Cost);
                if (byCost != 0) return byCost;
                int byA = x.A.CompareTo(y.A);
                return byA != 0 ? byA : x.B.CompareTo(y.B);
            });
            var parents = new int[anchors.Count];
            for (int i = 0; i < parents.Length; i++) parents[i] = i;
            int Find(int i)
            {
                while (parents[i] != i) { parents[i] = parents[parents[i]]; i = parents[i]; }
                return i;
            }

            var result = new List<Link>();
            var used = new HashSet<Link>();
            foreach (var edge in options)
            {
                int a = Find(edge.A), b = Find(edge.B);
                if (a == b) continue;
                parents[a] = b;
                used.Add(edge);
                result.Add(edge);
            }
            if (result.Count != anchors.Count - 1)
                throw new InvalidOperationException("Деякі поселення неможливо з'єднати без перетину перешкод. Зменште ширину дороги, змістіть точки або забезпечте прохід через міст.");

            int tree = result.Count;
            foreach (var edge in options)
            {
                if (result.Count >= tree + Mathf.Max(0, extraLinks)) break;
                if (used.Add(edge)) result.Add(edge);
            }
            progress?.Invoke(total, total);
            return new Plan { Anchors = resolved, Links = result, TreeLinks = tree };
        }

        private sealed class Grid
        {
            private readonly int _width, _depth;
            private readonly bool[] _passable;
            private readonly sbyte[] _edgeStates;
            private readonly float _clearance, _grade, _penalty, _cell;
            private readonly SurfaceSampler _sample;
            public readonly Vector3[] Points;

            public Grid(Rect bounds, SurfaceSampler sampler, float cell, float clearance, float maxSlope, float penalty)
            {
                _sample = sampler;
                _clearance = Mathf.Max(.1f, clearance);
                _cell = Mathf.Max(.65f, cell);
                _grade = Mathf.Tan(Mathf.Clamp(maxSlope, 1f, 45f) * Mathf.Deg2Rad);
                _penalty = Mathf.Max(0, penalty);
                _width = Mathf.Max(1, Mathf.FloorToInt(bounds.width / _cell));
                _depth = Mathf.Max(1, Mathf.FloorToInt(bounds.height / _cell));
                long count = (long)_width * _depth;
                if (count > 120000)
                    throw new InvalidOperationException("Дорожня сітка надто велика (понад 120 000 клітинок). Збільшіть крок A*.");

                Points = new Vector3[(int)count];
                _passable = new bool[Points.Length];
                _edgeStates = new sbyte[Points.Length * 8];
                for (int z = 0; z < _depth; z++)
                for (int x = 0; x < _width; x++)
                {
                    int index = z * _width + x;
                    var p = new Vector2(bounds.xMin + (x + .5f) * _cell, bounds.yMin + (z + .5f) * _cell);
                    _passable[index] = sampler(p, _clearance, out Points[index]);
                }
            }

            public int FindNearest(Vector3 point, float radius, HashSet<int> excluded)
            {
                int found = -1;
                float best = radius * radius;
                for (int i = 0; i < Points.Length; i++)
                {
                    if (!_passable[i] || excluded.Contains(i)) continue;
                    float dx = Points[i].x - point.x, dz = Points[i].z - point.z;
                    float d = dx * dx + dz * dz;
                    if (d >= best) continue;
                    found = i; best = d;
                }
                return found;
            }

            private static float Horizontal(Vector3 a, Vector3 b)
            {
                float x = b.x - a.x, z = b.z - a.z;
                return Mathf.Sqrt(x * x + z * z);
            }

            public bool ValidSegment(Vector3 a, Vector3 b, float resolution)
            {
                float length = Horizontal(a, b);
                int steps = Mathf.Max(1, Mathf.CeilToInt(length / Mathf.Clamp(resolution, .25f, 1f)));
                Vector3 previous = a;
                for (int i = 1; i <= steps; i++)
                {
                    var p = Vector3.Lerp(a, b, (float)i / steps);
                    if (!_sample(new Vector2(p.x, p.z), _clearance, out var next)) return false;
                    float run = Horizontal(previous, next);
                    if (Mathf.Abs(next.y - previous.y) > run * _grade + .08f) return false;
                    previous = next;
                }
                return true;
            }

            private bool EdgeValid(int from, int to, int direction)
            {
                int index = from * 8 + direction;
                if (_edgeStates[index] != 0) return _edgeStates[index] > 0;
                bool valid = ValidSegment(Points[from], Points[to], Mathf.Min(_cell, 1f));
                _edgeStates[index] = (sbyte)(valid ? 1 : -1);
                int reverse = direction ^ 1;
                if (direction >= 4) reverse = direction switch { 4 => 7, 5 => 6, 6 => 5, _ => 4 };
                _edgeStates[to * 8 + reverse] = _edgeStates[index];
                return valid;
            }

            public float StepCost(Vector3 a, Vector3 b)
            {
                float run = Horizontal(a, b);
                float slope = Mathf.Abs(a.y - b.y) / Mathf.Max(.01f, run);
                return slope > _grade ? float.PositiveInfinity : run * (1f + _penalty * slope * slope);
            }

            public bool Search(int start, int goal, out List<Vector3> path)
            {
                path = null;
                if (start == goal) return false;
                var g = new float[Points.Length];
                var came = new int[Points.Length];
                var closed = new bool[Points.Length];
                for (int i = 0; i < Points.Length; i++) { g[i] = float.PositiveInfinity; came[i] = -1; }
                var open = new Heap();
                g[start] = 0; open.Add(start, Horizontal(Points[start], Points[goal]));
                while (open.Count > 0)
                {
                    int node = open.Pop();
                    if (closed[node]) continue;
                    closed[node] = true;
                    if (node == goal)
                    {
                        path = new List<Vector3>();
                        for (int i = goal; i >= 0; i = came[i]) path.Add(Points[i]);
                        path.Reverse();
                        return true;
                    }

                    int x = node % _width, z = node / _width;
                    for (int d = 0; d < 8; d++)
                    {
                        int nx = x + Dx[d], nz = z + Dz[d];
                        if (nx < 0 || nz < 0 || nx >= _width || nz >= _depth) continue;
                        int neighbour = nz * _width + nx;
                        if (closed[neighbour] || !_passable[neighbour]) continue;
                        if (d >= 4 && (!_passable[z * _width + nx] || !_passable[nz * _width + x])) continue;
                        float value = g[node] + StepCost(Points[node], Points[neighbour]);
                        if (value >= g[neighbour] || !EdgeValid(node, neighbour, d)) continue;
                        g[neighbour] = value;
                        came[neighbour] = node;
                        open.Add(neighbour, value + Horizontal(Points[neighbour], Points[goal]));
                    }
                }
                return false;
            }

            private static Vector3 Catmull(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
            {
                float t2 = t * t, t3 = t2 * t;
                return .5f * (2f * b + (-a + c) * t + (2f * a - 5f * b + 4f * c - d) * t2 +
                    (-a + 3f * b - 3f * c + d) * t3);
            }

            public List<Vector3> Smooth(List<Vector3> raw, float resolution)
            {
                resolution = Mathf.Clamp(resolution, .4f, 2f);
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    var result = new List<Vector3> { raw[0] };
                    bool valid = true;
                    for (int i = 0; i < raw.Count - 1 && valid; i++)
                    {
                        Vector3 a = raw[Mathf.Max(i - 1, 0)], b = raw[i], c = raw[i + 1], d = raw[Mathf.Min(i + 2, raw.Count - 1)];
                        int count = Mathf.Max(1, Mathf.CeilToInt(Horizontal(b, c) / resolution));
                        for (int j = 1; j <= count; j++)
                        {
                            float t = (float)j / count;
                            var p = attempt == 0 ? Catmull(a, b, c, d, t) : Vector3.Lerp(b, c, t);
                            if (!_sample(new Vector2(p.x, p.z), _clearance, out var ground) ||
                                !ValidSegment(result[^1], ground, resolution))
                            {
                                valid = false; break;
                            }
                            if ((ground - result[^1]).sqrMagnitude > .0001f) result.Add(ground);
                        }
                    }
                    if (valid && result.Count >= 2) return result;
                }
                return null;
            }
        }

        private sealed class Heap
        {
            private readonly List<(int Node, float Priority)> _items = new();
            public int Count => _items.Count;

            public void Add(int node, float priority)
            {
                int i = _items.Count;
                var item = (node, priority);
                _items.Add(item);
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (_items[parent].Priority <= priority) break;
                    _items[i] = _items[parent]; i = parent;
                }
                _items[i] = item;
            }

            public int Pop()
            {
                int node = _items[0].Node;
                var last = _items[^1];
                _items.RemoveAt(_items.Count - 1);
                int i = 0;
                while (2 * i + 1 < _items.Count)
                {
                    int child = 2 * i + 1;
                    if (child + 1 < _items.Count && _items[child + 1].Priority < _items[child].Priority) child++;
                    if (_items[child].Priority >= last.Priority) break;
                    _items[i] = _items[child]; i = child;
                }
                if (_items.Count > 0) _items[i] = last;
                return node;
            }
        }
    }
}
