using System.Reflection;
using TMPro;
using TopDown.UI;
using UnityEngine;
using UnityEngine.UI;

namespace TopDown.Online.UI
{
    /// <summary>
    /// 联机面板共用的小控件工厂。目前只有输入框（昵称/搜索/密码/房间名都用它），
    /// 保证四个面板的输入观感完全一致。
    /// </summary>
    public static class OnlineUiKit
    {
        private static readonly FieldInfo TextAlignmentField = typeof(TMP_InputField).GetField(
            "m_TextAlignment", BindingFlags.NonPublic | BindingFlags.Instance);

        public static TMP_InputField Field(
            Transform parent,
            string name,
            Vector2 anchor,
            Vector2 pivot,
            Vector2 position,
            Vector2 size,
            string placeholderText,
            int limit,
            float fontSize = 26f,
            bool underline = true)
        {
            RectTransform root = MenuUi.Rect(parent, name, anchor, pivot, position, size);

            var background = root.gameObject.AddComponent<Image>();
            // 完全透明但仍接收点击：视觉上只留下划线
            background.color = new Color(1f, 1f, 1f, 0f);
            background.raycastTarget = true;

            RectTransform area = MenuUi.Stretch(root, "TextArea", 6f, 6f, 4f, 8f);
            area.gameObject.AddComponent<RectMask2D>();

            TextMeshProUGUI placeholder = MenuUi.Text(
                area, "Placeholder", placeholderText, fontSize,
                MenuUi.WithAlpha(MenuTheme.InkFaint, 0.5f), TextAlignmentOptions.MidlineLeft);
            MenuUi.Fill(placeholder.rectTransform);

            TextMeshProUGUI text = MenuUi.Text(
                area, "Text", string.Empty, fontSize, MenuTheme.InkStrong, TextAlignmentOptions.MidlineLeft);
            text.enableWordWrapping = false;
            text.richText = false;
            MenuUi.Fill(text.rectTransform);

            Image line = null;
            if (underline)
            {
                line = MenuUi.Image(root, "Underline", null, MenuUi.WithAlpha(MenuTheme.Ink, 0.22f));
                MenuUi.Place(line.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                    Vector2.zero, new Vector2(size.x, 2f));
            }

            var field = root.gameObject.AddComponent<TMP_InputField>();
            field.targetGraphic = background;
            field.transition = Selectable.Transition.None;
            field.textViewport = area;
            field.textComponent = text;
            field.placeholder = placeholder;
            field.fontAsset = MenuTheme.ResolveFont();
            field.pointSize = fontSize;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.characterLimit = limit;
            field.restoreOriginalTextOnEscape = false;
            field.customCaretColor = true;
            field.caretColor = MenuTheme.StampRedSoft;
            field.caretWidth = 2;
            field.selectionColor = new Color(0.84f, 0.19f, 0.09f, 0.35f);

            // TMP_InputField 会用私有字段 m_TextAlignment 覆盖对齐方式，只设 textComponent 无效
            placeholder.alignment = TextAlignmentOptions.MidlineLeft;
            TextAlignmentField?.SetValue(field, TextAlignmentOptions.MidlineLeft);

            if (line != null)
            {
                Image captured = line;
                field.onSelect.AddListener(_ => captured.color = MenuUi.WithAlpha(MenuTheme.StampRed, 0.85f));
                field.onDeselect.AddListener(_ => captured.color = MenuUi.WithAlpha(MenuTheme.Ink, 0.22f));
            }

            return field;
        }

        /// <summary>输入框上方的字段名（小号大写间距）。</summary>
        public static TextMeshProUGUI Label(
            Transform parent,
            string name,
            string content,
            Vector2 anchor,
            Vector2 pivot,
            Vector2 position,
            Vector2 size,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
        {
            TextMeshProUGUI label = MenuUi.Text(
                parent, name, content, MenuTheme.TinySize,
                MenuUi.WithAlpha(MenuTheme.InkFaint, 0.95f), alignment);
            label.characterSpacing = 4f;
            MenuUi.Place(label.rectTransform, anchor, pivot, position, size);
            return label;
        }
    }
}
