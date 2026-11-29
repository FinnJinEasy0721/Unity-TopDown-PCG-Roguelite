using System;
using TMPro;
using TopDown.UI.Hud;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UImage = UnityEngine.UI.Image;

namespace TopDown.UI.Pause
{
    /// <summary>暂停菜单的 UGUI 构建工具：斜切卡片、文字、分隔线、键帽提示。</summary>
    internal static class PauseUi
    {
        public static TextMeshProUGUI Text(
            Transform parent,
            string name,
            string content,
            float size,
            Color color,
            TextAlignmentOptions alignment,
            FontStyles style = FontStyles.Normal,
            bool wrap = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var text = go.GetComponent<TextMeshProUGUI>();
            text.font = PauseTheme.ResolveFont();
            text.text = content;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.fontStyle = style;
            text.richText = true;
            text.raycastTarget = false;
            text.enableWordWrapping = wrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.margin = Vector4.zero;

            return text;
        }

        /// <summary>
        /// 斜切卡片：填充 + 描边两层，返回内部内容区。
        /// 卡片根节点按传入的锚点/位置/尺寸摆放，内容区四边拉满。
        /// </summary>
        public static RectTransform Card(
            Transform parent,
            string name,
            Vector2 anchor,
            Vector2 pivot,
            Vector2 position,
            Vector2 size,
            Color fill,
            Color border)
        {
            RectTransform root = HudUi.CreateRect(parent, name);
            HudUi.Place(root, anchor, anchor, pivot, position, size);

            UImage fillImage = HudUi.CreateImage(root, "Fill", HudArt.ChamferFill, fill, true);
            HudUi.Stretch((RectTransform)fillImage.transform);

            UImage borderImage = HudUi.CreateImage(root, "Border", HudArt.ChamferBorder, border, true);
            HudUi.Stretch((RectTransform)borderImage.transform);

            RectTransform content = HudUi.CreateRect(root, "Content");
            HudUi.Stretch(content);
            return content;
        }

        public static UImage Rule(Transform parent, string name, Color color, float height = 2f)
        {
            UImage image = HudUi.CreateImage(parent, name, HudArt.White, color);
            image.rectTransform.sizeDelta = new Vector2(image.rectTransform.sizeDelta.x, height);
            return image;
        }

        /// <summary>右上角红色斜切角标：两块细矩形拼出的 L 形，纯装饰。</summary>
        public static void CornerMark(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 position, float length, float thickness, Color color)
        {
            UImage horizontal = HudUi.CreateImage(parent, name + "_H", HudArt.White, color);
            HudUi.Place(horizontal.rectTransform, anchor, pivot, position, new Vector2(length, thickness));

            UImage vertical = HudUi.CreateImage(parent, name + "_V", HudArt.White, color);
            HudUi.Place(vertical.rectTransform, anchor, pivot, position, new Vector2(thickness, length));
        }

        /// <summary>底部键位提示：「W/S 移动   Enter 确认   ESC 返回」。</summary>
        public static TextMeshProUGUI KeyHint(Transform parent, string name, string content)
        {
            TextMeshProUGUI hint = Text(
                parent, name, content, PauseTheme.TinySize, PauseTheme.TextFaint,
                TextAlignmentOptions.BottomLeft);
            hint.characterSpacing = 2f;
            return hint;
        }
    }

    /// <summary>
    /// HUD 风条目的焦点视觉：左侧红色竖条、淡红底、标题提亮并右移。
    /// 用 unscaled 时间插值，暂停（timeScale=0）时依然顺滑。
    /// </summary>
    internal sealed class PauseRowVisual
    {
        public UImage Wash;
        public UImage Bar;
        public TextMeshProUGUI Index;
        public TextMeshProUGUI Label;
        public TextMeshProUGUI Hint;
        public float LabelBaseX;
        public float BarHeight = 28f;
        public float Target;
        public float Amount;
        public bool Interactable = true;

