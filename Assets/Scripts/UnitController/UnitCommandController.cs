using Strategy.Networking;
using Strategy.Presentation;
using System.Collections.Generic;
using Strategy.Buildings;
using Strategy.Core;
using Strategy.Maps;
using Strategy.UI;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using SelectionDragBoxUI = Strategy.UI.SelectionDragBoxUI;

namespace Strategy.Units
{
    /// <summary>
    /// Обробляє весь ввід гравця для виділення юнітів та видачі наказів.
    /// Перетягування лівою кнопкою виконує мульти-виділення через BoxCast; правий клік по ворогу
    /// видає наказ атаки; правий клік по землі видає наказ переміщення зі зміщеннями формації у шаховому порядку.
    /// </summary>
    public class UnitCommandController : MonoBehaviour
    {
        [SerializeField] private GameObject _cubePrefab;
        [SerializeField] private LayerMask _enemyMask;
        [SerializeField] private LayerMask _cubeMask;
        [SerializeField] private LayerMask _selectedLayerMask;
        [SerializeField] private List<GameObject> _selections = new();
        [SerializeField] private float _formationSpacing = 4f;
        [SerializeField] private float _navMeshSampleRadius = 3f;
        [SerializeField] private float _navMeshFallbackSampleRadius = 8f;
        [SerializeField, Min(0f)] private float _destinationClearancePadding = 0.75f;
        [SerializeField, Min(1)] private int _destinationSearchRings = 4;
        [SerializeField, Min(4)] private int _destinationCandidatesPerRing = 8;
        [SerializeField] private float _selectionDragThreshold = 0.35f;
        [SerializeField, Min(1f)] private float _selectionDragScreenThreshold = 6f;
        [SerializeField] private SelectionDragBoxUI _selectionDragBox;
        [SerializeField] private LayerMask _destinationBlockerMask;

        private readonly Collider[] _destinationOverlapBuffer = new Collider[32];
        private readonly List<Vector3> _reservedMoveDestinations = new();
        private readonly List<GameObject> _dragUnitBuffer = new();
        private readonly List<GameObject> _dragBuildingBuffer = new();
        private readonly List<Vector3> _dragGroundCornerBuffer = new();
        private readonly List<GameObject> _commandTargetBuffer = new();
        private UnitPathQuery _moveQuery;
        private UnityEngine.Camera _camera;
        private int _outpostZoneMask, _buildingMask;
        private Texture2D _captureCursor, _attackCursor;
        private ContextCursor _contextCursor;
        private RaycastHit[] _commandHits = new RaycastHit[32];
        private enum ContextCursor { None, Capture, Attack }
        private Vector3 _startPoint;
        private Vector2 _dragStartScreenPoint;
        private Vector2 _dragCurrentScreenPoint;
        private bool _hasDragStartGroundPoint;
        private bool _isSelectionPressActive;
        private bool _isCtrlSelectionPress;
        private static int _lastHandledLeftReleaseFrame = -1;
        private static bool _isSelectionDragActive;

        private enum SelectionKind
        {
            None,
            Unit,
            Building
        }

        public static bool DidHandleLeftReleaseThisFrame => _lastHandledLeftReleaseFrame == Time.frameCount;
        public static bool IsSelectionDragActive => _isSelectionDragActive;

        public int SelectedUnitCount
        {
            get
            {
                RemoveDeadSelections();
                int count = 0;

                for (int i = 0; i < _selections.Count; i++)
                {
                    if (IsUnitSelection(_selections[i]))
                        count++;
                }

                return count;
            }
        }

        private void Awake()
        {
            _camera = GetComponent<UnityEngine.Camera>();
            _outpostZoneMask = LayerMask.GetMask("OutpostZone");
            _buildingMask = LayerMask.GetMask("Building");
            _selections ??= new List<GameObject>();

            if (_destinationBlockerMask.value == 0)
                _destinationBlockerMask = LayerMask.GetMask("PlayerUnit", "EnemyUnit");
        }

        private void OnEnable()
        {
            EventManager.OnUnitDestroyed += RemoveDestroyedSelection;
            EventManager.OnBuildingDestroyed += RemoveDestroyedSelection;
        }

        private void OnDisable()
        {
            EventManager.OnUnitDestroyed -= RemoveDestroyedSelection;
            EventManager.OnBuildingDestroyed -= RemoveDestroyedSelection;
            CancelSelectionPress();
            SetContextCursor(ContextCursor.None);
        }

        private void Update()
        {
            if (BattleTouchInput.Enabled)
            {
                UpdateTouch();
                return;
            }

            var mouse = Mouse.current;
            if (mouse == null || InGamePauseMenuUI.IsOpen || BuildingPlacementManager.ConsumesWorldClick)
            {
                if (_isSelectionPressActive) CancelSelectionPress();
                SetContextCursor(ContextCursor.None);
                return;
            }

            if (Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame && _selections.Count > 0 &&
                !BattleInputGuard.KeyboardCaptured)
                DispatchOrder(PlayerCommandType.Hold);

            if (mouse.rightButton.wasPressedThisFrame && _selections.Count > 0 &&
                !BattleInputGuard.IsOverUi(mouse.position.ReadValue()))
                ControlUnits();

            if (mouse.leftButton.wasPressedThisFrame)
                StartSelectionPress();

            if (_isSelectionPressActive)
            {
                bool released = mouse.leftButton.wasReleasedThisFrame;
                if ((!mouse.leftButton.isPressed && !released) || BattleInputGuard.IsOverUi(mouse.position.ReadValue()))
                    CancelSelectionPress();
                else
                {
                    UpdateSelectionPress();
                    if (released) EndSelection();
                }
            }
            UpdateContextCursor();
        }

        /// <summary>Копіює поточний живий вибір у наданий список, не відкриваючи внутрішню колекцію для змін ззовні.</summary>
        public void CopySelectedUnits(List<GameObject> target)
        {
            if (target == null)
                return;

            target.Clear();
            RemoveDeadSelections();

            for (int i = 0; i < _selections.Count; i++)
            {
                GameObject selection = _selections[i];
                if (IsUnitSelection(selection))
                    target.Add(selection);
            }
        }

        public void CopySelectedObjects(List<GameObject> target)
        {
            if (target == null)
                return;

            target.Clear();
            RemoveDeadSelections();

            for (int i = 0; i < _selections.Count; i++)
                target.Add(_selections[i]);
        }

        /// <summary>Знімає поточне виділення через ті самі події, які використовує звичайний gameplay-ввід.</summary>
        public void ClearSelection()
        {
            DeselectAll();
        }

        /// <summary>
        /// Перевиділяє набір юнітів із зовнішньої системи, наприклад control group, зберігаючи єдиний подієвий шлях selection-стану.
        /// </summary>
        public void SelectUnits(IEnumerable<GameObject> units)
        {
            DeselectAll(false);

            if (units == null)
            {
                PublishSelectionChanged();
                return;
            }

            foreach (GameObject unit in units)
            {
                if (IsUnitSelection(unit))
                    TryAddSelection(unit, false);
            }

            PublishSelectionChanged();
        }

