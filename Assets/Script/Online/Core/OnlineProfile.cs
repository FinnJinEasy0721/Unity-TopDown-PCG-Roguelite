using UnityEngine;

namespace TopDown.Online
{
    /// <summary>
    /// 本机玩家昵称：主菜单「用户设置」里填写，存 PlayerPrefs。
    /// 首次进入时生成「玩家1234」这样带随机数的默认名，避免多人同名叫「玩家」。
    /// </summary>
    public static class OnlineProfile
    {
        private static string nickname = string.Empty;

        /// <summary>昵称变化（房间列表/房间页据此刷新显示）。</summary>
        public static event System.Action Changed;

        public static string Nickname
        {
            get
            {
                if (string.IsNullOrWhiteSpace(nickname)) nickname = PlayerPrefs.GetString(OnlineConfig.NicknameKey, string.Empty);
                if (string.IsNullOrWhiteSpace(nickname)) nickname = CreateDefaultNickname();
                return nickname;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Load()
        {
            nickname = PlayerPrefs.GetString(OnlineConfig.NicknameKey, string.Empty);
            if (string.IsNullOrWhiteSpace(nickname))
            {
                nickname = CreateDefaultNickname();
                PlayerPrefs.SetString(OnlineConfig.NicknameKey, nickname);
                PlayerPrefs.Save();
            }
        }

        /// <summary>保存昵称。留空或全是空格时拒绝，返回 false。</summary>
        public static bool SetNickname(string value)
        {
            string cleaned = Sanitize(value);
            if (string.IsNullOrEmpty(cleaned)) return false;

            nickname = cleaned;
            PlayerPrefs.SetString(OnlineConfig.NicknameKey, cleaned);
            PlayerPrefs.Save();
            Changed?.Invoke();
            return true;
        }

        /// <summary>去掉控制字符与换行，裁掉首尾空白，并按最大长度截断。</summary>
        public static string Sanitize(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;

            var builder = new System.Text.StringBuilder(OnlineConfig.MaxNicknameLength);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (char.IsControl(c)) continue;
                builder.Append(c);
                if (builder.Length >= OnlineConfig.MaxNicknameLength) break;
            }

            return builder.ToString().Trim();
        }

        private static string CreateDefaultNickname()
        {
            int suffix = Random.Range(1000, 10000);
            return OnlineConfig.DefaultNicknamePrefix + suffix;
        }
    }
}
