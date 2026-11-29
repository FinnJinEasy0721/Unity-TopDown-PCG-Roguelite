using kcp2k;
using Mirror;
using TopDown.Player;
using UnityEngine;

namespace TopDown.Online
{
    /// <summary>
    /// 联机专用网络管理器：固定端口/人数，且不自动生成玩家（玩家对象由进图引导负责）。
    /// 挂在主菜单场景里并跨场景保留，所以从大厅进图后连接不会断。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OnlineNetworkManager : NetworkManager
    {
        public static OnlineNetworkManager Instance => singleton as OnlineNetworkManager;

        private NetworkLobby lobby;

        [Header("联机玩家")]
        [Tooltip("带 NetworkIdentity 的玩家预制体；进图时为每个连接生成")]
        [SerializeField] private GameObject onlinePlayerPrefab;

        public GameObject OnlinePlayerPrefab
        {
            get => onlinePlayerPrefab;
            set => onlinePlayerPrefab = value;
        }

        public override void Awake()
        {
            base.Awake();

            lobby = GetComponent<NetworkLobby>();

            maxConnections = OnlineConfig.MaxPlayers;
            autoCreatePlayer = false;
            offlineScene = string.Empty;
            onlineScene = string.Empty;
            runInBackground = true;
            dontDestroyOnLoad = true;

            if (transport == null) transport = GetComponent<Transport>();

            if (transport is KcpTransport kcp)
            {
                kcp.port = OnlineConfig.GamePort;
            }
            else if (transport is PortTransport portTransport)
            {
                portTransport.Port = OnlineConfig.GamePort;
            }
        }

        // NetworkManager 在 StartClient/StartServer 时用「=」重写 NetworkClient/NetworkServer 的
        // OnConnectedEvent，外部 += 的订阅会被冲掉，所以必须走派生类的虚方法。

        public override void OnClientConnect()
        {
            base.OnClientConnect();
            if (lobby != null) lobby.NotifyClientConnected();
        }

        public override void OnClientDisconnect()
        {
            if (lobby != null) lobby.NotifyClientDisconnected();
            base.OnClientDisconnect();
        }

        public override void OnServerDisconnect(NetworkConnectionToClient connection)
        {
            if (lobby != null) lobby.NotifyServerDisconnected(connection);
            base.OnServerDisconnect(connection);
        }

        /// <summary>
        /// 场景切换完成后：先清掉场景里预置的 Player（避免和网络玩家重叠），
        /// 再为每个已连接的客户端生成一个玩家对象。
        /// </summary>
        public override void OnServerSceneChanged(string sceneName)
        {
            ClearScenePlayers();
            base.OnServerSceneChanged(sceneName);
        }

        /// <summary>
        /// 客户端在场景切换后重新 ready 时才生成玩家：
        /// ServerChangeScene 会把所有连接置为 not ready，在 OnServerSceneChanged 里生成会被跳过。
        /// </summary>
        public override void OnServerReady(NetworkConnectionToClient connection)
        {
            base.OnServerReady(connection);

            if (!OnlineSession.IsMatchActive) return;
            if (connection == null || connection.identity != null) return;

            if (playerPrefab == null)
            {
                Debug.LogError("[Online] playerPrefab 未设置，进图后不会生成玩家", this);
                return;
            }

            GameObject player = Instantiate(playerPrefab, NextSpawnPosition(), Quaternion.identity);

            // 倒地时长来自房间设置：0 表示不倒地、血量归零直接死亡
            PlayerHealth playerHealth = player.GetComponent<PlayerHealth>();
            if (playerHealth != null) playerHealth.SetDownDuration(OnlineSession.Settings.downSeconds);

            NetworkServer.AddPlayerForConnection(connection, player);
        }

        private static Vector3 sceneSpawnPoint;
        private static int spawnIndex;

        private static Vector3 NextSpawnPosition()
        {
            int index = spawnIndex++;
            return sceneSpawnPoint + new Vector3((index % 4) * 1.4f, 0f, (index / 4) * 1.4f);
        }

        private static void ClearScenePlayers()
        {
            if (!OnlineSession.IsMatchActive) return;

            bool recorded = false;
            PlayerHealth[] all = Object.FindObjectsOfType<PlayerHealth>(true);
            for (int i = 0; i < all.Length; i++)
            {
                PlayerHealth health = all[i];
                if (health == null) continue;
                if (health.GetComponent<NetworkIdentity>() != null) continue;

                // 记住场景原本的出生点，网络玩家都从这里排开生成
                if (!recorded)
                {
                    sceneSpawnPoint = health.transform.position;
                    recorded = true;
                }

                Destroy(health.gameObject);
            }

            spawnIndex = 0;
        }

        /// <summary>把端口写回 transport（改了常量后运行时也生效）。</summary>
        public void ApplyPort()
        {
            if (transport == null) return;

            if (transport is KcpTransport kcp) kcp.port = OnlineConfig.GamePort;
            else if (transport is PortTransport portTransport) portTransport.Port = OnlineConfig.GamePort;
        }
    }
}
