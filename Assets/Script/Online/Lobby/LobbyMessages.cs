using System;
using Mirror;

namespace TopDown.Online
{
    /// <summary>
    /// 大厅只用一个网络消息类型：kind 区分动作，json 承载具体负载。
    /// 这样 Weaver 只需要处理两个 string 字段，避免嵌套类型带来的序列化风险。
    /// </summary>
    public struct LobbyMessage : NetworkMessage
    {
        public string kind;
        public string json;
    }

    public static class LobbyMessageKind
    {
        public const string Join = "join";
        public const string JoinResult = "joinResult";
        public const string State = "state";
        public const string Ready = "ready";
        public const string Kick = "kick";
        public const string Start = "start";
        public const string Settings = "settings";
        public const string Heartbeat = "heartbeat";
        public const string Leave = "leave";
        public const string Notice = "notice";
    }

    [Serializable]
    public sealed class LobbyMember
    {
        public int connectionId;
        public string nickname = string.Empty;
        public int ping;
        public bool ready;
        public bool isHost;

        public LobbyMember Clone() => new LobbyMember
        {
            connectionId = connectionId,
            nickname = nickname,
            ping = ping,
            ready = ready,
            isHost = isHost,
        };
    }

    [Serializable]
    public sealed class LobbyStatePayload
    {
        public string roomId = string.Empty;
        public string roomName = string.Empty;
        public bool locked;
        public LobbySettings settings;
        public LobbyMember[] members = Array.Empty<LobbyMember>();
    }

    [Serializable]
    public sealed class LobbyJoinPayload
    {
        public string nickname = string.Empty;
        public string password = string.Empty;
    }

    [Serializable]
    public sealed class LobbyJoinResultPayload
    {
        public bool accepted;
        public string reason = string.Empty;

        /// <summary>服务端给这条连接分配的 id（客户端据此在成员表里认出自己）。</summary>
        public int connectionId = -1;
    }

    [Serializable]
    public sealed class LobbyReadyPayload
    {
        public bool ready;
    }

    [Serializable]
    public sealed class LobbyKickPayload
    {
        public int connectionId;
    }

    [Serializable]
    public sealed class LobbySettingsPayload
    {
        public string roomName = string.Empty;
        public LobbySettings settings;
    }

    [Serializable]
    public sealed class LobbyHeartbeatPayload
    {
        public int ping;
    }

    [Serializable]
    public sealed class LobbyNoticePayload
    {
        public string text = string.Empty;
    }
}
