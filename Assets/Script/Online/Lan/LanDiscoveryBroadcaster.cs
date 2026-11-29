using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

namespace TopDown.Online
{
    /// <summary>
    /// 房主的房间广播：每秒把 <see cref="LanRoomInfo"/> 发到局域网广播地址，
    /// 同时发往 127.0.0.1 的端口探测段，让同机开的多个实例也能互相发现。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LanDiscoveryBroadcaster : MonoBehaviour
    {
        private UdpClient client;
        private LanRoomInfo info;
        private float nextSend;
        private bool running;

        public bool IsRunning => running;

        public void Configure(LanRoomInfo roomInfo)
        {
            info = roomInfo;
            nextSend = 0f;
        }

        public void StartBroadcast()
        {
            if (running) return;

            try
            {
                client = new UdpClient();
                client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                client.EnableBroadcast = true;
                client.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
                running = true;
                nextSend = 0f;
            }
            catch (Exception exception)
            {
                Debug.LogError($"[LanDiscovery] 无法创建广播端口：{exception.Message}", this);
                client = null;
                running = false;
            }
        }

        public void StopBroadcast()
        {
            running = false;
            if (client == null) return;

            try { client.Close(); }
            catch (Exception) { /* 关闭失败不影响退出 */ }

            client = null;
        }

        private void Update()
        {
            if (!running || info == null) return;
            if (Time.unscaledTime < nextSend) return;

            nextSend = Time.unscaledTime + OnlineConfig.BroadcastInterval;
            SendOnce();
        }

        private void SendOnce()
        {
            if (client == null) return;

            byte[] payload;
            try
            {
                payload = Encoding.UTF8.GetBytes(JsonUtility.ToJson(info));
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[LanDiscovery] 房间信息序列化失败：{exception.Message}", this);
                return;
            }

            // 1) 局域网广播：所有监听 47800 的实例都会收到
            TrySend(payload, new IPEndPoint(IPAddress.Broadcast, OnlineConfig.DiscoveryPort));

            // 2) 本机回环端口段：同机多实例各占一个端口，逐個投递
            for (int i = 0; i < OnlineConfig.PortProbeCount; i++)
            {
                TrySend(payload, new IPEndPoint(IPAddress.Loopback, OnlineConfig.DiscoveryPort + i));
            }
        }

        private void TrySend(byte[] payload, IPEndPoint target)
        {
            try
            {
                client.Send(payload, payload.Length, target);
            }
            catch (SocketException)
            {
                // 某个回环端口无人监听时会收到 ICMP 端口不可达，忽略即可
            }
            catch (ObjectDisposedException)
            {
                running = false;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[LanDiscovery] 广播失败：{exception.Message}", this);
            }
        }

        private void OnDestroy() => StopBroadcast();

        private void OnApplicationQuit() => StopBroadcast();
    }
}