        public void SelectObjects(IEnumerable<GameObject> objects)
        {
            DeselectAll(false);

            if (objects == null)
            {
                PublishSelectionChanged();
                return;
            }

            foreach (GameObject selection in objects)
                TryAddSelection(selection, false);

            PublishSelectionChanged();
        }

        private void UpdateTouch()
        {
            BattleTouchInput.Poll();
            SetContextCursor(ContextCursor.None);
            if (BattleTouchInput.Cancelled || BuildingPlacementManager.ConsumesWorldClick ||
                InGamePauseMenuUI.IsOpen || BattleTouchInput.Panning)
            {
                if (_isSelectionPressActive) CancelSelectionPress();
                return;
            }
            if (BattleTouchInput.Tap || BattleTouchInput.Command)
            {
                if (_isSelectionPressActive) CancelSelectionPress();
                _isCtrlSelectionPress = false;
                if (BattleTouchInput.Command && _selections.Count > 0)
                    ControlUnits();
                else if (!HandleClickSelection()) return;
                // SelectionManager обробляє лише ті відпускання, які не стали наказом або вибором.
                _lastHandledLeftReleaseFrame = Time.frameCount;
                return;
            }
            if (!BattleTouchInput.BoxSelection) return;
            if (BattleTouchInput.Pressed) StartSelectionPress();
            if (!_isSelectionPressActive) return;
            if (BattleTouchInput.Held || BattleTouchInput.Released) UpdateSelectionPress();
            if (BattleTouchInput.Released) EndSelection();
        }

        private void ControlUnits()
        {
            RemoveDeadSelections();

            if (_selections == null || _selections.Count == 0 || !TryCreateMouseRay(out Ray ray))
                return;

            if (TryRaycastAttackTarget(ray, out Transform attackTarget))
            {
                DispatchAttackCommand(attackTarget);
                return;
            }

            bool attackMove = !BattleTouchInput.Enabled && IsCtrlPressed();
            if (TryRaycastInterior(ray, out BattlefieldInterior interior))
            {
                if (HasCommandableCombatSelection(true)) DispatchOrder(PlayerCommandType.AttackMove, interior.Center);
                else if (!interior.IsOwnedStructure) DispatchAttackCommand(interior.transform);
                return;
            }
            if (!attackMove && TryRaycastCaptureZone(ray, out var zone))
            {
                DispatchOrder(PlayerCommandType.Capture, target: zone.transform);
                return;
            }

            if (Physics.Raycast(ray, out RaycastHit groundHit, 1000f, _cubeMask))
            {
                if (HasDefensePointSelection(groundHit.point))
                    DispatchOrder(PlayerCommandType.DefenseAttackPoint, groundHit.point);
                if (!HasCommandableCombatSelection()) return;
                if (attackMove)
                    DispatchOrder(PlayerCommandType.AttackMove, groundHit.point);
                else DispatchMoveCommand(groundHit.point);
            }
        }

        // Та сама перевірка для підказки курсора і фактичної команди захоплення.
        private bool TryRaycastCaptureZone(Ray ray, out OutpostCaptureZone zone)
        {
            zone = null;
            if (!HasCommandableCombatSelection(true) ||
                !Physics.Raycast(ray, out var hit, 1000f, _outpostZoneMask, QueryTriggerInteraction.Collide))
                return false;
            zone = hit.collider.GetComponentInParent<OutpostCaptureZone>();
            return zone && FogOfWar.CanSee(LocalPlayerContext.LocalTeam, zone.transform.position) &&
                zone.CanTake(LocalPlayerContext.LocalTeam);
        }

        private void UpdateContextCursor()
        {
            Mouse mouse = Mouse.current;
            ContextCursor cursor = ContextCursor.None;
            if (Application.isFocused && mouse != null && !_isSelectionPressActive &&
                !BuildingPlacementManager.ConsumesWorldClick && _camera &&
                _camera.pixelRect.Contains(mouse.position.ReadValue()) &&
                !BattleInputGuard.IsOverUi(mouse.position.ReadValue()) &&
                (HasCommandableCombatSelection() || HasDefenseSelection()) && TryCreateMouseRay(out var ray))
            {
                if (TryRaycastAttackTarget(ray, out _)) cursor = ContextCursor.Attack;
                else if (!IsCtrlPressed() && TryRaycastCaptureZone(ray, out _) &&
                    !TryRaycastInterior(ray, out _)) cursor = ContextCursor.Capture;
                else if (HasDefenseSelection() && Physics.Raycast(ray, out var ground, 1000f, _cubeMask) &&
                    HasDefensePointSelection(ground.point)) cursor = ContextCursor.Attack;
            }
            SetContextCursor(cursor);
        }

        private void SetContextCursor(ContextCursor cursor)
        {
            if (_contextCursor == cursor) return;
            _contextCursor = cursor;
            if (cursor == ContextCursor.Capture)
            {
                if (!_captureCursor) _captureCursor = CreateCaptureCursor();
                Cursor.SetCursor(_captureCursor, new Vector2(1, 1), CursorMode.Auto);
            }
            else if (cursor == ContextCursor.Attack)
            {
                if (!_attackCursor) _attackCursor = CreateAttackCursor();
                Cursor.SetCursor(_attackCursor, new Vector2(16, 16), CursorMode.Auto);
            }
            else Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
        }

        private static Texture2D CreateAttackCursor()
        {
            const int size = 32;
            var pixels = new Color32[size * size];
            var outline = new Color32(16, 24, 30, 255);
            var orange = new Color32(255, 112, 73, 255);
            var white = new Color32(244, 249, 250, 255);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Abs(x - 15.5f), dy = Mathf.Abs(y - 15.5f);
                float radius = Mathf.Sqrt(dx * dx + dy * dy);
                bool outerTick = dx < 2.5f && dy > 7.5f && dy < 15f ||
                                 dy < 2.5f && dx > 7.5f && dx < 15f;
                bool tick = dx < 1.5f && dy > 8.5f && dy < 14f ||
                            dy < 1.5f && dx > 8.5f && dx < 14f;
                if (radius >= 9f && radius <= 13f || outerTick) pixels[y * size + x] = outline;
                if (radius >= 10f && radius <= 12f || tick) pixels[y * size + x] = orange;
                if (dx < 1.5f && dy < 1.5f) pixels[y * size + x] = outline;
                if (dx < .6f && dy < .6f) pixels[y * size + x] = white;
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { name = "Attack Cursor", filterMode = FilterMode.Point };
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return texture;
        }


        private void OnApplicationFocus(bool focused)
        {
            if (focused) return;
            CancelSelectionPress();
            SetContextCursor(ContextCursor.None);
        }

        private void OnDestroy()
        {
            SetContextCursor(ContextCursor.None);
            if (_captureCursor) Destroy(_captureCursor);
            if (_attackCursor) Destroy(_attackCursor);
        }

