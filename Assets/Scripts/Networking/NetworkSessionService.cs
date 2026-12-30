using System;
using System.Threading.Tasks;
using Strategy.Core;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace Strategy.Networking
{
    public readonly struct NetworkSessionResult
    {
        public bool Success { get; }
        public string JoinCode { get; }
        public string Message { get; }
        private NetworkSessionResult(bool success, string joinCode, string message)
        {
            Success = success; JoinCode = joinCode; Message = message;
        }
        public static NetworkSessionResult Ok(string code, string message) => new(true, code, message);
        public static NetworkSessionResult Fail(string message) => new(false, string.Empty, message);
    }

    // MPS володіє запуском NGO для Relay. Прямий локальний транспорт використовується тільки для
    // перевірки того самого ігрового протоколу без Unity Cloud.
    public static class NetworkSessionService
    {
        private static ISession _session;
        private static bool _busy, _leaving, _returning;
        public static event Action<string> StatusChanged;
        internal static void Report(string message) => StatusChanged?.Invoke(message);
        public static bool IsOnline => NetworkCommandBridge.Active != null &&
                                       NetworkCommandBridge.Active.SessionActive;
        public static bool IsReplica => MatchLaunchContext.CurrentConfig?.Mode == MatchLaunchMode.OnlineClient;
        public static bool SimulationAllowed => !_returning && !_leaving && !IsReplica &&
            (!IsOnline || NetworkCommandBridge.Active.MatchReady);

        public static async Task<NetworkSessionResult> HostLobbyAsync(MatchLaunchConfig config)
        {
            if (_busy || _leaving || IsOnline) return NetworkSessionResult.Fail("Сесію вже відкрито.");
            if (!ValidateHostConfig(config, out string error)) return NetworkSessionResult.Fail(error);
            _busy = true;
            try
            {
                await InitializeUnityServices();
                var bridge = EnsureNetworkManager();
                bridge.PrepareHost(config);
                var options = new SessionOptions { MaxPlayers = 2, IsPrivate = true }.WithRelayNetwork();
                _session = await MultiplayerService.Instance.CreateSessionAsync(options);
                return NetworkSessionResult.Ok(_session.Code, "Код запрошення: " + _session.Code);
            }
            catch (Exception exception)
            {
                await LeaveAsync();
                return NetworkSessionResult.Fail("Не вдалося створити мережеву сесію: " + exception.Message);
            }
            finally { _busy = false; }
        }

        public static async Task<NetworkSessionResult> JoinLobbyAsync(string code)
        {
            if (_busy || _leaving || IsOnline) return NetworkSessionResult.Fail("Сесію вже відкрито.");
            if (string.IsNullOrWhiteSpace(code)) return NetworkSessionResult.Fail("Введіть код запрошення.");
            _busy = true;
            try
            {
                await InitializeUnityServices();
                EnsureNetworkManager().PrepareClient();
                _session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code.Trim());
                return NetworkSessionResult.Ok(_session.Code, "Підключення, очікуємо підтвердження господаря…");
            }
            catch (Exception exception)
            {
                await LeaveAsync();
                return NetworkSessionResult.Fail("Не вдалося приєднатися: " + exception.Message);
            }
            finally { _busy = false; }
        }

        public static bool TryStartMatch(out string message)
        {
            var bridge = NetworkCommandBridge.Active;
            if (!bridge) { message = "Немає мережевої сесії."; return false; }
            return bridge.TryStartMatch(out message);
        }

        // Для двох окремих локальних процесів; не вимагає аутентифікації чи Relay.
        public static bool HostDirect(MatchLaunchConfig config, ushort port, out string message)
        {
            if (IsOnline || _busy || _leaving) { message = "Сесію вже відкрито."; return false; }
            if (!ValidateHostConfig(config, out message)) return false;
            var bridge = EnsureNetworkManager();
            bridge.PrepareHost(config);
            var manager = bridge.GetComponent<NetworkManager>();
            manager.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", port, "127.0.0.1");
            if (manager.StartHost()) { message = "Local host listening."; return true; }
            bridge.StopSession();
            message = "Unable to start local host.";
            return false;
        }

        public static bool JoinDirect(ushort port, out string message)
        {
            if (IsOnline || _busy || _leaving) { message = "Сесію вже відкрито."; return false; }
            var bridge = EnsureNetworkManager();
            bridge.PrepareClient();
            var manager = bridge.GetComponent<NetworkManager>();
            manager.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", port);
            if (manager.StartClient()) { message = "Local client connecting."; return true; }
            bridge.StopSession();
            message = "Unable to start local client.";
            return false;
        }

        public static async Task LeaveAsync()
        {
            if (_leaving) { while (_leaving) await Task.Yield(); return; }
            _leaving = true;
            try
            {
                var bridge = NetworkCommandBridge.Active;
                if (bridge) bridge.StopSession();
                var session = _session;
                _session = null;
                Task cleanup = session != null && session.IsHost ? session.AsHost().DeleteAsync() : session?.LeaveAsync();
                if (cleanup != null)
                {
                    if (await Task.WhenAny(cleanup, Task.Delay(5000)) == cleanup)
                        await cleanup;
                    else
                    {
                        Debug.LogWarning("Online session cleanup timed out; shutting down local transport.");
                        _ = ObserveCleanup(cleanup);
                    }
                }
            }
            catch (SessionException e) when (e.Error == SessionError.SessionNotFound)
            {
                // Інша сторона вже закрила лобі; бажаний стан досягнуто.
            }
            catch (Exception e) { Debug.LogWarning("Online session cleanup: " + e.Message); }
            finally
            {
                if (NetworkManager.Singleton && NetworkManager.Singleton.IsListening)
                    NetworkManager.Singleton.Shutdown();
                if (MatchLaunchContext.CurrentConfig?.IsOnline == true) MatchLaunchContext.Clear();
                _leaving = false;
            }
        }

        private static async Task ObserveCleanup(Task cleanup)
        {
            try { await cleanup; } catch (Exception e) { Debug.LogWarning("Online cleanup: " + e.Message); }
        }

        public static async void ReturnToMenu(string scene = "MainMenu")
        {
            if (_returning) return;
            _returning = true;
            await LeaveAsync();
            MatchLaunchContext.Clear();
            Time.timeScale = 1;
            var loading = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(scene);
            if (loading != null) while (!loading.isDone) await Task.Yield();
            _returning = false;
        }

        public static bool ValidateHostConfig(MatchLaunchConfig config, out string message)
        {
            message = "Для онлайн v1 оберіть 2 людей з різних альянсів; інші місця — боти або відкриті.";
            if (config == null || config.Mode != MatchLaunchMode.OnlineHost || config.Map == null ||
                config.Map.ScenePath.Contains("MechanicsRange") || config.Teams.Count < 2 || config.Teams.Count > 8) return false;
            var teams = new System.Collections.Generic.HashSet<Strategy.Units.TeamType>();
            var points = new System.Collections.Generic.HashSet<int>();
            TeamLaunchSlot first = null, second = null;
            foreach (var slot in config.Teams)
            {
                if (slot == null || slot.Team == Strategy.Units.TeamType.Neutral ||
                    !teams.Add(slot.Team) || !points.Add(slot.SpawnSlotIndex) || slot.AllianceId <= 0) return false;
                switch (slot.Controller)
                {
                    case TeamControllerKind.LocalHuman: if (first != null) return false; first = slot; break;
                    case TeamControllerKind.RemoteHuman: if (second != null) return false; second = slot; break;
                    case TeamControllerKind.AI: break;
                    default: return false;
                }
            }
            if (first == null || second == null || first.Team != config.LocalTeam ||
                first.AllianceId == second.AllianceId) return false;
            foreach (var slot in config.Teams)
                if (slot.AllianceId != first.AllianceId && slot.AllianceId != second.AllianceId) return false;
            message = "";
            return true;
        }

        private static async Task InitializeUnityServices()
        {
            var options = new InitializationOptions();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var args = Environment.GetCommandLineArgs();
            int profile = Array.IndexOf(args, "-strategyOnlineProfile");
            if (profile >= 0 && profile + 1 < args.Length) options.SetProfile(args[profile + 1]);
#endif
            await UnityServices.InitializeAsync(options);
            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        private static NetworkCommandBridge EnsureNetworkManager()
        {
            var manager = NetworkManager.Singleton;
            if (!manager)
            {
                GameObject root = new("Strategy Network");
                UnityEngine.Object.DontDestroyOnLoad(root);
                manager = root.AddComponent<NetworkManager>();
                UnityTransport transport = root.AddComponent<UnityTransport>();
                manager.NetworkConfig = new NetworkConfig { NetworkTransport = transport, EnableSceneManagement = true };
            }
            if (!manager.TryGetComponent(out UnityTransport existing))
                existing = manager.gameObject.AddComponent<UnityTransport>();
            manager.NetworkConfig.NetworkTransport = existing;
            manager.NetworkConfig.EnableSceneManagement = true;
            if (!manager.TryGetComponent(out NetworkCommandBridge bridge))
                bridge = manager.gameObject.AddComponent<NetworkCommandBridge>();
            return bridge;
        }
    }
}
