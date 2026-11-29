using UnityEngine;

namespace TopDown.UI
{
    /// <summary>
    /// 地图页可选的一个区域。字段全部是给界面直接显示的文案，
    /// 场景名必须已经加入 Build Settings，否则加载会失败。
    /// </summary>
    public sealed class MapEntry
    {
        /// <summary>要加载的场景名（Build Settings 里的文件名，不含扩展名）。</summary>
        public string sceneName;

        /// <summary>任务卡标题，例如「任务区 07」。</summary>
        public string displayName;

        /// <summary>副标题：区域 + 具体地点。</summary>
        public string region;

        /// <summary>威胁等级（文字）。</summary>
        public string threat;

        /// <summary>建议编制。</summary>
        public string squad;

        /// <summary>天气。</summary>
        public string weather;

        /// <summary>感染者情况。</summary>
        public string infected;

        /// <summary>图钉在地图贴图上的归一化位置（左下为原点）。</summary>
        public Vector2 pinAnchor;

        /// <summary>图钉旁的标签。</summary>
        public string pinLabel = "撤离点";

        public MapEntry(
            string sceneName,
            string displayName,
            string region,
            string threat,
            string squad,
            string weather,
            string infected,
            Vector2 pinAnchor,
            string pinLabel = "撤离点")
        {
            this.sceneName = sceneName;
            this.displayName = displayName;
            this.region = region;
            this.threat = threat;
            this.squad = squad;
            this.weather = weather;
            this.infected = infected;
            this.pinAnchor = pinAnchor;
            this.pinLabel = pinLabel;
        }
    }

    /// <summary>
    /// 可选区域表。文案先按场景内容写的占位，改名字/威胁/天气/图钉位置只需要改这里的表。
    /// 顺序 = 地图页图钉与左右键切换的顺序，第一个是默认选中项。
    /// </summary>
    public static class MapTable
    {
        public static readonly MapEntry[] Entries =
        {
            new MapEntry(
                "SampleScene",
                "任务区 07",
                "商业带 · 立体停车场",
                "中高",
                "单人",
                "暴雨转晴",
                "成群游荡",
                new Vector2(0.615f, 0.445f)),

            new MapEntry(
                "City",
                "任务区 08",
                "旧港区 · 集装箱堆场",
                "高",
                "单人",
                "阴天 · 场内多处明火",
                "密集游荡",
                new Vector2(0.300f, 0.340f)),
        };

        public static int Count => Entries.Length;

        /// <summary>把任意下标折回合法范围（支持负数与越界）。</summary>
        public static int Wrap(int index)
        {
            if (Entries.Length == 0) return 0;
            return ((index % Entries.Length) + Entries.Length) % Entries.Length;
        }

        public static MapEntry Get(int index)
        {
            if (Entries.Length == 0) return null;
            return Entries[Wrap(index)];
        }
    }

    /// <summary>上次选中的区域，记在本机；没有记录时落在第一张图。</summary>
    public static class MapSelection
    {
        private const string Key = "TopDown.Map";

        public static int Current
        {
            get { return MapTable.Wrap(PlayerPrefs.GetInt(Key, 0)); }
        }

        public static void Set(int index)
        {
            PlayerPrefs.SetInt(Key, MapTable.Wrap(index));
            PlayerPrefs.Save();
        }
    }
}