        private static Texture2D CreateCaptureCursor()
        {
            const int size = 32;
            var pixels = new Color32[size*size];
            var outline = new Color32(16,24,30,255);
            var white = new Color32(244,249,250,255);
            var cyan = new Color32(91,231,222,255);
            void Fill(Color32 color, params Vector2[] polygon)
            {
                for(int y=0;y<size;y++)
                for(int x=0;x<size;x++)
                {
                    bool inside=false;
                    for(int i=0,j=polygon.Length-1;i<polygon.Length;j=i++)
                    {
                        var a=polygon[i]; var b=polygon[j];
                        if ((a.y>y+.5f)!=(b.y>y+.5f) &&
                            x+.5f<(b.x-a.x)*(y+.5f-a.y)/(b.y-a.y)+a.x) inside=!inside;
                    }
                    if(inside) pixels[(size-1-y)*size+x]=color;
                }
            }
            // Оригінальна контурна іконка: стрілка та бірюзовий прапор.
            Fill(outline,new(17,4),new(30,4),new(30,17),new(20,17),new(20,29),new(17,29));
            Fill(white,new(18,5),new(19,5),new(19,28),new(18,28));
            Fill(cyan,new(20,5),new(29,5),new(29,15),new(20,15));
            Fill(outline,new(1,0),new(1,23),new(7,17),new(12,26),new(16,24),new(11,15),new(19,15));
            Fill(white,new(2,3),new(2,20),new(7,15),new(12,24),new(14,23),new(9,14),new(16,14));
            var texture=new Texture2D(size,size,TextureFormat.RGBA32,false);
            texture.name="Capture Cursor";
            texture.SetPixels32(pixels);
            texture.Apply(false,false);
            return texture;
        }
        private int RaycastCommandTargets(Ray ray, int mask)
        {
            // Переповнений буфер не гарантує наявності найближчого колайдера.
            int count;
            while ((count = Physics.RaycastNonAlloc(ray, _commandHits, 1000f, mask,
                       QueryTriggerInteraction.Collide)) == _commandHits.Length)
                System.Array.Resize(ref _commandHits, _commandHits.Length * 2);
            return count;
        }

        private bool TryRaycastInterior(Ray ray, out BattlefieldInterior interior)
        {
            interior = null;
            float closest = float.PositiveInfinity;
            int count = RaycastCommandTargets(ray, _buildingMask);
            for (int i = 0; i < count; i++)
            {
                var hit = _commandHits[i];
                var candidate = hit.collider.GetComponentInParent<BattlefieldInterior>();
                if (candidate == null || !candidate.CanOccupy(LocalPlayerContext.LocalTeam) ||
                    !FogOfWar.CanSee(LocalPlayerContext.LocalTeam, candidate.Center) || hit.distance >= closest) continue;
                closest = hit.distance;
                interior = candidate;
            }
            return interior != null;
        }

        private void DispatchOrder(PlayerCommandType type, Vector3 position = default, Transform target = null)
        {
            var command = PlayerCommand.Order(type, LocalPlayerContext.LocalTeam, LocalPlayerContext.LocalPlayerId,
                (type == PlayerCommandType.Hold || type == PlayerCommandType.DefenseAttackPoint ? SnapshotAttackSelection() : SnapshotCommandableUnits()), position, target);
            if (CommandDispatcher.Dispatch(command, PlayerCommandExecutor.Execute)) BattleAudio.AcknowledgeOrder();
        }

        private void DispatchAttackCommand(Transform enemy)
        {
            GameObject[] targets = SnapshotAttackSelection();
            PlayerCommand command = PlayerCommand.AttackTarget(
                LocalPlayerContext.LocalTeam,
                LocalPlayerContext.LocalPlayerId,
                targets,
                enemy);

            if (CommandDispatcher.Dispatch(command, PlayerCommandExecutor.Execute)) BattleAudio.AcknowledgeOrder();
        }

        private bool TryRaycastAttackTarget(Ray ray, out Transform target)
        {
            target = null;
            int attackMask = _enemyMask.value | _buildingMask;

            if (attackMask == 0)
                return false;

            int count = RaycastCommandTargets(ray, attackMask);
            float closestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (_commandHits[i].distance >= closestDistance) continue;
                Transform candidate = _commandHits[i].collider.transform;
                if (!IsAttackableTarget(candidate))
                    continue;
                target = candidate;
                closestDistance = _commandHits[i].distance;
            }
            return target != null;
        }

        private bool HasCommandableCombatSelection(bool requireSquad = false)
        {
            for (int i = 0; i < _selections.Count; i++)
            {
                var selection = _selections[i];
                if (selection && selection.TryGetComponent(out UnitCombat combat) && !combat.IsDead &&
                    combat.Team == LocalPlayerContext.LocalTeam && combat.Squad?.Locked != true &&
                    (!requireSquad || combat.Squad != null))
                    return true;
            }
            return false;
        }

        private bool HasDefenseSelection(Transform target = null)
        {
            foreach (var selected in _selections)
                if (selected && selected.TryGetComponent(out DefenseEmplacement defense) &&
                    defense.Team == LocalPlayerContext.LocalTeam && defense.Ready &&
                    (!target || defense.CanOrderTarget(target))) return true;
            return false;
        }

        private bool HasDefensePointSelection(Vector3 point)
        {
            foreach (var selected in _selections)
                if (selected && selected.TryGetComponent(out DefenseEmplacement defense) &&
                    defense.Team == LocalPlayerContext.LocalTeam && defense.CanOrderPoint(point)) return true;
            return false;
        }

        private bool IsAttackableTarget(Transform target)
        {
            var team = LocalPlayerContext.LocalTeam;
            if ((!HasCommandableCombatSelection() && !HasDefenseSelection(target)) ||
                !PlayerCommandExecutor.CanAttackTarget(team, target))
                return false;
            // Нейтральну будівлю піхота займає, техніка може обстріляти її.
            return target.GetComponentInParent<BattlefieldInterior>() is not { } interior ||
                !interior.CanOccupy(team) || !HasCommandableCombatSelection(true);
        }

        /// <summary>
        /// Видає наказ усім вибраним юнітам переміститися до позицій формації у шаховому порядку навколо targetPoint,
        /// прив'язуючи кожен пункт призначення до доступної точки NavMesh перед викликом SetDestination.
        /// </summary>
        private void DispatchMoveCommand(Vector3 targetPoint)
        {
            GameObject[] targets = SnapshotCommandableUnits();
            PlayerCommand command = PlayerCommand.MoveUnits(
                LocalPlayerContext.LocalTeam,
                LocalPlayerContext.LocalPlayerId,
                targets,
                targetPoint);

            if (CommandDispatcher.Dispatch(command, NetworkSessionService.IsOnline ? PlayerCommandExecutor.Execute : ExecuteMoveCommand))
                BattleAudio.AcknowledgeOrder();
        }

