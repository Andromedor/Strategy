using System.Collections.Generic;
using Strategy.Buildings;
using Strategy.Data;
using Strategy.Maps;
using Strategy.Units;
using UnityEngine;
using UnityEngine.AI;

namespace Strategy.Core
{
    public static class PlayerCommandExecutor
    {
        private static readonly List<GameObject> CommandUnits = new();
        private static readonly List<BuildingProduction> CommandFactories = new();

        public static bool Execute(PlayerCommand command)
        {
            return command.Type switch
            {
                PlayerCommandType.BuildStructure => Object.FindAnyObjectByType<BuildingPlacementManager>(FindObjectsInactive.Include)?.ExecuteOnlineBuild(command) ?? false,
                PlayerCommandType.Research => ExecuteResearch(command),
                PlayerCommandType.Retreat or PlayerCommandType.Reinforce or
                PlayerCommandType.Rearm or PlayerCommandType.Capture or PlayerCommandType.Stance => ExecuteSquadOrder(command),
                PlayerCommandType.AttackMove or PlayerCommandType.MoveUnits => ExecuteMoveUnits(command),
                PlayerCommandType.AttackTarget => ExecuteAttackTarget(command),
                PlayerCommandType.Hold => ExecuteSquadOrder(command) | ExecuteDefenseOrder(command),
                PlayerCommandType.DefenseAttackPoint => ExecuteDefenseOrder(command),
                PlayerCommandType.Repair => ExecuteRepair(command),
                PlayerCommandType.ProduceUnit => ExecuteProduceUnit(command, out _),
                PlayerCommandType.UpgradeOutpost => ExecuteUpgradeOutpost(command),
                _ => false
            };
        }

        public static bool ExecuteMoveUnits(PlayerCommand command)
        {
            BuildCommandUnits(command);

            if (CommandUnits.Count == 0)
                return false;

            Vector3 anchor = command.TargetPosition;
            Quaternion rotation = ResolveFormationRotation(CommandUnits[0], anchor);
            float spacing = ResolveFormationSpacing(CommandUnits);
            bool accepted = false;
            int fallbackSlot = CommandUnits.Count;

            for (int i = 0; i < CommandUnits.Count; i++)
            {
                GameObject unit = CommandUnits[i];
                if (unit == null)
                    continue;

                Vector3 destination = i == 0
                    ? anchor
                    : anchor + rotation * ResolveFormationOffset(i, spacing);

                UnitSpawnActivator spawnActivator = unit.GetComponent<UnitSpawnActivator>();
                NavMeshAgent agent = unit.GetComponent<NavMeshAgent>();

                if (TrySampleNavMesh(destination, agent, out Vector3 sampledDestination))
                    destination = sampledDestination;

                if (unit.TryGetComponent(out UnitCombat member) && member.UnitData && !member.UnitData.IsInfantry)
                {
                    if (BattlefieldInterior.FindAt(anchor)) continue;
                    // Опорна точка наказу може лежати зовні, а задній ряд строю потрапляти в будинок.
                    for (int attempt = 0; attempt < 8 && BattlefieldInterior.FindAt(destination); attempt++)
                    {
                        var next = anchor + rotation * ResolveFormationOffset(fallbackSlot++, spacing);
                        if (TrySampleNavMesh(next, agent, out var alternate)) destination = alternate;
                    }
                    if (BattlefieldInterior.FindAt(destination)) continue;
                }
                if (member != null && member.Squad != null)
                {
                    accepted |= member.Squad.Move(destination, command.Type == PlayerCommandType.AttackMove);
                    continue;
                }

                if (spawnActivator != null && spawnActivator.IsSpawning)
                {
                    spawnActivator.QueueMoveAfterSpawn(destination);
                }
                else if (agent == null || !agent.enabled || !agent.isOnNavMesh || !agent.SetDestination(destination))
                {
                    continue;
                }

                accepted = true;
                EventManager.RaiseUnitMoveCommand(unit, destination);
            }

            return accepted;
        }

