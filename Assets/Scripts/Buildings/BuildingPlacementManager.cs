using Strategy.Networking;
using System.Collections.Generic;
using Strategy.Core;
using Strategy.Buildings;
using Strategy.Units;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

using Strategy.Data;
using Strategy.UI;
namespace Strategy.Buildings
{
    /// <summary>
    /// Керує інтерактивним процесом розміщення будівель: створює примарний об'єкт попереднього перегляду, що
    /// слідує за курсором, перевіряє розміщення відносно зон будівництва та на перетин,
    /// обробляє обертання клавішами Q/E, підтверджує або скасовує розміщення за кліком миші.
    /// </summary>
    public class BuildingPlacementManager : MonoBehaviour
    {
        [Header("Raycast")]
        [SerializeField] private UnityEngine.Camera _camera;
        [SerializeField] private LayerMask _groundMask;

        [Header("Team")]
        [SerializeField] private TeamType _currentTeam;

        [Header("Placement check")]
        [SerializeField] private LayerMask _blockMask;

        [Header("Grid")]
        [SerializeField] private BuildingPlacementGridConfig _gridConfig;
        [SerializeField] private bool _useGridPlacement = true;

        [Header("Rotation")]
        [SerializeField] private float _rotationStep = 90f;

        [Header("Preview Colors")]
        [SerializeField] private Color _validColor = new Color(0f, 1f, 0f, 0.5f);
        [SerializeField] private Color _invalidColor = new Color(1f, 0f, 0f, 0.5f);

        public static bool IsPlacing { get; private set; }
        private static int _lastPlacementClickFrame = -1;
        public static bool ConsumesWorldClick => IsPlacing || _lastPlacementClickFrame == Time.frameCount;
        private bool _isValidPlacement;
        private bool _canPlaceClick;

        private GameObject _previewObject;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _propertyBlock;
        private BuildingData _currentBuildingData;
        private ConstructionCenter _currentConstructionCenter;
        private Vector2Int _currentGridCell;
        private int _rotationSteps;
        private readonly HashSet<Vector2Int> _visitedBuildAreaCells = new();
        private readonly List<Vector2Int> _gridCellBuffer = new();
        private readonly List<Vector3> _gridCellCenterBuffer = new();
        private readonly List<Vector2Int> _invalidGridCellBuffer = new();
        private readonly List<Vector3> _buildAreaGridCellCenters = new();
        private readonly List<GridMarkerState> _gridMarkers = new();
        private readonly List<GridMarkerState> _buildAreaGridMarkers = new();
        private MaterialPropertyBlock _gridMarkerPropertyBlock;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            IsPlacing = false;
            _lastPlacementClickFrame = -1;
        }

        private void Awake()
        {
            if (_camera == null)
                _camera = UnityEngine.Camera.main;
        }

        private void OnEnable()
        {
            EventManager.OnConstructionCenterSelected += SetConstructionCenter;
            EventManager.OnConstructionClosed += ClearConstructionCenter;
        }

        private void OnDisable()
        {
            EventManager.OnConstructionCenterSelected -= SetConstructionCenter;
            EventManager.OnConstructionClosed -= ClearConstructionCenter;
            if (_currentBuildingData != null)
                EndPlacement();
        }

        /// <summary>Зберігає активний ConstructionCenter, якщо він належить поточній команді; інакше очищає посилання.</summary>
        private void SetConstructionCenter(ConstructionCenter constructionCenter)
        {
            _currentConstructionCenter = IsConstructionCenterForCurrentTeam(constructionCenter)
                ? constructionCenter
                : null;
        }

        /// <summary>Скасовує активне розміщення, приховує візуал зони будівництва та очищає збережене посилання на ConstructionCenter.</summary>
        private void ClearConstructionCenter()
        {
            if (IsPlacing)
                EndPlacement();

            if (_currentConstructionCenter != null)
                _currentConstructionCenter.HideBuildArea();

            _currentConstructionCenter = null;
        }

