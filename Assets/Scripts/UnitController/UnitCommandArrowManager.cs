using System.Collections.Generic;
using Strategy.Buildings;
using Strategy.Core;
using Strategy.Maps;
using Strategy.Presentation;
using UnityEngine;
using UnityEngine.AI;

namespace Strategy.Units
{
    /// <summary>Керування візуальними маршрутами виділених юнітів без впливу на їх навігацію.</summary>
    public class UnitCommandArrowManager : MonoBehaviour
    {
        [Header("Line Settings")]
        [SerializeField] private Material _moveLineMaterial;
        [SerializeField] private Material _attackLineMaterial;

        [Header("Visual Settings")]
        [SerializeField, Min(0f)] private float _arrivalDistancePadding = .35f;
        [SerializeField, Min(0f)] private float _arrivalVelocityThreshold = .2f;
        [SerializeField] private float _lineWidth = .15f;
        [SerializeField] private float _heightOffset = .08f;

        private static readonly Color MoveColor = new(.18f, .95f, .72f, .94f);
        private static readonly Color AttackColor = new(1f, .31f, .19f, .95f);
        private readonly Dictionary<GameObject, CommandVisual> _commands = new();
        private readonly List<GameObject> _units = new();
        private int _pathReadFrame = -1, _pathReads;
        private const int PathReadsPerFrame = 8;

        // Масиви проєкції виділяються лише для активної лінії. Не зберігаємо їх для невиділеної армії.
        private sealed class RouteVisual
        {
            public LineRenderer Line;
            public NavMeshAgent Agent;
            public readonly Vector3[] Corners = new Vector3[64];
            public readonly Vector3[] Points = new Vector3[128];
            public float NextProjection, NextPathRead;
            public int CornerCount;
            public bool HasPathCache;
            public Vector3 PathDestination, SteeringTarget;
            public NavMeshPathStatus PathStatus;
        }

        private sealed class CommandVisual
        {
            public bool IsAttack, ExplicitAttack;
            public Transform AttackTarget;
            public Vector3 Destination;
            public RouteVisual Route;
        }

        private void OnEnable()
        {
            EventManager.OnUnitMoveCommand += ShowMoveLine;
            EventManager.OnUnitAttackTargetChanged += ShowAttackLine;
            EventManager.OnUnitSelected += ShowLastCommandForUnit;
            EventManager.OnUnitDeselected += HideLineOnly;
            EventManager.OnUnitDestroyed += ClearUnit;
        }

        private void OnDisable()
        {
            EventManager.OnUnitMoveCommand -= ShowMoveLine;
            EventManager.OnUnitAttackTargetChanged -= ShowAttackLine;
            EventManager.OnUnitSelected -= ShowLastCommandForUnit;
            EventManager.OnUnitDeselected -= HideLineOnly;
            EventManager.OnUnitDestroyed -= ClearUnit;
            foreach (var command in _commands.Values) HideRoute(command);
            _commands.Clear();
        }

        private void Update()
        {
            _units.Clear();
            foreach (var unit in _commands.Keys) _units.Add(unit);
            foreach (var unit in _units)
            {
                if (!_commands.TryGetValue(unit, out var command)) continue;
                if (!IsLocalActor(unit) || (!command.IsAttack && HasMoveCommandArrived(unit, command.Destination)) ||
                    (command.IsAttack && !command.AttackTarget))
                {
                    ClearUnit(unit);
                    continue;
                }

                if (!IsUnitSelected(unit)) { HideRoute(command); continue; }
                if (command.IsAttack && !IsCurrentCommandValid(unit, command)) { ClearUnit(unit); continue; }
                ShowRoute(unit, command, false);
            }
        }

        private CommandVisual CommandFor(GameObject unit)
        {
            if (!_commands.TryGetValue(unit, out var command))
            {
                command = new CommandVisual();
                _commands.Add(unit, command);
            }
            return command;
        }

        private void ShowMoveLine(GameObject unit, Vector3 targetPosition)
        {
            if (!IsLocalActor(unit)) return;
            var command = CommandFor(unit);
            command.IsAttack = false;
            command.ExplicitAttack = false;
            command.AttackTarget = null;
            command.Destination = targetPosition;
            if (IsUnitSelected(unit)) ShowRoute(unit, command, true);
        }

