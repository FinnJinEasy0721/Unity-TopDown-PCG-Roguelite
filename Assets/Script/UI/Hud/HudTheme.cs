using UnityEngine;

namespace TopDown.UI.Hud
{
    /// <summary>
    /// 局内 HUD 的统一配色与尺寸。所有面板只引用这里的常量，
    /// 想整体换风格（例如改成夜视绿）只需要改这一个文件。
    /// </summary>
    public static class HudTheme
    {
        // 面板
        public static readonly Color PanelFill = new Color(0.035f, 0.042f, 0.048f, 0.86f);
        public static readonly Color PanelFillIdle = new Color(0.035f, 0.042f, 0.048f, 0.70f);
        public static readonly Color PanelBorder = new Color(0.84f, 0.87f, 0.83f, 0.22f);
        public static readonly Color PanelBorderActive = new Color(0.93f, 0.94f, 0.90f, 0.88f);
        public static readonly Color KeyCapFill = new Color(0.10f, 0.11f, 0.12f, 0.95f);

        // 文字
        public static readonly Color TextPrimary = new Color(0.90f, 0.92f, 0.88f, 1f);
        public static readonly Color TextDim = new Color(0.52f, 0.55f, 0.52f, 1f);
        public static readonly Color TextFaint = new Color(0.34f, 0.36f, 0.34f, 1f);

        // 强调色：警戒红 + 工业黄
        public static readonly Color Accent = new Color(0.84f, 0.19f, 0.09f, 1f);
        public static readonly Color AccentDim = new Color(0.84f, 0.19f, 0.09f, 0.32f);
        public static readonly Color Hazard = new Color(0.90f, 0.76f, 0.22f, 1f);

        // 生命值：骨白 → 琥珀 → 警戒红
        public static readonly Color HealthHigh = new Color(0.82f, 0.86f, 0.80f, 1f);
        public static readonly Color HealthMid = new Color(0.92f, 0.70f, 0.20f, 1f);
        public static readonly Color HealthLow = new Color(0.90f, 0.22f, 0.10f, 1f);
        public static readonly Color Track = new Color(1f, 1f, 1f, 0.075f);

        // 布局
        public const float CornerMargin = 36f;
        public const float PanelChamfer = 14f;
        public const float LabelSize = 11f;
        public const float ValueSize = 44f;
        public const float SmallSize = 12f;

        public static Color HealthColor(float normalized)
        {
            if (normalized > 0.55f) return Color.Lerp(HealthMid, HealthHigh, Mathf.InverseLerp(0.55f, 0.85f, normalized));
            return Color.Lerp(HealthLow, HealthMid, Mathf.InverseLerp(0.12f, 0.55f, normalized));
        }
    }
}