        public void Tick()
        {
            Amount = Mathf.MoveTowards(Amount, Target, Time.unscaledDeltaTime * 12f);
            Apply();
        }

        public void Apply()
        {
            float t = Mathf.Clamp01(Amount);

            if (Wash != null)
            {
                Color color = PauseTheme.AccentWash;
                color.a = Interactable ? color.a * t : 0f;
                Wash.color = color;
            }

            if (Bar != null)
            {
                Color color = PauseTheme.Accent;
                color.a = Interactable ? Mathf.Lerp(0.25f, 1f, t) : 0.12f;
                Bar.color = color;

                // 焦点移动时竖条从 55% 拉伸到满高，给选中一个「弹一下」的感觉
                RectTransform barRect = Bar.rectTransform;
                barRect.sizeDelta = new Vector2(3f, Mathf.Lerp(BarHeight * 0.55f, BarHeight, t));
            }

            if (Index != null)
            {
                Index.color = Interactable
                    ? Color.Lerp(PauseTheme.TextFaint, PauseTheme.Accent, t)
                    : PauseTheme.WithAlpha(PauseTheme.TextFaint, 0.5f);
            }

            if (Label != null)
            {
                Label.color = Interactable
                    ? Color.Lerp(PauseTheme.TextDim, PauseTheme.TextPrimary, t)
                    : PauseTheme.WithAlpha(PauseTheme.TextFaint, 0.55f);

                RectTransform rect = Label.rectTransform;
                rect.anchoredPosition = new Vector2(LabelBaseX + Mathf.Lerp(0f, 10f, t), rect.anchoredPosition.y);
            }

            if (Hint != null)
            {
                Hint.color = Interactable
                    ? Color.Lerp(PauseTheme.WithAlpha(PauseTheme.TextFaint, 0.55f), PauseTheme.WithAlpha(PauseTheme.Hazard, 0.9f), t)
                    : PauseTheme.WithAlpha(PauseTheme.TextFaint, 0.35f);
            }
        }
    }

    /// <summary>暂停菜单的主条目：编号 + 标题 + 右侧英文提示。</summary>
    public sealed class PauseRow : MonoBehaviour, IMenuRow, IPointerEnterHandler, IPointerClickHandler
    {
        private PauseRowVisual visual;
        private Action onClick;
        private Action onHover;
        private bool interactable = true;

        public RectTransform Rect { get; private set; }
        public string Text { get; private set; }

        public static PauseRow Create(
            Transform parent,
            string name,
            string index,
            string title,
            string hint,
            Vector2 size,
            Action onClick,
            Action onHover)
        {
            RectTransform root = HudUi.CreateRect(parent, name);
            root.sizeDelta = size;

            var row = root.gameObject.AddComponent<PauseRow>();
            row.Rect = root;
            row.Text = title;
            row.onClick = onClick;
            row.onHover = onHover;

            var visual = new PauseRowVisual { Target = 0f };

            UImage wash = HudUi.CreateImage(root, "Wash", HudArt.White, new Color(1f, 1f, 1f, 0f));
            HudUi.Stretch((RectTransform)wash.transform);
            wash.raycastTarget = true;
            visual.Wash = wash;
            row.visual = visual;

            UImage bar = HudUi.CreateImage(root, "Bar", HudArt.White, PauseTheme.WithAlpha(PauseTheme.Accent, 0.25f));
            HudUi.Place(bar.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(3f, size.y * 0.58f));
            visual.Bar = bar;
            visual.BarHeight = size.y;

            TextMeshProUGUI indexLabel = PauseUi.Text(
                root, "Index", index, PauseTheme.TinySize, PauseTheme.TextFaint, TextAlignmentOptions.MidlineLeft);
            indexLabel.characterSpacing = 2f;
            HudUi.Place(indexLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(20f, 0f), new Vector2(44f, 24f));
            visual.Index = indexLabel;

            TextMeshProUGUI label = PauseUi.Text(
                root, "Label", title, PauseTheme.RowSize, PauseTheme.TextDim, TextAlignmentOptions.MidlineLeft);
            label.characterSpacing = 2f;
            HudUi.Place(label.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(72f, 0f), new Vector2(size.x - 72f - 170f, size.y));
            visual.Label = label;
            visual.LabelBaseX = 72f;

            TextMeshProUGUI hintLabel = PauseUi.Text(
                root, "Hint", hint, PauseTheme.TinySize, PauseTheme.TextFaint, TextAlignmentOptions.MidlineRight);
            hintLabel.characterSpacing = 3f;
            HudUi.Place(hintLabel.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-14f, 0f), new Vector2(170f, 24f));
            visual.Hint = hintLabel;

