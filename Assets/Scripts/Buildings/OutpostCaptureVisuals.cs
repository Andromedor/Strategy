using System.Collections.Generic;
using Strategy.Units;
using UnityEngine;
using UnityEngine.Rendering;

using Strategy.Core;
using Strategy.Buildings;
using Strategy.Data;
using Strategy.UI;
namespace Strategy.Buildings
{
    /// <summary>
    /// Відображає процедурне кільце прогресу та блимаючий кольоровий оверлей зони захоплення, поки
    /// відбувається захоплення Outpost. Обидва візуали приховуються, а колір зони відновлюється, коли
    /// захоплення не відбувається.
    /// </summary>
    public class OutpostCaptureVisuals : MonoBehaviour
    {
        private const string BaseColorProperty = "_BaseColor";
        private const string ColorProperty = "_Color";

        [Header("References")]
        [SerializeField] private Outpost _outpost;
        [SerializeField] private Renderer _flag;
        private MaterialPropertyBlock _flagColor;
        private static Mesh _captureBannerMesh;
        private bool _hasFactionBanner;
        [SerializeField] private Renderer _captureZoneRenderer;

        [Header("Progress Circle")]
        [SerializeField] private Vector3 _circleOffset = new Vector3(0f, 6f, -12f);
        [SerializeField, Min(0.1f)] private float _circleRadius = 2.4f;
        [SerializeField, Range(12, 128)] private int _circleSegments = 64;
        [SerializeField] private Color _circleBackgroundColor = new Color(1f, 1f, 1f, 0.2f);
        [SerializeField] private float _fillLift = 0.03f;

        [Header("Capture Zone Blink")]
        [SerializeField, Min(0.1f)] private float _blinkSpeed = 1.5f;
        [SerializeField, Range(0f, 1f)] private float _blinkMinAlpha = 0.18f;
        [SerializeField, Range(0f, 1f)] private float _blinkMaxAlpha = 0.48f;

        private GameObject _circleRoot;
        private MeshFilter _backgroundFilter;
        private MeshFilter _fillFilter;
        private MeshRenderer _backgroundRenderer;
        private MeshRenderer _fillRenderer;
        private Mesh _backgroundMesh;
        private Mesh _fillMesh;
        private Material _backgroundMaterial;
        private Material _fillMaterial;
        private MaterialPropertyBlock _zonePropertyBlock;
        private float _lastProgress = -1f;
        private TeamType? _lastCapturingTeam;

        private void Awake()
        {
            _flagColor = new MaterialPropertyBlock();
            ResolveReferences();
            ConfigureFactionBanner();
            CreateCircle();
            HideCircle();
            RestoreCaptureZoneColor();
        }

        private void OnDisable()
        {
            HideCircle();
            RestoreCaptureZoneColor();
        }

