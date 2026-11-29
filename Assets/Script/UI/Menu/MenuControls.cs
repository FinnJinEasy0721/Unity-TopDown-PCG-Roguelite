using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TopDown.UI
{
    /// <summary>可被菜单键盘导航的控件。</summary>
    public interface IMenuRow
    {
        RectTransform Rect { get; }
        void SetFocused(bool focused);
        void Submit();
        void Adjust(int direction);
    }

    /// <summary>纯鼠标热区：给地图图钉这类不是标准按钮的装饰件用。</summary>
    public sealed class MenuClickArea : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler
    {
        private Action onClick;
        private Action onHover;

        public static MenuClickArea Attach(GameObject target, Action onClick, Action onHover = null)
        {
            MenuClickArea area = target.GetComponent<MenuClickArea>();
            if (area == null) area = target.AddComponent<MenuClickArea>();
            area.onClick = onClick;
            area.onHover = onHover;
            return area;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            onClick?.Invoke();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            onHover?.Invoke();
        }
    }

    /// <summary>行内视觉（编号 / 标签 / 竖条 / 箭头 / 悬停底色）的焦点插值，与暂停菜单同一套语言。</summary>
    internal sealed class MenuRowVisual
    {
        public TextMeshProUGUI Label;
        public TextMeshProUGUI Index;
        public Image Underline;
        public Image Arrow;
        public Image Wash;
        public Image Bar;
        public MenuFocusSweep Sweep;
        public float LabelBaseX;
        public float ArrowBaseX;
        public float UnderlineBaseWidth;
        public float BarHeight = 28f;
        public float Target;
        public float Amount;
        public float Press;
        public bool Interactable = true;

        public void Tick()
        {
            float step = Time.unscaledDeltaTime;
            Amount = Mathf.MoveTowards(Amount, Target, step * 9f);
            Press = Mathf.MoveTowards(Press, 0f, step * 7f);
            Apply();
        }

        public void Apply()
        {
            float t = Mathf.Clamp01(Amount);
            Color ink = MenuTheme.Ink;
            Color accent = MenuTheme.StampRed;

            if (Label != null)
            {
                // 静息也要足够亮：深色面板上的骨白字，选中最亮一档
                Label.color = Interactable
                    ? Color.Lerp(MenuUi.WithAlpha(ink, 0.80f), MenuTheme.InkStrong, t)
                    : MenuUi.WithAlpha(MenuTheme.InkFaint, 0.70f);
                RectTransform rect = Label.rectTransform;
                rect.anchoredPosition = new Vector2(Mathf.Lerp(LabelBaseX, LabelBaseX + 10f, t), rect.anchoredPosition.y);
            }

            if (Index != null)
            {
                Index.color = Interactable
                    ? Color.Lerp(MenuTheme.InkFaint, MenuTheme.StampRedSoft, t)
                    : MenuUi.WithAlpha(MenuTheme.InkFaint, 0.35f);
            }

            if (Underline != null)
            {
                // 静息是一条很淡的分隔线，选中时整条转红并拉长
                Color rest = new Color(ink.r, ink.g, ink.b, 0.13f);
                Color hot = new Color(accent.r, accent.g, accent.b, 0.72f);
                Underline.color = Interactable ? Color.Lerp(rest, hot, t) : MenuUi.WithAlpha(MenuTheme.InkFaint, 0.16f);
                RectTransform rect = Underline.rectTransform;
                rect.sizeDelta = new Vector2(Mathf.Lerp(UnderlineBaseWidth, UnderlineBaseWidth + 26f, t), rect.sizeDelta.y);
            }

            if (Arrow != null)
            {
                Arrow.color = new Color(MenuTheme.StampRedSoft.r, MenuTheme.StampRedSoft.g, MenuTheme.StampRedSoft.b, Interactable ? t : 0f);
                RectTransform rect = Arrow.rectTransform;
                rect.anchoredPosition = new Vector2(Mathf.Lerp(ArrowBaseX, ArrowBaseX - 12f, t), rect.anchoredPosition.y);
            }

            if (Wash != null)
            {
                // 项目是线性色彩空间，UI alpha 的观感比数值亮一档，所以这里刻意取小值
                float wash = Mathf.Max(t * 0.075f, Press * 0.13f);
                Wash.color = new Color(accent.r, accent.g, accent.b, Interactable ? wash : 0f);
            }

            if (Bar != null)
            {
                Bar.color = new Color(accent.r, accent.g, accent.b, Interactable ? Mathf.Lerp(0.32f, 1f, t) : 0.12f);
                RectTransform rect = Bar.rectTransform;
                rect.sizeDelta = new Vector2(3f + Press * 2f, Mathf.Lerp(BarHeight * 0.5f, BarHeight, t));
            }
        }
    }

    /// <summary>档案条目式按钮：编号 + 手绘箭头 + 文字 + 右侧值 + 下划线。</summary>
    public sealed class MenuButtonRow : MonoBehaviour, IMenuRow, IPointerEnterHandler, IPointerClickHandler
    {
        private MenuRowVisual visual;
        private Action onClick;
        private Action onHover;
        private TextMeshProUGUI valueText;
        private bool interactable = true;

        public RectTransform Rect { get; private set; }
        public TextMeshProUGUI Label { get; private set; }
        public string Text { get; private set; }
        public bool Interactable => interactable;

        public static MenuButtonRow Create(
            Transform parent,
            string name,
            string index,
            string text,
            Vector2 size,
            Action onClick,
            Action onHover,
            string value = null,
            float fontSize = 0f,
            float valueWidth = 0f)
        {
            RectTransform root = MenuUi.Rect(parent, name, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, size);
            var row = root.gameObject.AddComponent<MenuButtonRow>();
            row.Rect = root;
            row.Text = text;
            row.onClick = onClick;
            row.onHover = onHover;

            var visual = new MenuRowVisual { Target = 0f };

            Image wash = MenuUi.Image(root, "Wash", null, new Color(0f, 0f, 0f, 0f), Image.Type.Simple, true);
            Fill(wash.rectTransform);
            visual.Wash = wash;

            // 焦点扫光压在文字之下：选中时一条柔光从左侧掠过去
            visual.Sweep = MenuFocusSweep.Create(root, Mathf.Min(size.x * 0.42f, 210f));

            Image bar = MenuUi.Image(root, "Bar", null, MenuUi.WithAlpha(MenuTheme.StampRed, 0.22f));
            Place(bar.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(3f, size.y * 0.58f));
            visual.Bar = bar;
            visual.BarHeight = size.y;

            TextMeshProUGUI indexLabel = MenuUi.Text(root, "Index", index, MenuTheme.SmallSize, MenuTheme.InkFaint, TextAlignmentOptions.MidlineLeft);
            indexLabel.characterSpacing = 2f;
            Place(indexLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(6f, 0f), new Vector2(48f, 22f));
            visual.Index = indexLabel;

            Image arrow = MenuUi.Image(root, "Arrow", MenuArt.Arrow, new Color(1f, 1f, 1f, 0f));
            Place(arrow.rectTransform, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(60f, 0f), new Vector2(11f, 16f));
            visual.Arrow = arrow;
            visual.ArrowBaseX = 60f;

            float labelSize = fontSize > 0f ? fontSize : MenuTheme.ButtonSize;
            float valueSpace = valueWidth > 0f ? valueWidth : 0f;

            TextMeshProUGUI label = MenuUi.Text(root, "Label", text, labelSize, MenuTheme.Ink, TextAlignmentOptions.MidlineLeft);
            label.characterSpacing = 2f;
            // 行标题永远单行：等宽字体更宽，换行会把"Bennelli_M4"拆成两行
            label.enableWordWrapping = false;
            Place(label.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(82f, 0f), new Vector2(size.x - 92f - valueSpace, size.y));
            visual.Label = label;
            visual.LabelBaseX = 82f;
            row.Label = label;

            Image underline = MenuUi.Image(root, "Underline", MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.16f));
            float width = Mathf.Max(120f, label.GetPreferredValues(text).x + 22f);
            Place(underline.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0.5f), new Vector2(82f, 11f), new Vector2(width, 7f));
            visual.Underline = underline;
            visual.UnderlineBaseWidth = width;

            // 整行底部的分隔线：让多条按钮读成一整张清单，而不是飘在空里的文字
            Image hairline = MenuUi.Image(root, "Hairline", MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.11f));
            Place(hairline.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(size.x, 5f));

            row.visual = visual;

            if (!string.IsNullOrEmpty(value))
            {
                float widthOfValue = valueWidth > 0f ? valueWidth : 260f;
                TextMeshProUGUI valueLabel = MenuUi.Text(root, "Value", value, MenuTheme.SmallSize, MenuTheme.InkSoft, TextAlignmentOptions.MidlineRight);
                Place(valueLabel.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-6f, 0f), new Vector2(widthOfValue, 26f));
                row.valueText = valueLabel;
            }

            return row;
        }

        public void SetText(string text)
        {
            Text = text;
            if (Label != null) Label.text = text;
        }

        public void SetValue(string value)
        {
            if (valueText != null) valueText.text = value;
        }

        /// <summary>单独设置右侧值文字的颜色（灰化条目的「未开放」需要保持可读）。</summary>
        public void SetValueColor(Color color)
        {
            if (valueText != null) valueText.color = color;
        }

        public void SetInteractable(bool value)
        {
            interactable = value;
            if (visual != null)
            {
                visual.Interactable = value;
                if (!value) visual.Target = 0f;
            }

            if (valueText != null)
                valueText.color = value ? MenuTheme.InkSoft : MenuUi.WithAlpha(MenuTheme.InkFaint, 0.45f);
        }

        public void SetFocused(bool focused)
        {
            if (visual == null) return;

            bool wasFocused = visual.Target > 0.5f;
            visual.Target = focused ? 1f : 0f;

            // 加重描边（TMP 的假粗体）：等宽细体在深底上单靠颜色不够醒目
            if (Label != null && Interactable) Label.fontStyle = focused ? FontStyles.Bold : FontStyles.Normal;

            if (focused && !wasFocused) visual.Sweep?.Play();
        }

        public void Submit()
        {
            if (!interactable) return;
            if (visual != null) visual.Press = 1f;
            onClick?.Invoke();
        }

        public void Adjust(int direction)
        {
            // 普通条目不支持左右键微调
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

        internal static void Fill(RectTransform rect, float left = 0f, float right = 0f, float top = 0f, float bottom = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        internal static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }

    /// <summary>滑杆行：左侧名称、右侧数值、下方墨色轨道与可拖动的方块手柄。</summary>
    public sealed class MenuSliderRow : MonoBehaviour, IMenuRow, IPointerDownHandler, IDragHandler, IPointerUpHandler, IPointerEnterHandler
    {
        private MenuRowVisual visual;
        private RectTransform trackRect;
        private Image fill;
        private Image handle;
        private TextMeshProUGUI valueLabel;
        private Func<float, string> format;
        private Action<float> changed;
        private Action onHover;
        private float min;
        private float max;
        private float value;

        public RectTransform Rect { get; private set; }
        public float Value => value;

        public static MenuSliderRow Create(
            Transform parent,
            string name,
            string text,
            float width,
            float min,
            float max,
            float value,
            Func<float, string> format,
            Action<float> changed,
            Action onHover)
        {
            RectTransform root = MenuUi.Rect(parent, name, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(width, 56f));
            var row = root.gameObject.AddComponent<MenuSliderRow>();
            row.Rect = root;
            row.min = min;
            row.max = Mathf.Max(max, min + 0.0001f);
            row.changed = changed;
            row.onHover = onHover;
            row.format = format;

            var visual = new MenuRowVisual { Target = 0f };

            Image wash = MenuUi.Image(root, "Wash", null, new Color(0f, 0f, 0f, 0f), Image.Type.Simple, true);
            MenuButtonRow.Fill(wash.rectTransform);
            visual.Wash = wash;

            Image bar = MenuUi.Image(root, "Bar", null, MenuUi.WithAlpha(MenuTheme.StampRed, 0.22f));
            MenuButtonRow.Place(bar.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(3f, 28f));
            visual.Bar = bar;
            visual.BarHeight = 28f;

            TextMeshProUGUI labelText = MenuUi.Text(root, "Label", text, MenuTheme.BodySize, MenuTheme.Ink, TextAlignmentOptions.MidlineLeft);
            labelText.characterSpacing = 1.5f;
            MenuButtonRow.Place(labelText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, -4f), new Vector2(width - 120f, 30f));
            visual.Label = labelText;

            TextMeshProUGUI valueText = MenuUi.Text(root, "Value", "0", MenuTheme.BodySize, MenuTheme.InkSoft, TextAlignmentOptions.MidlineRight);
            MenuButtonRow.Place(valueText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-4f, -4f), new Vector2(110f, 30f));
            row.valueLabel = valueText;

            Image trackBack = MenuUi.Image(root, "TrackBack", null, MenuUi.WithAlpha(MenuTheme.Ink, 0.14f));
            MenuButtonRow.Place(trackBack.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(4f, 8f), new Vector2(width - 8f, 6f));
            row.trackRect = trackBack.rectTransform;

            Image trackFill = MenuUi.Image(root, "TrackFill", null, MenuUi.WithAlpha(MenuTheme.StampRed, 0.62f));
            MenuButtonRow.Place(trackFill.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(4f, 8f), new Vector2(0f, 6f));
            row.fill = trackFill;

            Image handleImage = MenuUi.Image(root, "Handle", null, MenuTheme.StampRed);
            MenuButtonRow.Place(handleImage.rectTransform, new Vector2(0f, 0f), new Vector2(0.5f, 0.5f), new Vector2(4f, 11f), new Vector2(9f, 20f));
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
                ((RectTransform)fill.transform).sizeDelta = new Vector2(width * t, 6f);
                ((RectTransform)handle.transform).anchoredPosition = new Vector2(4f + width * t, 11f);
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
            // 滑杆没有「确认」语义，回车不做任何事。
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

        public void OnPointerUp(PointerEventData eventData)
        {
        }

        private void ApplyPointer(PointerEventData eventData)
        {
            if (trackRect == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    trackRect, eventData.position, eventData.pressEventCamera, out Vector2 local))
            {
                return;
            }

            // 轨道 rect 的 pivot 在左下角，局部坐标从 0 开始；
            // 用 rect.xMin 换算才与枢轴无关（原先按「中心为原点」算，整条轨道只映射到右半段，左半边点不动）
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

    /// <summary>勾选行（开关）。</summary>
    public sealed class MenuToggleRow : MonoBehaviour, IMenuRow, IPointerEnterHandler, IPointerClickHandler
    {
        private MenuRowVisual visual;
        private Image inner;
        private Image box;
        private TextMeshProUGUI valueLabel;
        private Action<bool> changed;
        private Action onHover;
        private bool isOn;

        public RectTransform Rect { get; private set; }
        public bool IsOn => isOn;

        public static MenuToggleRow Create(
            Transform parent,
            string name,
            string text,
            float width,
            bool initial,
            Action<bool> changed,
            Action onHover)
        {
            RectTransform root = MenuUi.Rect(parent, name, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(width, 44f));
            var row = root.gameObject.AddComponent<MenuToggleRow>();
            row.Rect = root;
            row.changed = changed;
            row.onHover = onHover;

            var visual = new MenuRowVisual { Target = 0f };

            Image wash = MenuUi.Image(root, "Wash", null, new Color(0f, 0f, 0f, 0f), Image.Type.Simple, true);
            MenuButtonRow.Fill(wash.rectTransform);
            visual.Wash = wash;

            TextMeshProUGUI label = MenuUi.Text(root, "Label", text, MenuTheme.BodySize, MenuTheme.Ink, TextAlignmentOptions.MidlineLeft);
            label.characterSpacing = 1.5f;
            MenuButtonRow.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, -2f), new Vector2(width - 150f, 32f));
            visual.Label = label;
            visual.LabelBaseX = 4f;

            Image bar = MenuUi.Image(root, "Bar", null, MenuUi.WithAlpha(MenuTheme.StampRed, 0.22f));
            MenuButtonRow.Place(bar.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(3f, 26f));
            visual.Bar = bar;
            visual.BarHeight = 26f;

            Image boxImage = MenuUi.Image(root, "Box", null, MenuUi.WithAlpha(MenuTheme.Ink, 0.55f));
            MenuButtonRow.Place(boxImage.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(width - 150f, -10f), new Vector2(22f, 22f));
            row.box = boxImage;

            // 开启时整块填成警戒红，关闭时留空心——不用叉号，避免被读成「不可用」或「已勾除」
            Image inner = MenuUi.Image(boxImage.transform, "Inner", null, MenuTheme.Paper);
            MenuButtonRow.Fill(inner.rectTransform, 2f, 2f, 2f, 2f);
            row.inner = inner;

            TextMeshProUGUI valueText = MenuUi.Text(root, "Value", "—", MenuTheme.BodySize, MenuTheme.InkSoft, TextAlignmentOptions.MidlineLeft);
            MenuButtonRow.Place(valueText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(width - 116f, -2f), new Vector2(112f, 32f));
            row.valueLabel = valueText;

            row.visual = visual;
            row.SetState(initial, false);
            return row;
        }

        public void SetState(bool on, bool notify)
        {
            isOn = on;

            if (inner != null) inner.color = on ? MenuTheme.StampRed : MenuTheme.Paper;
            if (box != null) box.color = MenuUi.WithAlpha(MenuTheme.Ink, on ? 0.9f : 0.45f);

            if (valueLabel != null)
            {
                valueLabel.text = on ? "已开启" : "已关闭";
                valueLabel.color = on ? MenuTheme.Ink : MenuTheme.InkSoft;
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

    /// <summary>循环选项行（画质档位这类离散值）。左右键/点击切换。</summary>
    public sealed class MenuCycleRow : MonoBehaviour, IMenuRow, IPointerEnterHandler, IPointerClickHandler
    {
        private MenuRowVisual visual;
        private TextMeshProUGUI valueLabel;
        private string[] options;
        private int index;
        private Action<int> changed;
        private Action onHover;

        public RectTransform Rect { get; private set; }
        public int Index => index;

        public static MenuCycleRow Create(
            Transform parent,
            string name,
            string text,
            float width,
            string[] options,
            int initial,
            Action<int> changed,
            Action onHover)
        {
            RectTransform root = MenuUi.Rect(parent, name, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(width, 44f));
            var row = root.gameObject.AddComponent<MenuCycleRow>();
            row.Rect = root;
            row.options = options;
            row.changed = changed;
            row.onHover = onHover;

            var visual = new MenuRowVisual { Target = 0f };

            Image wash = MenuUi.Image(root, "Wash", null, new Color(0f, 0f, 0f, 0f), Image.Type.Simple, true);
            MenuButtonRow.Fill(wash.rectTransform);
            visual.Wash = wash;

            TextMeshProUGUI label = MenuUi.Text(root, "Label", text, MenuTheme.BodySize, MenuTheme.Ink, TextAlignmentOptions.MidlineLeft);
            label.characterSpacing = 1.5f;
            MenuButtonRow.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, -2f), new Vector2(width - 170f, 32f));
            visual.Label = label;
            visual.LabelBaseX = 4f;

            Image bar = MenuUi.Image(root, "Bar", null, MenuUi.WithAlpha(MenuTheme.StampRed, 0.22f));
            MenuButtonRow.Place(bar.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(3f, 26f));
            visual.Bar = bar;
            visual.BarHeight = 26f;

            TextMeshProUGUI valueText = MenuUi.Text(root, "Value", "", MenuTheme.BodySize, MenuTheme.InkSoft, TextAlignmentOptions.MidlineRight);
            MenuButtonRow.Place(valueText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-4f, -2f), new Vector2(160f, 32f));
            row.valueLabel = valueText;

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
}
