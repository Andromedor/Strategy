using System;
using System.Collections.Generic;
using System.IO;
using Strategy.Core;
using Strategy.Data;
using Strategy.Maps;
using Strategy.Presentation;
using Strategy.Save;
using Strategy.Units;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Strategy.Networking
{
    // Одне джерело правди: хост; клієнт отримує репліки і надсилає лише запити.
    [DisallowMultipleComponent]
    public sealed class NetworkCommandBridge : MonoBehaviour
    {
        private const string Hello = "strategy/hello";
        private const string Config = "strategy/config";
        private const string Ready = "strategy/ready";
        private const string Order = "strategy/order";
        private const string Reply = "strategy/reply";
        private const string Frame = "strategy/frame";
        private const string FrameAck = "strategy/frame-ack";
        private const string Result = "strategy/result";
        private const string Audio = "strategy/audio";
        private const int MaxAudioCues = 24;
        private readonly List<(AudioCue Cue, Vector3 Point)> _audioCues = new(MaxAudioCues);
        private float _nextAudio;
        private const ulong NoRemote = ulong.MaxValue;
        private NetworkManager _manager;
        private OnlineWorldReplication _world;
        private MatchLaunchConfig _hostConfig;
        private TeamLaunchSlot _remoteSlot;
        private ulong _remote = NoRemote;
        private bool _registered, _clientFlow, _remoteReady, _started, _matchReady, _ended;
        private int _sequence, _lastReceivedOrder, _frameSequence, _frameReceiving = -1, _inFlightFrame;
        private string[] _frameParts;
        private int _receivedParts, _lastFrame = -1;
        private float _nextFrame, _orderWindow, _nextHello, _handshakeDeadline, _frameSentAt;
        private int _ordersThisWindow;
        public static NetworkCommandBridge Active { get; private set; }
        public bool SessionActive { get; private set; }
        public bool MatchReady => _matchReady;
        public bool RemoteReady => _remoteReady;
        public bool IsHost => _manager && _manager.IsServer;
        public int ReceivedFrameSequence => _lastFrame;
        public int ReplicaCount => _world?.ReplicaCount ?? 0;

        private void Awake()
        {
            Active = this;
            _manager = GetComponent<NetworkManager>();
            _world = new OnlineWorldReplication();
            _manager.OnClientDisconnectCallback += OnDisconnected;
            MatchVictorySystem.MatchEnded += OnMatchEnded;
        }

        private void OnDestroy()
        {
            MatchVictorySystem.MatchEnded -= OnMatchEnded;
            if (_manager) _manager.OnClientDisconnectCallback -= OnDisconnected;
            Unregister();
            if (Active == this) Active = null;
        }

        internal void PrepareHost(MatchLaunchConfig config)
        {
            ResetSession();
            SessionActive = true;
            _hostConfig = config;
            foreach (var slot in config.Teams)
                if (slot.Controller == TeamControllerKind.RemoteHuman) _remoteSlot = slot;
        }

        internal void PrepareClient()
        {
            ResetSession();
            SessionActive = true;
            _clientFlow = true;
            _nextHello = 0;
            _handshakeDeadline = Time.unscaledTime + 45f;
        }

        private void ResetSession()
        {
            Unregister();
            _world.Clear();
            _hostConfig = null;
            _remoteSlot = null;
            _remote = NoRemote;
            _clientFlow = _remoteReady = _started = _matchReady = _ended = false;
            _sequence = _lastReceivedOrder = _frameSequence = _ordersThisWindow = _inFlightFrame = 0;
            _frameReceiving = _lastFrame = -1;
            _frameParts = null;
            _receivedParts = 0;
            _audioCues.Clear();
            _nextAudio = 0f;
        }

        internal void StopSession()
        {
            SessionActive = false;
            ResetSession();
        }

        private void Update()
        {
            if (!SessionActive || !_manager || !_manager.IsListening) return;
            if (!_registered) Register();
            if (_manager.IsServer && _matchReady && Time.unscaledTime >= _nextAudio)
            {
                _nextAudio = Time.unscaledTime + .1f;
                FlushAudio();
            }
            if (_clientFlow && !_remoteReady)
            {
                if (Time.unscaledTime >= _handshakeDeadline)
                {
                    NetworkSessionService.Report("Не отримано підтвердження від господаря.");
                    NetworkSessionService.ReturnToMenu();
                    return;
                }
                if (_registered && _manager.IsConnectedClient && Time.unscaledTime >= _nextHello)
                {
                    _nextHello = Time.unscaledTime + 1f;
                    Send(Hello, NetworkManager.ServerClientId, OnlineWire.Protocol.ToString());
                }
            }
            if (_manager.IsServer && _matchReady && _remote != NoRemote && Time.unscaledTime >= _nextFrame)
            {
                if (_inFlightFrame == 0)
                {
                    _nextFrame = Time.unscaledTime + .15f;
                    SendFrame();
                }
                else if (Time.unscaledTime - _frameSentAt > 20f)
                {
                    NetworkSessionService.Report("Клієнт не підтвердив мережевий стан.");
                    NetworkSessionService.ReturnToMenu();
                }
            }
            else if (_clientFlow)
                _world.Interpolate(Time.unscaledDeltaTime);
        }

        private void Register()
        {
            var messages = _manager.CustomMessagingManager;
            if (messages == null) return;
            messages.RegisterNamedMessageHandler(Hello, OnHello);
            messages.RegisterNamedMessageHandler(Config, OnConfig);
            messages.RegisterNamedMessageHandler(Ready, OnReady);
            messages.RegisterNamedMessageHandler(Order, OnOrder);
            messages.RegisterNamedMessageHandler(Reply, OnReply);
            messages.RegisterNamedMessageHandler(Frame, OnFrame);
            messages.RegisterNamedMessageHandler(FrameAck, OnFrameAck);
            messages.RegisterNamedMessageHandler(Result, OnResult);
            messages.RegisterNamedMessageHandler(Audio, OnAudio);
            if (_manager.IsServer && _manager.SceneManager != null)
                _manager.SceneManager.OnLoadEventCompleted += OnSceneLoadCompleted;
            _registered = true;
        }

        private void Unregister()
        {
            if (!_registered || !_manager) return;
            var messages = _manager.CustomMessagingManager;
            if (messages != null)
                foreach (string name in new[] { Hello, Config, Ready, Order, Reply, Frame, FrameAck, Result, Audio })
                    messages.UnregisterNamedMessageHandler(name);
            if (_manager.SceneManager != null)
                _manager.SceneManager.OnLoadEventCompleted -= OnSceneLoadCompleted;
            _registered = false;
        }

        // Звукові події не змінюють ігровий стан, відкидання пакетів допустиме.
        internal void QueueAudio(AudioCue cue, Vector3 point)
        {
            if (!BattleAudio.IsNetworkCue(cue) || !_registered || !SessionActive || !IsHost || !_matchReady || _ended ||
                _remote == NoRemote || _remoteSlot == null ||
                !FogOfWar.CanSee(_remoteSlot.Team, point)) return;
            if (_audioCues.Count >= MaxAudioCues)
            {
                if (cue is AudioCue.Cannon or AudioCue.Artillery or AudioCue.Explosion or AudioCue.Death)
                {
                    int index = _audioCues.FindIndex(item => item.Cue is AudioCue.Rifle or AudioCue.MachineGun or AudioCue.Impact);
                    if (index >= 0) _audioCues[index] = (cue, point);
                }
                return;
            }
            _audioCues.Add((cue, point));
        }

        private void FlushAudio()
        {
            if (_audioCues.Count == 0) return;
            if (_registered && !_ended && _remote != NoRemote && _remoteSlot != null)
            {
                // Видимість могла змінитися за час очікування пакета в черзі.
                for (int i = _audioCues.Count - 1; i >= 0; i--)
                    if (!FogOfWar.CanSee(_remoteSlot.Team, _audioCues[i].Point))
                        _audioCues.RemoveAt(i);
                if (_audioCues.Count == 0) return;

                using var writer = new FastBufferWriter(1 + MaxAudioCues * 13, Allocator.Temp);
                writer.WriteValueSafe((byte)_audioCues.Count);
                foreach (var item in _audioCues)
                {
                    writer.WriteValueSafe((byte)item.Cue);
                    writer.WriteValueSafe(item.Point);
                }
                _manager.CustomMessagingManager.SendNamedMessage(Audio, _remote, writer, NetworkDelivery.Unreliable);
            }
            _audioCues.Clear();
        }

        private void OnAudio(ulong sender, FastBufferReader reader)
        {
            if (!_clientFlow || !_matchReady || _ended || sender != NetworkManager.ServerClientId) return;
            int remaining = reader.Length - reader.Position;
            if (remaining < 1 || remaining > 1 + MaxAudioCues * 13) return;
            reader.ReadValueSafe(out byte count);
            if (count > MaxAudioCues || reader.Length - reader.Position != count * 13) return;
            for (int i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out byte cue);
                reader.ReadValueSafe(out Vector3 point);
                if (!BattleAudio.IsNetworkCue((AudioCue)cue) || !float.IsFinite(point.x) ||
                    !float.IsFinite(point.y) || !float.IsFinite(point.z)) continue;
                BattleAudio.Receive((AudioCue)cue, point);
            }
        }

        private void Send(string name, ulong recipient, string payload, NetworkDelivery delivery = NetworkDelivery.ReliableFragmentedSequenced)
        {
            if (!_registered || payload == null || payload.Length > OnlineWire.MaxPacketChars) return;
            // Частини кадру малі; NGO фрагментує і доставляє їх у порядку.
            using var writer = new FastBufferWriter(4 + payload.Length * 2 + 16, Allocator.Temp);
            writer.WriteValueSafe(payload);
            _manager.CustomMessagingManager.SendNamedMessage(name, recipient, writer,
                delivery);
        }

        private static string Read(FastBufferReader reader)
        {
            if (reader.Length > OnlineWire.MaxPacketChars * 2 + 4) throw new InvalidDataException("Invalid packet length.");
            reader.ReadValueSafe(out string value);
            if (value == null || value.Length > OnlineWire.MaxPacketChars)
                throw new InvalidDataException("Invalid online packet size.");
            return value;
        }

        private void OnHello(ulong sender, FastBufferReader reader)
        {
            if (!_manager.IsServer || sender == NetworkManager.ServerClientId || _remoteSlot == null) return;
            try
            {
                if (_started && sender == _remote) return;
                if (_started || (_remote != NoRemote && sender != _remote) ||
                    Read(reader) != OnlineWire.Protocol.ToString())
                {
                    _manager.DisconnectClient(sender);
                    return;
                }
                _remote = sender;
                var wire = new OnlineMatchWire
                {
                    protocol = OnlineWire.Protocol, mapId = _hostConfig.MapId, mode = _hostConfig.TeamMode,
                    localTeam = _remoteSlot.Team, localPlayerId = _remoteSlot.PlayerId
                };
                foreach (var slot in _hostConfig.Teams)
                    wire.teams.Add(new TeamSlotSnapshot
                    {
                        team = slot.Team, allianceId = slot.AllianceId,
                        controller = slot.Team == _remoteSlot.Team ? TeamControllerKind.LocalHuman :
                            slot.Controller == TeamControllerKind.LocalHuman ? TeamControllerKind.RemoteHuman : slot.Controller,
                        playerId = slot.PlayerId, spawnSlotIndex = slot.SpawnSlotIndex, playerName = slot.PlayerName,
                        startingResources = slot.StartingResources, aiDifficulty = slot.AiDifficulty
                    });
                Send(Config, sender, JsonUtility.ToJson(wire));
            }
            catch (Exception e) { Debug.LogWarning("Online hello: " + e.Message); _manager.DisconnectClient(sender); }
        }

        private void OnConfig(ulong sender, FastBufferReader reader)
        {
            if (!_clientFlow || sender != NetworkManager.ServerClientId || _started) return;
            try
            {
                var wire = JsonUtility.FromJson<OnlineMatchWire>(Read(reader));
                var catalog = Resources.Load<MapCatalog>("MapCatalog");
                var map = catalog ? catalog.FindById(wire.mapId) : null;
                if (wire.protocol != OnlineWire.Protocol || !map || wire.teams == null)
                    throw new InvalidDataException("Карта або версія гри не збігаються.");
                var slots = new List<TeamLaunchSlot>();
                foreach (var slot in wire.teams)
                    slots.Add(new TeamLaunchSlot(slot.team, slot.allianceId, slot.controller, slot.playerId,
                        slot.spawnSlotIndex, slot.playerName, slot.aiDifficulty, slot.startingResources));
                MatchLaunchContext.SetConfig(new MatchLaunchConfig(MatchLaunchMode.OnlineClient, wire.mode, map,
                    wire.localTeam, wire.localPlayerId, slots));
                _remoteReady = true;
                Send(Ready, NetworkManager.ServerClientId, OnlineWire.Protocol.ToString());
                NetworkSessionService.Report("Готово. Господар може запустити матч.");
            }
            catch (Exception e)
            {
                NetworkSessionService.Report(e.Message);
                NetworkSessionService.ReturnToMenu();
            }
        }

        private void OnReady(ulong sender, FastBufferReader reader)
        {
            if (!_manager.IsServer || sender != _remote || _started) return;
            try
            {
                if (Read(reader) != OnlineWire.Protocol.ToString()) return;
                _remoteReady = true;
                NetworkSessionService.Report("Обидва гравці готові. Запускайте матч.");
            }
            catch { _manager.DisconnectClient(sender); }
        }

        public bool TryStartMatch(out string message)
        {
            message = "Очікуємо другого гравця та підтвердження карти.";
            if (!_manager || !_manager.IsServer || _started || !_remoteReady || _remote == NoRemote ||
                !_manager.ConnectedClients.ContainsKey(_remote)) return false;
            _started = true;
            MatchLaunchContext.SetConfig(_hostConfig);
            string scene = Path.GetFileNameWithoutExtension(_hostConfig.Map.ScenePath);
            if (_manager.SceneManager.LoadScene(scene, LoadSceneMode.Single) != SceneEventProgressStatus.Started)
            {
                MatchLaunchContext.Clear();
                _started = false;
                message = "Не вдалося завантажити карту.";
                return false;
            }
            message = "Завантажуємо карту для двох гравців.";
            return true;
        }

        private void OnSceneLoadCompleted(string scene, LoadSceneMode mode, List<ulong> completed, List<ulong> timedOut)
        {
            if (!_started || !_manager.IsServer || scene != Path.GetFileNameWithoutExtension(_hostConfig.Map.ScenePath)) return;
            if (!completed.Contains(_remote) || !completed.Contains(NetworkManager.ServerClientId) || timedOut.Count > 0)
            {
                NetworkSessionService.Report("Обидва клієнти не завантажили карту.");
                NetworkSessionService.ReturnToMenu();
                return;
            }
            _matchReady = true;
            _nextFrame = 0;
        }

        internal static int CaptureEntityId(GameObject actor)
        {
            var bridge = Active;
            return bridge && bridge.IsHost && bridge._started ? bridge._world.ServerId(actor) : 0;
        }

        internal static bool TryRelay(PlayerCommand command)
        {
            return Active && Active.SendCommand(command);
        }

        private bool SendCommand(PlayerCommand command)
        {
            if (!_clientFlow || !_matchReady || !_manager.IsConnectedClient ||
                command.Team != LocalPlayerContext.LocalTeam) return false;
            var targets = new List<int>();
            if (command.Targets != null)
                foreach (var actor in command.Targets)
                {
                    int id = _world.ClientId(actor);
                    if (id > 0 && !targets.Contains(id)) targets.Add(id);
                }
            if (targets.Count > OnlineWire.MaxOrderTargets) return false;
            int target = command.TargetTransform ? _world.ClientId(command.TargetTransform.gameObject) : 0;
            var registry = Resources.Load<GameAssetRegistry>("GameAssetRegistry");
            if (!registry) return false;
            string asset = null;
            if (command.BuildingData && !registry.TryGetId(command.BuildingData, out asset)) return false;
            if (command.ProductionItem && !registry.TryGetId(command.ProductionItem, out asset)) return false;
            var packet = new OnlineCommandWire { sequence = ++_sequence, type = command.Type,
                position = command.TargetPosition, target = target, targets = targets.ToArray(), asset = asset, option = command.Option };
            Send(Order, NetworkManager.ServerClientId, JsonUtility.ToJson(packet));
            return true;
        }

        private void OnOrder(ulong sender, FastBufferReader reader)
        {
            if (!_manager.IsServer || !_matchReady || sender != _remote) return;
            OnlineCommandWire wire = null;
            bool accepted = false;
            try
            {
                wire = JsonUtility.FromJson<OnlineCommandWire>(Read(reader));
                if (wire == null || wire.sequence <= _lastReceivedOrder) return;
                _lastReceivedOrder = wire.sequence;
                if (Time.unscaledTime >= _orderWindow + 1f) { _orderWindow = Time.unscaledTime; _ordersThisWindow = 0; }
                if (++_ordersThisWindow <= 30 && TryDecode(wire, out var command))
                    accepted = CommandDispatcher.Dispatch(command, PlayerCommandExecutor.Execute);
            }
            catch (Exception e) { Debug.LogWarning("Online command rejected: " + e.Message); }
            if (wire != null)
                Send(Reply, sender, JsonUtility.ToJson(new OnlineReplyWire
                { sequence = wire.sequence, accepted = accepted, reason = accepted ? "" : "Наказ відхилено господарем матчу." }));
        }

        private bool TryDecode(OnlineCommandWire wire, out PlayerCommand command)
        {
            command = default;
            if (!Enum.IsDefined(typeof(PlayerCommandType), wire.type) || wire.targets == null ||
                wire.targets.Length > OnlineWire.MaxOrderTargets || !Finite(wire.position)) return false;
            var team = _remoteSlot.Team;
            int player = _remoteSlot.PlayerId;
            var targets = new List<GameObject>(wire.targets.Length);
            foreach (int id in wire.targets)
            {
                var actor = _world.ServerResolve(id);
                if (!actor || actor.GetComponentInParent<ITeam>() is not { } owner || owner.Team != team ||
                    targets.Contains(actor)) return false;
                targets.Add(actor);
            }
            var target = _world.ServerResolve(wire.target);
            if (wire.target != 0 && !target) return false;
            if ((wire.type is PlayerCommandType.MoveUnits or PlayerCommandType.AttackMove or PlayerCommandType.BuildStructure or PlayerCommandType.DefenseAttackPoint) &&
                !PlayableMapBounds.ContainsXZ(wire.position, 0, 0)) return false;
            var registry = Resources.Load<GameAssetRegistry>("GameAssetRegistry");
            switch (wire.type)
            {
                case PlayerCommandType.BuildStructure:
                    var building = registry.GetBuilding(wire.asset);
                    if (!building || wire.option < 0 || wire.option > 3 || targets.Count != 0) return false;
                    command = PlayerCommand.BuildStructure(team, player, building, wire.position, wire.option);
                    break;
                case PlayerCommandType.ProduceUnit:
                    var item = registry.GetProductionItem(wire.asset);
                    if (!item) return false;
                    command = PlayerCommand.ProduceUnit(team, player, targets, item);
                    break;
                case PlayerCommandType.AttackTarget:
                    if (!target) return false;
                    command = PlayerCommand.AttackTarget(team, player, targets, target.transform);
                    break;
                case PlayerCommandType.DefenseAttackPoint:
                    // Клієнт вибирає місце на карті. Висоту вибуху визначає поверхня на хості.
                    var origin = new Vector3(wire.position.x, 1000f, wire.position.z);
                    if (target || !Physics.Raycast(origin, Vector3.down, out var ground, 2000f,
                            LayerMask.GetMask("Ground"), QueryTriggerInteraction.Ignore)) return false;
                    command = PlayerCommand.Order(wire.type, team, player, targets, ground.point);
                    break;
                case PlayerCommandType.UpgradeOutpost:
                    if (!target) return false;
                    command = PlayerCommand.UpgradeOutpost(team, player, target.transform);
                    break;
                default:
                    command = PlayerCommand.Order(wire.type, team, player, targets, wire.position,
                        target ? target.transform : null, wire.option);
                    break;
            }
            return true;
        }

        private static bool Finite(Vector3 p) => !float.IsNaN(p.x) && !float.IsInfinity(p.x) &&
            !float.IsNaN(p.y) && !float.IsInfinity(p.y) && !float.IsNaN(p.z) && !float.IsInfinity(p.z);

        private void OnReply(ulong sender, FastBufferReader reader)
        {
            if (!_clientFlow || sender != NetworkManager.ServerClientId) return;
            try
            {
                var reply = JsonUtility.FromJson<OnlineReplyWire>(Read(reader));
                if (!reply.accepted) NetworkSessionService.Report(reply.reason);
            }
            catch (Exception e) { Debug.LogWarning(e.Message); }
        }

        private void SendFrame()
        {
            try
            {
                var frame = _world.Capture(_remoteSlot.Team);
                if (frame == null) return;
                string body = OnlineWire.Pack(JsonUtility.ToJson(frame));
                const int chunk = 2000;
                int count = Mathf.CeilToInt((float)body.Length / chunk);
                if (count <= 0 || count > OnlineWire.MaxFrameChunks)
                    throw new InvalidDataException("Перевищено розмір мережевого кадру.");
                int sequence = ++_frameSequence;
                _inFlightFrame = sequence;
                _frameSentAt = Time.unscaledTime;
                for (int i = 0; i < count; i++)
                    Send(Frame, _remote, JsonUtility.ToJson(new OnlineFrameChunk
                    { sequence = sequence, index = i, count = count,
                        body = body.Substring(i * chunk, Mathf.Min(chunk, body.Length - i * chunk)) }));
            }
            catch (Exception e)
            {
                Debug.LogError("Online frame: " + e.Message);
                NetworkSessionService.ReturnToMenu();
            }
        }

        private void OnFrameAck(ulong sender, FastBufferReader reader)
        {
            if (!_manager.IsServer || sender != _remote || _inFlightFrame == 0) return;
            try
            {
                if (int.TryParse(Read(reader), out int sequence) && sequence == _inFlightFrame)
                    _inFlightFrame = 0;
            }
            catch (Exception e) { Debug.LogWarning("Online frame ack: " + e.Message); }
        }

        private void OnFrame(ulong sender, FastBufferReader reader)
        {
            if (!_clientFlow || _ended || sender != NetworkManager.ServerClientId || !MatchLaunchContext.HasConfig) return;
            try
            {
                var part = JsonUtility.FromJson<OnlineFrameChunk>(Read(reader));
                if (part.sequence <= _lastFrame || part.sequence < _frameReceiving || part.count <= 0 ||
                    part.count > OnlineWire.MaxFrameChunks || part.index < 0 || part.index >= part.count || part.body == null) return;
                if (_frameReceiving != part.sequence)
                {
                    _frameReceiving = part.sequence;
                    _frameParts = new string[part.count];
                    _receivedParts = 0;
                }
                if (_frameParts == null || _frameParts.Length != part.count || _frameParts[part.index] != null) return;
                _frameParts[part.index] = part.body;
                if (++_receivedParts != _frameParts.Length) return;
                var state = JsonUtility.FromJson<SaveGameSnapshot>(OnlineWire.Unpack(string.Concat(_frameParts)));
                if (state == null || state.mapId != MatchLaunchContext.CurrentConfig.MapId ||
                    SceneManager.GetActiveScene().name != Path.GetFileNameWithoutExtension(MatchLaunchContext.CurrentConfig.Map.ScenePath))
                    return;
                _world.Apply(state);
                _lastFrame = part.sequence;
                Send(FrameAck, NetworkManager.ServerClientId, _lastFrame.ToString());
                _frameParts = null;
                _matchReady = true;
                _started = true;
            }
            catch (Exception e)
            {
                Debug.LogError("Online replica frame: " + e.Message);
                NetworkSessionService.ReturnToMenu();
            }
        }

        private void OnMatchEnded(MatchResult result)
        {
            if (!_manager.IsServer || !_matchReady || _remote == NoRemote) return;
            Send(Result, _remote, result.IsVictory ? "defeat" : "victory");
            _matchReady = false;
        }

        private void OnResult(ulong sender, FastBufferReader reader)
        {
            if (!_clientFlow || sender != NetworkManager.ServerClientId) return;
            var result = Read(reader);
            if (result != "victory" && result != "defeat") return;
            _matchReady = false;
            _ended = true;
            MatchVictorySystem.ApplyOnlineResult(result == "victory");
        }

        private void OnDisconnected(ulong id)
        {
            if (!SessionActive) return;
            if (_manager.IsServer && id != _remote) return;
            if (_manager.IsServer && !_started)
            {
                _remote = NoRemote; _remoteReady = false; _lastReceivedOrder = 0;
                NetworkSessionService.Report("Гравець від'єднався. Очікуємо нового.");
                return;
            }
            NetworkSessionService.Report("Мережевий матч завершено: з'єднання перервано.");
            NetworkSessionService.ReturnToMenu();
        }
    }
}