        private bool ExecuteMoveCommand(PlayerCommand command)
        {
            Vector3 targetPoint = command.TargetPosition;
            GameObject firstUnit = GetFirstCommandableUnit(command.Targets);
            if (firstUnit == null)
                return false;

            Quaternion rotation = PlayerCommandExecutor.ResolveFormationRotation(firstUnit, targetPoint);
            float formationSpacing = ResolveFormationSpacing(command.Targets);
            bool accepted = false;
            int index = 0;
            _reservedMoveDestinations.Clear();

            for (int i = 0; i < command.Targets.Count; i++)
            {
                GameObject selection = command.Targets[i];
                if (selection == null)
                    continue;

                NavMeshAgent agent = selection.GetComponent<NavMeshAgent>();
                UnitSpawnActivator spawnActivator = selection.GetComponent<UnitSpawnActivator>();

                if (agent == null && spawnActivator == null)
                    continue;

                int formationIndex = index++;
                Vector3 destination = formationIndex == 0
                    ? targetPoint
                    : GetChessFormationPosition(targetPoint, formationIndex, formationSpacing, rotation);

                if (selection.TryGetComponent(out UnitCombat member) && member.Squad != null)
                {
                    accepted |= member.Squad.Move(destination, false);
                    continue;
                }

                if (spawnActivator != null && spawnActivator.IsSpawning)
                {
                    Vector3 queuedDestination = ResolveQueuedSpawnMoveDestination(agent, destination);
                    spawnActivator.QueueMoveAfterSpawn(queuedDestination);
                    ReserveMoveDestination(agent, queuedDestination);
                    EventManager.RaiseUnitMoveCommand(selection, queuedDestination);
                    accepted = true;
                    continue;
                }

                if (agent == null)
                    continue;

                if (!TryResolveNavMeshDestination(agent, destination, out destination))
                    continue;

                if (!agent.SetDestination(destination))
                    continue;

                ReserveMoveDestination(agent, destination);
                EventManager.RaiseUnitMoveCommand(selection, destination);
                accepted = true;
            }

            return accepted;
        }

        /// <summary>
        /// Зондує NavMesh поблизу requestedDestination (із запасним радіусом) та перевіряє досяжність шляху.
        /// Повертається до останнього досяжного кута, коли існує лише частковий шлях.
        /// </summary>
        private bool TryResolveNavMeshDestination(
            NavMeshAgent agent,
            Vector3 requestedDestination,
            out Vector3 resolvedDestination)
        {
            resolvedDestination = requestedDestination;

            if (agent == null || !agent.enabled || !TryEnsureAgentOnNavMesh(agent))
                return false;

            return TryFindReachableMoveDestination(agent, requestedDestination, out resolvedDestination);
        }

        private Vector3 ResolveQueuedSpawnMoveDestination(NavMeshAgent agent, Vector3 requestedDestination)
        {
            if (agent == null)
                return requestedDestination;

            if (TryFindOpenMoveDestination(agent, requestedDestination, out Vector3 destination))
                return destination;

            return requestedDestination;
        }

        private bool TryFindReachableMoveDestination(
            NavMeshAgent agent,
            Vector3 requestedDestination,
            out Vector3 resolvedDestination)
        {
            foreach (Vector3 candidate in GetDestinationCandidates(agent, requestedDestination))
            {
                if (!TrySampleDestination(agent, candidate, _navMeshSampleRadius, out NavMeshHit navHit) &&
                    !TrySampleDestination(agent, candidate, _navMeshFallbackSampleRadius, out navHit))
                {
                    continue;
                }

                float clearanceRadius = ResolveDestinationClearanceRadius(agent);

                if (IsDestinationBlocked(agent, navHit.position, clearanceRadius))
                    continue;

                if (TryCalculateReachableDestination(agent, navHit.position, clearanceRadius, out resolvedDestination))
                    return true;
            }

            resolvedDestination = requestedDestination;
            return false;
        }

        private bool TryFindOpenMoveDestination(
            NavMeshAgent agent,
            Vector3 requestedDestination,
            out Vector3 resolvedDestination)
        {
            foreach (Vector3 candidate in GetDestinationCandidates(agent, requestedDestination))
            {
                if (!TrySampleDestination(agent, candidate, _navMeshSampleRadius, out NavMeshHit navHit) &&
                    !TrySampleDestination(agent, candidate, _navMeshFallbackSampleRadius, out navHit))
                {
                    continue;
                }

                if (IsDestinationBlocked(agent, navHit.position, ResolveDestinationClearanceRadius(agent)))
                    continue;

                resolvedDestination = navHit.position;
                return true;
            }

            resolvedDestination = requestedDestination;
            return false;
        }

        private bool TryCalculateReachableDestination(
            NavMeshAgent agent,
            Vector3 requestedDestination,
            float clearanceRadius,
            out Vector3 resolvedDestination)
        {
            _moveQuery ??= new UnitPathQuery();
            if (!_moveQuery.TryResolve(agent, requestedDestination, out resolvedDestination))
                return false;

            return resolvedDestination == requestedDestination ||
                   !IsDestinationBlocked(agent, resolvedDestination, clearanceRadius);
        }

        private IEnumerable<Vector3> GetDestinationCandidates(NavMeshAgent agent, Vector3 center)
        {
            yield return center;

            int rings = Mathf.Max(1, _destinationSearchRings);
            int candidatesPerRing = Mathf.Max(4, _destinationCandidatesPerRing);
            float spacing = ResolveDestinationSpacing(agent);

            for (int ring = 1; ring <= rings; ring++)
            {
                float radius = spacing * ring;
                float ringOffset = ring % 2 == 0 ? 0f : 0.5f;

                for (int i = 0; i < candidatesPerRing; i++)
                {
                    float angle = ((i + ringOffset) / candidatesPerRing) * Mathf.PI * 2f;
                    yield return center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                }
            }
        }

        private bool IsDestinationBlocked(NavMeshAgent agent, Vector3 destination, float clearanceRadius)
        {
            float reservedDistance = clearanceRadius * 2f;
            float reservedDistanceSqr = reservedDistance * reservedDistance;

            foreach (Vector3 reservedDestination in _reservedMoveDestinations)
            {
                Vector3 offset = destination - reservedDestination;
                offset.y = 0f;

                if (offset.sqrMagnitude <= reservedDistanceSqr)
                    return true;
            }

            if (_destinationBlockerMask.value == 0)
                return UnitDestinationReservations.IsReservedByOther(
                    agent != null ? agent.gameObject : null,
                    destination,
                    clearanceRadius);

            if (UnitDestinationReservations.IsReservedByOther(
                    agent != null ? agent.gameObject : null,
                    destination,
                    clearanceRadius))
            {
                return true;
            }

            int hitCount = Physics.OverlapSphereNonAlloc(
                destination + Vector3.up * 0.5f,
                clearanceRadius,
                _destinationOverlapBuffer,
                _destinationBlockerMask,
                QueryTriggerInteraction.Ignore);

            Transform ownRoot = agent != null ? agent.transform.root : null;

            for (int i = 0; i < hitCount; i++)
            {
                Collider hit = _destinationOverlapBuffer[i];

                if (hit == null || !hit.enabled)
                    continue;

                if (ownRoot != null && hit.transform.root == ownRoot)
                    continue;

                return true;
            }

            return false;
        }

