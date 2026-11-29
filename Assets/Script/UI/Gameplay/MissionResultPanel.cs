using TMPro;
using TopDown.Core;
using TopDown.Gameplay;
using TopDown.UI.Hud;
using TopDown.UI.Pause;
using UnityEngine;

namespace TopDown.UI
{
    /// <summary>
    /// 结算页内容：结果大标题 + 四项数据 + 重新开始 / 返回主菜单。
    /// 数据由 <see cref="MissionResultRoot"/> 在显示前通过 <see cref="Apply"/> 注入，
    /// 布局与暂停菜单同源（PausePanelBase 的标题区与入场动效）。
    /// </summary>
    public sealed class MissionResultPanel : PausePanelBase
    {
        private const float StatCellWidth = 258f;
        private const float StatCellGap = 26f;

        private TextMeshProUGUI kicker;
        private TextMeshProUGUI title;
        private TextMeshProUGUI subtitle;
        private TextMeshProUGUI note;

        private readonly TextMeshProUGUI[] statValues = new TextMeshProUGUI[4];
        private readonly TextMeshProUGUI[] statLabels = new TextMeshProUGUI[4];

        private MissionReport report;
        private bool hasReport;

        public override string PanelTitle => "行动结算";

        /// <summary>结算页没有上一级，只能选按钮。</summary>
        public override bool CanGoBack => false;

        protected override void Build()
        {
            kicker = PauseUi.Text(Area, "Kicker", "MISSION REPORT", PauseTheme.TinySize,
                PauseTheme.TextFaint, TextAlignmentOptions.TopLeft);
            kicker.characterSpacing = 8f;
            HudUi.Place(kicker.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(2f, -2f), new Vector2(ContentWidth, 20f));
            AddIntroItem(kicker.rectTransform, -14f);

            title = PauseUi.Text(Area, "Title", "行动失败", 64f,
                PauseTheme.Accent, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            title.characterSpacing = 10f;
            HudUi.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -22f), new Vector2(ContentWidth, 82f));
            AddIntroItem(title.rectTransform, -20f);

            subtitle = PauseUi.Text(Area, "Subtitle", "", PauseTheme.SmallSize,
                PauseTheme.TextDim, TextAlignmentOptions.TopLeft);
            subtitle.characterSpacing = 1.5f;
            HudUi.Place(subtitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(2f, -108f), new Vector2(ContentWidth, 24f));
            AddIntroItem(subtitle.rectTransform, -12f);

