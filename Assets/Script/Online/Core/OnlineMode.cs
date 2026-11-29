using UnityEngine;

namespace TopDown.Online
{
    /// <summary>联网模式：局域网（本期可用）与线上（本期只占位）。</summary>
    public enum NetworkMode
    {
        Lan = 0,
        Online = 1,
    }

    /// <summary>
    /// 房间列表顶部「当前联网模式」的选择结果，存在 PlayerPrefs 里。
    /// </summary>
    public static class OnlineModeSelection
    {
        /// <summary>线上模式是否已经接入（本期为 false，入口保留但点击提示即将开放）。</summary>
        public const bool OnlineAvailable = false;

        public static NetworkMode Current { get; private set; } = NetworkMode.Lan;

        /// <summary>换模式时触发，房间列表据此清空并重新发现。</summary>
        public static event System.Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Load()
        {
            int stored = PlayerPrefs.GetInt(OnlineConfig.ModeKey, (int)NetworkMode.Lan);
            Current = stored == (int)NetworkMode.Online && OnlineAvailable
                ? NetworkMode.Online
                : NetworkMode.Lan;
        }

        public static void Set(NetworkMode mode)
        {
            if (mode == NetworkMode.Online && !OnlineAvailable) return;
            if (Current == mode) return;

            Current = mode;
            PlayerPrefs.SetInt(OnlineConfig.ModeKey, (int)mode);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        public static string Describe(NetworkMode mode) =>
            mode == NetworkMode.Online ? "线上" : "局域网";
    }
}
