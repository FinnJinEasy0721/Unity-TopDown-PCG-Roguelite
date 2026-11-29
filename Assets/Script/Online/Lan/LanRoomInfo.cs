using System;

namespace TopDown.Online
{
    /// <summary>
    /// 局域网房间广播包。用 JsonUtility 序列化成字符串，所以字段必须是 public 且可序列化。
    /// </summary>
    [Serializable]
    public sealed class LanRoomInfo
    {
        public int protocol = OnlineConfig.ProtocolVersion;
        public string roomId = string.Empty;
        public string roomName = string.Empty;
        public string hostName = string.Empty;
        public int mode;
        public string mapScene = string.Empty;
        public string mapName = string.Empty;
        public int players = 1;
        public int maxPlayers = OnlineConfig.MaxPlayers;
        public bool locked;
        public int difficulty;

        [NonSerialized] public float lastSeen;

        /// <summary>广播包的来源 IP（由发现监听填入），加入房间时用它连接。</summary>
        [NonSerialized] public string address;

        public string DescribePair() => $"{DescribeMode(mode)} · {mapName}";

        public string DescribePlayers() => $"{players}/{maxPlayers}";

        public static string DescribeMode(int mode) => mode switch
        {
            0 => "自由",
            1 => "战役",
            2 => "逃离",
            3 => "无尽",
            _ => "未知",
        };

        public static string DescribeDifficulty(int difficulty) => difficulty switch
        {
            0 => "轻松",
            1 => "标准",
            2 => "硬核",
            _ => "标准",
        };
    }
}
