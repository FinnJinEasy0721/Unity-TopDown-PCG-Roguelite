using UnityEngine;
using UnityEngine.UI;

namespace TopDown.View
{
    /// <summary>
    /// 屏幕准星：跟随鼠标、随当前散布张开，并在开火瞬间向外顶一下（纯视觉，不影响弹道）。
    /// 四段线默认带深色描边，亮背景（天空/白墙）与暗背景都能看清。
    /// 开镜时额外做一次「聚焦」收拢：间隙压缩、线段变细变短、开火顶开被抑制。
    /// 自己搭 Canvas，不依赖任何美术资源；鼠标位置由组合根每帧注入，
    /// 因此这里不需要知道输入库的存在。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CrosshairHud : MonoBehaviour
    {
        [Header("引用")]
        [Tooltip("散布来源，用于把角度换算成准星张开像素")]
        [SerializeField] private TopDown.Weapon.PlayerWeaponFire fire;
        [Tooltip("用于世界尺寸换算的相机，留空取主相机")]
        [SerializeField] private Camera viewCamera;

        [Header("外观")]
        [SerializeField] private Color color = new Color(1f, 1f, 1f, 0.95f);
        [SerializeField, Min(1f)] private float segmentLength = 12f;
        [SerializeField, Min(1f)] private float segmentThickness = 4f;
        [Tooltip("静止时的最小间隙（像素）")]
        [SerializeField, Min(0f)] private float baseGap = 8f;
        [Tooltip("间隙上限（像素），避免大散布时准星飞出屏幕")]
        [SerializeField, Min(1f)] private float maxGap = 90f;
        [Tooltip("把散布角换算成屏幕像素时使用的参考距离（米）")]
        [SerializeField, Min(0.1f)] private float referenceDistance = 6f;
        [SerializeField] private bool showCenterDot = true;
        [SerializeField, Min(1f)] private float dotSize = 3f;

        [Header("描边")]
        [Tooltip("在线段后面加一圈深色描边，保证任何背景上都清晰")]
        [SerializeField] private bool showOutline = true;
        [Tooltip("描边比线段粗多少像素")]
        [SerializeField, Min(0f)] private float outlineExtra = 3f;
        [SerializeField] private Color outlineColor = new Color(0f, 0f, 0f, 0.7f);

        [Header("开镜聚焦")]
        [Tooltip("聚焦完成后的间隙（像素）")]
        [SerializeField, Min(0f)] private float focusGap = 2f;
        [Tooltip("聚焦完成后的线段长度（像素）")]
        [SerializeField, Min(1f)] private float focusSegmentLength = 10f;
        [Tooltip("聚焦完成后的线段粗细（像素）")]
        [SerializeField, Min(1f)] private float focusSegmentThickness = 3f;
        [Tooltip("聚焦时对开火顶开的抑制比例，1 表示完全抑制")]
        [SerializeField, Range(0f, 1f)] private float focusKickSuppression = 0.85f;

        [Header("命中反馈")]
        [Tooltip("命中/击杀时在准星上画一个 X 标记")]
        [SerializeField] private bool showHitMarker = true;
        [Tooltip("普通命中标记停留时间（秒）")]
        [SerializeField, Min(0.01f)] private float hitMarkerSeconds = 0.2f;
        [Tooltip("击杀标记停留时间（秒）")]
        [SerializeField, Min(0.01f)] private float killMarkerSeconds = 0.35f;
        [SerializeField, Min(1f)] private float hitMarkerLength = 14f;
        [SerializeField, Min(1f)] private float hitMarkerThickness = 4f;
        [Tooltip("标记离准星中心的距离（像素）")]
        [SerializeField, Min(0f)] private float hitMarkerGap = 12f;
        [SerializeField] private Color hitMarkerColor = new Color(1f, 1f, 1f, 0.95f);
        [SerializeField] private Color killMarkerColor = new Color(1f, 0.25f, 0.16f, 1f);
        [Tooltip("击杀标记相对普通命中标记的放大倍率")]
        [SerializeField, Min(1f)] private float killMarkerScale = 1.5f;

        private Canvas canvas;
        private RectTransform root;
        private RectTransform[] segments;
        private RectTransform[] outlines;
        private RectTransform[] markers;
        private RectTransform[] markerOutlines;
        private RectTransform dot;
        private RectTransform dotOutline;
        private bool armed;
        private bool hasPointer;
        private Vector2 pointer;
        private float spreadDegrees;
        private float kickDegrees;
        private float focus;
        private bool focusTarget;
        private float focusSeconds = 0.16f;

        private Color markerColor;
        private float markerTimer;
        private float markerDuration = 1f;
        private float markerScale = 1f;

        /// <summary>当前聚焦程度（0 普通准星，1 完全开镜），用于验证与外部联动。</summary>
        public float Focus => focus;

        /// <summary>命中标记是否正在显示（调试/验证用）。</summary>
        public bool HitMarkerVisible => markerTimer > 0f;

        /// <summary>最近一次标记是否为击杀颜色。</summary>
        public Color CurrentMarkerColor => markerColor;

        private void Awake()
        {
            if (viewCamera == null) viewCamera = Camera.main;
            Build();
        }

        private void OnEnable()
        {
            if (fire == null) return;

            fire.ShotFired += HandleShot;
            fire.SpreadChanged += HandleSpread;
        }

        private void OnDisable()
        {
            if (fire != null)
            {
                fire.ShotFired -= HandleShot;
                fire.SpreadChanged -= HandleSpread;
            }

            Cursor.visible = true;
        }

        /// <summary>由组合根注入本帧的屏幕指针位置。</summary>
        public void SetPointer(Vector2 screenPosition)
        {
            pointer = screenPosition;
            hasPointer = true;
        }

        /// <summary>由组合根注入是否手持武器；空手时隐藏准星并恢复系统光标。</summary>
        public void SetArmed(bool value)
        {
            if (armed == value) return;

            armed = value;
            if (root != null) root.gameObject.SetActive(value);
            Cursor.visible = !value;
        }

        /// <summary>由组合根注入开镜聚焦状态；<paramref name="seconds"/> 是收拢/还原的过渡时长。</summary>
        public void SetScopeFocus(bool active, float seconds)
        {
            focusTarget = active;
            focusSeconds = Mathf.Max(0.01f, seconds);
        }

        private void HandleSpread(float degrees) => spreadDegrees = degrees;

        private void HandleShot(TopDown.Weapon.ShotReport report)
        {
            if (report.Weapon == null) return;

            kickDegrees = Mathf.Min(30f, kickDegrees + report.Weapon.Combat.VisualKickDegrees);

            if (!showHitMarker || !report.HitDamageable) return;

            markerColor = report.Killed ? killMarkerColor : hitMarkerColor;
            markerDuration = report.Killed ? killMarkerSeconds : hitMarkerSeconds;
            markerTimer = markerDuration;
            markerScale = report.Killed ? killMarkerScale : 1f;
        }

        private void Update()
        {
            if (root == null) return;

            kickDegrees *= Mathf.Exp(-14f * Time.deltaTime);
            if (kickDegrees < 0.01f) kickDegrees = 0f;

            focus = Mathf.MoveTowards(focus, focusTarget ? 1f : 0f, Time.deltaTime / focusSeconds);

            Vector2 screenPoint = hasPointer ? pointer : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            screenPoint.x = Mathf.Clamp(screenPoint.x, 0f, Screen.width);
            screenPoint.y = Mathf.Clamp(screenPoint.y, 0f, Screen.height);
            root.position = new Vector3(screenPoint.x, screenPoint.y, 0f);

            LayoutSegments(ComputeGapPixels());
            TickMarker();
        }

        private void TickMarker()
        {
            if (markers == null) return;

            if (markerTimer > 0f)
            {
                markerTimer -= Time.unscaledDeltaTime;

                float t = 1f - Mathf.Clamp01(markerTimer / Mathf.Max(0.0001f, markerDuration));
                float alpha = 1f - t * t;
                float scale = Mathf.Lerp(markerScale, 1f, Mathf.Clamp01(t * 2.5f));
                ApplyMarker(alpha, scale);
            }
            else
            {
                ApplyMarker(0f, 1f);
            }
        }

        private void ApplyMarker(float alpha, float scale)
        {
            bool visible = alpha > 0.01f;

            for (int i = 0; i < markers.Length; i++)
            {
                RectTransform marker = markers[i];
                if (marker == null) continue;

                RectTransform outline = markerOutlines != null && i < markerOutlines.Length ? markerOutlines[i] : null;

                // 描边必须与线体同步显隐：不可见时提前 continue 会让四块黑色描边永久停在准星正中
                marker.gameObject.SetActive(visible);
                if (outline != null) outline.gameObject.SetActive(visible);
                if (!visible) continue;

                float length = hitMarkerLength * scale;
                float thickness = hitMarkerThickness * scale;
                float angle = 45f + i * 90f;
                float radians = angle * Mathf.Deg2Rad;
                Vector2 offset = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * (hitMarkerGap * scale + length * 0.5f);

                marker.sizeDelta = new Vector2(thickness, length);
                marker.anchoredPosition = offset;
                marker.localEulerAngles = new Vector3(0f, 0f, angle);

                Color color = markerColor;
                color.a *= alpha;
                marker.GetComponent<Image>().color = color;

                if (outline == null) continue;

                outline.sizeDelta = new Vector2(thickness + outlineExtra, length + outlineExtra);
                outline.anchoredPosition = offset;
                outline.localEulerAngles = new Vector3(0f, 0f, angle);

                Color outlineColorValue = outlineColor;
                outlineColorValue.a *= alpha;
                outline.GetComponent<Image>().color = outlineColorValue;
            }
        }

        private float ComputeGapPixels()
        {
            float pixelsPerWorldUnit = PixelsPerWorldUnit();

            // 开镜时准星已经收拢，后坐力的顶开跟着一起抑制，否则一枪就把准星炸出镜筒
            float effectiveKick = kickDegrees * Mathf.Lerp(1f, 1f - focusKickSuppression, focus);
            float worldRadius = Mathf.Tan((spreadDegrees + effectiveKick) * Mathf.Deg2Rad) * referenceDistance;
            float gap = Mathf.Clamp(baseGap + worldRadius * pixelsPerWorldUnit, baseGap, maxGap);
            return Mathf.Lerp(gap, focusGap, focus);
        }

        /// <summary>
        /// 准星所在平面上「1 米 = 多少像素」：跟随相机直接给出视野半高（透视下由机位距离换算），
        /// 其他相机按正交视野或竖直 FOV 自行推算，保证透视/正交下准星张开幅度一致。
        /// </summary>
        private float PixelsPerWorldUnit()
        {
            if (viewCamera == null) viewCamera = Camera.main;
            if (viewCamera == null) return Screen.height / Mathf.Max(0.01f, referenceDistance * 2f);

            float halfHeight = referenceDistance;
            if (viewCamera.TryGetComponent(out TopDownCameraFollow follow)) halfHeight = follow.CurrentViewHalfHeight;
            else if (viewCamera.orthographic) halfHeight = viewCamera.orthographicSize;
            else halfHeight = referenceDistance * Mathf.Tan(0.5f * viewCamera.fieldOfView * Mathf.Deg2Rad);

            return Screen.height / Mathf.Max(0.01f, halfHeight * 2f);
        }

        private void LayoutSegments(float gap)
        {
            float length = Mathf.Lerp(segmentLength, focusSegmentLength, focus);
            float thickness = Mathf.Lerp(segmentThickness, focusSegmentThickness, focus);
            float offset = gap + length * 0.5f;

            segments[0].anchoredPosition = new Vector2(offset, 0f);   // 右
            segments[1].anchoredPosition = new Vector2(-offset, 0f);  // 左
            segments[2].anchoredPosition = new Vector2(0f, offset);   // 上
            segments[3].anchoredPosition = new Vector2(0f, -offset);  // 下

            for (int i = 0; i < segments.Length; i++)
            {
                segments[i].sizeDelta = new Vector2(length, thickness);

                if (outlines == null) continue;

                outlines[i].anchoredPosition = segments[i].anchoredPosition;
                outlines[i].sizeDelta = new Vector2(length + outlineExtra, thickness + outlineExtra);
            }

            if (dot != null) dot.gameObject.SetActive(showCenterDot);
            if (dotOutline != null) dotOutline.gameObject.SetActive(showCenterDot && showOutline);
        }

        private void Build()
        {
            if (root != null) return;

            var canvasObject = new GameObject("CrosshairCanvas", typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);

            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = 1f;

            var rootObject = new GameObject("Root", typeof(RectTransform));
            rootObject.transform.SetParent(canvasObject.transform, false);
            root = (RectTransform)rootObject.transform;
            root.anchorMin = new Vector2(0.5f, 0.5f);
            root.anchorMax = new Vector2(0.5f, 0.5f);
            root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = Vector2.zero;

            // 先建描边、再建线段，UGUI 后建的绘制在上层
            if (showOutline)
            {
                dotOutline = CreateSegment(root, "DotOutline", dotSize + outlineExtra, dotSize + outlineExtra, outlineColor, false);

                outlines = new RectTransform[4];
                for (int i = 0; i < outlines.Length; i++)
                {
                    bool vertical = i >= 2;
                    outlines[i] = CreateSegment(root, $"Outline{i}",
                        segmentLength + outlineExtra, segmentThickness + outlineExtra, outlineColor, vertical);
                }
            }

            segments = new RectTransform[4];
            for (int i = 0; i < segments.Length; i++)
            {
                bool vertical = i >= 2;
                segments[i] = CreateSegment(root, $"Segment{i}",
                    segmentLength, segmentThickness, color, vertical);
            }

            dot = CreateSegment(root, "Dot", dotSize, dotSize, color, false);

            BuildHitMarker();

            root.gameObject.SetActive(armed);
        }

        private void BuildHitMarker()
        {
            if (!showHitMarker) return;

            if (showOutline)
            {
                markerOutlines = new RectTransform[4];
                for (int i = 0; i < markerOutlines.Length; i++)
                {
                    markerOutlines[i] = CreateBar(
                        root,
                        $"HitMarkerOutline{i}",
                        hitMarkerThickness + outlineExtra,
                        hitMarkerLength + outlineExtra,
                        outlineColor);
                }
            }

            markers = new RectTransform[4];
            for (int i = 0; i < markers.Length; i++)
            {
                markers[i] = CreateBar(root, $"HitMarker{i}", hitMarkerThickness, hitMarkerLength, hitMarkerColor);
            }

            ApplyMarker(0f, 1f);
        }

        private static RectTransform CreateBar(RectTransform parent, string name, float width, float height, Color barColor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);

            var rect = (RectTransform)go.transform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(width, height);

            var image = go.GetComponent<Image>();
            image.color = barColor;
            image.raycastTarget = false;

            return rect;
        }

        private RectTransform CreateSegment(
            RectTransform parent,
            string name,
            float length,
            float thickness,
            Color segmentColor,
            bool vertical)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);

            var rect = (RectTransform)go.transform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(length, thickness);

            if (vertical) rect.localRotation = Quaternion.Euler(0f, 0f, 90f);

            var image = go.GetComponent<Image>();
            image.color = segmentColor;
            image.raycastTarget = false;

            return rect;
        }
    }
}