        private void ReserveMoveDestination(NavMeshAgent agent, Vector3 destination)
        {
            if (agent == null)
                return;

            _reservedMoveDestinations.Add(destination);
        }

        private float ResolveFormationSpacing(IReadOnlyList<GameObject> targets)
        {
            float spacing = Mathf.Max(0.1f, _formationSpacing);

            for (int i = 0; i < targets.Count; i++)
            {
                GameObject selection = targets[i];
                if (selection == null)
                    continue;

                NavMeshAgent agent = selection.GetComponent<NavMeshAgent>();

                if (agent == null)
                    continue;

                // Сусідні місця в одному ряду мають пройти сувору перевірку бронювання.
                spacing = Mathf.Max(spacing, 2f * ResolveDestinationClearanceRadius(agent) + .01f);
                if (selection.TryGetComponent(out UnitCombat member) && member.Squad != null)
                    spacing = Mathf.Max(spacing, member.Squad.Data.Spacing * 5);
            }

            return spacing;
        }

        private float ResolveDestinationSpacing(NavMeshAgent agent)
        {
            if (agent == null)
                return Mathf.Max(0.1f, _formationSpacing);

            return Mathf.Max(_formationSpacing, agent.radius * 2f + _destinationClearancePadding);
        }

        private float ResolveDestinationClearanceRadius(NavMeshAgent agent)
        {
            float radius = agent != null ? agent.radius : _formationSpacing * 0.5f;
            return Mathf.Max(0.1f, radius + _destinationClearancePadding);
        }

        /// <summary>Обгортає NavMesh.SamplePosition, обмежений areaMask агента, із затиснутим мінімальним радіусом.</summary>
        private static bool TrySampleDestination(
            NavMeshAgent agent,
            Vector3 destination,
            float radius,
            out NavMeshHit hit)
        {
            return UnitPathQuery.Sample(agent, destination, Mathf.Max(0.05f, radius), out hit);
        }

        /// <summary>Переміщує агента до найближчої точки NavMesh, якщо він якимось чином зійшов з поверхні; повертає false, якщо відновлення не вдалося.</summary>
        private bool TryEnsureAgentOnNavMesh(NavMeshAgent agent)
        {
            if (agent.isOnNavMesh)
                return true;

            if (!UnitPathQuery.Sample(agent, agent.transform.position, _navMeshFallbackSampleRadius, out NavMeshHit hit))
            {
                return false;
            }

            agent.Warp(hit.position);
            return agent.isOnNavMesh;
        }

        /// <summary>Обчислює зміщення формації у шаховому порядку (почергово ліво/право, відступаючі ряди) для юніта з індексом відносно центральної точки переміщення.</summary>
        private static Vector3 GetChessFormationPosition(
            Vector3 center,
            int index,
            float spacing,
            Quaternion rotation)
        {
            int formationIndex = index - 1;
            int row = formationIndex / 2 + 1;
            int side = formationIndex % 2 == 0 ? -1 : 1;
            float x = side * spacing * 0.5f;

            if (row % 2 == 0)
                x += side * spacing * 0.5f;

            float z = -row * spacing;

            return center + rotation * new Vector3(x, 0f, z);
        }

        private static GameObject GetFirstCommandableUnit(IReadOnlyList<GameObject> targets)
        {
            for (int i = 0; i < targets.Count; i++)
            {
                GameObject obj = targets[i];
                if (obj != null &&
                    (obj.GetComponent<NavMeshAgent>() != null ||
                     obj.GetComponent<UnitSpawnActivator>() != null))
                {
                    return obj;
                }
            }

            return null;
        }

        /// <summary>Фіксує склад групи на момент видачі наказу, щоб подальша зміна вибору не змінювала його адресатів.</summary>
        private GameObject[] SnapshotCommandableUnits()
        {
            FillCommandableUnits();
            return _commandTargetBuffer.ToArray();
        }

        private void FillCommandableUnits()
        {
            _commandTargetBuffer.Clear();

            for (int i = 0; i < _selections.Count; i++)
            {
                GameObject selection = _selections[i];

                if (selection == null)
                    continue;

                if (selection.GetComponent<NavMeshAgent>() == null &&
                    selection.GetComponent<UnitSpawnActivator>() == null &&
                    selection.GetComponent<UnitCombat>() == null)
                {
                    continue;
                }

                _commandTargetBuffer.Add(selection);
            }

        }

        private GameObject[] SnapshotAttackSelection()
        {
            FillCommandableUnits();
            foreach (var selected in _selections)
                if (selected && selected.TryGetComponent(out DefenseEmplacement defense) &&
                    defense.Team == LocalPlayerContext.LocalTeam && !_commandTargetBuffer.Contains(selected))
                    _commandTargetBuffer.Add(selected);
            return _commandTargetBuffer.ToArray();
        }

        private void StartSelectionPress()
        {
            if (BuildingPlacementManager.ConsumesWorldClick || !TryCreateMouseRay(out _))
                return;

            _dragStartScreenPoint = BattleTouchInput.Enabled ? BattleTouchInput.StartPosition : Mouse.current.position.ReadValue();
            if (!BattleTouchInput.Enabled && BattleInputGuard.IsOverUi(_dragStartScreenPoint)) return;
            _dragCurrentScreenPoint = _dragStartScreenPoint;
            _hasDragStartGroundPoint = RaycastToGround(out _startPoint);
            _isCtrlSelectionPress = !BattleTouchInput.Enabled && IsCtrlPressed();
            _isSelectionPressActive = true;
        }

        private void CancelSelectionPress()
        {
            _isSelectionPressActive = false;
            _isSelectionDragActive = false;
            HideSelectionVisual();
        }

        /// <summary>Ініціює куб виділення перетягуванням, як тільки переміщення перевищує поріг, потім змінює його розмір для відстеження курсора.</summary>
        private void UpdateSelectionPress()
        {
            _dragCurrentScreenPoint = (BattleTouchInput.Enabled ? BattleTouchInput.Position : Mouse.current.position.ReadValue());

            if (!_isSelectionDragActive)
            {
                float screenThreshold = Mathf.Max(
                    _selectionDragScreenThreshold,
                    _selectionDragThreshold * 16f);
                if (BattleTouchInput.Enabled) screenThreshold = BattleTouchInput.DragThreshold;

                if ((_dragCurrentScreenPoint - _dragStartScreenPoint).sqrMagnitude <
                    screenThreshold * screenThreshold)
                {
                    return;
                }

                BeginSelectionDrag();
            }

            UpdateSelectionVisual(_dragCurrentScreenPoint);
        }

        /// <summary>Спавнить префаб куба — візуальний прямокутник виділення — у початковій позиції перетягування.</summary>
        private void BeginSelectionDrag()
        {
            _isSelectionDragActive = true;
            if (_selectionDragBox != null)
                _selectionDragBox.Show(_dragStartScreenPoint, _dragCurrentScreenPoint);
        }

