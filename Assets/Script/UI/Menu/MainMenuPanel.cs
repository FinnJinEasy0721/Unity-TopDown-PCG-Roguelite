using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TopDown.UI
{
    /// <summary>
    /// 面板一：主菜单首页。左侧是标题与五条行动条目，右侧挂一张行动简报卡。
    /// 版式按「左操作、右情报」分区：左列全部可点，右列只读，避免视线左右来回跳。
    /// </summary>
    public sealed class MainMenuPanel : MenuPanelBase
    {
        private const float RowWidth = 720f;
        private const float RowHeight = 74f;
        private const float RowGap = 6f;
        private const float RowsTop = -276f;

        private static readonly string[] BriefingLines =
        {
            "城区 · 商业带（封锁第 41 天）",
            "活体感染 · 夜间活跃",
            "清剿完毕后前往撤离点",
            "待命 · 等待行动指令"
        };

        private static readonly string[] BriefingLabels =
        {
            "区域", "威胁", "目标", "状态"
        };

        public override string PanelTitle => "主菜单";

        protected override void Build()
        {
            BuildColumnRule();
            BuildTitleBlock();
            BuildButtons();
            BuildBriefingCard();
            BuildAbstract();
            BuildHint();
            BuildProfileEntry();
        }

        /// <summary>两栏之间的标尺：一条细竖线 + 每 50px 一道刻度，把"左操作 / 右情报"分开。</summary>
        private void BuildColumnRule()
        {
            // 所有装饰都塞进同一个容器：入场动画按顶层元素错峰，装饰只算一个
            RectTransform group = MenuUi.Stretch(Area, "ColumnRuleGroup");

            Image line = MenuUi.Image(group, "Rule", null, MenuUi.WithAlpha(MenuTheme.Ink, 0.10f));
            MenuUi.Place(line.rectTransform, new Vector2(0f, 1f), new Vector2(0.5f, 1f),
                new Vector2(772f, -8f), new Vector2(1f, 748f));

            for (int i = 0; i < 15; i++)
            {
                bool major = i % 5 == 0;
                Image tick = MenuUi.Image(group, "Tick" + i, null,
                    MenuUi.WithAlpha(MenuTheme.Ink, major ? 0.30f : 0.14f));
                MenuUi.Place(tick.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
                    new Vector2(772f, -12f - i * 50f), new Vector2(major ? 10f : 5f, 1f));
            }
        }

        // ───────────────────────── 标题 ─────────────────────────

        private void BuildTitleBlock()
        {
            TextMeshProUGUI kicker = MenuUi.Text(
                Area, "Kicker", "行动档案 // OPERATION DOSSIER", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.MidlineLeft);
            kicker.characterSpacing = 9f;
            MenuUi.Place(kicker.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -4f), new Vector2(700f, 22f));

            TextMeshProUGUI title = MenuUi.Text(
                Area, "Title", Root.Title, MenuTheme.TitleSize,
                MenuTheme.InkStrong, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            title.characterSpacing = 10f;
            title.lineSpacing = -12f;
            // 标题永远是单行：中文长标题按可用宽度自动缩小，绝不折行/压到右栏
            title.enableWordWrapping = false;
            MenuUi.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(4f, -26f), new Vector2(780f, 148f));

            const float maxTitleWidth = 716f;
            Vector2 preferred = title.GetPreferredValues(Root.Title);
            if (preferred.x > maxTitleWidth)
            {
                title.fontSize = Mathf.Max(56f, MenuTheme.TitleSize * maxTitleWidth / preferred.x);
            }

            title.gameObject.AddComponent<MenuTypewriter>().Play(Root.Title);

            // 场景没有填副标题时用英文代号占位，避免标题下面留一条空白
            string subtitleText = string.IsNullOrWhiteSpace(Root.Subtitle) ? "TOP DOWN" : Root.Subtitle;
            TextMeshProUGUI subtitle = MenuUi.Text(
                Area, "Subtitle", subtitleText, MenuTheme.SubtitleSize,
                MenuTheme.InkSoft, TextAlignmentOptions.MidlineLeft);
            subtitle.characterSpacing = 14f;
            subtitle.enableWordWrapping = false;
            MenuUi.Place(subtitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -176f), new Vector2(700f, 44f));

            // 标题下方的警戒带：把标题区"封"起来，也是红黑配色的第一处强调
            RawImage band = MenuUi.HazardBand(Area, "HazardRule");
            MenuUi.Place(band.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(12f, -232f), new Vector2(520f, 14f));

            // 从 0 长到 520，跟着标题一起"拉"出来
            band.gameObject.AddComponent<MenuRevealBar>().Play(520f, 0.22f);
        }

        // ───────────────────────── 条目 ─────────────────────────

        private void BuildButtons()
        {
            AddButton("01", "单人游戏", "SOLO", 0, Root.OpenModeSelect);
            AddButton("02", "多人游戏", "MULTIPLAYER", 1, Root.OpenOnlineRoomList);
            AddButton("03", "选项", "OPTIONS", 2, Root.OpenOptions);
            AddButton("04", "退出游戏", "QUIT", 3, Root.QuitGame);
            AddButton("05", "制作组", "CREDITS", 4, Root.OpenCredits);
        }

        private float RowY(int index)
        {
            return RowsTop - (RowHeight + RowGap) * index;
        }

        private MenuButtonRow AddButton(string index, string text, string code, int slot, Action action)
        {
            MenuButtonRow row = null;
            row = MenuButtonRow.Create(
                Area,
                "Button_" + index,
                index,
                text,
                new Vector2(RowWidth, RowHeight),
                action,
                () => FocusRow(row),
                code,
                MenuTheme.ButtonSize,
                132f);

            PlaceRow(row, RowY(slot));
            row.SetValueColor(MenuTheme.InkFaint);
            AddRow(row);
            return row;
        }

        private void AddDisabledButton(string index, string text, string value, int slot)
        {
            MenuButtonRow row = MenuButtonRow.Create(
                Area,
                "Button_" + index,
                index,
                text,
                new Vector2(RowWidth, RowHeight),
                null,
                null,
                value,
                MenuTheme.ButtonSize,
                132f);

            PlaceRow(row, RowY(slot));
            row.SetInteractable(false);
            row.SetValueColor(MenuUi.WithAlpha(MenuTheme.InkFaint, 0.85f));
            // 不加进焦点列表：键盘导航会直接跳过它
        }

        private static void PlaceRow(MenuButtonRow row, float y)
        {
            RectTransform rect = row.Rect;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(0f, y);
            rect.sizeDelta = new Vector2(RowWidth, RowHeight);
        }

        // ───────────────────────── 行动简报（右栏） ─────────────────────────

        private void BuildBriefingCard()
        {
            RectTransform card = MenuUi.SectionCard(
                Area, "BriefingCard", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(800f, -8f), new Vector2(804f, 556f), 180f);

            TextMeshProUGUI kicker = MenuUi.Text(
                card, "Kicker", "OPERATION BRIEF", MenuTheme.TinySize,
                MenuTheme.StampRedSoft, TextAlignmentOptions.TopLeft);
            kicker.characterSpacing = 9f;
            MenuUi.Place(kicker.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(34f, -30f), new Vector2(420f, 20f));

            TextMeshProUGUI heading = MenuUi.Text(
                card, "Heading", "行动简报", 40f, MenuTheme.InkStrong,
                TextAlignmentOptions.TopLeft, FontStyles.Bold);
            heading.characterSpacing = 6f;
            MenuUi.Place(heading.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(32f, -52f), new Vector2(460f, 52f));

            TextMeshProUGUI code = MenuUi.Text(
                card, "SectorCode", "SECTOR 07", 22f, MenuTheme.InkFaint,
                TextAlignmentOptions.MidlineRight);
            code.characterSpacing = 6f;
            MenuUi.Place(code.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-34f, -62f), new Vector2(280f, 30f));

            Image rule = MenuUi.Image(card, "Rule", MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.30f));
            MenuUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(34f, -132f), new Vector2(736f, 7f));

            for (int i = 0; i < BriefingLines.Length; i++)
            {
                float y = -154f - i * 46f;

                TextMeshProUGUI label = MenuUi.Text(
                    card, "Label" + i, BriefingLabels[i], 19f,
                    MenuUi.WithAlpha(MenuTheme.InkFaint, 0.95f), TextAlignmentOptions.MidlineLeft);
                label.characterSpacing = 4f;
                MenuUi.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(34f, y), new Vector2(140f, 30f));

                TextMeshProUGUI value = MenuUi.Text(
                    card, "Value" + i, BriefingLines[i], 24f,
                    MenuTheme.Ink, TextAlignmentOptions.MidlineLeft);
                value.characterSpacing = 1.5f;
                value.enableWordWrapping = false;
                MenuUi.Place(value.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(196f, y), new Vector2(570f, 30f));

                if (i < BriefingLines.Length - 1)
                {
                    Image hair = MenuUi.Image(card, "Hair" + i, MenuArt.InkLine,
                        MenuUi.WithAlpha(MenuTheme.Ink, 0.09f));
                    MenuUi.Place(hair.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                        new Vector2(34f, y - 23f), new Vector2(736f, 5f));
                }
            }

            BuildThreat(card, -344f);
            BuildSignal(card);
        }

        private void BuildThreat(RectTransform card, float y)
        {
            TextMeshProUGUI label = MenuUi.Text(
                card, "ThreatLabel", "威胁等级", 19f,
                MenuUi.WithAlpha(MenuTheme.InkFaint, 0.95f), TextAlignmentOptions.MidlineLeft);
            label.characterSpacing = 4f;
            MenuUi.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(34f, y), new Vector2(140f, 30f));

            Image track = MenuUi.Image(card, "ThreatTrack", null, MenuUi.WithAlpha(MenuTheme.Ink, 0.12f));
            MenuUi.Place(track.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(196f, y - 14f), new Vector2(420f, 6f));

            Image fill = MenuUi.Image(card, "ThreatFill", null, MenuTheme.StampRed);
            MenuUi.Place(fill.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(196f, y - 14f), new Vector2(420f * 0.74f, 6f));

            TextMeshProUGUI value = MenuUi.Text(
                card, "ThreatValue", "HIGH · 74", 19f, MenuTheme.StampRedSoft,
                TextAlignmentOptions.MidlineRight);
            value.characterSpacing = 2f;
            MenuUi.Place(value.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-34f, y), new Vector2(220f, 30f));
        }

        private void BuildSignal(RectTransform card)
        {
            Image dot = MenuUi.Image(card, "LiveDot", MenuArt.SoftCircle, MenuTheme.StampRedSoft);
            MenuUi.Place(dot.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0.5f),
                new Vector2(36f, 44f), new Vector2(12f, 12f));
            dot.gameObject.AddComponent<MenuPulse>();

            TextMeshProUGUI signal = MenuUi.Text(
                card, "Signal", "SIGNAL ACTIVE　·　作战室在线", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.MidlineLeft);
            signal.characterSpacing = 4f;
            MenuUi.Place(signal.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(58f, 34f), new Vector2(420f, 20f));

            // 右下角一个巨大的淡编号，给空着的地方一点体积感
            TextMeshProUGUI serial = MenuUi.Text(
                card, "BigSerial", "07", 116f, MenuUi.WithAlpha(MenuTheme.Ink, 0.055f),
                TextAlignmentOptions.BottomRight, FontStyles.Bold);
            serial.characterSpacing = 4f;
            MenuUi.Place(serial.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-28f, 12f), new Vector2(220f, 130f));
        }

        // ───────────────────────── 摘要与提示 ─────────────────────────

        private void BuildAbstract()
        {
            Image bar = MenuUi.Image(Area, "AbstractBar", null, MenuUi.WithAlpha(MenuTheme.StampRed, 0.85f));
            MenuUi.Place(bar.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(800f, -600f), new Vector2(3f, 86f));

            TextMeshProUGUI body = MenuUi.Text(
                Area, "Abstract",
                "本档案记录了城区封锁后的第四十一天。\n撤离通道已封闭，幸存者据点位于商业带地下停车场。\n清剿行动由单人执行，禁止留下影像资料。",
                19f, MenuUi.WithAlpha(MenuTheme.InkSoft, 0.86f), TextAlignmentOptions.TopLeft);
            body.lineSpacing = 18f;
            body.characterSpacing = 1.5f;
            MenuUi.Place(body.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(818f, -598f), new Vector2(786f, 110f));

            TextMeshProUGUI meta = MenuUi.Text(
                Area, "AbstractMeta", "档案 07　·　抄送 作战室　·　分级 绝密", MenuTheme.TinySize,
                MenuUi.WithAlpha(MenuTheme.InkFaint, 0.8f), TextAlignmentOptions.TopLeft);
            meta.characterSpacing = 4f;
            MenuUi.Place(meta.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(818f, -716f), new Vector2(786f, 22f));
        }

        private void BuildHint()
        {
            TextMeshProUGUI hint = MenuUi.Text(
                Area, "Hint", "W/S 或 ↑/↓ 选择　·　Enter 确认　·　鼠标可直接点击",
                MenuTheme.TinySize, MenuUi.WithAlpha(MenuTheme.InkFaint, 0.9f), TextAlignmentOptions.BottomLeft);
            hint.characterSpacing = 3f;
            MenuUi.Place(hint.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(10f, 4f), new Vector2(760f, 22f));
        }

        /// <summary>右下角的用户设置入口：显示当前战斗代号，点进去改昵称。</summary>
        private void BuildProfileEntry()
        {
            MenuButtonRow row = null;
            row = MenuButtonRow.Create(
                Area,
                "Button_Profile",
                "ID",
                "用户设置",
                new Vector2(340f, 56f),
                Root.OpenProfile,
                () => FocusRow(row),
                "CALLSIGN",
                MenuTheme.SmallSize,
                150f);

            RectTransform rect = row.Rect;
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(1f, 0f);
            rect.anchoredPosition = new Vector2(-6f, 0f);
            rect.sizeDelta = new Vector2(340f, 56f);

            row.SetValueColor(MenuTheme.InkFaint);
            AddRow(row);
        }
    }
}