            UnityEngine.UI.Image rule = HudUi.CreateImage(Area, "Rule", HudArt.White,
                new Color(1f, 1f, 1f, 0.16f));
            HudUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -140f), new Vector2(ContentWidth, 2f));

            BuildStatRow();
            BuildButtons();

            note = PauseUi.Text(Area, "Note", "", PauseTheme.TinySize,
                PauseTheme.TextFaint, TextAlignmentOptions.BottomLeft);
            note.characterSpacing = 2f;
            HudUi.Place(note.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(2f, 118f), new Vector2(ContentWidth, 20f));
        }

        private void BuildStatRow()
        {
            for (int i = 0; i < 4; i++)
            {
                float x = i * (StatCellWidth + StatCellGap);

                UnityEngine.RectTransform cell = HudUi.CreateRect(Area, "Stat" + i);
                HudUi.Place(cell, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, -170f), new Vector2(StatCellWidth, 104f));

                UnityEngine.UI.Image bar = HudUi.CreateImage(cell, "Bar", HudArt.White,
                    PauseTheme.WithAlpha(PauseTheme.Accent, 0.55f));
                HudUi.Place((UnityEngine.RectTransform)bar.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    Vector2.zero, new Vector2(36f, 2f));

                statLabels[i] = PauseUi.Text(cell, "Label", "", PauseTheme.TinySize,
                    PauseTheme.TextFaint, TextAlignmentOptions.TopLeft);
                statLabels[i].characterSpacing = 5f;
                HudUi.Place(statLabels[i].rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(0f, -12f), new Vector2(StatCellWidth, 18f));

                statValues[i] = PauseUi.Text(cell, "Value", "—", 42f,
                    PauseTheme.TextPrimary, TextAlignmentOptions.TopLeft);
                statValues[i].characterSpacing = 2f;
                HudUi.Place(statValues[i].rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(0f, -34f), new Vector2(StatCellWidth, 56f));

                AddIntroItem(cell, 16f, 0.10f + i * 0.05f);
            }
        }

        private void BuildButtons()
        {
            PauseButton restart = null;
            restart = PauseButton.Create(
                Area, "RestartButton", "重新开始",
                new Vector2(300f, 56f),
                PauseTheme.CardFill, PauseTheme.Border, PauseTheme.AccentWash,
                () => (Navigator as MissionResultRoot)?.RequestRestart(),
                () => FocusRow(restart));

            HudUi.Place(restart.Rect, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(0f, 0f), new Vector2(300f, 56f));
            AddRow(restart);
            AddIntroItem(restart.Rect, 18f, 0.32f);

            PauseButton toMenu = null;
            toMenu = PauseButton.Create(
                Area, "MainMenuButton", "返回主菜单",
                new Vector2(300f, 56f),
                PauseTheme.CardFill, PauseTheme.Border, PauseTheme.AccentWash,
                () => (Navigator as MissionResultRoot)?.RequestMainMenu(),
                () => FocusRow(toMenu));

            HudUi.Place(toMenu.Rect, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(320f, 0f), new Vector2(300f, 56f));
            AddRow(toMenu);
            AddIntroItem(toMenu.Rect, 18f, 0.36f);
        }

        /// <summary>注入本局统计并刷新文字。</summary>
        public void Apply(MissionReport value)
        {
            report = value;
            hasReport = true;
            Refresh();
        }

        private void Refresh()
        {
            if (!hasReport) return;

            bool victory = report.Victory;

            if (title != null)
            {
                title.text = victory ? "撤离成功" : "行动失败";
                title.color = victory ? HudTheme.HealthHigh : PauseTheme.Accent;
            }

            if (kicker != null)
            {
                kicker.text = $"任务简报 // {GameModeSelection.DisplayName(report.Mode)}";
            }

            if (subtitle != null)
            {
                subtitle.text = victory
                    ? "已抵达撤离点并完成驻留，本次行动结束。"
                    : "单兵失联 —— " + (string.IsNullOrEmpty(report.FailureReason) ? "单兵阵亡" : report.FailureReason);
                subtitle.color = victory
                    ? PauseTheme.WithAlpha(HudTheme.HealthHigh, 0.9f)
                    : PauseTheme.TextDim;
            }

            switch (report.Mode)
            {
                case GameMode.Escape:
                    SetStat(0, "撤离驻留", $"{report.EscapeSeconds:0.0} / {report.EscapeGoal:0}s");
                    SetStat(1, "波次", report.Waves.ToString("00"));
                    SetStat(2, "击杀", report.Kills.ToString("00"));
                    SetStat(3, "存活时长", FormatDuration(report.SurvivalSeconds));
                    if (note != null) note.text = "离开撤离区会暂停驻留计时，计时不清零。";
                    break;

                default:
                    SetStat(0, "到达波次", report.Waves.ToString("00"));
                    SetStat(1, "击杀", report.Kills.ToString("00"));
                    SetStat(2, "存活时长", FormatDuration(report.SurvivalSeconds));
                    SetStat(3, "峰值同屏", report.PeakAlive.ToString("00"));
                    if (note != null) note.text = "清空场上丧尸后 3 秒进入下一波，最迟 20 秒强制推进。";
                    break;
            }
        }

        private void SetStat(int index, string label, string value)
        {
            if (index < 0 || index >= statValues.Length) return;

            if (statLabels[index] != null) statLabels[index].text = label;
            if (statValues[index] != null) statValues[index].text = value;
        }

        private static string FormatDuration(float seconds)
        {
            if (seconds < 60f) return $"{seconds:0.0}s";

            int minutes = Mathf.FloorToInt(seconds / 60f);
            float rest = seconds - minutes * 60f;
            return $"{minutes:00}:{rest:00.0}";
        }
    }
}
