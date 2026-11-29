using UnityEngine;

namespace TopDown.UI
{
    /// <summary>
    /// 菜单选项的读写与应用。全部存在 PlayerPrefs 里；
    /// 主音量直接作用到 AudioListener，音乐/音效分轨先只保存数值，等接入 AudioMixer 后再用。
    /// </summary>
    public static class MenuOptions
    {
        private const string MasterKey = "TopDown.Options.MasterVolume";
        private const string MusicKey = "TopDown.Options.MusicVolume";
        private const string SfxKey = "TopDown.Options.SfxVolume";
        private const string SensitivityKey = "TopDown.Options.MouseSensitivity";
        private const string FullscreenKey = "TopDown.Options.Fullscreen";
        private const string QualityKey = "TopDown.Options.Quality";

        public static readonly string[] QualityNames = { "低", "中", "高" };

        public static float MasterVolume
        {
            get { return PlayerPrefs.GetFloat(MasterKey, 0.8f); }
            set
            {
                float clamped = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(MasterKey, clamped);
                PlayerPrefs.Save();
                AudioListener.volume = clamped;
            }
        }

        public static float MusicVolume
        {
            get { return PlayerPrefs.GetFloat(MusicKey, 0.7f); }
            set
            {
                PlayerPrefs.SetFloat(MusicKey, Mathf.Clamp01(value));
                PlayerPrefs.Save();
            }
        }

        public static float SfxVolume
        {
            get { return PlayerPrefs.GetFloat(SfxKey, 0.9f); }
            set
            {
                PlayerPrefs.SetFloat(SfxKey, Mathf.Clamp01(value));
                PlayerPrefs.Save();
            }
        }

        /// <summary>鼠标灵敏度倍率，供后续接入实际瞄准/视角使用。</summary>
        public static float MouseSensitivity
        {
            get { return PlayerPrefs.GetFloat(SensitivityKey, 1f); }
            set
            {
                PlayerPrefs.SetFloat(SensitivityKey, Mathf.Clamp(value, 0.2f, 4f));
                PlayerPrefs.Save();
            }
        }

        public static bool Fullscreen
        {
            get { return PlayerPrefs.GetInt(FullscreenKey, Screen.fullScreen ? 1 : 0) == 1; }
            set
            {
                PlayerPrefs.SetInt(FullscreenKey, value ? 1 : 0);
                PlayerPrefs.Save();
                Screen.fullScreen = value;
            }
        }

        /// <summary>画质档位（0 低 / 1 中 / 2 高），映射到项目现有 Quality 等级。</summary>
        public static int QualityLevel
        {
            get { return Mathf.Clamp(PlayerPrefs.GetInt(QualityKey, DefaultQuality()), 0, QualityNames.Length - 1); }
            set
            {
                int clamped = Mathf.Clamp(value, 0, QualityNames.Length - 1);
                PlayerPrefs.SetInt(QualityKey, clamped);
                PlayerPrefs.Save();
                ApplyQuality(clamped);
            }
        }

        /// <summary>进入菜单时调用一次，把存档里的设置应用到运行时。</summary>
        public static void Apply()
        {
            AudioListener.volume = Mathf.Clamp01(MasterVolume);
            ApplyQuality(QualityLevel);
        }

        private static int DefaultQuality()
        {
            int level = QualitySettings.GetQualityLevel();
            if (level <= 0) return 0;
            if (level >= QualitySettings.names.Length - 1) return QualityNames.Length - 1;
            return Mathf.Clamp(Mathf.RoundToInt(level / Mathf.Max(1f, QualitySettings.names.Length - 1f) * (QualityNames.Length - 1)), 0, QualityNames.Length - 1);
        }

        private static void ApplyQuality(int menuLevel)
        {
            int levels = QualitySettings.names.Length;
            if (levels <= 1)
            {
                QualitySettings.SetQualityLevel(0, true);
                return;
            }

            int mapped = Mathf.RoundToInt(menuLevel / (float)(QualityNames.Length - 1) * (levels - 1));
            QualitySettings.SetQualityLevel(Mathf.Clamp(mapped, 0, levels - 1), true);
        }
    }
}
