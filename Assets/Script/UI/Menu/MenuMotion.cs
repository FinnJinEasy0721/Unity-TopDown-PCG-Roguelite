using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TopDown.UI
{
    /// <summary>
    /// 全屏扫描转场：一条不透明的黑板从屏幕左侧扫到右侧，扫过中点时切换面板。
    /// 黑板的左右边各压一条红线，扫到屏幕上时像一道扫描光栅。
    /// 全部用 unscaled 时间驱动，暂停/慢动作下依然按真实速度播完。
    /// </summary>
    public sealed class MenuTransition : MonoBehaviour
    {
        private const float DefaultDuration = 0.46f;
        private const float BandWidth = 2400f;
        private const float BandHeight = 1400f;

        private RectTransform band;
        private Action pending;
        private bool running;
        private bool swapped;
        private float elapsed;
        private float duration = DefaultDuration;

        public bool IsPlaying => running;

        /// <summary>在画布最上层创建转场层（自带 RectMask2D，超出屏幕的部分会被裁掉）。</summary>
        public static MenuTransition Create(Transform canvas)
        {
            var go = new GameObject("MenuTransition", typeof(RectTransform), typeof(RectMask2D));
            go.transform.SetParent(canvas, false);

            var root = (RectTransform)go.transform;
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;
            root.pivot = new Vector2(0.5f, 0.5f);

            var transition = go.AddComponent<MenuTransition>();
            transition.BuildBand(root);
            go.SetActive(false);
            return transition;
        }

        private void BuildBand(RectTransform root)
        {
            var bandObject = new GameObject("Band", typeof(RectTransform));
            bandObject.transform.SetParent(root, false);

            band = (RectTransform)bandObject.transform;
            band.anchorMin = new Vector2(0.5f, 0.5f);
            band.anchorMax = new Vector2(0.5f, 0.5f);
            band.pivot = new Vector2(0.5f, 0.5f);
            band.sizeDelta = new Vector2(BandWidth, BandHeight);
            band.anchoredPosition = new Vector2(-BandWidth, 0f);

            Image body = MenuUi.Image(band, "Body", null, new Color(0.024f, 0.028f, 0.032f, 1f));
            MenuUi.Fill(body.rectTransform);

            // 前缘（右）一条亮红线、后缘（左）一条窄红线，中间两道极淡的拖动条纹
            Image lead = MenuUi.Image(band, "Lead", null, MenuTheme.StampRedSoft);
            MenuUi.Place(lead.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(0f, 0f), new Vector2(6f, BandHeight));

            Image trail = MenuUi.Image(band, "Trail", null, MenuUi.WithAlpha(MenuTheme.StampRed, 0.55f));
            MenuUi.Place(trail.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(0f, 0f), new Vector2(2f, BandHeight));

            for (int i = 0; i < 3; i++)
            {
                Image stripe = MenuUi.Image(band, "Stripe" + i, null,
                    MenuUi.WithAlpha(MenuTheme.StampRed, 0.16f - i * 0.045f));
                MenuUi.Place(stripe.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                    new Vector2(-28f - i * 26f, 0f), new Vector2(1f, BandHeight));
            }
        }

        /// <summary>播一次转场；中途被再次调用时直接忽略，避免叠加。</summary>
        public void Play(Action swap)
        {
            if (running) return;

            pending = swap;
            elapsed = 0f;
            swapped = false;
            running = true;

            if (band != null) band.anchoredPosition = new Vector2(-BandWidth, 0f);
            gameObject.SetActive(true);
        }

        private void Update()
        {
            if (!running) return;

            elapsed += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(elapsed / duration);

            if (band != null)
            {
                // 加速-匀速-加速的手感：0→0.5 扫进来，0.5→1 扫出去
                float eased = progress;
                band.anchoredPosition = new Vector2(Mathf.Lerp(-BandWidth, BandWidth, eased), 0f);
            }

            if (!swapped && progress >= 0.5f)
            {
                swapped = true;
                Action action = pending;
                pending = null;
                action?.Invoke();
            }

            if (progress >= 1f)
            {
                running = false;
                pending = null;
                gameObject.SetActive(false);
            }
        }
    }

    /// <summary>面板内的循环扫描光带：每 period 秒扫过一次，其余时间停在屏幕外。</summary>
    [DisallowMultipleComponent]
    public sealed class MenuScanSweep : MonoBehaviour
    {
        public float period = 9f;
        public float sweepSeconds = 3.2f;
        public float padding = 260f;

        private RectTransform rect;
        private float offset;

        private void Awake()
        {
            rect = (RectTransform)transform;
        }

        private void OnEnable()
        {
            offset = UnityEngine.Random.Range(0f, period * 0.6f);
        }

        private void Update()
        {
            if (rect == null) return;

            var parent = rect.parent as RectTransform;
            if (parent == null) return;

            float travel = parent.rect.width + padding * 2f;
            offset += Time.unscaledDeltaTime;
            if (offset >= period) offset -= period;

            bool sweeping = offset <= sweepSeconds;
            float t = sweeping ? Mathf.Clamp01(offset / Mathf.Max(0.01f, sweepSeconds)) : 0f;
            float x = sweeping
                ? Mathf.Lerp(-travel * 0.5f, travel * 0.5f, t)
                : -travel * 0.5f - padding;

            rect.anchoredPosition = new Vector2(x, 0f);
        }
    }

    /// <summary>
    /// 打字机：逐字显示 TMP 文本。用 maxVisibleCharacters 实现，不会改变排版宽度，
    /// 因此在标题这种居左对齐的文本上不会跳动。面板每次激活都会重播。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MenuTypewriter : MonoBehaviour
    {
        public float characterDelay = 0.085f;
        public float startDelay = 0.06f;

        private TextMeshProUGUI label;
        private string content;
        private float elapsed;
        private bool finished;

        public void Play(string text)
        {
            content = text;
            elapsed = 0f;
            finished = false;
            Apply(0);
        }

        private void Awake()
        {
            label = GetComponent<TextMeshProUGUI>();
            if (string.IsNullOrEmpty(content) && label != null) content = label.text;
        }

        private void OnEnable()
        {
            elapsed = 0f;
            finished = false;
            Apply(0);
        }

        private void Update()
        {
            if (finished) return;

            elapsed += Time.unscaledDeltaTime;
            float time = elapsed - startDelay;
            if (time < 0f)
            {
                Apply(0);
                return;
            }

            Apply(Mathf.FloorToInt(time / Mathf.Max(0.001f, characterDelay)) + 1);
        }

        private void Apply(int visible)
        {
            if (label == null) label = GetComponent<TextMeshProUGUI>();
            if (label == null) return;

            int length = string.IsNullOrEmpty(content) ? 0 : content.Length;
            visible = Mathf.Clamp(visible, 0, length);
            label.maxVisibleCharacters = visible;

            if (visible >= length)
            {
                finished = true;
                label.maxVisibleCharacters = 9999;
            }
        }
    }

    /// <summary>一条从 0 长到目标宽度的红线/细线，用于标题下方的"划线"入场。</summary>
    [DisallowMultipleComponent]
    public sealed class MenuRevealBar : MonoBehaviour
    {
        public float targetWidth = 520f;
        public float duration = 0.5f;
        public float delay = 0.12f;

        private RectTransform rect;
        private float height;
        private float elapsed;

        public void Play(float width, float delaySeconds = 0.12f)
        {
            rect = (RectTransform)transform;
            targetWidth = width;
            delay = delaySeconds;
            height = rect.sizeDelta.y;
            elapsed = 0f;
            rect.sizeDelta = new Vector2(0f, height);
            enabled = true;
        }

        private void OnEnable()
        {
            if (rect == null) rect = (RectTransform)transform;
            if (height <= 0f) height = rect.sizeDelta.y;
            rect.sizeDelta = new Vector2(0f, height);
            elapsed = 0f;
        }

        private void Update()
        {
            if (rect == null) return;

            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01((elapsed - delay) / Mathf.Max(0.01f, duration));
            rect.sizeDelta = new Vector2(targetWidth * Mathf.SmoothStep(0f, 1f, t), height);

            if (t >= 1f) enabled = false;
        }
    }

    /// <summary>焦点扫光：一行被选中时，一条柔光从左侧扫到右侧，扫完即隐。</summary>
    [DisallowMultipleComponent]
    public sealed class MenuFocusSweep : MonoBehaviour
    {
        private const float Duration = 0.34f;

        private RectTransform rect;
        private Image image;
        private float bandWidth;
        private float elapsed;
        private bool running;

        public static MenuFocusSweep Create(RectTransform parent, float width = 150f)
        {
            Image visual = MenuUi.Image(parent, "FocusSweep", MenuArt.ScanBand,
                new Color(1f, 0.62f, 0.52f, 0f));
            visual.raycastTarget = false;

            RectTransform rect = visual.rectTransform;
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(width, 0f);
            rect.anchoredPosition = new Vector2(-width, 0f);

            var sweep = visual.gameObject.AddComponent<MenuFocusSweep>();
            sweep.rect = rect;
            sweep.image = visual;
            sweep.bandWidth = width;
            // 压在最下层：先插进来，后面的文字仍然盖在光带上
            rect.SetSiblingIndex(1);
            return sweep;
        }

        public void Play()
        {
            elapsed = 0f;
            running = true;
            gameObject.SetActive(true);
            Apply(0f);
        }

        private void Apply(float progress)
        {
            if (rect == null || image == null) return;

            var parent = rect.parent as RectTransform;
            float width = parent != null ? parent.rect.width : 640f;
            float x = Mathf.Lerp(-bandWidth, width + bandWidth, progress);

            rect.anchoredPosition = new Vector2(x, 0f);
            image.color = new Color(1f, 0.62f, 0.52f, Mathf.Sin(progress * Mathf.PI) * 0.16f);
        }

        private void Update()
        {
            if (!running) return;

            elapsed += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(elapsed / Duration);
            Apply(progress);

            if (progress >= 1f)
            {
                running = false;
                if (image != null) image.color = new Color(1f, 0.62f, 0.52f, 0f);
            }
        }
    }

    /// <summary>呼吸/脉冲：在线指示点、威胁条这类需要持续微动的小元素。</summary>
    [DisallowMultipleComponent]
    public sealed class MenuPulse : MonoBehaviour
    {
        public float period = 2.4f;
        public float minAlpha = 0.35f;
        public float maxAlpha = 1f;
        public float scaleAmount = 0.14f;
        public float phase;

        private Graphic graphic;
        private Color baseColor;
        private Vector3 baseScale;

        private void Awake()
        {
            Capture();
        }

        private void OnEnable()
        {
            Capture();
        }

        private void Capture()
        {
            graphic = GetComponent<Graphic>();
            if (graphic != null) baseColor = graphic.color;
            baseScale = transform.localScale;
        }

        private void Update()
        {
            float t = (Mathf.Sin((Time.unscaledTime + phase) * Mathf.PI * 2f / Mathf.Max(0.01f, period)) + 1f) * 0.5f;

            if (graphic != null)
            {
                Color color = baseColor;
                color.a = baseColor.a * Mathf.Lerp(minAlpha, maxAlpha, t);
                graphic.color = color;
            }

            if (scaleAmount > 0f && graphic != null)
            {
                float k = 1f + scaleAmount * t;
                transform.localScale = new Vector3(baseScale.x * k, baseScale.y * k, baseScale.z);
            }
        }
    }
}
