using TMPro;
using TopDown.UI.Hud;
using UnityEngine;
using UnityEngine.UI;
using UImage = UnityEngine.UI.Image;

namespace TopDown.UI
{
    /// <summary>
    /// 菜单 UI 的基础构建工具：RectTransform、文本、图片、纸张底板、手绘线。
    /// 所有控件都用代码创建，与项目其它 HUD 的做法保持一致。
    /// </summary>
    public static class MenuUi
    {
        public static RectTransform Node(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        /// <summary>创建固定锚点的矩形。</summary>
        public static RectTransform Rect(
            Transform parent,
            string name,
            Vector2 anchor,
            Vector2 pivot,
            Vector2 anchoredPosition,
            Vector2 size)
        {
            RectTransform rect = Node(parent, name);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
            return rect;
        }

        /// <summary>创建四边拉伸的容器（留出内边距）。</summary>
        public static RectTransform Stretch(
            Transform parent,
            string name,
            float left = 0f,
            float right = 0f,
            float top = 0f,
            float bottom = 0f)
        {
            RectTransform rect = Node(parent, name);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
            return rect;
        }

        public static RectTransform Place(
            RectTransform rect,
            Vector2 anchor,
            Vector2 pivot,
            Vector2 anchoredPosition,
            Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
            return rect;
        }

        /// <summary>把矩形拉满父级（可留内边距）。</summary>
        public static RectTransform Fill(
            RectTransform rect,
            float left = 0f,
            float right = 0f,
            float top = 0f,
            float bottom = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
            return rect;
        }

        public static Image Image(
            Transform parent,
            string name,
            Sprite sprite,
            Color color,
            UImage.Type type = UImage.Type.Simple,
            bool raycastTarget = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(UImage));
            go.transform.SetParent(parent, false);

            var image = go.GetComponent<UImage>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = raycastTarget;
            image.type = sprite != null ? type : UImage.Type.Simple;
            return image;
        }

        /// <summary>黄黑警戒胶带：用 RawImage.uvRect 平铺，任意宽度都保持 45° 斜纹。</summary>
        public static RawImage HazardBand(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(parent, false);

            var raw = go.GetComponent<RawImage>();
            raw.texture = MenuArt.HazardTexture;
            raw.color = Color.white;
            raw.raycastTarget = false;
            raw.uvRect = new Rect(0f, 0f, 1f, 1f);
            go.AddComponent<MenuHazardBand>();
            return raw;
        }

        public static TextMeshProUGUI Text(
            Transform parent,
            string name,
            string content,
            float fontSize,
            Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.TopLeft,
            FontStyles style = FontStyles.Normal)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var text = go.GetComponent<TextMeshProUGUI>();
            text.font = MenuTheme.ResolveFont();
            text.text = content;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = alignment;
            text.fontStyle = style;
            text.richText = true;
            text.raycastTarget = false;
            text.enableWordWrapping = true;
            text.overflowMode = TextOverflowModes.Overflow;
            return text;
        }

        /// <summary>纸张底板（撕边）。</summary>
        public static Image PaperPanel(Transform parent, string name, Color? tint = null)
        {
            Image panel = Image(parent, name, MenuArt.TornSheet, tint ?? Color.white, UImage.Type.Simple);
            panel.raycastTarget = false;
            return panel;
        }

        /// <summary>
        /// 统一的深色斜切卡片：填充 + 细描边 + 顶部红线。
        /// 子元素直接挂在返回的卡片上，坐标以卡片左上角为原点。
        /// </summary>
        public static RectTransform SectionCard(
            Transform parent,
            string name,
            Vector2 anchor,
            Vector2 pivot,
            Vector2 position,
            Vector2 size,
            float accentWidth = 180f)
        {
            RectTransform card = Rect(parent, name, anchor, pivot, position, size);

            Image fill = Image(card, "Fill", HudArt.ChamferFill, MenuTheme.CardFill, UImage.Type.Sliced);
            Fill(fill.rectTransform);

            Image border = Image(card, "Border", HudArt.ChamferBorder, MenuTheme.CardBorder, UImage.Type.Sliced);
            Fill(border.rectTransform);

            if (accentWidth > 0f)
            {
                Image accent = Image(card, "TopAccent", null, MenuTheme.StampRed);
                Place(accent.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    Vector2.zero, new Vector2(accentWidth, 3f));
            }

            return card;
        }

        /// <summary>手绘横线，用作下划线/分隔线。</summary>
        public static Image Rule(Transform parent, string name, Color color, float height = 4f)
        {
            Image line = Image(parent, name, MenuArt.InkLine, color, UImage.Type.Simple, false);
            line.rectTransform.sizeDelta = new Vector2(line.rectTransform.sizeDelta.x, height);
            return line;
        }

        /// <summary>一小段胶带，用于把照片/纸条"贴"在纸上。</summary>
        public static Image Tape(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size, float angle)
        {
            Image tape = Image(parent, name, MenuArt.Tape, new Color(1f, 1f, 1f, 0.9f), UImage.Type.Simple, false);
            RectTransform rect = tape.rectTransform;
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            rect.localRotation = Quaternion.Euler(0f, 0f, angle);
            return tape;
        }

        /// <summary>红色印章（环形轮廓 + 文字），整体略微倾斜。</summary>
        public static RectTransform Stamp(
            Transform parent,
            string name,
            string content,
            Vector2 anchor,
            Vector2 position,
            float size,
            float angle)
        {
            RectTransform root = Rect(parent, name, anchor, new Vector2(0.5f, 0.5f), position, new Vector2(size, size));
            root.localRotation = Quaternion.Euler(0f, 0f, angle);

            Image ring = Image(root, "Ring", MenuArt.StampRing, new Color(1f, 1f, 1f, 0.9f));
            ring.rectTransform.anchorMin = Vector2.zero;
            ring.rectTransform.anchorMax = Vector2.one;
            ring.rectTransform.offsetMin = Vector2.zero;
            ring.rectTransform.offsetMax = Vector2.zero;

            TextMeshProUGUI label = Text(root, "Label", content, size * 0.19f, MenuTheme.StampRedSoft, TextAlignmentOptions.Center, FontStyles.Bold);
            label.characterSpacing = 6f;
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(size * 0.1f, size * 0.1f);
            label.rectTransform.offsetMax = new Vector2(-size * 0.1f, -size * 0.1f);
            return root;
        }

        public static void SetText(TextMeshProUGUI text, string content)
        {
            if (text != null) text.text = content;
        }

        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }
    }
}
