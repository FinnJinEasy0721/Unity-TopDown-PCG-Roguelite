using UnityEngine;

namespace TopDown.Core
{
    /// <summary>局内玩法模式。</summary>
    public enum GameMode
    {
        /// <summary>不启用任何模式：保留场景原样，自由游玩（从编辑器直接启动场景时的默认值）。</summary>
        FreePlay = 0,

        /// <summary>单人战役（暂未开放，只占位）。</summary>
        Campaign = 1,

        /// <summary>逃离模式：前往撤离点并驻留 20 秒。</summary>
        Escape = 2,

        /// <summary>无尽模式：一波接一波，直到阵亡。</summary>
        Endless = 3,
    }

    /// <summary>
    /// 主菜单与局内之间的唯一通信点：菜单写入，场景读取。
    /// 同时写一份 PlayerPrefs，因此直接启动场景（不经菜单）会沿用上次选择的模式，
    /// 暂停菜单的「重新开始本关」重载场景后也仍然是同一个模式。
    /// </summary>
    public static class GameModeSelection
    {
        private const string PrefsKey = "TopDown.GameMode";

        private static GameMode current = GameMode.FreePlay;
        private static bool loaded;

        /// <summary>当前选择的模式。</summary>
        public static GameMode Current
        {
            get
            {
                EnsureLoaded();
                return current;
            }
        }

        /// <summary>是否是需要模式导演接管玩法的模式（逃离/无尽）。</summary>
        public static bool IsDirected(GameMode mode)
        {
            return mode == GameMode.Escape || mode == GameMode.Endless;
        }

        /// <summary>写入选择（同时落盘，供下次启动与重开场景使用）。</summary>
        public static void Set(GameMode mode)
        {
            loaded = true;
            current = mode;
            PlayerPrefs.SetInt(PrefsKey, (int)mode);
            PlayerPrefs.Save();
        }

        /// <summary>中文名，用于主菜单、HUD 与结算页。</summary>
        public static string DisplayName(GameMode mode)
        {
            switch (mode)
            {
                case GameMode.Campaign: return "单人战役";
                case GameMode.Escape: return "逃离模式";
                case GameMode.Endless: return "无尽模式";
                default: return "自由模式";
            }
        }

        /// <summary>英文代号，用于 HUD 小标与结算页 kicker。</summary>
        public static string CodeName(GameMode mode)
        {
            switch (mode)
            {
                case GameMode.Campaign: return "CAMPAIGN";
                case GameMode.Escape: return "ESCAPE";
                case GameMode.Endless: return "ENDLESS";
                default: return "FREE PLAY";
            }
        }

        private static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;

            int value = PlayerPrefs.GetInt(PrefsKey, (int)GameMode.FreePlay);
            current = value == (int)GameMode.Campaign
                      || value == (int)GameMode.Escape
                      || value == (int)GameMode.Endless
                      || value == (int)GameMode.FreePlay
                ? (GameMode)value
                : GameMode.FreePlay;
        }
    }
}