        /// <summary>Переміщує та масштабує куб виділення так, щоб він охоплював від початкової точки перетягування до поточної позиції курсора.</summary>
        private void UpdateSelectionVisual(Vector2 currentScreenPoint)
        {
            if (_selectionDragBox != null)
                _selectionDragBox.UpdateBox(_dragStartScreenPoint, currentScreenPoint);
        }

        /// <summary>Використовує OverlapBox з межами куба виділення для пошуку юнітів гравця всередині та додає їх до _selections через RaiseUnitSelected.</summary>
        private void HideSelectionVisual()
        {
            if (_selectionDragBox != null)
                _selectionDragBox.Hide();
        }

        private Rect GetDragScreenRect()
        {
            Vector2 min = Vector2.Min(_dragStartScreenPoint, _dragCurrentScreenPoint);
            Vector2 max = Vector2.Max(_dragStartScreenPoint, _dragCurrentScreenPoint);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private bool TryBuildDragWorldBroadphase(Rect screenRect, out Vector3 center, out Vector3 halfExtents)
        {
            _dragGroundCornerBuffer.Clear();

            TryAddGroundPoint(new Vector2(screenRect.xMin, screenRect.yMin));
            TryAddGroundPoint(new Vector2(screenRect.xMin, screenRect.yMax));
            TryAddGroundPoint(new Vector2(screenRect.xMax, screenRect.yMin));
            TryAddGroundPoint(new Vector2(screenRect.xMax, screenRect.yMax));

            if (_dragGroundCornerBuffer.Count == 0)
            {
                center = Vector3.zero;
                halfExtents = Vector3.zero;
                return false;
            }

            Vector3 min = _dragGroundCornerBuffer[0];
            Vector3 max = _dragGroundCornerBuffer[0];

            for (int i = 1; i < _dragGroundCornerBuffer.Count; i++)
            {
                min = Vector3.Min(min, _dragGroundCornerBuffer[i]);
                max = Vector3.Max(max, _dragGroundCornerBuffer[i]);
            }

            center = (min + max) * 0.5f;
            center.y = 8f;
            halfExtents = new Vector3(
                Mathf.Max(0.5f, (max.x - min.x) * 0.5f + 1f),
                40f,
                Mathf.Max(0.5f, (max.z - min.z) * 0.5f + 1f));
            return true;
        }

        private void TryAddGroundPoint(Vector2 screenPoint)
        {
            if (TryScreenPointToGround(screenPoint, out Vector3 point))
                _dragGroundCornerBuffer.Add(point);
        }

        private bool TryScreenPointToGround(Vector2 screenPoint, out Vector3 point)
        {
            point = Vector3.zero;

            if (_camera == null)
                _camera = GetComponent<UnityEngine.Camera>();

            if (_camera == null)
                return false;

            Ray ray = _camera.ScreenPointToRay(screenPoint);

            if (Physics.Raycast(ray, out RaycastHit hit, 1000f, _cubeMask))
            {
                point = hit.point;
                return true;
            }

            // Кути рамки за межею карти також потрібні для пошуку кандидатів.
            // Остаточний відбір виконується за екранними координатами колайдерів.
            if (!new Plane(Vector3.up, 0f).Raycast(ray, out float distance) || distance > 1000f)
                return false;
            point = ray.GetPoint(distance);
            return true;
        }

        private void EndSelection()
        {
            if (!_isSelectionPressActive)
                return;

            _isSelectionPressActive = false;

            if (!_isSelectionDragActive)
            {
                if (HandleClickSelection())
                    _lastHandledLeftReleaseFrame = Time.frameCount;

                return;
            }

            _dragCurrentScreenPoint = (BattleTouchInput.Enabled ? BattleTouchInput.Position : Mouse.current.position.ReadValue());
            ApplyScreenDragSelection(GetDragScreenRect());
            HideSelectionVisual();
            _isSelectionDragActive = false;
            _lastHandledLeftReleaseFrame = Time.frameCount;
        }

        /// <summary>Викидає RaiseUnitDeselected для кожного вибраного юніта та очищає список виділення.</summary>
        private void DeselectAll(bool publish = true)
        {
            foreach (GameObject selection in _selections)
            {
                if (selection == null)
                    continue;

                if (IsBuildingSelection(selection))
                    EventManager.RaiseBuildingDeselected(selection);
                else if (IsUnitSelection(selection))
                    EventManager.RaiseUnitDeselected(selection);
            }

            _selections.Clear();

            if (publish)
                PublishSelectionChanged();
        }

        private bool TryAddSelection(GameObject selection, bool publish = true)
        {
            if (!TryResolveSelectionRoot(selection, out GameObject root, out SelectionKind kind) ||
                _selections.Contains(root))
            {
                return false;
            }

            _selections.Add(root);

            if (kind == SelectionKind.Building)
            {
                EnsureBuildingSelectionState(root);
                EventManager.RaiseBuildingSelected(root);
            }
            else
            {
                EventManager.RaiseUnitSelected(root);
            }

            if (publish)
                PublishSelectionChanged();

            return true;
        }

        private bool TryRemoveSelection(GameObject selection, bool publish = true)
        {
            if (!TryResolveSelectionRoot(selection, out GameObject root, out SelectionKind kind))
                return false;

            if (!_selections.Remove(root))
                return false;

            if (kind == SelectionKind.Building)
                EventManager.RaiseBuildingDeselected(root);
            else if (kind == SelectionKind.Unit)
                EventManager.RaiseUnitDeselected(root);

            if (publish)
                PublishSelectionChanged();

            return true;
        }

        private bool TryToggleSelection(GameObject selection)
        {
            if (!TryResolveSelectionRoot(selection, out GameObject root, out _))
                return false;

            return _selections.Contains(root)
                ? TryRemoveSelection(root)
                : TryAddSelection(root);
        }

        private void RemoveDeadSelections()
        {
            for (int i = _selections.Count - 1; i >= 0; i--)
            {
                if (_selections[i] == null)
                    _selections.RemoveAt(i);
            }
        }

        private bool HandleClickSelection()
        {
            if (!TryCreateMouseRay(out Ray ray))
                return false;

            if (TryFindClickedUnit(ray, out GameObject unit))
            {
                DeselectAll(false);
                TryAddSelection(unit, false);
                PublishSelectionChanged();
                return true;
            }

            if (TryFindClickedBuilding(ray, out GameObject building))
            {
                if (BattleTouchInput.Enabled && _selections.Contains(building) &&
                    building.TryGetComponent(out DefenseEmplacement _))
                {
                    DispatchOrder(PlayerCommandType.Hold);
                    return true;
                }
                if (_isCtrlSelectionPress)
                {
                    TryToggleSelection(building);
                    return true;
                }

                DeselectAll(false);
                TryAddSelection(building, false);
                PublishSelectionChanged();
                return true;
            }

            if (BattleTouchInput.Enabled && (HasCommandableCombatSelection() || HasDefenseSelection()) && !TappedFriendlyFlag(ray))
            {
                ControlUnits();
                return true;
            }

            if (!_isCtrlSelectionPress)
                DeselectAll();

            return false;
        }

        private bool TappedFriendlyFlag(Ray ray)
        {
            // Тригер охоплює всю зону. З виділеним загоном відкриваємо панель лише біля прапора.
            if (!Physics.Raycast(ray, out var hit, 1000f, _outpostZoneMask, QueryTriggerInteraction.Collide) ||
                hit.collider.GetComponentInParent<OutpostCaptureZone>() is not { } zone ||
                !zone.Point || zone.Point.Owner != LocalPlayerContext.LocalTeam) return false;
            Vector2 flag = _camera.WorldToScreenPoint(zone.Flag);
            float radius = BattleTouchInput.DragThreshold * 2f;
            return (BattleTouchInput.Position - flag).sqrMagnitude <= radius * radius &&
                !TryRaycastAttackTarget(ray, out _);
        }

        private bool TryFindClickedUnit(Ray ray, out GameObject unit)
        {
            unit = null;
            int unitMask = LayerMask.GetMask("PlayerUnit");

            if (unitMask == 0 || !Physics.Raycast(ray, out RaycastHit hit, 1000f, unitMask))
                return false;

            return TryResolveUnitRoot(hit.collider, out unit);
        }

        private bool TryFindClickedBuilding(Ray ray, out GameObject building)
        {
            building = null;
            int buildingMask = LayerMask.GetMask("Building");

            if (buildingMask == 0 ||
                !Physics.Raycast(ray, out RaycastHit hit, 1000f, buildingMask, QueryTriggerInteraction.Collide))
            {
                return false;
            }

            return TryResolveBuildingRoot(hit.collider, out building);
        }

        private void CollectDragSelection(Collider[] hits)
        {
            CollectDragSelection(hits, default, false);
        }

        private void CollectDragSelection(Collider[] hits, Rect screenRect, bool useScreenRect)
        {
            _dragUnitBuffer.Clear();
            _dragBuildingBuffer.Clear();

            for (int i = 0; i < hits.Length; i++)
            {
                Collider hit = hits[i];
                if (hit == null)
                    continue;

                if (useScreenRect && !IsColliderInsideScreenRect(hit, screenRect))
                    continue;

                if (TryResolveUnitRoot(hit, out GameObject unit))
                {
                    AddUnique(_dragUnitBuffer, unit);
                    continue;
                }

                if (TryResolveBuildingRoot(hit, out GameObject building))
                    AddUnique(_dragBuildingBuffer, building);
            }
        }

        private void ApplyDragSelection(Collider[] hits)
        {
            DeselectAll(false);
            CollectDragSelection(hits);

            List<GameObject> selectedBuffer = _dragUnitBuffer.Count > 0
                ? _dragUnitBuffer
                : _dragBuildingBuffer;

            for (int i = 0; i < selectedBuffer.Count; i++)
                TryAddSelection(selectedBuffer[i], false);

            PublishSelectionChanged();
        }

        private void ApplyScreenDragSelection(Rect screenRect)
        {
            DeselectAll(false);

            if (!TryBuildDragWorldBroadphase(screenRect, out Vector3 center, out Vector3 halfExtents))
            {
                PublishSelectionChanged();
                return;
            }

            Collider[] hits = Physics.OverlapBox(
                center,
                halfExtents,
                Quaternion.identity,
                GetSelectableLayerMask(),
                QueryTriggerInteraction.Collide);

            CollectDragSelection(hits, screenRect, true);

            List<GameObject> selectedBuffer = _dragUnitBuffer.Count > 0
                ? _dragUnitBuffer
                : _dragBuildingBuffer;

            for (int i = 0; i < selectedBuffer.Count; i++)
                TryAddSelection(selectedBuffer[i], false);

            PublishSelectionChanged();
        }

        private bool IsColliderInsideScreenRect(Collider hit, Rect screenRect)
        {
            if (_camera == null)
                _camera = GetComponent<UnityEngine.Camera>();

            if (_camera == null || hit == null)
                return false;

            Bounds bounds = hit.bounds;
            Vector3 min = bounds.min;
            Vector3 max = bounds.max;

            return IsWorldPointInsideScreenRect(bounds.center, screenRect) ||
                   IsWorldPointInsideScreenRect(new Vector3(min.x, min.y, min.z), screenRect) ||
                   IsWorldPointInsideScreenRect(new Vector3(min.x, min.y, max.z), screenRect) ||
                   IsWorldPointInsideScreenRect(new Vector3(min.x, max.y, min.z), screenRect) ||
                   IsWorldPointInsideScreenRect(new Vector3(min.x, max.y, max.z), screenRect) ||
                   IsWorldPointInsideScreenRect(new Vector3(max.x, min.y, min.z), screenRect) ||
                   IsWorldPointInsideScreenRect(new Vector3(max.x, min.y, max.z), screenRect) ||
                   IsWorldPointInsideScreenRect(new Vector3(max.x, max.y, min.z), screenRect) ||
                   IsWorldPointInsideScreenRect(new Vector3(max.x, max.y, max.z), screenRect);
        }

        private bool IsWorldPointInsideScreenRect(Vector3 worldPoint, Rect screenRect)
        {
            Vector3 screenPoint = _camera.WorldToScreenPoint(worldPoint);
            return screenPoint.z > 0f && screenRect.Contains((Vector2)screenPoint);
        }

        private static void AddUnique(List<GameObject> target, GameObject value)
        {
            if (value != null && !target.Contains(value))
                target.Add(value);
        }

        private int GetSelectableLayerMask()
        {
            return _selectedLayerMask.value |
                   LayerMask.GetMask("PlayerUnit") |
                   LayerMask.GetMask("Building");
        }

        private static bool TryResolveSelectionRoot(
            GameObject selection,
            out GameObject root,
            out SelectionKind kind)
        {
            root = null;
            kind = SelectionKind.None;

            if (selection == null || selection.CompareTag("Enemy"))
                return false;

            if (TryResolveUnitRoot(selection, out root))
            {
                kind = SelectionKind.Unit;
                return true;
            }

            if (TryResolveBuildingRoot(selection, out root))
            {
                kind = SelectionKind.Building;
                return true;
            }

            return false;
        }

        private static bool TryResolveUnitRoot(Collider collider, out GameObject unit)
        {
            unit = null;

            if (collider == null)
                return false;

            return TryResolveUnitRoot(collider.gameObject, out unit);
        }

        private static bool TryResolveUnitRoot(GameObject selection, out GameObject unit)
        {
            unit = null;

            if (selection == null || selection.CompareTag("Enemy"))
                return false;

            if (selection.GetComponentInParent<BuildingProduction>() != null ||
                selection.GetComponentInParent<ConstructionCenter>() != null ||
                selection.GetComponentInParent<Outpost>() != null)
            {
                return false;
            }

            NavMeshAgent agent = selection.GetComponentInParent<NavMeshAgent>();
            UnitCombat combat = selection.GetComponentInParent<UnitCombat>();
            UnitSelectionState state = selection.GetComponentInParent<UnitSelectionState>();
            GameObject candidate =
                agent != null ? agent.gameObject :
                combat != null ? combat.gameObject :
                state != null ? state.gameObject :
                selection.layer == LayerMask.NameToLayer("PlayerUnit") ? selection : null;

            if (candidate == null || !BelongsToPlayer(candidate))
                return false;

            unit = SquadController.Root(candidate);
            return unit != null;
        }

        private static bool TryResolveBuildingRoot(Collider collider, out GameObject building)
        {
            building = null;

            if (collider == null)
                return false;

            return TryResolveBuildingRoot(collider.gameObject, out building);
        }

        private static bool TryResolveBuildingRoot(GameObject selection, out GameObject building)
        {
            building = null;

            if (selection == null || selection.GetComponentInParent<Outpost>() != null)
                return false;

            var support = selection.GetComponentInParent<SupportCenter>();
            if (support && support.Ready(LocalPlayerContext.LocalTeam))
            {
                building = support.gameObject;
                return true;
            }

            BuildingProduction factory = selection.GetComponentInParent<BuildingProduction>();
            if (factory != null)
            {
                if (BuildingConstructionState.IsConstructing(factory) ||
                    !BelongsToPlayer(factory.gameObject))
                {
                    return false;
                }

                building = factory.gameObject;
                return true;
            }

            ConstructionCenter constructionCenter = selection.GetComponentInParent<ConstructionCenter>();
            if (constructionCenter != null)
            {
                if (BuildingConstructionState.IsConstructing(constructionCenter) ||
                    !BelongsToPlayer(constructionCenter.gameObject))
                {
                    return false;
                }

                building = constructionCenter.gameObject;
                return true;
            }

            var defensive = selection.GetComponentInParent<BuildingHealth>();
            if (defensive && !defensive.IsDead && !BuildingConstructionState.IsConstructing(defensive) &&
                BelongsToPlayer(defensive.gameObject) &&
                (defensive.GetComponent<DefenseEmplacement>() || defensive.GetComponent<BattlefieldInterior>()))
            {
                building = defensive.gameObject;
                return true;
            }
            return false;
        }

        private static bool IsUnitSelection(GameObject selection)
        {
            return TryResolveUnitRoot(selection, out _);
        }

        private static bool IsBuildingSelection(GameObject selection)
        {
            return TryResolveBuildingRoot(selection, out _);
        }

        private static bool BelongsToPlayer(GameObject selection)
        {
            ConstructionCenter constructionCenter =
                selection != null ? selection.GetComponentInParent<ConstructionCenter>() : null;
            if (constructionCenter != null)
                return constructionCenter.BelongsToTeam(LocalPlayerContext.LocalTeam);

            TeamComponent team = selection != null ? selection.GetComponentInParent<TeamComponent>() : null;
            return team == null || LocalPlayerContext.IsLocalTeam(team.Team);
        }

        private static void EnsureBuildingSelectionState(GameObject building)
        {
            if (building != null && building.GetComponent<BuildingSelectionState>() == null)
                building.AddComponent<BuildingSelectionState>();
        }

        private void PublishSelectionChanged()
        {
            RemoveDeadSelections();
            PublishSelectionContext();
            EventManager.RaiseSelectionChanged(_selections);
        }

        private void RemoveDestroyedSelection(GameObject destroyed)
        {
            if (destroyed == null || _selections == null || !_selections.Remove(destroyed))
                return;

            var successor = SquadController.Root(destroyed);
            if (successor && successor != destroyed) TryAddSelection(successor, false);

            PublishSelectionChanged();
        }

        private void PublishSelectionContext()
        {
            BuildingProduction factory = GetFirstSelectedFactory();
            if (factory != null)
            {
                SelectionManager.SetSelectedFactory(factory);
                EventManager.RaiseFactorySelected(factory);
                EventManager.RaiseOpenPanel(PanelType.Factory);
                return;
            }

            ConstructionCenter constructionCenter = GetFirstSelectedConstructionCenter();
            if (constructionCenter != null && GetSelectedUnitCountInternal() == 0)
            {
                SelectionManager.SetSelectedFactory(null);
                EventManager.RaiseConstructionCenterSelected(constructionCenter);
                EventManager.RaiseOpenPanel(PanelType.Construction);
                return;
            }

            SelectionManager.SetSelectedFactory(null);
            EventManager.RaiseConstructionClosed();
            EventManager.RaiseOpenPanel(PanelType.MainMenu);
        }

        private BuildingProduction GetFirstSelectedFactory()
        {
            for (int i = 0; i < _selections.Count; i++)
            {
                GameObject selection = _selections[i];
                if (selection == null)
                    continue;

                BuildingProduction factory = selection.GetComponent<BuildingProduction>();
                if (factory != null && !BuildingConstructionState.IsConstructing(factory))
                    return factory;
            }

            return null;
        }

        private ConstructionCenter GetFirstSelectedConstructionCenter()
        {
            for (int i = 0; i < _selections.Count; i++)
            {
                GameObject selection = _selections[i];
                if (selection == null)
                    continue;

                ConstructionCenter constructionCenter = selection.GetComponent<ConstructionCenter>();
                if (constructionCenter != null &&
                    !BuildingConstructionState.IsConstructing(constructionCenter) &&
                    constructionCenter.BelongsToTeam(LocalPlayerContext.LocalTeam))
                {
                    return constructionCenter;
                }
            }

            return null;
        }

        private int GetSelectedUnitCountInternal()
        {
            int count = 0;

            for (int i = 0; i < _selections.Count; i++)
            {
                if (IsUnitSelection(_selections[i]))
                    count++;
            }

            return count;
        }

        /// <summary>Кидає промінь із камери через курсор миші до маски шару землі/куба; повертає точку попадання.</summary>
        private bool RaycastToGround(out Vector3 point)
        {
            point = Vector3.zero;

            if (!TryCreateMouseRay(out Ray ray))
                return false;

            if (!Physics.Raycast(ray, out RaycastHit hit, 1000f, _cubeMask))
                return false;

            point = hit.point;
            return true;
        }

        /// <summary>Створює промінь у світовому просторі з камери через поточну позицію миші; повертає false, якщо камера недоступна.</summary>
        private bool TryCreateMouseRay(out Ray ray)
        {
            if (_camera == null)
                _camera = GetComponent<UnityEngine.Camera>();

            if (_camera == null || (!BattleTouchInput.Enabled && Mouse.current == null))
            {
                ray = default;
                return false;
            }

            ray = _camera.ScreenPointToRay((BattleTouchInput.Enabled ? BattleTouchInput.Position : Mouse.current.position.ReadValue()));
            return true;
        }

        private static bool IsCtrlPressed()
        {
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard.ctrlKey.isPressed && !BattleInputGuard.KeyboardCaptured;
        }
    }
}
