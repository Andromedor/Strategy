using UnityEngine;
using UnityEngine.Rendering;

namespace Strategy.Presentation
{
    /// <summary>Спільна проєкція тактичних маркерів на фактичну поверхню карти.</summary>
    internal static class TacticalMarkerProjection
    {
        private const string MaterialPath = "Graphics/TacticalMarker";
        private static Material _material;
        private static MaterialPropertyBlock _properties;
        private static bool _runtimeMaterial;
        private static readonly int GroundMask = LayerMask.GetMask("Ground");
        // Спільна межа 512 променів на кадр: маршрути 320, кільця 192.
        private const int RouteSampleBudget = 320;
        private const int RingSampleBudget = 192;
        private static int _budgetFrame = -1, _routeSamples, _ringSamples;

        internal static Material Material
        {
            get
            {
                if (_material) return _material;
                _material = Resources.Load<Material>(MaterialPath);
                if (_material) return _material;
                var shader = Shader.Find("Strategy/TacticalMarker");
                if (!shader) return null;
                _material = new Material(shader) { name = "Tactical Marker Runtime" };
                _runtimeMaterial = true;
                return _material;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            if (_runtimeMaterial && _material) Object.Destroy(_material);
            _material = null;
            _runtimeMaterial = false;
            _properties = null;
            _budgetFrame = -1;
            _routeSamples = _ringSamples = 0;
        }

        internal static bool TryReserveSamples(int count, bool ring)
        {
            if (_budgetFrame != Time.frameCount)
            {
                _budgetFrame = Time.frameCount;
                _routeSamples = _ringSamples = 0;
            }
            if (ring)
            {
                if (count > RingSampleBudget - _ringSamples) return false;
                _ringSamples += count;
            }
            else
            {
                if (count > RouteSampleBudget - _routeSamples) return false;
                _routeSamples += count;
            }
            return true;
        }

        internal static Vector3 Project(Vector3 point, float offset)
        {
            // Ground містить також проїжджі мости та схили, але не бійців, дерева чи будівлі.
            if (Physics.Raycast(point + Vector3.up * 12f, Vector3.down, out var hit, 32f,
                GroundMask, QueryTriggerInteraction.Ignore))
                point.y = hit.point.y;
            point.y += offset;
            return point;
        }

        internal static int FillPath(Vector3 start, Vector3 destination, Vector3[] corners, int cornerCount,
            Vector3[] output, float offset, float minimumSpacing = 1.25f)
        {
            if (output == null || output.Length < 2) return 0;
            // Запас на всі кути маршруту — за довгого шляху збільшуємо крок, а не обрізаємо маршрут.
            // Не обрізаємо маршрут, якщо його кути не вміщуються; у такому випадку лишаємо індикатор цілі.
            cornerCount = corners != null && cornerCount <= output.Length - 2
                ? Mathf.Clamp(cornerCount, 0, corners.Length) : 0;
            int segments = cornerCount > 0 ? cornerCount : 1;
            float length = 0f;
            Vector3 from = start;
            for (int i = 0; i < segments; i++)
            {
                Vector3 to = cornerCount > 0 ? corners[i] : destination;
                length += Vector3.Distance(from, to);
                from = to;
            }
            float spacing = Mathf.Max(minimumSpacing, length / Mathf.Max(1, output.Length - 1 - segments));
            int planned = 1;
            from = start;
            for (int segment = 0; segment < segments; segment++)
            {
                Vector3 to = cornerCount > 0 ? corners[segment] : destination;
                int available = output.Length - planned - (segments - segment - 1);
                planned += Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(from, to) / spacing), 1, available);
                from = to;
            }
            // Резервуємо точну кількість потрібних променів до початку проєкції.
            if (!TryReserveSamples(planned, false)) return 0;
            int count = 1;
            output[0] = Project(start, offset);
            from = start;
            for (int segment = 0; segment < segments; segment++)
            {
                Vector3 to = cornerCount > 0 ? corners[segment] : destination;
                float distance = Vector3.Distance(from, to);
                int available = output.Length - count - (segments - segment - 1);
                int steps = Mathf.Clamp(Mathf.CeilToInt(distance / spacing), 1, available);
                for (int step = 1; step <= steps; step++)
                    output[count++] = Project(Vector3.Lerp(from, to, (float)step / steps), offset);
                from = to;
            }
            return count;
        }


        internal static void Configure(LineRenderer line, Color color, bool dashed)
        {
            var material = Material;
            if (!material) return;
            line.sharedMaterial = material;
            _properties ??= new MaterialPropertyBlock();
            _properties.Clear();
            _properties.SetColor("_BaseColor", color);
            _properties.SetFloat("_Dashed", dashed ? 1f : 0f);
            line.SetPropertyBlock(_properties);
            line.startColor = line.endColor = Color.white;
            line.textureMode = LineTextureMode.Tile;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.alignment = LineAlignment.TransformZ;
        }
    }
}
