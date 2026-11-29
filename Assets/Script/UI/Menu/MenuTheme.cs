using TMPro;
using UnityEngine;

namespace TopDown.UI
{
    /// <summary>
    /// 主菜单的配色、字号与版式常量。整体与局内暂停菜单同一套语言：
    /// 近黑背景 + 深色斜切玻璃面板 + 骨白字 + 警戒红强调。
    /// 只放常量与字体引用，不含任何状态逻辑。
    /// </summary>
    public static class MenuTheme
    {
        /// <summary>版式参考分辨率，CanvasScaler 按它等比缩放。</summary>
        public const float ReferenceWidth = 1920f;
        public const float ReferenceHeight = 1080f;

        // 正文：深色面板上的骨白字。InkStrong 只用于正在被操作的那一行。
        public static readonly Color Ink = new Color32(0xE6, 0xEA, 0xE0, 0xFF);
        public static readonly Color InkStrong = new Color32(0xFA, 0xFC, 0xF6, 0xFF);
        public static readonly Color InkSoft = new Color32(0xA8, 0xAE, 0xA5, 0xFF);
        public static readonly Color InkFaint = new Color32(0x74, 0x7B, 0x73, 0xFF);

        // 面板与更深的底色（Paper 仍保留语义：卡片/开关的空心内部）
        public static readonly Color Paper = new Color32(0x0B, 0x0D, 0x0E, 0xFF);
        public static readonly Color PaperShade = new Color32(0x12, 0x15, 0x17, 0xFF);
        public static readonly Color Desk = new Color32(0x05, 0x06, 0x07, 0xFF);
        public static readonly Color PanelFill = new Color32(0x08, 0x0A, 0x0B, 0xFA);
        public static readonly Color PanelBorder = new Color32(0xD6, 0xDE, 0xD6, 0x38);

        // 卡片：比面板底亮一档，靠描边与顶部红线从底色里"浮"起来
        public static readonly Color CardFill = new Color32(0x0E, 0x12, 0x15, 0xFF);
        public static readonly Color CardBorder = new Color32(0xC8, 0xD2, 0xC9, 0x24);

        // 警戒红：与暂停菜单的 Accent 同源
        public static readonly Color StampRed = new Color32(0xD6, 0x30, 0x17, 0xFF);
        public static readonly Color StampRedSoft = new Color32(0xF0, 0x54, 0x3C, 0xFF);

        // 警戒带里的黄
        public static readonly Color AlertAmber = new Color32(0xE8, 0xB3, 0x2C, 0xFF);

        // 编号/坐标这类次要信息
        public static readonly Color InkType = new Color32(0x7A, 0x80, 0x78, 0xFF);

        // 字号
        public const float TitleSize = 118f;
        public const float SubtitleSize = 30f;
        public const float ButtonSize = 40f;
        public const float HeadingSize = 42f;
        public const float BodySize = 22f;
        public const float SmallSize = 19f;
        public const float TinySize = 15f;

        /// <summary>菜单统一字体，由组合根在构建界面前注入（未注入时回落到 TMP 默认字体 + 中文 fallback）。</summary>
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
    }
}