        private void Update()
        {
            if (!IsPlacing || _previewObject == null || (!BattleTouchInput.Enabled && Mouse.current == null))
                return;

            if (BattleTouchInput.Enabled)
            {
                BattleTouchInput.Poll();
                if (!BattleTouchInput.Held && !BattleTouchInput.Released) return;
                bool mobileGround = TryPositionObject();
                CheckPlacement(mobileGround);
                UpdatePreviewColor();
                UpdateBuildAreaGridMarkers();
                if (BattleTouchInput.Tap && _isValidPlacement)
                {
                    _lastPlacementClickFrame = Time.frameCount;
                    ConfirmPlacement();
                }
                return;
            }

            bool hasGround = TryPositionObject();
            HandleRotation();
            CheckPlacement(hasGround);
            UpdatePreviewColor();
            UpdateBuildAreaGridMarkers();

            if (!_canPlaceClick)
            {
                if (!Mouse.current.leftButton.isPressed)
                    _canPlaceClick = true;

                return;
            }

            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                    return;

                if (_isValidPlacement)
                    ConfirmPlacement();
            }

            if (Mouse.current.rightButton.wasPressedThisFrame)
            {
                // Порядок Update не повинен перетворювати скасування будівництва на наказ руху.
                _lastPlacementClickFrame = Time.frameCount;
                EndPlacement();
            }
        }

        /// <summary>
        /// Починає сеанс розміщення для вказаного BuildingData: створює об'єкт попереднього перегляду,
        /// вимикає його ігрові компоненти та показує всі доступні оверлеї зон будівництва.
        /// </summary>
        public void StartPlacement(BuildingData buildingData)
        {
            if (IsPlacing)
                return;

            if (buildingData == null || buildingData.Prefab == null)
                return;

            if (!HasAvailableConstructionArea())
                return;

            _currentBuildingData = buildingData;
            _rotationSteps = 0;

            CreatePreviewObject(buildingData.Prefab);

            IsPlacing = true;
            _canPlaceClick = false;

            ShowAllBuildAreas();

            _renderers = _previewObject.GetComponentsInChildren<Renderer>();
            _propertyBlock = new MaterialPropertyBlock();

            CheckPlacement(TryPositionObject());
            UpdatePreviewColor();
        }

        /// <summary>Створює префаб усередині тимчасового неактивного кореня, щоб відкласти виклик Awake, після чого переміщує його до контейнера попереднього перегляду.</summary>
        private void CreatePreviewObject(GameObject prefab)
        {
            Transform previewContainer = RuntimeObjectContainer.Get("Building Previews");
            GameObject inactiveRoot = new GameObject("BuildingPlacementPreviewRoot");
            inactiveRoot.transform.SetParent(previewContainer, false);
            inactiveRoot.SetActive(false);

            _previewObject = Instantiate(prefab, inactiveRoot.transform);
            _previewObject.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            DisablePreviewGameplay();

            _previewObject.transform.SetParent(previewContainer, true);
            _previewObject.SetActive(true);
            Destroy(inactiveRoot);
        }

        // Готова будівля створюється окремо, тому зберігати стани компонентів копії не потрібно.
        private void DisablePreviewGameplay()
        {
            foreach (Behaviour behaviour in _previewObject.GetComponentsInChildren<Behaviour>(true))
                behaviour.enabled = false;

            foreach (Collider previewCollider in _previewObject.GetComponentsInChildren<Collider>(true))
                previewCollider.enabled = false;

            foreach (Rigidbody rigidbody in _previewObject.GetComponentsInChildren<Rigidbody>(true))
            {
                rigidbody.detectCollisions = false;
                rigidbody.isKinematic = true;
            }
        }

        /// <summary>Кидає промінь від курсора миші проти маски землі та переміщує об'єкт попереднього перегляду до точки попадання.</summary>
        private bool TryPositionObject()
        {
            if (_camera == null)
                _camera = UnityEngine.Camera.main;

            if (_camera == null || (!BattleTouchInput.Enabled && Mouse.current == null))
                return false;

            Ray ray = _camera.ScreenPointToRay((BattleTouchInput.Enabled ? BattleTouchInput.Position : Mouse.current.position.ReadValue()));
            if (!Physics.Raycast(ray, out var hit, 1000f, _groundMask))
                return false;

            if (IsGridPlacementActive())
            {
                _currentGridCell = BuildingGridPlacementService.WorldToCell(hit.point, _gridConfig);
                _previewObject.transform.SetPositionAndRotation(
                    BuildingGridPlacementService.GetPlacementPosition(
                        _currentBuildingData, _currentGridCell, _rotationSteps, _gridConfig),
                    BuildingGridPlacementService.RotationFromSteps(_rotationSteps));
            }
            else
            {
                _previewObject.transform.position = hit.point;
            }

            return true;
        }

        /// <summary>Обертає об'єкт попереднього перегляду на _rotationStep градусів навколо осі Y при натисканні Q або E.</summary>
        public void CancelMobilePlacement()
        {
            if (!IsPlacing) return;
            _lastPlacementClickFrame = Time.frameCount;
            EndPlacement();
        }

        public void RotateMobilePlacement()
        {
            if (!IsPlacing || _previewObject == null) return;
            _rotationSteps = BuildingGridPlacementService.NormalizeRotationSteps(_rotationSteps + ResolveRotationStepCells());
            if (IsGridPlacementActive()) TryPositionObject();
            else _previewObject.transform.Rotate(Vector3.up, _rotationStep);
            CheckPlacement(true);
            UpdatePreviewColor();
            UpdateBuildAreaGridMarkers();
        }

        private void HandleRotation()
        {
            if (Keyboard.current == null)
                return;

            if (Keyboard.current.qKey.wasPressedThisFrame)
            {
                if (IsGridPlacementActive())
                {
                    _rotationSteps = BuildingGridPlacementService.NormalizeRotationSteps(_rotationSteps - ResolveRotationStepCells());
                    _previewObject.transform.SetPositionAndRotation(
                        BuildingGridPlacementService.GetPlacementPosition(
                            _currentBuildingData,
                            _currentGridCell,
                            _rotationSteps,
                            _gridConfig),
                        BuildingGridPlacementService.RotationFromSteps(_rotationSteps));
                }
                else
                {
                    _previewObject.transform.Rotate(Vector3.up, -_rotationStep);
                }
            }

            if (Keyboard.current.eKey.wasPressedThisFrame)
            {
                if (IsGridPlacementActive())
                {
                    _rotationSteps = BuildingGridPlacementService.NormalizeRotationSteps(_rotationSteps + ResolveRotationStepCells());
                    _previewObject.transform.SetPositionAndRotation(
                        BuildingGridPlacementService.GetPlacementPosition(
                            _currentBuildingData,
                            _currentGridCell,
                            _rotationSteps,
                            _gridConfig),
                        BuildingGridPlacementService.RotationFromSteps(_rotationSteps));
                }
                else
                {
                    _previewObject.transform.Rotate(Vector3.up, _rotationStep);
                }
            }
        }

        /// <summary>
        /// Встановлює _isValidPlacement, перевіряючи, чи знаходиться попередній перегляд усередині дійсної зони будівництва
        /// та чи не виявляє OverlapBox у його позиції жодних блокуючих об'єктів.
        /// </summary>
        private void CheckPlacement(bool hasGround)
        {
            _isValidPlacement = true;

            if (!hasGround || !HasAvailableConstructionArea())
            {
                _isValidPlacement = false;
                RefreshGridFootprintBuffers();
                return;
            }

            if (IsGridPlacementActive())
            {
                _isValidPlacement = BuildingGridPlacementService.EvaluatePlacement(
                    _currentBuildingData,
                    _currentGridCell,
                    _rotationSteps,
                    _gridConfig,
                    ResolveCurrentTeam(),
                    _blockMask,
                    _previewObject.transform,
                    _gridCellBuffer,
                    _gridCellCenterBuffer,
                    _invalidGridCellBuffer);
                return;
            }

            if (!IsInsideAnyConstructionArea(_previewObject.transform.position) ||
                !BuildingGridPlacementService.IsBuildingFootprintWithinMapBounds(
                    _currentBuildingData, _previewObject.transform.position, _previewObject.transform.rotation))
            {
                _isValidPlacement = false;
                return;
            }

            Vector3 center =
                _previewObject.transform.position +
                _previewObject.transform.rotation * _currentBuildingData.CheckBoxOffset;

            Collider[] hits = Physics.OverlapBox(
                center,
                _currentBuildingData.CheckBoxSize / 2f,
                _previewObject.transform.rotation,
                _blockMask
            );

            foreach (Collider hit in hits)
            {
                if (hit.transform.IsChildOf(_previewObject.transform))
                    continue;

                _isValidPlacement = false;
                break;
            }
        }

        /// <summary>Повертає true, якщо вказана світова позиція знаходиться в межах радіуса будівництва хоча б одного активного центру будівництва поточної команди.</summary>
        private bool IsInsideAnyConstructionArea(Vector3 position)
        {
            foreach (ConstructionCenter center in ConstructionCenter.All)
            {
                if (IsConstructionCenterForCurrentTeam(center) && center.IsInsideBuildArea(position))
                    return true;
            }

            return false;
        }

        /// <summary>Забарвлює всі рендерери попереднього перегляду зеленим (допустимо) або червоним (недопустимо) через MaterialPropertyBlock.</summary>
        private void UpdatePreviewColor()
        {
            if (_renderers == null || _propertyBlock == null)
                return;

            Color color = _isValidPlacement ? _validColor : _invalidColor;

            foreach (Renderer renderer in _renderers)
            {
                if (renderer == null)
                    continue;

                renderer.GetPropertyBlock(_propertyBlock);
                _propertyBlock.SetColor("_BaseColor", color);
                renderer.SetPropertyBlock(_propertyBlock);
            }

            UpdateGridMarkers();
        }

        /// <summary>
        /// Витрачає ресурси, створює чистий інстанс будівлі з prefab і прибирає preview.
        /// Це не переносить вимкнені preview-компоненти в gameplay-об'єкт.
        /// </summary>
        private void ConfirmPlacement()
        {
            if (_previewObject == null || _currentBuildingData == null)
                return;

            if (NetworkSessionService.IsOnline)
            {
                var command = PlayerCommand.BuildStructure(ResolveCurrentTeam(), LocalPlayerContext.LocalPlayerId,
                    _currentBuildingData, _previewObject.transform.position, _rotationSteps);
                if (CommandDispatcher.Dispatch(command, PlayerCommandExecutor.Execute)) EndPlacement();
                return;
            }

            if (!TrySpendPlacementCost())
                return;

            Vector3 position = _previewObject.transform.position;
            Quaternion rotation = _previewObject.transform.rotation;
            Vector2Int placedCell = _currentGridCell;
            int placedRotationSteps = _rotationSteps;
            BuildingData placedData = _currentBuildingData;
            TeamType placedTeam = ResolveCurrentTeam();

            GameObject building = Instantiate(
                placedData.Prefab,
                position,
                rotation,
                RuntimeObjectContainer.Get("Buildings"));
            building.name = string.IsNullOrWhiteSpace(placedData.BuildingName)
                ? placedData.Prefab.name
                : placedData.BuildingName;

            TeamObjectSetup.AssignTeam(building, placedTeam);

            if (IsGridPlacementActive())
            {
                BuildingGridOccupancy occupancy = building.GetComponent<BuildingGridOccupancy>();

                if (occupancy == null)
                    occupancy = building.AddComponent<BuildingGridOccupancy>();

                occupancy.Initialize(placedData, _gridConfig, placedCell, placedRotationSteps);
            }

            BeginPlacedBuildingConstruction(building, placedData);
            EndPlacement();
        }

        /// <summary>Запускає стан будівництва для щойно розміщеної будівлі.</summary>
        internal BuildingPlacementGridConfig OnlineGridConfig => _gridConfig;
        internal LayerMask OnlineBlockMask => _blockMask;

        internal bool ExecuteOnlineBuild(PlayerCommand command)
        {
            if (!NetworkSessionService.SimulationAllowed || command.BuildingData == null ||
                _gridConfig == null || command.Option < 0 || command.Option > 3) return false;
            var registry = Resources.Load<GameAssetRegistry>("GameAssetRegistry");
            if (!registry) return false;
            bool allowed = false;
            foreach (var id in new[] { "heavy_factory", "barracks", "ResearchCenter", "MedicalCenter",
                "DefenseInfantry", "DefenseArmour", "DefenseArea", "InfantryShelter" })
                if (registry.GetBuilding(id) == command.BuildingData) { allowed = true; break; }
            if (!allowed) return false;
            return BuildingCommandExecutor.TryExecuteBuildStructure(command, _gridConfig, _blockMask, 0, out _, true);
        }

        private void BeginPlacedBuildingConstruction(GameObject building, BuildingData buildingData)
        {
            if (building == null)
                return;

            BuildingConstructionState construction = building.GetComponent<BuildingConstructionState>();
            if (construction == null)
                construction = building.AddComponent<BuildingConstructionState>();

            construction.Begin(buildingData);
        }

        private void EndPlacement()
        {
            if (_previewObject != null)
                Destroy(_previewObject);

            _previewObject = null;
            IsPlacing = false;
            _renderers = null;
            _propertyBlock = null;
            _currentBuildingData = null;
            _gridCellBuffer.Clear();
            _gridCellCenterBuffer.Clear();
            _invalidGridCellBuffer.Clear();
            HideGridMarkers();
            HideAllBuildAreas();
        }

        /// <summary>Вираховує економічну вартість будівлі з ресурсів гравця; повертає true, якщо доступно (або безкоштовно).</summary>
        private bool TrySpendPlacementCost()
        {
            TeamType currentTeam = ResolveCurrentTeam();
            if (_currentBuildingData == null || !LocalPlayerContext.IsLocalTeam(currentTeam))
                return true;

            int cost = Mathf.Max(0, _currentBuildingData.EconomyCost);
            return cost == 0 ||
                   ResourceManager.Instance == null ||
                   ResourceManager.Instance.Spend(currentTeam, cost);
        }

        private bool IsGridPlacementActive()
        {
            return _useGridPlacement && _currentBuildingData != null;
        }

        private int ResolveRotationStepCells()
        {
            if (Mathf.Approximately(_rotationStep, 0f))
                return 1;

            return Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(_rotationStep) / 90f));
        }

        private void RefreshGridFootprintBuffers()
        {
            _gridCellBuffer.Clear();
            _gridCellCenterBuffer.Clear();
            _invalidGridCellBuffer.Clear();

            if (!IsGridPlacementActive())
                return;

            BuildingGridPlacementService.GetOccupiedCells(
                _currentBuildingData,
                _currentGridCell,
                _rotationSteps,
                _gridConfig,
                _gridCellBuffer);
            BuildingGridPlacementService.GetOccupiedCellCenters(
                _currentBuildingData,
                _currentGridCell,
                _rotationSteps,
                _gridConfig,
                _gridCellCenterBuffer);

            _invalidGridCellBuffer.AddRange(_gridCellBuffer);
        }

        private void UpdateGridMarkers()
        {
            if (!IsGridPlacementActive() ||
                _gridConfig == null ||
                _gridConfig.MarkerPrefab == null ||
                _gridCellCenterBuffer.Count == 0)
            {
                HideGridMarkers();
                return;
            }

            EnsureGridMarkerCount(_gridMarkers, _gridCellCenterBuffer.Count, "Placement Cell");

            float cellSize = BuildingGridPlacementService.ResolveCellSize(_gridConfig);
            float markerSize = cellSize * _gridConfig.MarkerScale;

            for (int i = 0; i < _gridMarkers.Count; i++)
            {
                GridMarkerState marker = _gridMarkers[i];
                bool visible = i < _gridCellCenterBuffer.Count &&
                    BuildingGridPlacementService.IsCellWithinMapBounds(_gridCellCenterBuffer[i], _gridConfig);
                marker.GameObject.SetActive(visible);

                if (!visible)
                    continue;

                Vector3 markerPosition = _gridCellCenterBuffer[i] + Vector3.up * _gridConfig.MarkerYOffset;
                marker.GameObject.transform.SetPositionAndRotation(markerPosition, Quaternion.identity);
                marker.GameObject.transform.localScale = new Vector3(markerSize, 0.04f, markerSize);
                Color color = i < _gridCellBuffer.Count && _invalidGridCellBuffer.Contains(_gridCellBuffer[i])
                    ? _gridConfig.InvalidCellColor
                    : _gridConfig.ValidCellColor;
                SetGridMarkerColor(marker, color);
            }
        }

        private void UpdateBuildAreaGridMarkers()
        {
            if (!_useGridPlacement ||
                _gridConfig == null ||
                _gridConfig.MarkerPrefab == null)
            {
                HideMarkers(_buildAreaGridMarkers);
                return;
            }

            _buildAreaGridCellCenters.Clear();
            _visitedBuildAreaCells.Clear();
            float cellSize = BuildingGridPlacementService.ResolveCellSize(_gridConfig);

            foreach (ConstructionCenter center in ConstructionCenter.All)
            {
                if (!IsConstructionCenterForCurrentTeam(center))
                    continue;

                Vector2Int centerCell = BuildingGridPlacementService.WorldToCell(center.Position, _gridConfig);
                int radiusCells = Mathf.CeilToInt(center.BuildRadius / cellSize);

                for (int x = -radiusCells; x <= radiusCells; x++)
                {
                    for (int y = -radiusCells; y <= radiusCells; y++)
                    {
                        Vector2Int cell = centerCell + new Vector2Int(x, y);

                        if (_gridCellBuffer.Contains(cell))
                            continue;

                        Vector3 cellCenter = BuildingGridPlacementService.CellToWorld(cell, _gridConfig);
                        // Клітинка поза радіусом одного центру може бути в зоні сусіднього.
                        if (BuildingGridPlacementService.IsCellWithinMapBounds(cellCenter, _gridConfig) &&
                            center.IsInsideBuildArea(cellCenter) && _visitedBuildAreaCells.Add(cell))
                            _buildAreaGridCellCenters.Add(cellCenter);
                    }
                }
            }

            EnsureGridMarkerCount(_buildAreaGridMarkers, _buildAreaGridCellCenters.Count, "Build Area Cell");

            float markerSize = cellSize * _gridConfig.MarkerScale;

            for (int i = 0; i < _buildAreaGridMarkers.Count; i++)
            {
                GridMarkerState marker = _buildAreaGridMarkers[i];
                bool visible = i < _buildAreaGridCellCenters.Count;
                marker.GameObject.SetActive(visible);

                if (!visible)
                    continue;

                Vector3 markerPosition = _buildAreaGridCellCenters[i] + Vector3.up * _gridConfig.MarkerYOffset;
                marker.GameObject.transform.SetPositionAndRotation(markerPosition, Quaternion.identity);
                marker.GameObject.transform.localScale = new Vector3(markerSize, 0.025f, markerSize);
                Vector2Int cell = BuildingGridPlacementService.WorldToCell(_buildAreaGridCellCenters[i], _gridConfig);
                Color color = BuildingGridPlacementService.IsReservedByOther(cell, null) ||
                              BuildingGridPlacementService.IsCellBlocked(
                                  _buildAreaGridCellCenters[i],
                                  _gridConfig,
                                  _blockMask)
                    ? _gridConfig.InvalidCellColor
                    : _gridConfig.BuildAreaCellColor;
                SetGridMarkerColor(marker, color);
            }
        }

        private void EnsureGridMarkerCount(List<GridMarkerState> markers, int count, string suffix)
        {
            while (markers.Count < count)
                markers.Add(CreateGridMarker(suffix));
        }

        private GridMarkerState CreateGridMarker(string suffix)
        {
            Transform markerContainer = RuntimeObjectContainer.Get("Building Grid Markers");
            GameObject markerObject = Instantiate(_gridConfig.MarkerPrefab, markerContainer);
            markerObject.name = $"{_gridConfig.MarkerPrefab.name} ({suffix})";

            foreach (Collider markerCollider in markerObject.GetComponentsInChildren<Collider>(true))
                markerCollider.enabled = false;

            return new GridMarkerState
            {
                GameObject = markerObject,
                Renderers = markerObject.GetComponentsInChildren<Renderer>(true)
            };
        }

        private void SetGridMarkerColor(GridMarkerState marker, Color color)
        {
            if (_gridMarkerPropertyBlock == null)
                _gridMarkerPropertyBlock = new MaterialPropertyBlock();

            foreach (Renderer renderer in marker.Renderers)
            {
                if (renderer == null)
                    continue;

                renderer.GetPropertyBlock(_gridMarkerPropertyBlock);
                _gridMarkerPropertyBlock.SetColor("_BaseColor", color);
                _gridMarkerPropertyBlock.SetColor("_Color", color);
                renderer.SetPropertyBlock(_gridMarkerPropertyBlock);
            }
        }

        private void HideGridMarkers()
        {
            HideMarkers(_gridMarkers);
        }

        private static void HideMarkers(List<GridMarkerState> markers)
        {
            foreach (GridMarkerState marker in markers)
            {
                if (marker.GameObject != null)
                    marker.GameObject.SetActive(false);
            }
        }

        private void ShowAllBuildAreas()
        {
            foreach (ConstructionCenter center in ConstructionCenter.All)
            {
                if (IsConstructionCenterForCurrentTeam(center))
                    center.ShowBuildArea();
            }
        }

        private void HideAllBuildAreas()
        {
            foreach (ConstructionCenter center in ConstructionCenter.All)
            {
                if (IsConstructionCenterForCurrentTeam(center))
                    center.HideBuildArea();
            }

            HideMarkers(_buildAreaGridMarkers);
            _buildAreaGridCellCenters.Clear();
        }

        /// <summary>Повертає true, якщо в сцені існує хоча б один увімкнений ConstructionCenter, що належить поточній команді.</summary>
        private bool HasAvailableConstructionArea()
        {
            foreach (ConstructionCenter center in ConstructionCenter.All)
            {
                if (IsConstructionCenterForCurrentTeam(center))
                    return true;
            }

            return false;
        }

        private bool IsConstructionCenterForCurrentTeam(ConstructionCenter center)
        {
            if (center == null || !center.isActiveAndEnabled)
                return false;

            return center.BelongsToTeam(ResolveCurrentTeam());
        }

        private TeamType ResolveCurrentTeam()
        {
            return _currentTeam == TeamType.Player
                ? LocalPlayerContext.LocalTeam
                : _currentTeam;
        }

        private sealed class GridMarkerState
        {
            public GameObject GameObject;
            public Renderer[] Renderers;
        }
    }
}