        private void Update()
        {
            if (_outpost == null)
                return;

            if (_flag)
            {
                bool capturing = _outpost.IsBeingCaptured;
                TeamType? team = capturing ? _outpost.CapturingTeam : _outpost.Owner;
                float rise = capturing ? _outpost.CaptureProgress : team.HasValue ? 1f : 0f;
                var p = _flag.transform.localPosition;
                // Зберігаємо вихідні координати полотна для емблеми його шейдера.
                p.y = _hasFactionBanner ? 1.25f + 3.35f * rise - 3.44f * _flag.transform.localScale.y
                    : 1.4f + 3.6f * rise;
                _flag.transform.localPosition = p;
                _flag.enabled = team.HasValue;
                if (team.HasValue)
                {
                    Color color = _outpost.GetColorForTeam(team.Value);
                    color.a = 1;
                    _flag.GetPropertyBlock(_flagColor);
                    _flagColor.SetColor(_hasFactionBanner ? "_Livery" : BaseColorProperty, color);
                    _flag.SetPropertyBlock(_flagColor);
                }
            }

            if (!_outpost.IsBeingCaptured || _outpost.CapturingTeam == null)
            {
                HideCircle();
                RestoreCaptureZoneColor();
                return;
            }

            TeamType capturingTeam = _outpost.CapturingTeam.Value;

            ShowCircle();
            UpdateProgressCircle(_outpost.CaptureProgress, capturingTeam);
            BlinkCaptureZone(capturingTeam);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetFlagMesh()
        {
            if (_captureBannerMesh) Destroy(_captureBannerMesh);
            _captureBannerMesh = null;
        }

        private void ConfigureFactionBanner()
        {
            // Старий Standard містить стовп і саме оригінальне анімоване полотно.
            // Відокремлюємо лише його трикутники один раз для всіх форпостів.
            var standard = transform.Find("Frame/Standard");
            if (!_flag || !standard || !standard.TryGetComponent(out MeshFilter source) ||
                !standard.TryGetComponent(out MeshRenderer roof) ||
                !_flag.TryGetComponent(out MeshFilter target) || !source.sharedMesh)
                return;

            if (!_captureBannerMesh)
            {
                var original = source.sharedMesh;
                var colors = original.colors32;
                if (colors.Length != original.vertexCount) return;
                var indices = original.triangles;
                var cloth = new List<int>(indices.Length);
                for (int i = 0; i < indices.Length; i += 3)
                {
                    int a = indices[i], b = indices[i+1], c = indices[i+2];
                    // Колірний канал alpha < 0.15 позначає тканину Team;
                    // решта матеріалів Standard належить тільки стовпу.
                    if (colors[a].a < 38 && colors[b].a < 38 && colors[c].a < 38)
                    {
                        cloth.Add(a); cloth.Add(b); cloth.Add(c);
                    }
                }
                if (cloth.Count == 0) return;
                _captureBannerMesh = Instantiate(original);
                _captureBannerMesh.name = "Faction Capture Banner";
                _captureBannerMesh.hideFlags = HideFlags.HideAndDontSave;
                _captureBannerMesh.SetTriangles(cloth, 0);
            }

            target.sharedMesh = _captureBannerMesh;
            _flag.sharedMaterial = roof.sharedMaterial;
            _flag.transform.localScale = Vector3.one * .65f;
            _flag.transform.localRotation = Quaternion.identity;
            _flag.transform.localPosition = new Vector3(6f, 1.25f - 3.44f * .65f, -12f);
            roof.enabled = false;
            _hasFactionBanner = true;
            _flag.enabled = false;
        }
        private void OnValidate()
        {
            _circleRadius = Mathf.Max(0.1f, _circleRadius);
            _circleSegments = Mathf.Clamp(_circleSegments, 12, 128);
            _blinkSpeed = Mathf.Max(0.1f, _blinkSpeed);
            _blinkMaxAlpha = Mathf.Max(_blinkMinAlpha, _blinkMaxAlpha);
        }

        /// <summary>Автоматично заповнює посилання на Outpost та рендерер зони захоплення, якщо вони не призначені, та ініціалізує блок властивостей.</summary>
        private void ResolveReferences()
        {
            if (_outpost == null)
                _outpost = GetComponent<Outpost>();

            if (_captureZoneRenderer == null)
            {
                Transform captureZone = transform.Find("CaptureZone");

                if (captureZone != null)
                    _captureZoneRenderer = captureZone.GetComponent<Renderer>();
            }

            if (_zonePropertyBlock == null)
                _zonePropertyBlock = new MaterialPropertyBlock();
        }

        /// <summary>Створює runtime-об'єкти, матеріали та меші для фонового диска та дуги заповнення кільця прогресу.</summary>
        private void CreateCircle()
        {
            if (_circleRoot != null)
                return;

            _backgroundMaterial = CreateTransparentMaterial("Outpost Capture Circle Background");
            _fillMaterial = CreateTransparentMaterial("Outpost Capture Circle Fill");

            _circleRoot = new GameObject("CaptureProgressCircle");
            _circleRoot.transform.SetParent(transform, false);
            _circleRoot.transform.localPosition = _circleOffset;
            _circleRoot.transform.localRotation = Quaternion.identity;

            CreateCirclePart(
                "Background",
                0f,
                _circleBackgroundColor,
                _backgroundMaterial,
                out _backgroundFilter,
                out _backgroundRenderer,
                out _backgroundMesh);

            CreateCirclePart(
                "Fill",
                _fillLift,
                Color.white,
                _fillMaterial,
                out _fillFilter,
                out _fillRenderer,
                out _fillMesh);

            BuildDiscMesh(_backgroundMesh, 1f);
        }

        /// <summary>Створює дочірній GameObject із MeshFilter/MeshRenderer для одного шару кільця прогресу (фон або заповнення).</summary>
        private void CreateCirclePart(
            string name,
            float lift,
            Color color,
            Material material,
            out MeshFilter meshFilter,
            out MeshRenderer meshRenderer,
            out Mesh mesh)
        {
            GameObject circlePart = new GameObject(name);
            circlePart.transform.SetParent(_circleRoot.transform, false);
            circlePart.transform.localPosition = new Vector3(0f, lift, 0f);

            meshFilter = circlePart.AddComponent<MeshFilter>();
            meshRenderer = circlePart.AddComponent<MeshRenderer>();
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.sharedMaterial = material;

            mesh = new Mesh { name = $"OutpostCapture{name}Mesh" };
            mesh.MarkDynamic();
            meshFilter.sharedMesh = mesh;

            SetMaterialColor(material, color);
        }

        /// <summary>Створює прозорий runtime-матеріал без тіней, використовуючи найкращий доступний unlit-шейдер.</summary>
        private Material CreateTransparentMaterial(string materialName)
        {
            Shader shader =
                Shader.Find("Sprites/Default") ??
                Shader.Find("Universal Render Pipeline/Unlit") ??
                Shader.Find("Unlit/Color");

            Material material = new Material(shader)
            {
                name = materialName,
                hideFlags = HideFlags.HideAndDontSave,
                renderQueue = 3000
            };

            if (material.HasProperty("_Cull"))
                material.SetFloat("_Cull", (float)CullMode.Off);

            if (material.HasProperty("_ZWrite"))
                material.SetFloat("_ZWrite", 0f);

            return material;
        }

        /// <summary>Оновлює колір дуги заповнення відповідно до команди-захопника та перебудовує меш заповнення при зміні прогресу або команди.</summary>
        private void UpdateProgressCircle(float progress, TeamType capturingTeam)
        {
            Color fillColor = _outpost.GetColorForTeam(capturingTeam);
            fillColor.a = 0.9f;

            SetMaterialColor(_fillMaterial, fillColor);

            if (!Mathf.Approximately(_lastProgress, progress) || _lastCapturingTeam != capturingTeam)
            {
                BuildDiscMesh(_fillMesh, progress);
                _lastProgress = progress;
                _lastCapturingTeam = capturingTeam;
            }
        }

        /// <summary>Генерує меш диска у формі сектора (кутового зрізу), що охоплює [0, progress] довжини кола.</summary>
        private void BuildDiscMesh(Mesh mesh, float progress)
        {
            mesh.Clear();

            progress = Mathf.Clamp01(progress);

            if (progress <= 0f)
                return;

            int segmentCount = Mathf.Max(1, Mathf.CeilToInt(_circleSegments * progress));
            float sweepAngle = 360f * progress;

            Vector3[] vertices = new Vector3[segmentCount + 2];
            int[] triangles = new int[segmentCount * 3];

            vertices[0] = Vector3.zero;

            for (int i = 0; i <= segmentCount; i++)
            {
                float angle = -90f + sweepAngle * i / segmentCount;
                float radians = angle * Mathf.Deg2Rad;
                vertices[i + 1] = new Vector3(
                    Mathf.Cos(radians) * _circleRadius,
                    0f,
                    Mathf.Sin(radians) * _circleRadius);
            }

            for (int i = 0; i < segmentCount; i++)
            {
                int triangleIndex = i * 3;
                triangles[triangleIndex] = 0;
                triangles[triangleIndex + 1] = i + 2;
                triangles[triangleIndex + 2] = i + 1;
            }

            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
        }

        /// <summary>Анімує колір рендерера зони захоплення між мінімальним та максимальним значеннями альфа за допомогою синусоїди із заданою швидкістю блимання.</summary>
        private void BlinkCaptureZone(TeamType capturingTeam)
        {
            if (_captureZoneRenderer == null)
                return;

            float pulse = (Mathf.Sin(Time.time * _blinkSpeed * Mathf.PI * 2f) + 1f) * 0.5f;
            Color color = _outpost.GetColorForTeam(capturingTeam);
            color.a = Mathf.Lerp(_blinkMinAlpha, _blinkMaxAlpha, pulse);

            SetRendererColor(_captureZoneRenderer, color);
        }

        /// <summary>Скидає рендерер зони захоплення до стабільного кольору власника аванпосту та очищає кешований стан прогресу.</summary>
        private void RestoreCaptureZoneColor()
        {
            if (_outpost == null || _captureZoneRenderer == null)
                return;

            SetRendererColor(_captureZoneRenderer, _outpost.CurrentZoneColor);
            _lastProgress = -1f;
            _lastCapturingTeam = null;
        }

        private void ShowCircle()
        {
            if (_circleRoot != null && !_circleRoot.activeSelf)
                _circleRoot.SetActive(true);
        }

        private void HideCircle()
        {
            if (_circleRoot != null && _circleRoot.activeSelf)
                _circleRoot.SetActive(false);
        }

        /// <summary>Застосовує колір до властивостей шейдера _BaseColor і _Color рендерера через спільний MaterialPropertyBlock.</summary>
        private void SetRendererColor(Renderer targetRenderer, Color color)
        {
            if (_zonePropertyBlock == null)
                _zonePropertyBlock = new MaterialPropertyBlock();

            targetRenderer.GetPropertyBlock(_zonePropertyBlock);
            _zonePropertyBlock.SetColor(BaseColorProperty, color);
            _zonePropertyBlock.SetColor(ColorProperty, color);
            targetRenderer.SetPropertyBlock(_zonePropertyBlock);
        }

        /// <summary>Встановлює _BaseColor, _Color та застаріле material.color для матеріалу, захищаючись від відсутніх властивостей.</summary>
        private static void SetMaterialColor(Material material, Color color)
        {
            if (material == null)
                return;

            if (material.HasProperty(BaseColorProperty))
                material.SetColor(BaseColorProperty, color);

            if (material.HasProperty(ColorProperty))
                material.SetColor(ColorProperty, color);

            material.color = color;
        }
    }
}
