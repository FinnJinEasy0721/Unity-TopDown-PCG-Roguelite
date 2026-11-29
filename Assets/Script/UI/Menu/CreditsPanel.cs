using TMPro;
using TopDown.UI.Hud;
using UnityEngine;
using UnityEngine.UI;

namespace TopDown.UI
{
    /// <summary>
    /// 制作组面板：两块并排的档案卡。
    /// 左栏是开发者档案（署名 / 学校届别 / 担任 / 联络），
    /// 右栏是项目档案（简介 / 技术参数 / AI 资产声明）。
    /// </summary>
    public sealed class CreditsPanel : MenuPanelBase
    {
        private static readonly Vector2 TopLeft = new Vector2(0f, 1f);

        // 右栏：label, value 成对排列，两列三行
        private static readonly string[,] TechRows =
        {
            { "引擎", "团结引擎 1.10.4" },
            { "渲染", "内置渲染管线" },
            { "版本", "v0.9" },
            { "平台", "Windows PC" },
            { "周期", "2026.09 — 2026.11" },
            { "开发", "单人独立制作" }
        };

        public override string PanelTitle => "制作组";

        protected override void Build()
        {
            BuildHeader();
            BuildCard();
            BuildActions();
        }

        private void BuildHeader()
        {
            TextMeshProUGUI title = MenuUi.Text(
                Area, "Title", "制作组", 34f, MenuTheme.Ink, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            title.characterSpacing = 6f;
            MenuUi.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(2f, -6f), new Vector2(420f, 44f));

            TextMeshProUGUI kicker = MenuUi.Text(
                Area, "Kicker", "CREDITS // 制作组档案", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.TopLeft);
            kicker.characterSpacing = 5f;
            MenuUi.Place(kicker.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, -48f), new Vector2(700f, 20f));

            TextMeshProUGUI meta = MenuUi.Text(
                Area, "Meta", "SINGLE DEVELOPER　·　一人制作", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.TopRight);
            meta.characterSpacing = 4f;
            MenuUi.Place(meta.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-2f, -48f), new Vector2(560f, 20f));

