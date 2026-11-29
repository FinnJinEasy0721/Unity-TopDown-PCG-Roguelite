using System;
using System.Collections;
using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace TopDown.Online
{
    /// <summary>
    /// 房间大厅：房主权威地维护成员表并把整份状态广播给所有人。
    /// 只负责「谁在房间里、准备没准备、参数是什么、能不能开始」，
    /// 真正的对局同步由进图后的 Online 组件负责。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkLobby : MonoBehaviour
    {
        public static NetworkLobby Instance { get; private set; }

        [SerializeField, Min(1f)] private float connectTimeoutSeconds = 12f;

        private readonly Dictionary<int, LobbyMember> members = new Dictionary<int, LobbyMember>();

        private LobbySettings settings;
        private string roomId = string.Empty;
        private string roomName = string.Empty;
        private string password = string.Empty;

        private bool hosting;
        private bool connecting;
        private int myConnectionId = -1;
        private bool joinSent;
        private bool leaving;
        private bool serverHandlersRegistered;
        private bool clientHandlersRegistered;
        private float connectStartedAt;
        private float nextHeartbeat;

        private LanDiscoveryBroadcaster broadcaster;

        /// <summary>成员表或房间参数发生变化。</summary>
        public event Action StateChanged;

        /// <summary>给本地玩家的提示文案（错误/成功都走这里）。</summary>
        public event Action<string> Notice;

        /// <summary>加入结果：accepted + 失败原因。</summary>
        public event Action<bool, string> JoinResolved;

        public event Action Kicked;

        /// <summary>房主点了开始（房主与客户端都会触发）。</summary>
        public event Action GameStarting;

        /// <summary>与房主的连接断开（非主动离开）。</summary>
        public event Action ConnectionLost;

        public bool IsHost => hosting;
        public bool IsConnecting => connecting;
        public bool IsConnected => hosting ? NetworkServer.active : (NetworkClient.active && NetworkClient.isConnected);
        public string RoomId => roomId;
        public string RoomName => roomName;
        public bool HasPassword => !string.IsNullOrEmpty(password);
        public LobbySettings Settings => settings;
        public int MemberCount => members.Count;
        public int MaxPlayers => OnlineConfig.MaxPlayers;

        public IReadOnlyCollection<LobbyMember> Members => members.Values;

        public int LocalConnectionId => hosting ? NetworkConnection.LocalConnectionId : myConnectionId;

        public bool AllReady
        {
            get
            {
                if (members.Count == 0) return false;

                foreach (LobbyMember member in members.Values)
                {
                    if (member.isHost) continue;
                    if (!member.ready) return false;
                }

                return true;
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ───────────────────────── 房主 ─────────────────────────

        public void HostRoom(string roomNameInput, string passwordInput, LobbySettings initialSettings)
        {
            if (IsConnected) LeaveRoom();

            OnlineNetworkManager manager = OnlineNetworkManager.Instance;
            if (manager == null)
            {
                Notice?.Invoke("场景里缺少 OnlineNetworkManager");
                return;
            }

            roomName = SanitizeRoomName(roomNameInput);
            password = passwordInput ?? string.Empty;
            roomId = GenerateRoomId();
            settings = initialSettings;
            hosting = true;
            leaving = false;
            joinSent = false;
            connecting = false;

            members.Clear();

            RegisterServerHandlers();
            // host 模式下 SendToAll 也会经过本地客户端，必须同样注册客户端 handler
            RegisterClientHandlers();
            manager.ApplyPort();
            manager.StartHost();

            StartCoroutine(FinishHostNextFrame());
        }

        private IEnumerator FinishHostNextFrame()
        {
            yield return null;

            if (!NetworkServer.active)
            {
                hosting = false;
                members.Clear();
                OnlineSession.End();
                Notice?.Invoke("开房失败：端口可能被占用（7777）");
                StateChanged?.Invoke();
                yield break;
            }

            int localId = LocalConnectionId;
            members[localId] = new LobbyMember
            {
                connectionId = localId,
                nickname = OnlineProfile.Nickname,
                ready = true,
                isHost = true,
                ping = 0,
            };

            OnlineSession.BeginHost(roomId, roomName, settings);
            StartBroadcast();
            BroadcastState();
        }

        /// <summary>房主改房间名 / 模式 / 地图 / 难度 / 队伤等参数。</summary>
        public void UpdateRoomSettings(string newRoomName, LobbySettings newSettings)
        {
            if (!hosting) return;

            roomName = SanitizeRoomName(newRoomName);
            settings = newSettings;

            OnlineSession.UpdateSettings(settings);
            SendPayload(LobbyMessageKind.Settings, new LobbySettingsPayload
            {
                roomName = roomName,
                settings = settings,
            });

            RefreshBroadcast();
            BroadcastState();
        }

        /// <summary>房主踢人。</summary>
        public void Kick(int connectionId)
        {
            if (!hosting || connectionId == LocalConnectionId) return;
            if (!members.TryGetValue(connectionId, out LobbyMember member)) return;

            members.Remove(connectionId);
            RefreshBroadcast();

            if (NetworkServer.connections.TryGetValue(connectionId, out NetworkConnectionToClient connection))
            {
                connection.Send(new LobbyMessage
                {
                    kind = LobbyMessageKind.Kick,
                    json = JsonUtility.ToJson(new LobbyKickPayload { connectionId = connectionId }),
                });

                // 先让 kick 消息走完再断开，且下一帧才广播状态：
                // 否则会对仍留在 connections 里的已断开连接发送 state（KCP 会刷 invalid connectionId）
                StartCoroutine(DisconnectAfterKick(connection));
            }
            else
            {
                BroadcastState();
            }

            Notice?.Invoke($"已将「{member.nickname}」移出房间");
        }

        private IEnumerator DisconnectAfterKick(NetworkConnectionToClient connection)
        {
            yield return null;

            if (connection != null) connection.Disconnect();

            yield return null;
            BroadcastState();
        }

        /// <summary>房主开始行动。要求除房主外所有成员都已准备。</summary>
        public bool StartGame()
        {
            if (!hosting) return false;

            if (!AllReady)
            {
                Notice?.Invoke("还有成员没有准备");
                return false;
            }

            SendPayload(LobbyMessageKind.Start, new LobbyNoticePayload { text = "start" });
            BeginMatchLocal();

            // 房主负责切场景：Mirror 会把所有客户端一起带过去
            OnlineNetworkManager manager = OnlineNetworkManager.Instance;
            if (!string.IsNullOrEmpty(settings.mapScene))
            {
                if (manager != null)
                {
                    if (manager.OnlinePlayerPrefab != null) manager.playerPrefab = manager.OnlinePlayerPrefab;
                    manager.ServerChangeScene(settings.mapScene);
                }
            }

            return true;
        }

        // ───────────────────────── 客户端 ─────────────────────────

        public void JoinRoom(string address, string passwordInput)
        {
            if (IsConnected) LeaveRoom();

            OnlineNetworkManager manager = OnlineNetworkManager.Instance;
            if (manager == null)
            {
                Notice?.Invoke("场景里缺少 OnlineNetworkManager");
                return;
            }

            password = passwordInput ?? string.Empty;
            hosting = false;
            leaving = false;
            joinSent = false;
            connecting = true;
            connectStartedAt = Time.unscaledTime;
            members.Clear();

            RegisterClientHandlers();

            manager.networkAddress = string.IsNullOrWhiteSpace(address) ? "127.0.0.1" : address;
            manager.StartClient();
        }

        /// <summary>客户端切换自己的准备状态。</summary>
        public void SetReady(bool ready)
        {
            if (hosting)
            {
                // 房主自己永远视为已准备，仅刷新 UI
                StateChanged?.Invoke();
                return;
            }

            if (!IsConnected) return;

            SendToServer(LobbyMessageKind.Ready, new LobbyReadyPayload { ready = ready });
        }

        // ───────────────────────── 离开 ─────────────────────────

        public void LeaveRoom()
        {
            leaving = true;
            StopBroadcast();

            OnlineNetworkManager manager = OnlineNetworkManager.Instance;

            if (hosting)
            {
                if (NetworkServer.active)
                {
                    NetworkServer.SendToAll(new LobbyMessage
                    {
                        kind = LobbyMessageKind.Notice,
                        json = JsonUtility.ToJson(new LobbyNoticePayload { text = "房主已解散房间" }),
                    });
                    manager?.StopHost();
                }
            }
            else if (NetworkClient.active)
            {
                if (joinSent && NetworkClient.isConnected) SendToServer(LobbyMessageKind.Leave, new LobbyNoticePayload());
                manager?.StopClient();
            }

            hosting = false;
            connecting = false;
            joinSent = false;
            members.Clear();
            roomId = string.Empty;
            roomName = string.Empty;
            password = string.Empty;

            // Mirror 在 StopHost/StopClient 时会清空消息注册表，标志必须跟着复位，
            // 否则「关房再开房」时新连接收不到 state 消息。
            serverHandlersRegistered = false;
            clientHandlersRegistered = false;

            OnlineSession.End();
            StateChanged?.Invoke();
        }

        private void BeginMatchLocal()
        {
            // 房间选择的玩法要写进本地模式选择，GameModeDirector 据此决定刷不刷怪
            TopDown.Core.GameModeSelection.Set((TopDown.Core.GameMode)settings.gameMode);

            OnlineSession.BeginMatch();
            GameStarting?.Invoke();
            StateChanged?.Invoke();
        }

        // ───────────────────────── 服务端消息 ─────────────────────────

        private void RegisterServerHandlers()
        {
            if (serverHandlersRegistered) return;
            serverHandlersRegistered = true;

            NetworkServer.RegisterHandler<LobbyMessage>(OnServerMessage, false);

            // 战斗伤害也走同一条注册时机：StopHost 会清空注册表，所以每次开房都要重登一次
            OnlineCombat.RegisterHandlers();
            OnlineReviveNetwork.RegisterHandlers();
        }

        private void RegisterClientHandlers()
        {
            if (clientHandlersRegistered) return;
            clientHandlersRegistered = true;

            NetworkClient.RegisterHandler<LobbyMessage>(OnClientMessage, false);
        }

        private void OnServerMessage(NetworkConnectionToClient connection, LobbyMessage message)
        {
            if (!hosting) return;

            Debug.Log($"[Lobby] server got '{message.kind}' from {connection.connectionId} json='{message.json}'");

            switch (message.kind)
            {
                case LobbyMessageKind.Join:
                    HandleJoin(connection, SafeParse<LobbyJoinPayload>(message.json));
                    break;

                case LobbyMessageKind.Ready:
                    HandleReady(connection, SafeParse<LobbyReadyPayload>(message.json));
                    break;

                case LobbyMessageKind.Heartbeat:
                    HandleHeartbeat(connection, SafeParse<LobbyHeartbeatPayload>(message.json));
                    break;

                case LobbyMessageKind.Leave:
                    RemoveMember(connection.connectionId, false);
                    break;
            }
        }

        private void HandleJoin(NetworkConnectionToClient connection, LobbyJoinPayload payload)
        {
            if (payload == null) return;

            if (members.Count >= OnlineConfig.MaxPlayers)
            {
                Reject(connection, "房间已满");
                return;
            }

            if (!string.IsNullOrEmpty(password) && payload.password != password)
            {
                Reject(connection, "密码错误");
                return;
            }

            if (members.ContainsKey(connection.connectionId)) return;

            members[connection.connectionId] = new LobbyMember
            {
                connectionId = connection.connectionId,
                nickname = SanitizeNickname(payload.nickname),
                ready = false,
                isHost = false,
                ping = 0,
            };

            connection.Send(new LobbyMessage
            {
                kind = LobbyMessageKind.JoinResult,
                json = JsonUtility.ToJson(new LobbyJoinResultPayload
                {
                    accepted = true,
                    connectionId = connection.connectionId,
                }),
            });

            RefreshBroadcast();
            BroadcastState();
        }

        private void HandleReady(NetworkConnectionToClient connection, LobbyReadyPayload payload)
        {
            if (payload == null) return;
            if (!members.TryGetValue(connection.connectionId, out LobbyMember member)) return;

            member.ready = payload.ready;
            BroadcastState();
        }

        private void HandleHeartbeat(NetworkConnectionToClient connection, LobbyHeartbeatPayload payload)
        {
            if (payload == null) return;
            if (!members.TryGetValue(connection.connectionId, out LobbyMember member)) return;

            int clamped = Mathf.Clamp(payload.ping, 0, 9999);
            if (Mathf.Abs(member.ping - clamped) < 5) return;

            member.ping = clamped;
            BroadcastState();
        }

        private void Reject(NetworkConnectionToClient connection, string reason)
        {
            connection.Send(new LobbyMessage
            {
                kind = LobbyMessageKind.JoinResult,
                json = JsonUtility.ToJson(new LobbyJoinResultPayload { accepted = false, reason = reason }),
            });

            connection.Disconnect();
        }

        private void RemoveMember(int connectionId, bool notify)
        {
            if (!members.TryGetValue(connectionId, out LobbyMember member)) return;

            members.Remove(connectionId);
            RefreshBroadcast();
            BroadcastState();

            if (notify) Notice?.Invoke($"「{member.nickname}」离开了房间");
        }

        // ───────────────────────── 客户端消息 ─────────────────────────

        /// <summary>由 OnlineNetworkManager.OnServerDisconnect 调用。</summary>
        public void NotifyServerDisconnected(NetworkConnectionToClient connection)
        {
            if (!hosting || connection == null) return;
            RemoveMember(connection.connectionId, true);
        }

        /// <summary>由 OnlineNetworkManager.OnClientConnect 调用。</summary>
        public void NotifyClientConnected()
        {
            if (hosting) return;
            if (joinSent) return;

            Debug.Log("[Lobby] client connected, waiting for ready before join");
            StartCoroutine(SendJoinWhenReady());
        }

        /// <summary>由 OnlineNetworkManager.OnClientDisconnect 调用。</summary>
        public void NotifyClientDisconnected()
        {
            if (hosting) return;

            bool wasLeaving = leaving;

            hosting = false;
            connecting = false;
            joinSent = false;
            members.Clear();
            roomId = string.Empty;
            roomName = string.Empty;
            password = string.Empty;

            OnlineSession.End();
            StateChanged?.Invoke();

            if (!wasLeaving) ConnectionLost?.Invoke();
        }

        /// <summary>
        /// 等 Mirror 的 ReadyMessage 走完再发 join：服务端在连接未 ready 时
        /// 收到自定义消息会走不同分支，容易表现为「连上了但永远进不了房间」。
        /// </summary>
        private System.Collections.IEnumerator SendJoinWhenReady()
        {
            float deadline = Time.unscaledTime + 5f;
            while (!NetworkClient.ready && Time.unscaledTime < deadline) yield return null;

            if (joinSent) yield break;

            joinSent = true;
            connecting = false;

            Debug.Log($"[Lobby] sending join ready={NetworkClient.ready} nick='{OnlineProfile.Nickname}'");

            SendToServer(LobbyMessageKind.Join, new LobbyJoinPayload
            {
                nickname = OnlineProfile.Nickname,
                password = password,
            });
        }

        private void OnClientMessage(LobbyMessage message)
        {
            switch (message.kind)
            {
                case LobbyMessageKind.JoinResult:
                {
                    LobbyJoinResultPayload result = SafeParse<LobbyJoinResultPayload>(message.json);
                    if (result == null) return;

                    if (result.accepted)
                    {
                        myConnectionId = result.connectionId;
                        JoinResolved?.Invoke(true, string.Empty);
                        return;
                    }

                    JoinResolved?.Invoke(false, result.reason);
                    Notice?.Invoke(result.reason);
                    LeaveRoom();
                    return;
                }

                case LobbyMessageKind.State:
                {
                    LobbyStatePayload state = SafeParse<LobbyStatePayload>(message.json);
                    if (state == null) return;

                    roomId = state.roomId;
                    roomName = state.roomName;
                    settings = state.settings;

                    members.Clear();
                    if (state.members != null)
                    {
                        for (int i = 0; i < state.members.Length; i++)
                        {
                            LobbyMember member = state.members[i];
                            if (member != null) members[member.connectionId] = member;
                        }
                    }

                    if (!hosting) OnlineSession.BeginClient(settings);
                    StateChanged?.Invoke();
                    return;
                }

                case LobbyMessageKind.Settings:
                {
                    LobbySettingsPayload payload = SafeParse<LobbySettingsPayload>(message.json);
                    if (payload == null) return;

                    roomName = payload.roomName;
                    settings = payload.settings;
                    OnlineSession.UpdateSettings(settings);
                    StateChanged?.Invoke();
                    return;
                }

                case LobbyMessageKind.Kick:
                    Kicked?.Invoke();
                    LeaveRoom();
                    return;

                case LobbyMessageKind.Start:
                    BeginMatchLocal();
                    return;

                case LobbyMessageKind.Notice:
                {
                    LobbyNoticePayload payload = SafeParse<LobbyNoticePayload>(message.json);
                    if (payload != null && !string.IsNullOrEmpty(payload.text)) Notice?.Invoke(payload.text);
                    return;
                }
            }
        }

        // ───────────────────────── 心跳 / 超时 ─────────────────────────

        private void Update()
        {
            if (connecting && !IsConnected && Time.unscaledTime - connectStartedAt > connectTimeoutSeconds)
            {
                connecting = false;
                Notice?.Invoke("连接超时，请确认房主仍在房间里");
                LeaveRoom();
                return;
            }

            if (hosting || !IsConnected || string.IsNullOrEmpty(roomId)) return;
            if (Time.unscaledTime < nextHeartbeat) return;

            nextHeartbeat = Time.unscaledTime + OnlineConfig.HeartbeatInterval;
            int rtt = Mathf.RoundToInt((float)(NetworkTime.rtt * 1000.0));
            SendToServer(LobbyMessageKind.Heartbeat, new LobbyHeartbeatPayload { ping = rtt });
        }

        // ───────────────────────── 广播与工具 ─────────────────────────

        private void BroadcastState()
        {
            LobbyMember[] array = new LobbyMember[members.Count];
            int index = 0;

            List<LobbyMember> ordered = new List<LobbyMember>(members.Values);
            ordered.Sort((a, b) => a.isHost == b.isHost ? a.connectionId.CompareTo(b.connectionId) : (a.isHost ? -1 : 1));

            for (int i = 0; i < ordered.Count && index < array.Length; i++)
            {
                array[index++] = ordered[i].Clone();
            }

            SendPayload(LobbyMessageKind.State, new LobbyStatePayload
            {
                roomId = roomId,
                roomName = roomName,
                locked = HasPassword,
                settings = settings,
                members = array,
            });

            StateChanged?.Invoke();
        }

        private void SendPayload(string kind, object payload)
        {
            string json = payload != null ? JsonUtility.ToJson(payload) : "{}";
            var message = new LobbyMessage { kind = kind, json = json };

            if (hosting)
            {
                if (NetworkServer.active) NetworkServer.SendToAll(message);
                return;
            }

            SendToServerMessage(message);
        }

        private void SendToServer(string kind, object payload)
        {
            string json = payload != null ? JsonUtility.ToJson(payload) : "{}";
            SendToServerMessage(new LobbyMessage { kind = kind, json = json });
        }

        private static void SendToServerMessage(LobbyMessage message)
        {
            if (!NetworkClient.isConnected) return;
            NetworkClient.Send(message);
        }

        private static T SafeParse<T>(string json) where T : class
        {
            if (string.IsNullOrEmpty(json)) return null;

            try
            {
                return JsonUtility.FromJson<T>(json);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private void StartBroadcast()
        {
            if (broadcaster == null) broadcaster = gameObject.GetComponent<LanDiscoveryBroadcaster>();
            if (broadcaster == null) broadcaster = gameObject.AddComponent<LanDiscoveryBroadcaster>();

            RefreshBroadcast();
            broadcaster.StartBroadcast();

            // 自己收不到自己的房间（发现监听会按 roomId 过滤）
            LanDiscoveryBrowser browser = FindObjectOfType<LanDiscoveryBrowser>();
            if (browser != null) browser.IgnoredRoomId = roomId;
        }

        private void RefreshBroadcast()
        {
            if (broadcaster == null || string.IsNullOrEmpty(roomId)) return;

            broadcaster.Configure(new LanRoomInfo
            {
                roomId = roomId,
                roomName = roomName,
                hostName = OnlineProfile.Nickname,
                mode = settings.gameMode,
                mapScene = settings.mapScene,
                mapName = settings.mapName,
                players = members.Count,
                maxPlayers = OnlineConfig.MaxPlayers,
                locked = HasPassword,
                difficulty = settings.difficulty,
            });
        }

        private void StopBroadcast()
        {
            if (broadcaster != null) broadcaster.StopBroadcast();

            LanDiscoveryBrowser browser = FindObjectOfType<LanDiscoveryBrowser>();
            if (browser != null) browser.IgnoredRoomId = null;
        }

        private static string GenerateRoomId()
        {
            int min = 1;
            for (int i = 1; i < OnlineConfig.RoomIdDigits; i++) min *= 10;

            int max = min * 10;
            return UnityEngine.Random.Range(min, max).ToString();
        }

        private static string SanitizeRoomName(string raw)
        {
            string cleaned = string.IsNullOrWhiteSpace(raw) ? "未命名行动" : raw.Trim();
            return cleaned.Length > OnlineConfig.MaxRoomNameLength
                ? cleaned.Substring(0, OnlineConfig.MaxRoomNameLength)
                : cleaned;
        }

        private static string SanitizeNickname(string raw)
        {
            string cleaned = OnlineProfile.Sanitize(raw);
            return string.IsNullOrEmpty(cleaned) ? "玩家" : cleaned;
        }
    }
}