            UImage underline = HudUi.CreateImage(root, "Underline", HudArt.White, new Color(1f, 1f, 1f, 0.06f));
            HudUi.Place(underline.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(72f, 1f), new Vector2(size.x - 86f, 1f));

            row.visual = visual;
            row.SetFocused(false);
            return row;
        }

        public void SetInteractable(bool value)
        {
            interactable = value;
            if (visual == null) return;
            visual.Interactable = value;
            if (!value) visual.Target = 0f;
        }

        public void SetFocused(bool focused)
        {
            if (visual == null) return;
            visual.Target = focused ? 1f : 0f;
        }

        public void Submit()
        {
            if (!interactable) return;
            onClick?.Invoke();
        }

        public void Adjust(int direction)
        {
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            onHover?.Invoke();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            Submit();
        }

        private void Update()
        {
            visual?.Tick();
        }
    }

    /// <summary>暂停设置页的滑杆行：标题 + 数值 + 轨道/手柄，支持点击、拖动与左右键。</summary>
    public sealed class PauseSliderRow : MonoBehaviour, IMenuRow, IPointerDownHandler, IDragHandler, IPointerEnterHandler
    {
        private PauseRowVisual visual;
        private RectTransform trackRect;
        private UImage fill;
        private UImage handle;
        private TextMeshProUGUI valueLabel;
        private Func<float, string> format;
        private Action<float> changed;
        private Action onHover;
        private float min;
        private float max;
        private float value;

        public RectTransform Rect { get; private set; }
        public float Value => value;

        public static PauseSliderRow Create(
            Transform parent,
            string name,
            string title,
            float width,
            float min,
            float max,
            float value,
            Func<float, string> format,
            Action<float> changed,
            Action onHover)
        {
            RectTransform root = HudUi.CreateRect(parent, name);
            root.sizeDelta = new Vector2(width, 54f);

            var row = root.gameObject.AddComponent<PauseSliderRow>();
            row.Rect = root;
            row.min = min;
            row.max = Mathf.Max(max, min + 0.0001f);
            row.format = format;
            row.changed = changed;
            row.onHover = onHover;

            var visual = new PauseRowVisual { Target = 0f };

            UImage wash = HudUi.CreateImage(root, "Wash", HudArt.White, new Color(1f, 1f, 1f, 0f));
            HudUi.Stretch((RectTransform)wash.transform);
            wash.raycastTarget = true;
            visual.Wash = wash;

            UImage bar = HudUi.CreateImage(root, "Bar", HudArt.White, PauseTheme.WithAlpha(PauseTheme.Accent, 0.25f));
            HudUi.Place(bar.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(3f, 28f));
            visual.Bar = bar;

            TextMeshProUGUI label = PauseUi.Text(
                root, "Label", title, PauseTheme.BodySize, PauseTheme.TextDim, TextAlignmentOptions.MidlineLeft);
            label.characterSpacing = 1.5f;
            HudUi.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -6f), new Vector2(width - 150f, 26f));
            visual.Label = label;
            visual.LabelBaseX = 18f;

            TextMeshProUGUI valueText = PauseUi.Text(
                root, "Value", "0", PauseTheme.BodySize, PauseTheme.TextPrimary, TextAlignmentOptions.MidlineRight);
            HudUi.Place(valueText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -6f), new Vector2(130f, 26f));
            row.valueLabel = valueText;

            UImage trackBack = HudUi.CreateImage(root, "TrackBack", HudArt.White, PauseTheme.Track);
            HudUi.Place(trackBack.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(18f, 8f), new Vector2(width - 36f, 4f));
            row.trackRect = trackBack.rectTransform;

            UImage trackFill = HudUi.CreateImage(root, "TrackFill", HudArt.White, PauseTheme.WithAlpha(PauseTheme.Accent, 0.75f));
            HudUi.Place(trackFill.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(18f, 8f), new Vector2(0f, 4f));
            row.fill = trackFill;

            UImage handleImage = HudUi.CreateImage(root, "Handle", HudArt.White, PauseTheme.TextPrimary);
            HudUi.Place(handleImage.rectTransform, new Vector2(0f, 0f), new Vector2(0.5f, 0.5f), new Vector2(18f, 10f), new Vector2(8f, 16f));
            row.handle = handleImage;

            row.visual = visual;
            row.SetValue(value, false);
            return row;
        }

        public void SetValue(float newValue, bool notify)
        {
            value = Mathf.Clamp(newValue, min, max);
            float t = Mathf.InverseLerp(min, max, value);

            if (trackRect != null && fill != null && handle != null)
            {
                float width = trackRect.sizeDelta.x;
                ((RectTransform)fill.transform).sizeDelta = new Vector2(width * t, 4f);
                ((RectTransform)handle.transform).anchoredPosition = new Vector2(18f + width * t, 10f);
            }

            if (valueLabel != null) valueLabel.text = format != null ? format(value) : value.ToString("0.00");
            if (notify) changed?.Invoke(value);
        }

        public void SetFocused(bool focused)
        {
            if (visual == null) return;
            visual.Target = focused ? 1f : 0f;
        }

        public void Submit()
        {
        }

        public void Adjust(int direction)
        {
            SetValue(value + (max - min) * 0.06f * direction, true);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            onHover?.Invoke();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            ApplyPointer(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            ApplyPointer(eventData);
        }

        private void ApplyPointer(PointerEventData eventData)
        {
            if (trackRect == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    trackRect, eventData.position, eventData.pressEventCamera, out Vector2 local))
            {
                return;
            }

            // 轨道 pivot 在左下角，局部坐标从 0 开始；用 rect.xMin 换算才与枢轴无关
            Rect rect = trackRect.rect;
            float width = Mathf.Max(1f, rect.width);
            float t = Mathf.Clamp01((local.x - rect.xMin) / width);
            SetValue(Mathf.Lerp(min, max, t), true);
        }

        private void Update()
        {
            visual?.Tick();
        }
    }

    /// <summary>暂停设置页的开关行。</summary>
    public sealed class PauseToggleRow : MonoBehaviour, IMenuRow, IPointerEnterHandler, IPointerClickHandler
    {
        private PauseRowVisual visual;
        private UImage inner;
        private UImage box;
        private TextMeshProUGUI valueLabel;
        private Action<bool> changed;
        private Action onHover;
        private bool isOn;

        public RectTransform Rect { get; private set; }
        public bool IsOn => isOn;

        public static PauseToggleRow Create(
            Transform parent,
            string name,
            string title,
            float width,
            bool initial,
            Action<bool> changed,
            Action onHover)
        {
            RectTransform root = HudUi.CreateRect(parent, name);
            root.sizeDelta = new Vector2(width, 42f);

            var row = root.gameObject.AddComponent<PauseToggleRow>();
            row.Rect = root;
            row.changed = changed;
            row.onHover = onHover;

            var visual = new PauseRowVisual { Target = 0f };

            UImage wash = HudUi.CreateImage(root, "Wash", HudArt.White, new Color(1f, 1f, 1f, 0f));
            HudUi.Stretch((RectTransform)wash.transform);
            wash.raycastTarget = true;
            visual.Wash = wash;

            TextMeshProUGUI label = PauseUi.Text(
                root, "Label", title, PauseTheme.BodySize, PauseTheme.TextDim, TextAlignmentOptions.MidlineLeft);
            label.characterSpacing = 1.5f;
            HudUi.Place(label.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, 0f), new Vector2(width - 190f, 28f));
            visual.Label = label;
            visual.LabelBaseX = 18f;

            UImage boxImage = HudUi.CreateImage(root, "Box", HudArt.KeyBorder, PauseTheme.WithAlpha(PauseTheme.TextPrimary, 0.55f), true);
            HudUi.Place(boxImage.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-12f, 0f), new Vector2(22f, 22f));
            row.box = boxImage;

            UImage innerImage = HudUi.CreateImage(boxImage.transform, "Inner", HudArt.White, PauseTheme.Accent);
            HudUi.Stretch((RectTransform)innerImage.transform, 3f, 3f, 3f, 3f);
            row.inner = innerImage;

            TextMeshProUGUI valueText = PauseUi.Text(
                root, "Value", "—", PauseTheme.SmallSize, PauseTheme.TextDim, TextAlignmentOptions.MidlineRight);
            HudUi.Place(valueText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-42f, 0f), new Vector2(110f, 26f));
            row.valueLabel = valueText;

            row.visual = visual;
            row.SetState(initial, false);
            return row;
        }

        public void SetState(bool on, bool notify)
        {
            isOn = on;

            if (inner != null) inner.enabled = on;
            if (box != null)
                box.color = on ? PauseTheme.Accent : PauseTheme.WithAlpha(PauseTheme.TextPrimary, 0.45f);

            if (valueLabel != null)
            {
                valueLabel.text = on ? "已开启" : "已关闭";
                valueLabel.color = on ? PauseTheme.TextPrimary : PauseTheme.TextDim;
            }

            if (notify) changed?.Invoke(on);
        }

        public void SetFocused(bool focused)
        {
            if (visual == null) return;
            visual.Target = focused ? 1f : 0f;
        }

        public void Submit()
        {
            SetState(!isOn, true);
        }

        public void Adjust(int direction)
        {
            SetState(!isOn, true);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            onHover?.Invoke();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            SetState(!isOn, true);
        }

        private void Update()
        {
            visual?.Tick();
        }
    }

    /// <summary>暂停设置页的循环选项行（画质档位、飙血档位）。</summary>
    public sealed class PauseCycleRow : MonoBehaviour, IMenuRow, IPointerEnterHandler, IPointerClickHandler
    {
        private PauseRowVisual visual;
        private TextMeshProUGUI valueLabel;
        private string[] options;
        private int index;
        private Action<int> changed;
        private Action onHover;

        public RectTransform Rect { get; private set; }
        public int Index => index;

        public static PauseCycleRow Create(
            Transform parent,
            string name,
            string title,
            float width,
            string[] options,
            int initial,
            Action<int> changed,
            Action onHover)
        {
            RectTransform root = HudUi.CreateRect(parent, name);
            root.sizeDelta = new Vector2(width, 42f);

            var row = root.gameObject.AddComponent<PauseCycleRow>();
            row.Rect = root;
            row.options = options;
            row.changed = changed;
            row.onHover = onHover;

            var visual = new PauseRowVisual { Target = 0f };

            UImage wash = HudUi.CreateImage(root, "Wash", HudArt.White, new Color(1f, 1f, 1f, 0f));
            HudUi.Stretch((RectTransform)wash.transform);
            wash.raycastTarget = true;
            visual.Wash = wash;

            TextMeshProUGUI label = PauseUi.Text(
                root, "Label", title, PauseTheme.BodySize, PauseTheme.TextDim, TextAlignmentOptions.MidlineLeft);
            label.characterSpacing = 1.5f;
            HudUi.Place(label.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, 0f), new Vector2(width - 230f, 28f));
            visual.Label = label;
            visual.LabelBaseX = 18f;

            TextMeshProUGUI valueText = PauseUi.Text(
                root, "Value", "", PauseTheme.BodySize, PauseTheme.TextPrimary, TextAlignmentOptions.MidlineRight);
            HudUi.Place(valueText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-38f, 0f), new Vector2(180f, 28f));
            row.valueLabel = valueText;

            TextMeshProUGUI arrow = PauseUi.Text(
                root, "Arrow", "‹ ›", PauseTheme.SmallSize, PauseTheme.TextFaint, TextAlignmentOptions.MidlineRight);
            HudUi.Place(arrow.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-12f, 0f), new Vector2(24f, 24f));
            visual.Hint = arrow;

            row.visual = visual;
            row.SetIndex(initial, false);
            return row;
        }

        public void SetIndex(int newIndex, bool notify)
        {
            if (options == null || options.Length == 0) return;
            index = ((newIndex % options.Length) + options.Length) % options.Length;
            if (valueLabel != null) valueLabel.text = options[index];
            if (notify) changed?.Invoke(index);
        }

        public void SetFocused(bool focused)
        {
            if (visual == null) return;
            visual.Target = focused ? 1f : 0f;
        }

        public void Submit()
        {
            SetIndex(index + 1, true);
        }

        public void Adjust(int direction)
        {
            SetIndex(index + direction, true);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            onHover?.Invoke();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            SetIndex(index + 1, true);
        }

        private void Update()
        {
            visual?.Tick();
        }
    }

    /// <summary>确认页的小按钮：横向排列，焦点时描边变红。</summary>
    public sealed class PauseButton : MonoBehaviour, IMenuRow, IPointerEnterHandler, IPointerClickHandler
    {
        private UImage fill;
        private UImage border;
        private TextMeshProUGUI label;
        private Action onClick;
        private Action onHover;
        private bool focused;
        private bool interactable = true;
        private Color restFill;
        private Color restBorder;
        private Color focusFill;

        public RectTransform Rect { get; private set; }

        public static PauseButton Create(
            Transform parent,
            string name,
            string text,
            Vector2 size,
            Color fillColor,
            Color borderColor,
            Color focusFillColor,
            Action onClick,
            Action onHover)
        {
            RectTransform root = HudUi.CreateRect(parent, name);
            root.sizeDelta = size;

            var button = root.gameObject.AddComponent<PauseButton>();
            button.Rect = root;
            button.onClick = onClick;
            button.onHover = onHover;
            button.restFill = fillColor;
            button.restBorder = borderColor;
            button.focusFill = focusFillColor;

            UImage bg = HudUi.CreateImage(root, "Fill", HudArt.ChamferFill, fillColor, true);
            HudUi.Stretch((RectTransform)bg.transform);
            bg.raycastTarget = true;
            button.fill = bg;

            UImage edge = HudUi.CreateImage(root, "Border", HudArt.ChamferBorder, borderColor, true);
            HudUi.Stretch((RectTransform)edge.transform);
            button.border = edge;

            TextMeshProUGUI labelText = PauseUi.Text(
                root, "Label", text, PauseTheme.BodySize, PauseTheme.TextPrimary, TextAlignmentOptions.Center);
            labelText.characterSpacing = 4f;
            HudUi.Stretch(labelText.rectTransform);
            button.label = labelText;

            return button;
        }

        public void SetFocused(bool value)
        {
            focused = value;
            Apply();
        }

        public void Submit()
        {
            if (!interactable) return;
            onClick?.Invoke();
        }

        public void Adjust(int direction)
        {
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            onHover?.Invoke();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            Submit();
        }

        private void Apply()
        {
            if (fill != null) fill.color = focused ? focusFill : restFill;
            if (border != null) border.color = focused ? PauseTheme.Accent : restBorder;
            if (label != null) label.color = focused ? PauseTheme.TextPrimary : PauseTheme.TextDim;
        }
    }
}
