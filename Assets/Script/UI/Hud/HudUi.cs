using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UImage = UnityEngine.UI.Image;

namespace TopDown.UI.Hud
{
    /// <summary>UGUI / TMP 的创建工具：HUD 所有控件都在运行时生成，不依赖预制体层级。</summary>
    internal static class HudUi
    {
        public static RectTransform CreateRect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static UImage CreateImage(Transform parent, string name, Sprite sprite, Color color, bool sliced = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(UImage));
            go.transform.SetParent(parent, false);

            var image = go.GetComponent<UImage>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;

            if (sliced)
            {
                image.type = UImage.Type.Sliced;
                image.pixelsPerUnitMultiplier = 1f;
            }

            return image;
        }

        public static RawImage CreateRawImage(Transform parent, string name, Texture texture, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(parent, false);

            var image = go.GetComponent<RawImage>();
            image.texture = texture;
            image.color = color;
            image.raycastTarget = false;

            return image;
        }

        public static TMP_Text CreateText(
            Transform parent,
            string name,
            TMP_FontAsset font,
            string content,
            float size,
            Color color,
            TextAlignmentOptions alignment)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var text = go.GetComponent<TextMeshProUGUI>();
            if (font != null) text.font = font;

            text.text = content;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
            text.richText = true;
            text.characterSpacing = 0f;
            text.margin = Vector4.zero;

            return text;
        }

        /// <summary>填充 + 描边两层组成的斜切面板，返回填充层，描边层从 out 参数拿到（用于高亮/受击闪红）。</summary>
        public static UImage CreatePanel(
            Transform parent,
            string name,
            Color fillColor,
            Color borderColor,
            out UImage border)
        {
            var root = CreateRect(parent, name);
            Stretch(root);

            var fill = CreateImage(root, "Fill", HudArt.ChamferFill, fillColor, true);
            Stretch((RectTransform)fill.transform);

            border = CreateImage(root, "Border", HudArt.ChamferBorder, borderColor, true);
            Stretch((RectTransform)border.transform);

            return fill;
        }

        public static void Place(
            RectTransform rect,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPosition,
            Vector2 size)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
        }

        /// <summary>四角同锚点的简化版（暂停菜单这类固定尺寸面板用）。</summary>
        public static void Place(
            RectTransform rect,
            Vector2 anchor,
            Vector2 pivot,
            Vector2 anchoredPosition,
            Vector2 size)
        {
            Place(rect, anchor, anchor, pivot, anchoredPosition, size);
        }

        public static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        /// <summary>带内边距的拉伸（left/right/top/bottom 单位是参考分辨率像素）。</summary>
        public static void Stretch(RectTransform rect, float left, float right, float top, float bottom)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        public static void SetAlpha(Graphic graphic, float alpha)
        {
            if (graphic == null) return;

            Color color = graphic.color;
            color.a = alpha;
            graphic.color = color;
        }
    }
}