        public static bool ExecuteAttackTarget(PlayerCommand command)
        {
            Transform target = command.TargetTransform;
            if (command.Targets == null || !CanAttackTarget(command.Team, target))
                return false;

            BuildCommandUnits(command);
            bool accepted = ExecuteDefenseOrder(command);
            for (int i = 0; i < CommandUnits.Count; i++)
            {
                GameObject unit = CommandUnits[i];
                UnitCombat combat = unit != null ? unit.GetComponent<UnitCombat>() : null;
                if (combat == null || combat.IsDead || !BelongsToTeam(unit, command.Team))
                    continue;

                if (combat.Squad != null)
                {
                    accepted |= combat.Squad.Attack(target);
                    continue;
                }
                combat.SetManualAttackTarget(target);
                accepted = true;
            }

            return accepted;
        }

        private static bool ExecuteRepair(PlayerCommand command)
        {
            if (command.Targets == null || command.Option is < 0 or > 1) return false;
            bool accepted = false;
            foreach (var target in command.Targets)
                accepted |= PaidRepair.SetOrder(target, command.Team, command.Option == 1);
            return accepted;
        }

        private static bool ExecuteDefenseOrder(PlayerCommand command)
        {
            bool accepted = false;
            if (command.Targets == null) return false;
            foreach (var target in command.Targets)
            {
                if (!target || !BelongsToTeam(target, command.Team) ||
                    !target.TryGetComponent(out DefenseEmplacement defense)) continue;
                accepted |= command.Type switch
                {
                    PlayerCommandType.AttackTarget => defense.OrderTarget(command.TargetTransform),
                    PlayerCommandType.DefenseAttackPoint => defense.OrderPoint(command.TargetPosition),
                    PlayerCommandType.Hold => defense.ClearManualOrder(),
                    _ => false
                };
            }
            return accepted;
        }

        private static bool ExecuteResearch(PlayerCommand command)
        {
            if (command.Targets == null || command.Targets.Count != 1 || !command.Targets[0] ||
                !command.Targets[0].TryGetComponent(out SupportCenter center)) return false;
            var economy = ResourceManager.Instance;
            return economy && economy.Research(command.Team).Start(center, command.Option, economy);
        }

        private static bool ExecuteSquadOrder(PlayerCommand command)
        {
            BuildCommandUnits(command);
            bool accepted = false;
            foreach (var unit in CommandUnits)
            {
                if (!unit.TryGetComponent(out UnitCombat combat) || combat.Squad == null || combat.Squad.Locked)
                    continue;
                var squad = combat.Squad;
                switch (command.Type)
                {
                    case PlayerCommandType.Retreat: accepted |= squad.Retreat(); break;
                    case PlayerCommandType.Reinforce: accepted |= squad.Recovery.Enqueue(); break;
                    case PlayerCommandType.Rearm: accepted |= squad.Equipment.Rearm(command.Option); break;
                    case PlayerCommandType.Capture when command.TargetTransform &&
                        FogOfWar.CanSee(command.Team, command.TargetTransform.position):
                        accepted |= squad.Capture(command.TargetTransform.GetComponentInParent<OutpostCaptureZone>());
                        break;
                    case PlayerCommandType.Hold: accepted |= squad.Hold(); break;
                    case PlayerCommandType.Stance when command.Option is >= 0 and <= 2:
                        squad.SetStance((SquadStance)command.Option);
                        accepted = true;
                        break;
                }
            }
            return accepted;
        }

        public static bool ExecuteProduceUnit(PlayerCommand command, out BuildingProduction targetFactory)
        {
            targetFactory = null;

            if (command.ProductionItem == null || command.Targets == null)
                return false;

            CommandFactories.Clear();
            for (int i = 0; i < command.Targets.Count; i++)
            {
                GameObject target = command.Targets[i];
                BuildingProduction factory = target != null ? target.GetComponent<BuildingProduction>() : null;

                if (factory == null ||
                    !factory.isActiveAndEnabled ||
                    BuildingConstructionState.IsConstructing(factory) ||
                    !BelongsToTeam(factory.gameObject, command.Team))
                {
                    continue;
                }

                CommandFactories.Add(factory);
            }

            return FactoryProductionDistributor.TryQueueLeastLoaded(
                CommandFactories,
                command.ProductionItem,
                out targetFactory);
        }

