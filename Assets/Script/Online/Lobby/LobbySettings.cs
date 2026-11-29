using System;

namespace TopDown.Online
{
    /// <summary>
    /// 房主在房间里可调的全部参数。随房间状态广播给所有成员，进图后由 GameModeDirector 采用。
    /// 用 struct + 基础字段，方便 JsonUtility 序列化后再塞进网络消息。
    /// </summary>
    [Serializable]
    public struct LobbySettings
    {
        public int gameMode;
        public string mapScene;
        public string mapName;
        public int difficulty;

        public int baseWaveSize;
        public int waveSizeGrowth;
        public int maxAlive;
        public float healthGrowth;
        public float speedGrowth;
        public float runChanceGrowth;

        public bool friendlyFire;
        public float friendlyFireMultiplier;
        public float downSeconds;
        public float reviveSeconds;

        public static LobbySettings CreateDefault(string mapScene, string mapName, int gameMode = 2)
        {
            var settings = new LobbySettings
            {
                gameMode = gameMode,
                mapScene = mapScene,
                mapName = mapName,
                friendlyFire = true,
                friendlyFireMultiplier = 1f,
            };

            ApplyDifficulty(ref settings, 1);
            return settings;
        }

        /// <summary>0 轻松 / 1 标准 / 2 硬核。只改难度相关字段，不动地图与玩法。</summary>
        public static void ApplyDifficulty(ref LobbySettings settings, int difficulty)
        {
            settings.difficulty = Math.Clamp(difficulty, 0, 2);

            switch (settings.difficulty)
            {
                case 0:
                    settings.baseWaveSize = 4;
                    settings.waveSizeGrowth = 2;
                    settings.maxAlive = 20;
                    settings.healthGrowth = 0.05f;
                    settings.speedGrowth = 0.02f;
                    settings.runChanceGrowth = 0.01f;
                    settings.downSeconds = 25f;
                    settings.reviveSeconds = 1.2f;
                    break;

                case 2:
                    settings.baseWaveSize = 8;
                    settings.waveSizeGrowth = 4;
                    settings.maxAlive = 40;
                    settings.healthGrowth = 0.12f;
                    settings.speedGrowth = 0.06f;
                    settings.runChanceGrowth = 0.03f;
                    settings.downSeconds = 10f;
                    settings.reviveSeconds = 2f;
                    break;

                default:
                    settings.baseWaveSize = 6;
                    settings.waveSizeGrowth = 3;
                    settings.maxAlive = 30;
                    settings.healthGrowth = 0.08f;
                    settings.speedGrowth = 0.04f;
                    settings.runChanceGrowth = 0.02f;
                    settings.downSeconds = 15f;
                    settings.reviveSeconds = 1.5f;
                    break;
            }
        }

        public readonly string Describe() =>
            $"{LanRoomInfo.DescribeMode(gameMode)} · {mapName} · {LanRoomInfo.DescribeDifficulty(difficulty)}";
    }
}
