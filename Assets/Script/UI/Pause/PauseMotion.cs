using UnityEngine;
using UnityEngine.UI;

namespace TopDown.UI.Pause
{
    /// <summary>
    /// 图形透明度呼吸：给状态点、危险横条这类装饰做「活着」的感觉。
    /// 用 unscaledTime，暂停（timeScale=0）时依然会动。
    /// </summary>
    public sealed class PausePulseGraphic : MonoBehaviour
    {
        private Graphic graphic;
        private Color baseColor;
        private bool cached;

        private float minAlpha = 0.45f;
        private float maxAlpha = 1f;
        private float period = 2f;

        public void Configure(float min, float max, float seconds)
        {
            minAlpha = Mathf.Clamp01(min);
            maxAlpha = Mathf.Clamp01(max);
            period = Mathf.Max(0.05f, seconds);
        }

        private void Awake() => Cache();

        private void OnEnable() => Cache();

        private void Cache()
        {
            if (graphic == null) graphic = GetComponent<Graphic>();
            if (graphic != null)
            {
                baseColor = graphic.color;
                cached = true;
            }
        }

        private void Update()
        {
            if (!cached) Cache();
            if (graphic == null) return;

            float t = (Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / period) + 1f) * 0.5f;
            t = Mathf.SmoothStep(0f, 1f, t);

            Color color = baseColor;
            color.a = baseColor.a * Mathf.Lerp(minAlpha, maxAlpha, t);
            graphic.color = color;
        }
    }

    /// <summary>
    /// 横向循环扫描线：在固定宽度的容器里从左到右移动，到右端后回到左端。
    /// 只改 anchoredPosition，不改尺寸，适合放在面板顶边做「终端扫描」装饰。
    /// </summary>
    public sealed class PauseSweep : MonoBehaviour
    {
        private RectTransform rect;
        private float containerWidth = 1200f;
        private float sweepWidth = 120f;
        private float speed = 210f;

        /// <param name="width">容器宽度（参考分辨率像素）。</param>
        /// <param name="sweep">扫描线自身宽度。</param>
        /// <param name="pixelsPerSecond">移动速度。</param>
        public void Configure(float width, float sweep, float pixelsPerSecond)
        {
            containerWidth = Mathf.Max(1f, width);
            sweepWidth = Mathf.Max(1f, sweep);
            speed = Mathf.Max(0f, pixelsPerSecond);
        }

        private void Awake() => rect = (RectTransform)transform;

        private void OnEnable()
        {
            if (rect == null) rect = (RectTransform)transform;
        }

        private void Update()
        {
            if (rect == null || speed <= 0f) return;

            float span = Mathf.Max(1f, containerWidth - sweepWidth);
            float t = Mathf.Repeat(Time.unscaledTime * speed, span);
            float x = -containerWidth * 0.5f + sweepWidth * 0.5f + t;
            rect.anchoredPosition = new Vector2(x, rect.anchoredPosition.y);
        }
    }
}
