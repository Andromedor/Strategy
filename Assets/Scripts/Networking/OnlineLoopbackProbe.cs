#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using Strategy.AI;
using Strategy.Core;
using Strategy.Maps;
using UnityEngine;
using UnityEngine.AI;
using Strategy.Units;
using System.Linq;
using System.Collections.Generic;
using Strategy.Buildings;
using Strategy.Data;

namespace Strategy.Networking
{
    // Доступно тільки в development build для ручного smoke двох окремих процесів.
    internal sealed class OnlineLoopbackProbe : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartIfRequested()
        {
            var arguments = Environment.GetCommandLineArgs();
            bool host = Array.IndexOf(arguments, "-strategyOnlineHost") >= 0;
            bool client = Array.IndexOf(arguments, "-strategyOnlineClient") >= 0;
            if (host == client) return;
            int relayArg = Array.IndexOf(arguments, "-strategyOnlineRelay");
            bool relay = relayArg >= 0;
            string code = relay && client && relayArg + 1 < arguments.Length ? arguments[relayArg + 1] : string.Empty;
            var root = new GameObject("Online Loopback Probe");
            DontDestroyOnLoad(root);
            root.AddComponent<OnlineLoopbackProbe>().StartCoroutine(Run(host, relay, code));
        }

        private static IEnumerator Run(bool host, bool relay, string code)
        {
            Application.runInBackground = true;
            const ushort port = 17777;
            bool connected;
            string status;
            if (host)
            {
                var catalog = Resources.Load<MapCatalog>("MapCatalog");
                var map = catalog ? catalog.FindById("frontier_junction") : null;
                if (!map || !map.SupportsMode(SkirmishTeamMode.TwoVsTwo))
                { Debug.LogError("[OnlineProbe] Frontier 2v2 not available"); yield break; }
                var config = MatchLaunchConfig.CreateDefault(map, SkirmishTeamMode.TwoVsTwo,
                    AiDifficultyLevel.Medium, 1000, MatchLaunchMode.OnlineHost);
                var first = config.Teams[0]; var second = config.Teams[1];
                config = new MatchLaunchConfig(config.Mode, config.TeamMode, map, config.LocalTeam, config.LocalPlayerId,
                    new[] { first, new TeamLaunchSlot(second.Team, second.AllianceId, TeamControllerKind.RemoteHuman,
                        second.PlayerId, second.SpawnSlotIndex, "Client", second.AiDifficulty, second.StartingResources), config.Teams[2], config.Teams[3] });
                if (relay)
                {
                    var task = NetworkSessionService.HostLobbyAsync(config);
                    while (!task.IsCompleted) yield return null;
                    if (task.IsFaulted || task.IsCanceled)
                    { Debug.LogError("[OnlineProbe] Relay host exception: " + task.Exception); yield break; }
                    connected = task.Result.Success;
                    status = task.Result.Message;
                    if (connected) Debug.Log("[OnlineProbe] Relay join code=" + task.Result.JoinCode);
                }
                else connected = NetworkSessionService.HostDirect(config, port, out status);
            }
            else if (relay)
            {
                var task = NetworkSessionService.JoinLobbyAsync(code);
                while (!task.IsCompleted) yield return null;
                if (task.IsFaulted || task.IsCanceled)
                { Debug.LogError("[OnlineProbe] Relay client exception: " + task.Exception); yield break; }
                connected = task.Result.Success;
                status = task.Result.Message;
            }
            else connected = NetworkSessionService.JoinDirect(port, out status);
            Debug.Log("[OnlineProbe] " + status);
            if (!connected) { Debug.LogError("[OnlineProbe] Session start failed"); yield break; }
            float deadline = Time.realtimeSinceStartup + 90f;
            if (host)
            {
                while (Time.realtimeSinceStartup < deadline && !NetworkCommandBridge.Active.RemoteReady)
                    yield return null;
                if (!NetworkSessionService.TryStartMatch(out status))
                { Debug.LogError("[OnlineProbe] " + status); yield break; }
            }
            while (Time.realtimeSinceStartup < deadline && !NetworkCommandBridge.Active.MatchReady)
                yield return null;
            if (!NetworkCommandBridge.Active.MatchReady)
            { Debug.LogError("[OnlineProbe] Timed out"); yield break; }
            Debug.Log("[OnlineProbe] Match ready. Team=" + LocalPlayerContext.LocalTeam +
                      " replicas=" + NetworkCommandBridge.Active.ReplicaCount);
            if (host)
            {
                CommandDispatcher.CommandExecuted += LogRemoteOrder;
                yield break;
            }

            // Frontier починається з бази, тому перевіряємо справжній цикл будівництва та виробництва.
            var team = LocalPlayerContext.LocalTeam;
            int playerId = LocalPlayerContext.LocalPlayerId;
            var center = ConstructionCenter.All.FirstOrDefault(c => c && c.BelongsToTeam(team));
            var manager = FindAnyObjectByType<BuildingPlacementManager>();
            var registry = Resources.Load<GameAssetRegistry>("GameAssetRegistry");
            var barracksData = registry ? registry.GetBuilding("barracks") : null;
            if (!center || !manager || !barracksData || !manager.OnlineGridConfig)
            { Debug.LogError("[OnlineProbe] Missing build prerequisites"); yield break; }
            var grid = manager.OnlineGridConfig;
            var cell = BuildingGridPlacementService.WorldToCell(center.Position, grid);
            var cells = new List<Vector2Int>();
            var centers = new List<Vector3>();
            var producer = barracksData.Prefab.GetComponent<BuildingProduction>();
            Vector3 buildPosition = Vector3.zero;
            bool found = false;
            for (int r = 1; r <= 12 && !found; r++)
                for (int x = -r; x <= r && !found; x++)
                    for (int z = -r; z <= r && !found; z++)
                    {
                        if (Mathf.Abs(x) != r && Mathf.Abs(z) != r) continue;
                        var candidate = cell + new Vector2Int(x, z);
                        if (!BuildingGridPlacementService.CanPlace(barracksData, candidate, 0, grid, team,
                                manager.OnlineBlockMask, null, cells, centers)) continue;
                        buildPosition = BuildingGridPlacementService.GetPlacementPosition(barracksData, candidate, 0, grid);
                        if (producer && !producer.HasNavigableExit(buildPosition, Quaternion.identity)) continue;
                        found = true;
                    }
            if (!found || !CommandDispatcher.Dispatch(PlayerCommand.BuildStructure(team, playerId, barracksData,
                    buildPosition), PlayerCommandExecutor.Execute))
            { Debug.LogError("[OnlineProbe] Build was not sent"); yield break; }
            BuildingProduction factory = null;
            float buildDeadline = Time.realtimeSinceStartup + 40f;
            while (Time.realtimeSinceStartup < buildDeadline)
            {
                factory = BuildingProduction.All.FirstOrDefault(f => f && f.GetComponent<TeamComponent>() &&
                    f.GetComponent<TeamComponent>().Team == team &&
                    f.GetComponent<BuildingGridOccupancy>()?.BuildingData == barracksData &&
                    !BuildingConstructionState.IsConstructing(f));
                if (factory) break;
                yield return null;
            }
            if (!factory) { Debug.LogError("[OnlineProbe] Build not replicated"); yield break; }
            Debug.Log("[OnlineProbe] Client construction replicated");
            var item = factory.Items.FirstOrDefault(i => i && i.UnitData && i.UnitData.IsInfantry);
            if (!item || !CommandDispatcher.Dispatch(PlayerCommand.ProduceUnit(team, playerId,
                    new[] { factory.gameObject }, item), PlayerCommandExecutor.Execute))
            { Debug.LogError("[OnlineProbe] Production was not sent"); yield break; }
            UnitCombat unit = null;
            float productionDeadline = Time.realtimeSinceStartup + 40f;
            while (Time.realtimeSinceStartup < productionDeadline)
            {
                unit = FindObjectsByType<UnitCombat>().FirstOrDefault(u => u.Team == team && !u.IsDead);
                if (unit) break;
                yield return null;
            }
            if (!unit) { Debug.LogError("[OnlineProbe] No local unit replica"); yield break; }
            Debug.Log("[OnlineProbe] Client production replicated");

            Vector3 origin = unit.transform.position;
            Vector3 destination = origin;
            for (int i = 0; i < 8; i++)
            {
                var offset = Quaternion.Euler(0, i * 45, 0) * Vector3.forward * 8;
                if (NavMesh.SamplePosition(origin + offset, out var hit, 3, NavMesh.AllAreas) &&
                    Vector3.Distance(origin, hit.position) > 4)
                {
                    destination = hit.position;
                    break;
                }
            }
            if (destination == origin) { Debug.LogError("[OnlineProbe] No move destination"); yield break; }
            var order = PlayerCommand.MoveUnits(LocalPlayerContext.LocalTeam, LocalPlayerContext.LocalPlayerId,
                new[] { unit.gameObject }, destination);
            if (!CommandDispatcher.Dispatch(order, PlayerCommandExecutor.Execute))
            { Debug.LogError("[OnlineProbe] Move was not sent"); yield break; }
            float moveDeadline = Time.realtimeSinceStartup + 20;
            while (unit && Vector3.Distance(origin, unit.transform.position) < 2 &&
                   Time.realtimeSinceStartup < moveDeadline)
                yield return null;
            if (unit && Vector3.Distance(origin, unit.transform.position) >= 2)
                Debug.Log("[OnlineProbe] Client move replicated");
            else Debug.LogError("[OnlineProbe] Client move not replicated");
            if (relay)
            {
                var leave = NetworkSessionService.LeaveAsync();
                while (!leave.IsCompleted) yield return null;
                Debug.Log("[OnlineProbe] Relay client left");
            }
        }

        private static void LogRemoteOrder(PlayerCommand command)
        {
            if (command.Team != LocalPlayerContext.LocalTeam)
                Debug.Log("[OnlineProbe] Host executed remote order " + command.Type);
        }
    }
}
#endif
