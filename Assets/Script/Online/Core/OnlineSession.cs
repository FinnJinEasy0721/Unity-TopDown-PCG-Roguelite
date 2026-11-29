using System;

namespace TopDown.Online
{
    /// <summary>
    /// 跨场景的联机会话状态。所有原有系统（丧尸、模式导演、补给箱……）
    /// 只需要判断 <see cref="IsMatchActive"/> 就能知道自己要不要走联机分支，
    /// 因此单人流程完全不受影响。
    /// </summary>
    public static class OnlineSession
    {
        /// <summary>是否在局域网/线上房间里（含大厅阶段）。</summary>
        public static bool IsOnline { get; private set; }

        /// <summary>是否是房主（权威端）。</summary>
        public static bool IsHost { get; private set; }

        /// <summary>是否已经点了「开始行动」并进入对局。</summary>
        public static bool IsMatchActive { get; private set; }

        public static string RoomId { get; private set; } = string.Empty;
        public static string RoomName { get; private set; } = string.Empty;

        public static LobbySettings Settings { get; private set; }

        /// <summary>会话状态变化（进图引导据此重新评估）。</summary>
        public static event Action Changed;

        public static void BeginHost(string roomId, string roomName, in LobbySettings settings)
        {
            IsOnline = true;
            IsHost = true;
            IsMatchActive = false;
            RoomId = roomId ?? string.Empty;
            RoomName = roomName ?? string.Empty;
            Settings = settings;
            Changed?.Invoke();
        }

        public static void BeginClient(in LobbySettings settings)
        {
            IsOnline = true;
            IsHost = false;
            IsMatchActive = false;
            Settings = settings;
            Changed?.Invoke();
        }

        public static void UpdateSettings(in LobbySettings settings)
        {
            Settings = settings;
            Changed?.Invoke();
        }

        /// <summary>房主点了开始（或客户端收到开始消息）。</summary>
        public static void BeginMatch()
        {
            if (!IsOnline) return;
            IsMatchActive = true;
            Changed?.Invoke();
        }

        public static void End()
        {
            IsOnline = false;
            IsHost = false;
            IsMatchActive = false;
            RoomId = string.Empty;
            RoomName = string.Empty;
            Settings = default;
            Changed?.Invoke();
        }
    }
}
