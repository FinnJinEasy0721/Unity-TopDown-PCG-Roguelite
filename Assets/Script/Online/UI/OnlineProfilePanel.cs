using System.Collections;
using TMPro;
using TopDown.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TopDown.Online.UI
{
    /// <summary>
    /// 主菜单右下角「用户设置」：只放一项——战斗代号（昵称）。
    /// 用 TMP_InputField 而不是自绘输入，是为了让中文输入法正常工作。
    /// </summary>
    public sealed class OnlineProfilePanel : MenuPanelBase
    {
        private TMP_InputField field;
        private TextMeshProUGUI counter;
        private TextMeshProUGUI error;
        private bool committed;

        public override string PanelTitle => "用户设置";

        protected override void Build()
        {
            TextMeshProUGUI kicker = MenuUi.Text(
                Area, "Kicker", "在线档案 // USER PROFILE", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.MidlineLeft);
            kicker.characterSpacing = 9f;
            MenuUi.Place(kicker.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -4f), new Vector2(700f, 22f));

            TextMeshProUGUI title = MenuUi.Text(
                Area, "Title", PanelTitle, 72f, MenuTheme.InkStrong,
                TextAlignmentOptions.TopLeft, FontStyles.Bold);
            title.characterSpacing = 8f;
            MenuUi.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(6f, -28f), new Vector2(900f, 96f));

            Image rule = MenuUi.Image(Area, "Rule", MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.28f));
            MenuUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(12f, -138f), new Vector2(760f, 6f));

            TextMeshProUGUI hint = MenuUi.Text(
                Area, "Intro",
                "这个代号会显示在房间列表、房间成员与对局中的队友头顶，最多 12 个字符。",
                MenuTheme.BodySize, MenuUi.WithAlpha(MenuTheme.InkSoft, 0.9f), TextAlignmentOptions.TopLeft);
            hint.lineSpacing = 14f;
            MenuUi.Place(hint.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -166f), new Vector2(900f, 40f));

            BuildField();

            error = MenuUi.Text(
                Area, "Error", string.Empty, MenuTheme.SmallSize,
                MenuTheme.StampRedSoft, TextAlignmentOptions.MidlineLeft);
            error.characterSpacing = 2f;
            MenuUi.Place(error.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(16f, -388f), new Vector2(760f, 26f));

            TextMeshProUGUI footer = MenuUi.Text(
                Area, "Footer", "Enter 保存并返回　·　Esc 放弃修改",
                MenuTheme.TinySize, MenuUi.WithAlpha(MenuTheme.InkFaint, 0.9f), TextAlignmentOptions.BottomLeft);
            footer.characterSpacing = 3f;
            MenuUi.Place(footer.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(12f, 4f), new Vector2(760f, 22f));
        }

        private void BuildField()
        {
            RectTransform card = MenuUi.SectionCard(
                Area, "FieldCard", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -238f), new Vector2(760f, 128f), 200f);

            TextMeshProUGUI label = MenuUi.Text(
                card, "Label", "战斗代号 / CALLSIGN", MenuTheme.TinySize,
                MenuUi.WithAlpha(MenuTheme.InkFaint, 0.95f), TextAlignmentOptions.MidlineLeft);
            label.characterSpacing = 6f;
            MenuUi.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(30f, -18f), new Vector2(420f, 20f));

            // 输入框：背景透明，只留一条下划线，视觉上像一个档案填写栏
            RectTransform fieldRoot = MenuUi.Rect(
                card, "Field", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(28f, -52f), new Vector2(704f, 52f));

            var background = fieldRoot.gameObject.AddComponent<Image>();
            // 完全透明：视觉上只留下方的红色下划线，看起来像一个档案填写栏
            background.color = new Color(1f, 1f, 1f, 0f);
            background.raycastTarget = true;

            RectTransform area = MenuUi.Stretch(fieldRoot, "TextArea", 6f, 6f, 4f, 6f);
            area.gameObject.AddComponent<RectMask2D>();

            TextMeshProUGUI placeholder = MenuUi.Text(
                area, "Placeholder", "输入你的战斗代号…", 34f,
                MenuUi.WithAlpha(MenuTheme.InkFaint, 0.55f), TextAlignmentOptions.MidlineLeft);
            // TMP 文本必须铺满输入区，否则它会按自身 preferred size 居中显示
            MenuUi.Fill(placeholder.rectTransform);

            TextMeshProUGUI text = MenuUi.Text(
                area, "Text", string.Empty, 34f, MenuTheme.InkStrong, TextAlignmentOptions.MidlineLeft);
            text.enableWordWrapping = false;
            text.richText = false;
            MenuUi.Fill(text.rectTransform);

            Image underline = MenuUi.Image(card, "Underline", null, MenuUi.WithAlpha(MenuTheme.StampRed, 0.85f));
            MenuUi.Place(underline.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(28f, -108f), new Vector2(704f, 2f));

            field = fieldRoot.gameObject.AddComponent<TMP_InputField>();
            field.targetGraphic = background;
            // 默认的 ColorTint 会把 targetGraphic 刷成白色，把暗色档案风直接毁掉
            field.transition = Selectable.Transition.None;
            field.textViewport = area;
            field.textComponent = text;
            field.placeholder = placeholder;
            field.fontAsset = MenuTheme.ResolveFont();
            field.pointSize = 34f;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.characterLimit = OnlineConfig.MaxNicknameLength;
            field.restoreOriginalTextOnEscape = false;
            field.customCaretColor = true;
            field.caretColor = MenuTheme.StampRedSoft;
            field.caretWidth = 3;
            field.selectionColor = new Color(0.84f, 0.19f, 0.09f, 0.35f);

            // TMP_InputField 每次 UpdateLabel 都会用 m_TextAlignment 覆盖 textComponent 的对齐，
            // 只设 textComponent.alignment 会被它刷回居中，所以这里直接改它的私有字段。
            placeholder.alignment = TextAlignmentOptions.MidlineLeft;
            typeof(TMP_InputField)
                .GetField("m_TextAlignment", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                ?.SetValue(field, TextAlignmentOptions.MidlineLeft);

            field.onSubmit.AddListener(_ => Commit());
            field.onValueChanged.AddListener(_ => RefreshCounter());

            counter = MenuUi.Text(
                card, "Counter", string.Empty, MenuTheme.TinySize,
                MenuUi.WithAlpha(MenuTheme.InkFaint, 0.9f), TextAlignmentOptions.MidlineRight);
            counter.characterSpacing = 3f;
            MenuUi.Place(counter.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-30f, -18f), new Vector2(200f, 20f));
        }

        public override void OnShow()
        {
            committed = false;
            if (error != null) error.text = string.Empty;

            if (field != null)
            {
                field.SetTextWithoutNotify(OnlineProfile.Nickname);
                field.caretPosition = field.text.Length;
            }

            RefreshCounter();
            StartCoroutine(ActivateNextFrame());
        }

        public override void OnHide()
        {
            if (field != null && field.isFocused) field.DeactivateInputField();
            StopAllCoroutines();
        }

        private IEnumerator ActivateNextFrame()
        {
            yield return null;
            if (field == null || !isActiveAndEnabled) yield break;

            field.ActivateInputField();
            field.caretPosition = field.text.Length;
        }

        protected override void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                Back();
                return;
            }

            // TMP_InputField 自己会吞掉 Enter 并触发 onSubmit，
            // 这里只兜底一次「输入框失焦时按 Enter」的情况。
            if ((keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
                && field != null && !field.isFocused)
            {
                Commit();
            }
        }

        private void Commit()
        {
            if (committed) return;

            string value = field != null ? field.text : string.Empty;
            if (!OnlineProfile.SetNickname(value))
            {
                if (error != null) error.text = "代号不能为空，也不能全是空格。";
                if (field != null)
                {
                    field.ActivateInputField();
                    field.caretPosition = field.text.Length;
                }
                return;
            }

            committed = true;
            Back();
        }

        private void RefreshCounter()
        {
            if (counter == null || field == null) return;
            counter.text = $"{field.text.Length} / {OnlineConfig.MaxNicknameLength}";
        }
    }
}
