using Mirror;
using UnityEngine;

namespace TopDown.Online.Probe
{
    /// <summary>
    /// 只有带 -probe host|client 命令行参数时才启动，避免影响正常游戏流程。
    /// 用于同机双开验证：Editor 里手动 StartHost，打包出来的 exe 用 -probe client 自动连接。
    /// </summary>
    public sealed class OnlineProbeBootstrap : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float clientLifeSeconds = 20f;

        private float nextReport;
        private bool subscribed;

        private void Start()
        {
            string role = ReadRole();
            if (string.IsNullOrEmpty(role)) return;

            if (NetworkManager.singleton == null)
            {
                Debug.LogError("[PROBE] 场景里没有 NetworkManager");
                return;
            }

            if (role == "host")
            {
                NetworkManager.singleton.StartHost();
                Debug.Log("[PROBE] host started");
                return;
            }

            if (role != "client") return;

            if (!subscribed)
            {
                subscribed = true;
                NetworkClient.OnConnectedEvent += () => Debug.Log("[PROBE] EVENT client connected");
                NetworkClient.OnDisconnectedEvent += () => Debug.Log("[PROBE] EVENT client disconnected");
                NetworkClient.OnErrorEvent += (error, reason) => Debug.Log($"[PROBE] EVENT client error {error} {reason}");
                NetworkServer.OnConnectedEvent += conn => Debug.Log($"[PROBE] EVENT server got connection {conn.connectionId}");
            }

            NetworkManager.singleton.networkAddress = "127.0.0.1";
            NetworkManager.singleton.StartClient();
            Debug.Log($"[PROBE] client started -> {NetworkManager.singleton.networkAddress}:{(NetworkManager.singleton.transport as kcp2k.KcpTransport)?.port}");
            Invoke(nameof(Quit), clientLifeSeconds);
        }

        private void Update()
        {
            if (!NetworkClient.active && !NetworkServer.active) return;
            if (Time.unscaledTime < nextReport) return;

            nextReport = Time.unscaledTime + 1f;

            NetworkConnection conn = NetworkClient.connection;
            Debug.Log(
                $"[PROBE] state server={NetworkServer.active} client={NetworkClient.active} " +
                $"connected={NetworkClient.isConnected} ready={NetworkClient.ready} " +
                $"connNull={conn == null} auth={(conn != null && conn.isAuthenticated)} " +
                $"localPlayer={NetworkClient.localPlayer != null} value={FindValue()}");
        }

        private static string FindValue()
        {
            var probe = FindObjectOfType<OnlineProbeBehaviour>();
            return probe == null ? "no-probe" : probe.ServerValue.ToString();
        }

        private void Quit()
        {
            Debug.Log("[PROBE] client quit");
            Application.Quit();
        }

        private static string ReadRole()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-probe") return args[i + 1];
            }

            return null;
        }
    }
}