            Image rule = MenuUi.Image(Area, "Rule", MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.4f));
            MenuUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(4f, -76f), new Vector2(480f, 7f));
        }

        private void BuildCard()
        {
            RectTransform card = MenuUi.Rect(
                Area, "CreditsCard", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -96f), new Vector2(1420f, 600f));

            Image fill = MenuUi.Image(card, "Fill", HudArt.ChamferFill, MenuTheme.PanelFill, Image.Type.Sliced);
            MenuUi.Fill(fill.rectTransform);

            Image border = MenuUi.Image(
                card, "Border", HudArt.ChamferBorder, MenuUi.WithAlpha(MenuTheme.Ink, 0.16f), Image.Type.Sliced);
            MenuUi.Fill(border.rectTransform);

            Image accent = MenuUi.Image(card, "TopAccent", null, MenuUi.WithAlpha(MenuTheme.StampRed, 0.9f));
            MenuUi.Place(accent.rectTransform, TopLeft, TopLeft, Vector2.zero, new Vector2(200f, 3f));

            Image divider = MenuUi.Image(card, "Divider", null, MenuUi.WithAlpha(MenuTheme.Ink, 0.10f));
            MenuUi.Place(divider.rectTransform, TopLeft, TopLeft, new Vector2(516f, -40f), new Vector2(1f, 520f));

            BuildDeveloperColumn(card);
            BuildProjectColumn(card);
        }

        private void BuildDeveloperColumn(RectTransform card)
        {
            const float x = 46f;
            const float width = 430f;

            AddLine(card, "DEVELOPER // 开发者", x, -38f, width, 18f, MenuTheme.InkFaint, 6f);

            TextMeshProUGUI name = MenuUi.Text(
                card, "DevName", "费锦意", 50f, MenuTheme.Ink, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            name.characterSpacing = 6f;
            MenuUi.Place(name.rectTransform, TopLeft, TopLeft, new Vector2(x, -56f), new Vector2(width, 66f));

            TextMeshProUGUI handle = MenuUi.Text(
                card, "DevHandle", "不要浪费先生", 26f, MenuTheme.StampRedSoft, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            handle.characterSpacing = 3f;
            MenuUi.Place(handle.rectTransform, TopLeft, TopLeft, new Vector2(x, -130f), new Vector2(width, 32f));

            AddLine(card, "重庆移通学院 · 软件工程", x, -168f, width, MenuTheme.SmallSize, MenuTheme.InkSoft, 2f);
            AddLine(card, "2028 届 · 在校学生", x, -196f, width, MenuTheme.SmallSize, MenuTheme.InkSoft, 2f);

            Image rule = MenuUi.Image(card, "DevRule", MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.28f));
            MenuUi.Place(rule.rectTransform, TopLeft, new Vector2(0f, 0.5f), new Vector2(x, -240f), new Vector2(360f, 7f));

            AddLine(card, "担任 / ROLE", x, -262f, width, MenuTheme.TinySize, MenuTheme.InkFaint, 5f);

            TextMeshProUGUI role = MenuUi.Text(
                card, "DevRole", "程序 · 系统设计 · 关卡场景\nUI / HUD · 音频 · 测试",
                MenuTheme.SmallSize, MenuTheme.Ink, TextAlignmentOptions.TopLeft);
            role.characterSpacing = 1.5f;
            role.lineSpacing = 10f;
            MenuUi.Place(role.rectTransform, TopLeft, TopLeft, new Vector2(x, -282f), new Vector2(width, 60f));

            AddLine(card, "联络 / CONTACT", x, -360f, width, MenuTheme.TinySize, MenuTheme.InkFaint, 5f);

            AddContactRow(card, 0, "GITHUB", "FinnJinEasy0721", x, -382f);
            AddContactRow(card, 1, "MAIL", "3121348826@qq.com", x, -410f);

            MenuUi.Stamp(card, "Stamp", "单兵", new Vector2(0f, 0f), new Vector2(96f, 76f), 132f, -8f);
        }

        private void AddContactRow(RectTransform card, int index, string label, string value, float x, float y)
        {
            TextMeshProUGUI tag = MenuUi.Text(
                card, "ContactLabel" + index, label, MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.MidlineLeft);
            tag.characterSpacing = 3f;
            MenuUi.Place(tag.rectTransform, TopLeft, TopLeft, new Vector2(x, y), new Vector2(64f, 22f));

            TextMeshProUGUI text = MenuUi.Text(
                card, "ContactValue" + index, value, MenuTheme.SmallSize - 1f,
                MenuTheme.InkSoft, TextAlignmentOptions.MidlineLeft);
            text.characterSpacing = 1f;
            MenuUi.Place(text.rectTransform, TopLeft, TopLeft, new Vector2(x + 68f, y), new Vector2(300f, 22f));
        }

        private void BuildProjectColumn(RectTransform card)
        {
            const float x = 556f;
            const float width = 818f;

            AddLine(card, "PROJECT DOSSIER // 项目档案", x, -38f, width, 18f, MenuTheme.InkFaint, 6f);

            TextMeshProUGUI title = MenuUi.Text(
                card, "ProjectTitle", "TOP DOWN", 44f, MenuTheme.Ink, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            title.characterSpacing = 10f;
            MenuUi.Place(title.rectTransform, TopLeft, TopLeft, new Vector2(x, -56f), new Vector2(width, 56f));

            AddLine(card, "城市清剿档案 · 俯视角清剿射击", x, -116f, width, 20f, MenuTheme.InkSoft, 3f);

            TextMeshProUGUI intro = MenuUi.Text(
                card, "ProjectIntro",
                "单人潜入封锁区的商业带，在弹药、换弹节奏与夜间感染潮之间取舍，逐区清剿并撤离。",
                19f, MenuUi.WithAlpha(MenuTheme.InkSoft, 0.78f), TextAlignmentOptions.TopLeft);
            intro.lineSpacing = 8f;
            intro.characterSpacing = 1f;
            MenuUi.Place(intro.rectTransform, TopLeft, TopLeft, new Vector2(x, -152f), new Vector2(width, 76f));

            Image rule = MenuUi.Image(card, "ProjectRule", MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.28f));
            MenuUi.Place(rule.rectTransform, TopLeft, new Vector2(0f, 0.5f), new Vector2(x, -244f), new Vector2(700f, 7f));

            BuildTechGrid(card, x);

            Image noticeRule = MenuUi.Image(card, "NoticeRule", null, MenuUi.WithAlpha(MenuTheme.Ink, 0.10f));
            MenuUi.Place(noticeRule.rectTransform, TopLeft, new Vector2(0f, 0.5f), new Vector2(x, -408f), new Vector2(width, 1f));

            AddLine(card, "AI 资产声明 / AI ASSET NOTICE", x, -424f, width, MenuTheme.TinySize, MenuTheme.StampRedSoft, 4f);

            TextMeshProUGUI notice = MenuUi.Text(
                card, "AssetNotice",
                "部分美术资产由 AI Agent 生成，仅用于个人作品展示。",
                MenuTheme.SmallSize - 3f, MenuTheme.InkFaint, TextAlignmentOptions.TopLeft);
            notice.characterSpacing = 1.5f;
            MenuUi.Place(notice.rectTransform, TopLeft, TopLeft, new Vector2(x, -446f), new Vector2(width, 26f));

            TextMeshProUGUI footer = MenuUi.Text(
                card, "Footer", "本作使用团结引擎制作 · 感谢游玩", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.BottomLeft);
            footer.characterSpacing = 4f;
            MenuUi.Place(footer.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(x, 34f), new Vector2(width, 20f));
        }

        private void BuildTechGrid(RectTransform card, float x)
        {
            const float columnWidth = 416f;
            const float top = 268f;
            const float rowGap = 40f;

            int rows = TechRows.GetLength(0) / 2;
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < 2; column++)
                {
                    int index = row * 2 + column;
                    float px = x + column * columnWidth;
                    float py = -(top + row * rowGap);

                    TextMeshProUGUI label = MenuUi.Text(
                        card, "TechLabel" + index, TechRows[index, 0], MenuTheme.TinySize,
                        MenuTheme.InkFaint, TextAlignmentOptions.MidlineLeft);
                    label.characterSpacing = 4f;
                    MenuUi.Place(label.rectTransform, TopLeft, TopLeft, new Vector2(px, py), new Vector2(64f, 22f));

                    TextMeshProUGUI value = MenuUi.Text(
                        card, "TechValue" + index, TechRows[index, 1], MenuTheme.SmallSize,
                        MenuTheme.Ink, TextAlignmentOptions.MidlineLeft);
                    value.characterSpacing = 1f;
                    MenuUi.Place(
                        value.rectTransform, TopLeft, TopLeft,
                        new Vector2(px + 68f, py), new Vector2(columnWidth - 68f, 22f));
                }
            }
        }

        /// <summary>左对齐单行文字，减少重复的 Place 样板代码。</summary>
        private static void AddLine(
            RectTransform parent,
            string content,
            float x,
            float y,
            float width,
            float size,
            Color color,
            float spacing)
        {
            TextMeshProUGUI text = MenuUi.Text(
                parent, "Line_" + content, content, size, color, TextAlignmentOptions.MidlineLeft);
            text.characterSpacing = spacing;
            MenuUi.Place(text.rectTransform, TopLeft, TopLeft, new Vector2(x, y), new Vector2(width, Mathf.Max(18f, size + 4f)));
        }

        private void BuildActions()
        {
            MenuButtonRow backRow = null;
            backRow = MenuButtonRow.Create(
                Area, "BackRow", "ESC", "返回主菜单",
                new Vector2(420f, 54f), Back, () => FocusRow(backRow));
            MenuUi.Place(backRow.Rect, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(2f, 2f), new Vector2(420f, 54f));
            AddRow(backRow);
        }
    }
}
