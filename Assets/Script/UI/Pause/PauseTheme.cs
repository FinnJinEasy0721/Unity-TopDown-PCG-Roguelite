using TMPro;
using UnityEngine;

namespace TopDown.UI.Pause
{
    /// <summary>
    /// 暂停菜单的配色、字号与字体。整体沿用局内 HUD 的战术风
    /// （黑玻璃面板 + 骨白字 + 警戒红强调），与 <c>TopDown.UI.Hud.HudTheme</c> 同源但不共享状态：
    /// 暂停菜单在场景根上，没有 HUD 预制体的字体引用，所以自己注入一次字体。
    /// </summary>
    public static class PauseTheme
    {
        // 面板
        public static readonly Color PanelFill = new Color(0.035f, 0.042f, 0.048f, 0.95f);
        public static readonly Color CardFill = new Color(0.055f, 0.063f, 0.070f, 0.92f);
        public static readonly Color CardFillSoft = new Color(0.070f, 0.078f, 0.084f, 0.85f);
        public static readonly Color Border = new Color(0.84f, 0.87f, 0.83f, 0.30f);
        public static readonly Color BorderStrong = new Color(0.93f, 0.94f, 0.90f, 0.85f);

        // 文字
        public static readonly Color TextPrimary = new Color(0.90f, 0.92f, 0.88f, 1f);
        public static readonly Color TextDim = new Color(0.55f, 0.58f, 0.55f, 1f);
        public static readonly Color TextFaint = new Color(0.36f, 0.38f, 0.36f, 1f);

        // 强调
        public static readonly Color Accent = new Color(0.84f, 0.19f, 0.09f, 1f);
        public static readonly Color AccentSoft = new Color(0.84f, 0.19f, 0.09f, 0.40f);
        public static readonly Color AccentWash = new Color(0.84f, 0.19f, 0.09f, 0.10f);
        public static readonly Color Hazard = new Color(0.90f, 0.76f, 0.22f, 1f);
        public static readonly Color Track = new Color(1f, 1f, 1f, 0.085f);

        // 版式
        public const float ReferenceWidth = 1920f;
        public const float ReferenceHeight = 1080f;
        public const float PanelWidth = 1200f;
        public const float PanelHeight = 680f;
        public const float RowHeight = 62f;
        public const float RowGap = 6f;

        public const float TitleSize = 84f;
        public const float HeadingSize = 30f;
        public const float RowSize = 28f;
        public const float BodySize = 20f;
        public const float SmallSize = 14f;
        public const float TinySize = 12f;
        public const float ValueSize = 40f;

        /// <summary>暂停菜单字体，由 <see cref="PauseRoot"/> 在构建界面前注入。</summary>
        public static TMP_FontAsset Font { get; private set; }

        public static void UseFont(TMP_FontAsset font)
        {
            Font = font != null ? font : TMP_Settings.defaultFontAsset;
        }

        public static TMP_FontAsset ResolveFont()
        {
            if (Font == null) Font = TMP_Settings.defaultFontAsset;
            return Font;
        }

        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }
    }
}
