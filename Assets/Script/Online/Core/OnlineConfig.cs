namespace TopDown.Online
{
    /// <summary>
    /// 联机相关的全局常量。端口、人数与协议版本都集中在这里，改动只需一处。
    /// </summary>
    public static class OnlineConfig
    {
        /// <summary>游戏数据传输端口（KcpTransport）。</summary>
        public const ushort GamePort = 7777;

        /// <summary>局域网房间广播端口。</summary>
        public const ushort DiscoveryPort = 47800;

        /// <summary>
        /// 发现端口探测数量。同机开多个实例时，每个实例会从 47800 起找第一个空闲端口，
        /// 房主则把广播同时发往这一整段端口，保证同机多实例也能互相发现。
        /// </summary>
        public const int PortProbeCount = 10;

        /// <summary>房间最多人数（含房主）。</summary>
        public const int MaxPlayers = 4;

        /// <summary>协议版本：两端不一致时直接拒绝加入，避免版本错配的诡异不同步。</summary>
        public const int ProtocolVersion = 1;

        /// <summary>昵称最大字符数。</summary>
        public const int MaxNicknameLength = 12;

        /// <summary>首次进入时随机昵称的前缀。</summary>
        public const string DefaultNicknamePrefix = "玩家";

        /// <summary>房间名最大字符数。</summary>
        public const int MaxRoomNameLength = 16;

        /// <summary>房间密码最大字符数。</summary>
        public const int MaxPasswordLength = 8;

        /// <summary>房间号位数（纯数字，便于口头报号）。</summary>
        public const int RoomIdDigits = 6;

        /// <summary>房间广播间隔（秒）。</summary>
        public const float BroadcastInterval = 1f;

        /// <summary>多久没收到心跳就把房间移除（秒）。</summary>
        public const float RoomTimeout = 2.5f;

        /// <summary>成员心跳间隔（秒），同时携带本机延迟。</summary>
        public const float HeartbeatInterval = 1.5f;

        public const string NicknameKey = "TopDown.Online.Nickname";
        public const string ModeKey = "TopDown.Online.Mode";
    }
}
