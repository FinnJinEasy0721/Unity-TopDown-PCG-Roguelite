using UnityEngine;

namespace TopDown.Core
{
    /// <summary>
    /// 跨场景生效的表现类设置：相机环绕转速与方向、断肢开关、飙血档位。
    /// 菜单改设置时即时写入 PlayerPrefs 并同步这里的静态值；游戏开始时（包括直接打开
    /// SampleScene 调试）再由 <see cref="RuntimeInitializeOnLoadMethodAttribute"/> 从存档读回，
    /// 所以不需要在预制体上挂引导组件。
    /// </summary>
    public static class GameplaySettings
    {
        private const string YawKey = "TopDown.Settings.CameraYawSpeed";
        private const string InvertYawKey = "TopDown.Settings.InvertCameraRotation";
        private const string DismemberKey = "TopDown.Settings.Dismemberment";
        private const string BloodKey = "TopDown.Settings.BloodLevel";

        public const float YawMin = 10f;
        public const float YawMax = 240f;
        public const float YawDefault = 60f;

        /// <summary>飙血档位名称，索引即 <see cref="BloodLevel"/>。</summary>
        public static readonly string[] BloodLevelNames = { "关", "低", "中", "高" };

        public const int BloodDefault = 2;

        /// <summary>Q/E 环绕相机的角速度（度/秒）。</summary>
        public static float CameraYawSpeed { get; private set; } = YawDefault;

        /// <summary>是否反转 Q/E 的环绕方向。关闭时 Q 向右转、E 向左转。</summary>
        public static bool InvertCameraRotation { get; private set; }

        /// <summary>是否允许把丧尸的肢体打断（关闭后仍会喷血、留血泊）。</summary>
        public static bool DismembermentEnabled { get; private set; } = true;

        /// <summary>0 关 / 1 低 / 2 中 / 3 高。</summary>
        public static int BloodLevel { get; private set; } = BloodDefault;

        /// <summary>喷血、血泊、屏幕血溅的倍率；0 表示完全不显示血液。</summary>
        public static float BloodScale
        {
            get
            {
                switch (BloodLevel)
                {
                    case 0: return 0f;
                    case 1: return 0.5f;
                    case 2: return 1f;
                    default: return 1.5f;
                }
            }
        }

        public static bool BloodEnabled => BloodLevel > 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void LoadOnPlay()
        {
            CameraYawSpeed = Mathf.Clamp(PlayerPrefs.GetFloat(YawKey, YawDefault), YawMin, YawMax);
            InvertCameraRotation = PlayerPrefs.GetInt(InvertYawKey, 0) == 1;
            DismembermentEnabled = PlayerPrefs.GetInt(DismemberKey, 1) == 1;
            BloodLevel = Mathf.Clamp(PlayerPrefs.GetInt(BloodKey, BloodDefault), 0, BloodLevelNames.Length - 1);
        }

        public static void SetCameraYawSpeed(float value)
        {
            CameraYawSpeed = Mathf.Clamp(value, YawMin, YawMax);
            PlayerPrefs.SetFloat(YawKey, CameraYawSpeed);
            PlayerPrefs.Save();
        }

        public static void SetInvertCameraRotation(bool value)
        {
            InvertCameraRotation = value;
            PlayerPrefs.SetInt(InvertYawKey, value ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void SetDismemberment(bool value)
        {
            DismembermentEnabled = value;
            PlayerPrefs.SetInt(DismemberKey, value ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void SetBloodLevel(int value)
        {
            BloodLevel = Mathf.Clamp(value, 0, BloodLevelNames.Length - 1);
            PlayerPrefs.SetInt(BloodKey, BloodLevel);
            PlayerPrefs.Save();
        }
    }
}