        public static bool ExecuteUpgradeOutpost(PlayerCommand command)
        {
            Outpost outpost = command.TargetTransform != null
                ? command.TargetTransform.GetComponentInParent<Outpost>()
                : null;

            return outpost != null && outpost.TryUpgrade(command.Team);
        }

        private static void BuildCommandUnits(PlayerCommand command)
        {
            CommandUnits.Clear();

            if (command.Targets == null)
                return;

            for (int i = 0; i < command.Targets.Count; i++)
            {
                GameObject target = command.Targets[i];
                if (target == null || !BelongsToTeam(target, command.Team))
                    continue;

                target = SquadController.Root(target);
                if (!target || CommandUnits.Contains(target) || !BelongsToTeam(target, command.Team)) continue;
                if (target.GetComponent<NavMeshAgent>() == null && target.GetComponent<UnitCombat>() == null &&
                    target.GetComponent<UnitSpawnActivator>() == null)
                {
                    continue;
                }

                CommandUnits.Add(target);
            }
        }

        private static bool BelongsToTeam(GameObject target, TeamType team)
        {
            TeamComponent teamComponent = target != null ? target.GetComponentInParent<TeamComponent>() : null;
            return teamComponent != null && teamComponent.Team == team;
        }

        internal static bool CanAttackTarget(TeamType sourceTeam, Transform target)
        {
            return target && target.gameObject.activeInHierarchy &&
                target.GetComponentInParent<Outpost>() == null &&
                target.GetComponentInParent<UnitCombat>() is not { IsDead: true } &&
                target.GetComponentInParent<BuildingHealth>() is not { IsDead: true } &&
                target.GetComponentInParent<IDamageable>() is Component damageable &&
                FogOfWar.CanSee(sourceTeam, damageable.transform.position) &&
                IsHostileTarget(sourceTeam, target);
        }

        private static bool IsHostileTarget(TeamType sourceTeam, Transform target)
        {
            if (target.GetComponentInParent<BattlefieldInterior>() is { } interior)
                return interior.CanAttack(sourceTeam);
            ITeam targetTeam = target.GetComponentInParent<ITeam>();
            return targetTeam != null && TeamRelations.AreHostile(sourceTeam, targetTeam.Team);
        }

        internal static Quaternion ResolveFormationRotation(GameObject firstUnit, Vector3 targetPosition)
        {
            if (firstUnit == null)
                return Quaternion.identity;

            Vector3 direction = targetPosition - firstUnit.transform.position;
            direction.y = 0f;

            if (direction.sqrMagnitude < 0.01f)
                direction = firstUnit.transform.forward;

            direction.y = 0f;
            return direction.sqrMagnitude > 0.01f
                ? Quaternion.LookRotation(direction.normalized)
                : Quaternion.identity;
        }

        private static float ResolveFormationSpacing(IReadOnlyList<GameObject> units)
        {
            float spacing = 4f;

            for (int i = 0; i < units.Count; i++)
            {
                UnitCombat combat = units[i] != null ? units[i].GetComponent<UnitCombat>() : null;
                if (combat != null && combat.UnitData != null)
                {
                    spacing = Mathf.Max(spacing, combat.Squad != null ? combat.Squad.Data.Spacing * 5 : combat.UnitData.FormationSpacing);
                    if (combat.Navigation != null)
                        spacing = Mathf.Max(spacing, 2f * combat.Navigation.radius);
                }
            }

            return spacing;
        }

        private static Vector3 ResolveFormationOffset(int index, float spacing)
        {
            int row = index / 3;
            // Центральне місце першого ряду вже зайняте ведучим.
            int column = index % 3;
            float x = (column == 0 ? 0 : column == 1 ? -1 : 1) * spacing;
            float z = -row * spacing;
            return new Vector3(x, 0f, z);
        }

        private static bool TrySampleNavMesh(Vector3 position, NavMeshAgent agent, out Vector3 sampledPosition)
        {
            sampledPosition = position;
            if (agent == null || !UnitPathQuery.Sample(agent, position, 5f, out NavMeshHit hit))
                return false;

            sampledPosition = hit.position;
            return true;
        }
    }
}
