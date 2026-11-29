using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace TopDown.Online
{
    /// <summary>
    /// 房间发现监听：后台线程收 UDP 包丢进队列，主线程解析成 <see cref="LanRoomInfo"/>。
    /// 绑定时从 47800 起找第一个空闲端口，所以同机可以同时开多个实例。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LanDiscoveryBrowser : MonoBehaviour
    {
        private struct RoomPacket
        {
            public string Json;
            public string Address;
        }

        private readonly ConcurrentQueue<RoomPacket> incoming = new ConcurrentQueue<RoomPacket>();
        private readonly Dictionary<string, LanRoomInfo> rooms = new Dictionary<string, LanRoomInfo>();
        private readonly List<LanRoomInfo> snapshot = new List<LanRoomInfo>();

        private UdpClient client;
        private Thread receiver;
        private volatile bool running;

        /// <summary>房间集合发生变化（新增/移除/信息更新）。</summary>
        public event Action Changed;

        /// <summary>实际绑定的发现端口，0 表示没在监听。</summary>
        public int BoundPort { get; private set; }

        /// <summary>本机自己开的房间号；收到自己的广播时忽略。</summary>
        public string IgnoredRoomId { get; set; }

        public int RoomCount => rooms.Count;

        public bool IsListening => running;

        public IReadOnlyList<LanRoomInfo> Rooms
        {
            get
            {
                snapshot.Clear();
                snapshot.AddRange(rooms.Values);
                return snapshot;
            }
        }

        public bool StartListening()
        {
            if (client != null) return true;

            for (int i = 0; i < OnlineConfig.PortProbeCount; i++)
            {
                int port = OnlineConfig.DiscoveryPort + i;
                try
                {
                    var udp = new UdpClient();
                    udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    udp.Client.Bind(new IPEndPoint(IPAddress.Any, port));
                    udp.Client.ReceiveTimeout = 500;

                    client = udp;
                    BoundPort = port;
                    break;
                }
                catch (SocketException)
                {
                    // 端口被占用：试下一个
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"[LanDiscovery] 绑定 {port} 失败：{exception.Message}", this);
                }
            }

            if (client == null)
            {
                Debug.LogError("[LanDiscovery] 没有可用的发现端口，房间列表将为空。", this);
                return false;
            }

            running = true;
            receiver = new Thread(ReceiveLoop)
            {
                IsBackground = true,
                Name = "TopDown.LanDiscovery",
            };
            receiver.Start();

            return true;
        }

        public void StopListening()
        {
            running = false;

            try { client?.Close(); }
            catch (Exception) { }

            client = null;
            BoundPort = 0;

            if (receiver != null && receiver.IsAlive)
            {
                try { receiver.Join(400); }
                catch (Exception) { }
            }

            receiver = null;
        }

        public void Clear()
        {
            if (rooms.Count == 0) return;
            rooms.Clear();
            Changed?.Invoke();
        }

        private void ReceiveLoop()
        {
            var remote = new IPEndPoint(IPAddress.Any, 0);

            while (running)
            {
                try
                {
                    byte[] data = client.Receive(ref remote);
                    if (data == null || data.Length == 0) continue;

                    incoming.Enqueue(new RoomPacket
                    {
                        Json = Encoding.UTF8.GetString(data),
                        Address = remote.Address.ToString(),
                    });
                }
                catch (SocketException)
                {
                    // ReceiveTimeout 到期：回循环检查 running
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception)
                {
                    // 单包异常不终止监听
                }
            }
        }

        private void Update()
        {
            bool changed = DrainIncoming();
            changed |= PurgeExpired();
            if (changed) Changed?.Invoke();
        }

        private bool DrainIncoming()
        {
            bool changed = false;

            while (incoming.TryDequeue(out RoomPacket packet))
            {
                LanRoomInfo info = null;
                try
                {
                    info = JsonUtility.FromJson<LanRoomInfo>(packet.Json);
                }
                catch (Exception)
                {
                    continue;
                }

                if (info == null || string.IsNullOrEmpty(info.roomId)) continue;
                if (info.protocol != OnlineConfig.ProtocolVersion) continue;
                if (!string.IsNullOrEmpty(IgnoredRoomId) && info.roomId == IgnoredRoomId) continue;

                info.lastSeen = Time.unscaledTime;
                info.address = packet.Address;

                if (rooms.TryGetValue(info.roomId, out LanRoomInfo existing))
                {
                    if (existing.roomName != info.roomName
                        || existing.players != info.players
                        || existing.mode != info.mode
                        || existing.mapScene != info.mapScene
                        || existing.locked != info.locked
                        || existing.difficulty != info.difficulty
                        || existing.hostName != info.hostName)
                    {
                        changed = true;
                    }
                }
                else
                {
                    changed = true;
                }

                rooms[info.roomId] = info;
            }

            return changed;
        }

        private bool PurgeExpired()
        {
            if (rooms.Count == 0) return false;

            List<string> expired = null;
            foreach (KeyValuePair<string, LanRoomInfo> pair in rooms)
            {
                if (Time.unscaledTime - pair.Value.lastSeen <= OnlineConfig.RoomTimeout) continue;

                expired ??= new List<string>();
                expired.Add(pair.Key);
            }

            if (expired == null) return false;

            for (int i = 0; i < expired.Count; i++) rooms.Remove(expired[i]);
            return true;
        }

        private void OnDestroy() => StopListening();

        private void OnApplicationQuit() => StopListening();
    }
}