        private void ShowAttackLine(GameObject unit, Transform target)
        {
            if (!IsLocalActor(unit)) return;
            // Автоматичний постріл не замінює явний наказ гравця.
            bool explicitAttack = !unit.TryGetComponent(out UnitCombat combat) ||
                target == combat.ManualAttackTarget;
            if (target && !explicitAttack && _commands.TryGetValue(unit, out var current) &&
                (!current.IsAttack || current.ExplicitAttack)) return;
            // Null означає скасування наказу, а не збереження попередньої червоної лінії.
            if (!CanShowAttackTarget(unit, target))
            {
                ClearUnit(unit);
                return;
            }
            var command = CommandFor(unit);
            command.IsAttack = true;
            command.ExplicitAttack = explicitAttack;
            command.AttackTarget = target;
            if (IsUnitSelected(unit)) ShowRoute(unit, command, true);
        }

        private void ShowLastCommandForUnit(GameObject unit)
        {
            if (!unit || !_commands.TryGetValue(unit, out var command)) return;
            if (!IsCurrentCommandValid(unit, command)) { ClearUnit(unit); return; }
            ShowRoute(unit, command, true);
        }

        private static bool CanShowAttackTarget(GameObject unit, Transform target)
        {
            if (!target || !target.gameObject.activeInHierarchy ||
                target.GetComponentInParent<UnitCombat>() is { IsDead: true }) return false;

            // Для прихованого від гравця ворога лінію не показуємо навіть при живому Transform.
            if (!FogOfWar.CanSee(LocalPlayerContext.LocalTeam, target.position)) return false;
            if (unit.TryGetComponent(out UnitCombat combat))
                return PlayerCommandExecutor.CanAttackTarget(combat.Team, target);
            return true;
        }

        private bool IsCurrentCommandValid(GameObject unit, CommandVisual command)
        {
            if (!command.IsAttack) return !HasMoveCommandArrived(unit, command.Destination);
            if (!CanShowAttackTarget(unit, command.AttackTarget)) return false;
            if (command.ExplicitAttack && unit.TryGetComponent(out UnitCombat combat))
                return combat.ManualAttackTarget == command.AttackTarget;
            return true;
        }

        private RouteVisual CreateRoute(GameObject unit)
        {
            var obj = new GameObject($"CommandLine_{unit.name}") { layer = LayerMask.NameToLayer("Ignore Raycast") };
            obj.transform.SetParent(RuntimeObjectContainer.Get("Command Lines"), false);
            obj.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var line = obj.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.widthMultiplier = _lineWidth;
            line.numCapVertices = 2;
            line.numCornerVertices = 3;
            return new RouteVisual { Line = line, Agent = unit.GetComponent<NavMeshAgent>() };
        }

        private void ShowRoute(GameObject unit, CommandVisual command, bool force)
        {
            if (command.Route == null || !command.Route.Line)
            {
                command.Route = CreateRoute(unit);
                force = true;
            }
            var route = command.Route;
            var line = route.Line;
            if (force)
            {
                if (TacticalMarkerProjection.Material)
                    TacticalMarkerProjection.Configure(line, command.IsAttack ? AttackColor : MoveColor, true);
                else line.sharedMaterial = command.IsAttack ? _attackLineMaterial : _moveLineMaterial;
            }
            float now = Time.unscaledTime;
            if (!force && now < route.NextProjection) return;
            int cornerCount = command.IsAttack ? 0 : ReadRouteCorners(route, unit.transform.position, now, force);
            Vector3 target = command.IsAttack ? command.AttackTarget.position : command.Destination;
            float lift = Mathf.Clamp(_heightOffset, .04f, .12f);
            if (!FullyVisibleRoute(unit.transform.position, target, route.Corners, cornerCount))
            {
                // Справжній шлях чи висоти під туманом можуть розкрити приховані перешкоди.
                // Лишаємо тільки прямий напрямок до вибраної точки, без зчитування рельєфу.
                Vector3 start = unit.transform.position;
                if (!FogOfWar.CanSee(LocalPlayerContext.LocalTeam, target)) target.y = start.y;
                DrawDirect(line, start, target, lift);
                route.NextProjection = now + .2f;
                return;
            }
            int count = TacticalMarkerProjection.FillPath(unit.transform.position, target, route.Corners,
                cornerCount, route.Points, lift);
            if (count == 0)
            {
                // Бюджет вичерпано: жодних додаткових променів навіть при примусовому оновленні.
                // Новий наказ одразу отримує простий індикатор, а рельєф уточнюється згодом.
                if (force || line.positionCount == 0)
                {
                    DrawDirect(line, unit.transform.position, target, lift);
                }
                route.NextProjection = 0f;
                return;
            }
            route.NextProjection = now + (line.isVisible ? .13f : .35f);
            line.positionCount = count;
            for (int i = 0; i < count; i++) line.SetPosition(i, route.Points[i]);
        }

