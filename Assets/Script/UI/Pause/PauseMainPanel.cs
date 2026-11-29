using System;
using TopDown.UI.Hud;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TopDown.UI.Pause
{
    /// <summary>
    /// 暂停主面板：左侧大字「PAUSED / 行动暂停」与现场摘要，
    /// 右侧六条行动选项。默认焦点停在「继续行动」，ESC 直接关闭。
    /// 每次进入都按「标题 → 简报卡 → 条目 → 底部提示」的阶梯依次滑入。
    /// </summary>
    public sealed class PauseMainPanel : PausePanelBase
    {
        private const float LeftWidth = 424f;
        private const float RowsX = 472f;
        private const float RowsWidth = 640f;
        private const float RowStep = PauseTheme.RowHeight + PauseTheme.RowGap;

        private TextMeshProUGUI survivalValue;
        private TextMeshProUGUI conditionValue;
        private TextMeshProUGUI stateValue;

        public override string PanelTitle => "暂停";

        protected override void Build()
        {
            BuildTitle();
            BuildConditionCard();
            BuildEntries();
            BuildFooter();
        }

        public override void OnShow()
        {
            base.OnShow();
            SetFocus(0, true);
            Refresh();
        }

        private void BuildTitle()
        {
            TextMeshProUGUI title = PauseUi.Text(
                Area, "PausedTitle", "PAUSED", PauseTheme.TitleSize, PauseTheme.TextPrimary,
                TextAlignmentOptions.TopLeft, FontStyles.Bold);
            title.characterSpacing = 14f;
            HudUi.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -6f), new Vector2(LeftWidth, 104f));
            AddIntroItem(title.rectTransform, -14f, 0f);

            Image accent = HudUi.CreateImage(Area, "Accent", HudArt.White, PauseTheme.Accent);
            HudUi.Place(accent.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(2f, -116f), new Vector2(188f, 5f));
            AddIntroItem(accent.rectTransform, -14f, 0.03f);

            TextMeshProUGUI subtitle = PauseUi.Text(
                Area, "Subtitle", "行动暂停", 24f, PauseTheme.TextDim, TextAlignmentOptions.TopLeft);
            subtitle.characterSpacing = 8f;
            HudUi.Place(subtitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(2f, -132f), new Vector2(LeftWidth, 32f));
            AddIntroItem(subtitle.rectTransform, -14f, 0.06f);

            TextMeshProUGUI serial = PauseUi.Text(
                Area, "Serial", "TD-0714 // OPERATION HELD", PauseTheme.TinySize,
                PauseTheme.TextFaint, TextAlignmentOptions.TopLeft);
            serial.characterSpacing = 3f;
            HudUi.Place(serial.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(2f, -172f), new Vector2(LeftWidth, 20f));
            AddIntroItem(serial.rectTransform, -14f, 0.09f);

            Image rule = HudUi.CreateImage(Area, "LeftRule", HudArt.White, new Color(1f, 1f, 1f, 0.12f));
            HudUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(2f, -200f), new Vector2(LeftWidth - 8f, 1f));
            AddIntroItem(rule.rectTransform, -14f, 0.12f);
        }

        private void BuildConditionCard()
        {
            RectTransform card = PauseUi.Card(
                Area, "ConditionCard",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -224f), new Vector2(LeftWidth, 196f),
                PauseTheme.CardFill, PauseTheme.Border);
            AddIntroItem((RectTransform)card.parent, -14f, 0.15f);

            conditionValue = AddField(card, "Condition", "时段 / 天气", "—", -18f, 18f);
            survivalValue = AddField(card, "Survival", "已存活", "00:00", -76f, 28f);
            stateValue = AddField(card, "State", "状态", "行动中", -138f, 18f);

            // 右上角呼吸小菱形：提示「时间已停住」
            Image pulse = HudUi.CreateImage(card, "HoldPulse", HudArt.White, PauseTheme.Accent);
            HudUi.Place(pulse.rectTransform, new Vector2(1f, 1f), new Vector2(0.5f, 0.5f),
                new Vector2(-24f, -24f), new Vector2(9f, 9f));
            pulse.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            pulse.gameObject.AddComponent<PausePulseGraphic>().Configure(0.28f, 1f, 2.2f);
        }

        private static TextMeshProUGUI AddField(
            RectTransform card,
            string name,
            string label,
            string value,
            float y,
            float valueSize)
        {
            TextMeshProUGUI labelText = PauseUi.Text(
                card, name + "Label", label, PauseTheme.TinySize, PauseTheme.TextFaint,
                TextAlignmentOptions.TopLeft);
            labelText.characterSpacing = 2f;
            HudUi.Place(labelText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(20f, y), new Vector2(120f, 18f));

            TextMeshProUGUI valueText = PauseUi.Text(
                card, name + "Value", value, valueSize, PauseTheme.TextPrimary,
                TextAlignmentOptions.TopLeft);
            HudUi.Place(valueText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(132f, y - 1f), new Vector2(276f, valueSize + 6f));

            return valueText;
        }

        private void BuildEntries()
        {
            // 左右两栏之间的极细分隔线
            Image divider = HudUi.CreateImage(Area, "Divider", HudArt.White, new Color(1f, 1f, 1f, 0.10f));
            HudUi.Place(divider.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(LeftWidth + 24f, 0f), new Vector2(1f, 480f));
            AddIntroItem(divider.rectTransform, 0f, 0.15f);

            float top = -40f;
            AddEntry("01", "继续行动", "CONTINUE", top, 0.20f, () => Pause?.Close());
            AddEntry("02", "战况简报", "SITUATION", top - RowStep, 0.23f, () => Pause?.ShowStatus());
            AddEntry("03", "设置", "OPTIONS", top - RowStep * 2f, 0.26f, () => Pause?.ShowOptions());
            AddEntry("04", "重新开始本关", "RESTART", top - RowStep * 3f, 0.29f, () => Pause?.RequestRestart());
            AddEntry("05", "返回主菜单", "MAIN MENU", top - RowStep * 4f, 0.32f, () => Pause?.RequestMainMenu());
            AddEntry("06", "退出游戏", "QUIT", top - RowStep * 5f, 0.35f, () => Pause?.RequestQuit());
        }

        private void AddEntry(string index, string title, string hint, float y, float delay, Action action)
        {
            PauseRow row = null;
            row = PauseRow.Create(
                Area, "Entry_" + index, index, title, hint,
                new Vector2(RowsWidth, PauseTheme.RowHeight),
                () =>
                {
                    Pause?.PlayClick();
                    action?.Invoke();
                },
                () =>
                {
                    Pause?.PlayHover();
                    if (row != null) FocusRow(row);
                });

            HudUi.Place(row.Rect, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(RowsX, y), new Vector2(RowsWidth, PauseTheme.RowHeight));
            AddIntroItem(row.Rect, 18f, delay);
            AddRow(row);
        }

        private void BuildFooter()
        {
            TextMeshProUGUI hint = PauseUi.KeyHint(
                Area, "KeyHint", "W/S  选择      Enter  确认      ESC  继续行动");
            HudUi.Place(hint.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(2f, 0f), new Vector2(640f, 20f));
            AddIntroItem(hint.rectTransform, 0f, 0.42f);
        }

        private void Refresh()
        {
            PauseModel model = Pause?.Model;
            if (model == null) return;

            if (conditionValue != null) conditionValue.text = model.TimeOfDayText + " · " + model.WeatherText;
            if (survivalValue != null) survivalValue.text = model.SurvivedText;
            if (stateValue != null) stateValue.text = model.StateText;
        }
    }
}
