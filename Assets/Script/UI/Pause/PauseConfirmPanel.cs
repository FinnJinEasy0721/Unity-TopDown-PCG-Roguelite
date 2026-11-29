using System;
using TopDown.UI.Hud;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TopDown.UI.Pause
{
    /// <summary>
    /// 二次确认卡：重新开始、返回主菜单、退出游戏都先走这里。
    /// 焦点默认停在「取消」上，误按回车不会把行动丢掉。
    /// </summary>
    public sealed class PauseConfirmPanel : PausePanelBase
    {
        private TextMeshProUGUI titleText;
        private TextMeshProUGUI messageText;
        private TextMeshProUGUI kickerText;

        private string pendingTitle = "确认操作";
        private string pendingMessage = "";
        private Action pendingConfirm;

        public override string PanelTitle => "确认";

        public void Configure(string title, string message, Action confirm)
        {
            pendingTitle = string.IsNullOrEmpty(title) ? "确认操作" : title;
            pendingMessage = message ?? "";
            pendingConfirm = confirm;

            if (gameObject.activeInHierarchy) Apply();
        }

        protected override void Build()
        {
            BuildHeader("CONFIRM", "二次确认 // IRREVERSIBLE");
            BuildBackHint("ESC  取消");

            RectTransform card = PauseUi.Card(
                Area, "ConfirmCard",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -8f), new Vector2(796f, 352f),
                PauseTheme.CardFill, PauseTheme.BorderStrong);

            Image bar = HudUi.CreateImage(card, "Accent", HudArt.White, PauseTheme.Accent);
            HudUi.Place(bar.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -22f), new Vector2(5f, 52f));
            bar.gameObject.AddComponent<PausePulseGraphic>().Configure(0.4f, 1f, 1.6f);

            kickerText = PauseUi.Text(
                card, "Kicker", "IRREVERSIBLE ACTION", PauseTheme.TinySize, PauseTheme.Accent,
                TextAlignmentOptions.TopLeft);
            kickerText.characterSpacing = 4f;
            HudUi.Place(kickerText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(26f, -18f), new Vector2(520f, 20f));

            titleText = PauseUi.Text(
                card, "Title", "确认操作", PauseTheme.HeadingSize, PauseTheme.TextPrimary,
                TextAlignmentOptions.TopLeft, FontStyles.Bold);
            titleText.characterSpacing = 4f;
            HudUi.Place(titleText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(26f, -44f), new Vector2(730f, 40f));

            messageText = PauseUi.Text(
                card, "Message", "", PauseTheme.SmallSize, PauseTheme.TextDim,
                TextAlignmentOptions.TopLeft, FontStyles.Normal, true);
            HudUi.Place(messageText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(26f, -104f), new Vector2(730f, 66f));

            PauseButton confirm = null;
            confirm = PauseButton.Create(
                card, "ConfirmButton", "确认执行",
                new Vector2(352f, 56f),
                PauseTheme.WithAlpha(PauseTheme.Accent, 0.16f),
                PauseTheme.WithAlpha(PauseTheme.Accent, 0.55f),
                PauseTheme.WithAlpha(PauseTheme.Accent, 0.34f),
                () =>
                {
                    Pause?.PlayClick();
                    Pause?.RunConfirmed(pendingConfirm);
                },
                () => Hover(confirm));
            HudUi.Place(confirm.Rect, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(26f, 26f), new Vector2(352f, 56f));
            AddRow(confirm);

            PauseButton cancel = null;
            cancel = PauseButton.Create(
                card, "CancelButton", "取消",
                new Vector2(352f, 56f),
                PauseTheme.CardFillSoft,
                PauseTheme.Border,
                PauseTheme.WithAlpha(PauseTheme.TextPrimary, 0.18f),
                () =>
                {
                    Pause?.PlayBack();
                    Pause?.Back(this);
                },
                () => Hover(cancel));
            HudUi.Place(cancel.Rect, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(418f, 26f), new Vector2(352f, 56f));
            AddRow(cancel);
        }

        /// <summary>鼠标悬停：与键盘移动保持一致的音效 + 焦点高亮。</summary>
        private void Hover(IMenuRow row)
        {
            Pause?.PlayHover();
            FocusRow(row);
        }

        public override void OnShow()
        {
            base.OnShow();
            Apply();
            // 默认停在「取消」，确认需要主动往下选一格
            SetFocus(1, true);
        }

        private void Apply()
        {
            if (titleText != null) titleText.text = pendingTitle;
            if (messageText != null) messageText.text = pendingMessage;
        }
    }
}