        private static void DrawDirect(LineRenderer line, Vector3 start, Vector3 end, float lift)
        {
            line.positionCount = 2;
            line.SetPosition(0, start + Vector3.up * lift);
            line.SetPosition(1, end + Vector3.up * lift);
        }

        private static bool FullyVisibleRoute(Vector3 start, Vector3 destination, Vector3[] corners, int count)
        {
            if (!FogOfWar.Active) return true;
            var team = LocalPlayerContext.LocalTeam;
            if (!FogOfWar.CanSee(team, start) || !FogOfWar.CanSee(team, destination)) return false;
            Vector3 from = start;
            int segments = count > 0 ? count : 1;
            for (int segment = 0; segment < segments; segment++)
            {
                Vector3 to = count > 0 ? corners[segment] : destination;
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to)));
                for (int i = 1; i <= steps; i++)
                    if (!FogOfWar.CanSee(team, Vector3.Lerp(from, to, (float)i / steps))) return false;
                from = to;
            }
            return true;
        }

        private int ReadRouteCorners(RouteVisual route, Vector3 start, float now, bool force)
        {
            var agent = route.Agent;
            if (!agent || !agent.enabled || !agent.isOnNavMesh || !agent.hasPath || agent.pathPending)
            {
                route.HasPathCache = false;
                route.CornerCount = 0;
                return 0;
            }

            // NavMeshAgent.path створює копію. Зчитуємо її лише при зміні мети, кута або
            // періодично для змін NavMesh; між цими перевірками використовуємо буфер кутів.
            Vector3 destination = agent.destination;
            Vector3 steering = agent.steeringTarget;
            var status = agent.pathStatus;
            bool unchanged = route.HasPathCache && !agent.isPathStale && status == route.PathStatus &&
                (destination - route.PathDestination).sqrMagnitude < .01f &&
                (steering - route.SteeringTarget).sqrMagnitude < .04f;
            if (!force && unchanged && now < route.NextPathRead) return route.CornerCount;
            if (_pathReadFrame != Time.frameCount) { _pathReadFrame = Time.frameCount; _pathReads = 0; }
            if (_pathReads >= PathReadsPerFrame) return unchanged ? route.CornerCount : 0;
            _pathReads++;

            var path = agent.path;
            int count = path.GetCornersNonAlloc(route.Corners);
            if (count >= route.Corners.Length) count = 0;
            // Перший кут зазвичай є поточною позицією агента; її не кешуємо,
            // щоб рухомий початок пунктиру не тягнувся назад у стару точку.
            if (count > 1 && (route.Corners[0] - start).sqrMagnitude < 1f)
            {
                System.Array.Copy(route.Corners, 1, route.Corners, 0, --count);
            }

            route.HasPathCache = true;
            route.CornerCount = count;
            route.PathDestination = destination;
            route.SteeringTarget = steering;
            route.PathStatus = status;
            route.NextPathRead = now + .75f;
            return count;
        }

        private bool HasMoveCommandArrived(GameObject unit, Vector3 targetPosition)
        {
            var agent = unit.GetComponent<NavMeshAgent>();
            if (agent == null || !agent.enabled || !agent.isOnNavMesh || agent.pathPending)
                return false;
            float arrivalDistance = Mathf.Max(.05f, agent.stoppingDistance + _arrivalDistancePadding);
            Vector3 offset = targetPosition - unit.transform.position;
            offset.y = 0f;
            if (offset.sqrMagnitude <= arrivalDistance * arrivalDistance) return true;
            if (!agent.hasPath) return false;
            Vector3 velocity = agent.velocity;
            velocity.y = 0f;
            return agent.remainingDistance <= arrivalDistance &&
                velocity.sqrMagnitude <= _arrivalVelocityThreshold * _arrivalVelocityThreshold;
        }

        private static bool IsLocalActor(GameObject unit) => unit &&
            (!unit.TryGetComponent(out UnitCombat combat) || LocalPlayerContext.IsLocalTeam(combat.Team));

        private static bool IsUnitSelected(GameObject unit) =>
            unit && unit.TryGetComponent(out UnitSelectionState state) && state.IsSelected;

        private void HideLineOnly(GameObject unit)
        {
            if (!ReferenceEquals(unit, null) && _commands.TryGetValue(unit, out var command))
                HideRoute(command);
        }

        private static void HideRoute(CommandVisual command)
        {
            if (command.Route?.Line)
            {
                command.Route.Line.gameObject.SetActive(false);
                Destroy(command.Route.Line.gameObject);
            }
            command.Route = null;
        }

        private void ClearUnit(GameObject unit)
        {
            if (ReferenceEquals(unit, null)) return;
            if (_commands.Remove(unit, out var command)) HideRoute(command);
        }
    }
}
