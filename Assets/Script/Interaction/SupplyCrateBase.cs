using System.Collections.Generic;
using TMPro;
using TopDown.View;
using UnityEngine;
using UnityEngine.Rendering;

namespace TopDown.Interaction
{
    /// <summary>
    /// 补给箱基类：注册到全局列表供交互器就近查找，并负责方块外观、呼吸发光、
    /// 世界空间环形进度与标签文字。子类只回答两个问题：现在能不能用、用完之后怎么结算。
    ///
    /// 交互时长、外形、颜色都是 Inspector 字段，同一个预制体在场景里各自摆不同参数即可。
    /// </summary>
    [DisallowMultipleComponent]
    public abstract class SupplyCrateBase : MonoBehaviour, IPlayerInteractable
    {
        // 俯视相机离地约 10m，环形画得太细在 720p 下只有一两个像素，几乎看不见
        private const float RingWidth = 0.055f;
        private const int RingSegments = 48;

        [Header("交互")]
        [Tooltip("玩家可以开始长按拾取的距离（米）")]
        [SerializeField, Min(0.5f)] private float interactRadius = 2f;
        [Tooltip("长按多久完成一次使用（秒）")]
        [SerializeField, Min(0.1f)] private float holdDuration = 1.5f;

        [Header("外观")]
        [Tooltip("方块本体；留空则自动找名为 Body 的子物体")]
        [SerializeField] private Transform body;
        [Tooltip("自转速度（度/秒）。补给箱默认静止放在地上，保持 0")]
        [SerializeField] private float spinSpeed = 0f;
        [Tooltip("呼吸发光的渲染器；留空则取本体上的渲染器")]
        [SerializeField] private Renderer glowRenderer;
        [Tooltip("呼吸最暗/最亮之间的自发光倍率")]
        [SerializeField, Min(0f)] private float glowMin = 0.35f;
        [SerializeField, Min(0f)] private float glowMax = 1.15f;
        [Tooltip("世界空间标签字体；留空使用 TMP 默认字体")]
        [SerializeField] private TMP_FontAsset labelFont;
        [SerializeField] private Color labelColor = new Color(0.94f, 0.95f, 0.92f, 1f);
        [Tooltip("环形轨道与长按进度的颜色")]
        [SerializeField] private Color ringColor = new Color(0.84f, 0.19f, 0.09f, 1f);
        [Tooltip("环形进度离地高度（米），按箱子模型高度调")]
        [SerializeField, Min(0.2f)] private float ringHeight = 1.0f;
        [Tooltip("环形半径（米），按箱子宽度调")]
        [SerializeField, Min(0.05f)] private float ringRadius = 0.34f;

        private static readonly List<SupplyCrateBase> Registered = new List<SupplyCrateBase>();

        private Transform ringBillboard;
        private LineRenderer ringTrack;
        private LineRenderer ringProgress;
        private Canvas labelCanvas;
        private TMP_Text label;
        private Material ringTrackMaterial;
        private Material ringProgressMaterial;
        private MaterialPropertyBlock glowBlock;
        private bool focused;
        private float holdProgress;
        private float glowTime;
        private bool consumed;

        public Vector3 InteractPosition => transform.position;
        public float InteractRadius => interactRadius;
        public float HoldDuration => holdDuration;
        public bool IsInteractable => !consumed && CanInteract;

        /// <summary>子类的可用条件（不含「已消耗」判断）。</summary>
        protected abstract bool CanInteract { get; }

        /// <summary>标签第一行文字（武器名 / 剩余次数）。</summary>
        protected abstract string LabelText { get; }

        /// <summary>是否已被消耗（已消耗的箱子不再参与交互，但外观保留）。</summary>
        protected bool Consumed => consumed;

        /// <summary>玩家当前是否在交互范围内（子类据此决定标签要不要显示具体内容）。</summary>
        protected bool Focused => focused;

        protected virtual void Awake()
        {
            if (body == null) body = transform.Find("Body");
            if (body == null) body = transform;
            if (glowRenderer == null) glowRenderer = body.GetComponentInChildren<Renderer>();
            glowBlock = new MaterialPropertyBlock();

            BuildRing();
            BuildLabel();
            RefreshLabel();
        }

        protected virtual void Start() { }

        protected virtual void OnEnable() => Registered.Add(this);

        protected virtual void OnDisable() => Registered.Remove(this);

        protected virtual void Update()
        {
            glowTime += Time.deltaTime;

            if (!consumed && body != null && Mathf.Abs(spinSpeed) > 0.01f)
            {
                body.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.Self);
            }

            ApplyGlow();
        }

        protected virtual void LateUpdate()
        {
            Camera camera = Camera.main;
            if (camera == null) return;

            if (ringBillboard != null) ringBillboard.rotation = camera.transform.rotation;
            if (labelCanvas != null) labelCanvas.transform.rotation = camera.transform.rotation;
        }

        private void OnDestroy()
        {
            Registered.Remove(this);

            if (ringTrackMaterial != null) Destroy(ringTrackMaterial);
            if (ringProgressMaterial != null) Destroy(ringProgressMaterial);
        }

        // ───────────────────────── 交互 ─────────────────────────

        public void SetFocused(bool value)
        {
            if (focused == value) return;

            focused = value;
            if (ringBillboard != null && !consumed)
            {
                ringBillboard.gameObject.SetActive(value || holdProgress > 0.0001f);
            }

            RefreshLabel();
        }

        public void SetHoldProgress(float progress)
        {
            holdProgress = Mathf.Clamp01(progress);
            if (ringProgress == null) return;

            if (ringBillboard != null && !consumed)
            {
                ringBillboard.gameObject.SetActive(focused || holdProgress > 0.0001f);
            }

            if (holdProgress <= 0.0001f)
            {
                ringProgress.gameObject.SetActive(false);
                return;
            }

            ringProgress.gameObject.SetActive(true);

            int segments = Mathf.Max(2, Mathf.CeilToInt(RingSegments * holdProgress));
            ringProgress.positionCount = segments + 1;

            for (int i = 0; i <= segments; i++)
            {
                float t = holdProgress * i / segments;
                float angle = (90f - 360f * t) * Mathf.Deg2Rad;
                float radius = ringRadius + RingWidth * 1.6f;
                ringProgress.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f));
            }
        }

        public void CompleteInteract(GameObject player)
        {
            if (!IsInteractable) return;

            SetHoldProgress(0f);
            HandleComplete(player);
        }

        /// <summary>子类在真正结算成功后调用。</summary>
        protected abstract void HandleComplete(GameObject player);

        /// <summary>
        /// 标记为已耗尽：箱子留在原地、外观保留，但不再参与交互，
        /// 标签改为「已取走 / 已用完」，呼吸光熄灭。
        /// </summary>
        protected void Deplete()
        {
            if (consumed) return;

            consumed = true;
            focused = false;
            holdProgress = 0f;

            if (ringBillboard != null) ringBillboard.gameObject.SetActive(false);
            if (ringProgress != null) ringProgress.gameObject.SetActive(false);

            // 熄灭呼吸光，但保留一点中性微光：夜里空箱仍然看得出轮廓，不会像凭空消失
            if (glowRenderer != null && glowBlock != null)
            {
                glowRenderer.GetPropertyBlock(glowBlock);
                glowBlock.SetColor("_EmissionColor", new Color(0.35f, 0.33f, 0.30f));
                glowRenderer.SetPropertyBlock(glowBlock);
            }

            RefreshLabel();
        }

        /// <summary>水平距离（俯视视角下垂直高度差不参与判断）。</summary>
        public float DistanceTo(Vector3 position)
        {
            Vector3 offset = position - transform.position;
            offset.y = 0f;
            return offset.magnitude;
        }

        /// <summary>找离给定位置最近、且还能交互的补给箱。</summary>
        public static SupplyCrateBase FindNearest(Vector3 position)
        {
            SupplyCrateBase nearest = null;
            float best = float.MaxValue;

            for (int i = 0; i < Registered.Count; i++)
            {
                SupplyCrateBase crate = Registered[i];
                if (crate == null || !crate.IsInteractable) continue;

                float distance = crate.DistanceTo(position);
                if (distance > crate.InteractRadius || distance >= best) continue;

                best = distance;
                nearest = crate;
            }

            return nearest;
        }

        /// <summary>更新标签（次数、内容、聚焦状态变化后调用）。</summary>
        protected void RefreshLabel()
        {
            if (label == null) return;

            string text = LabelText;
            label.text = string.IsNullOrEmpty(text) ? string.Empty : text;
        }

        // ───────────────────────── 视觉 ─────────────────────────

        private void BuildRing()
        {
            ringBillboard = new GameObject("Ring").transform;
            ringBillboard.SetParent(transform, false);
            ringBillboard.localPosition = new Vector3(0f, ringHeight, 0f);
            ringBillboard.gameObject.SetActive(false);

            ringTrack = CreateLine("RingTrack", new Color(1f, 1f, 1f, 0.32f), true, out ringTrackMaterial);
            FillCircle(ringTrack, ringRadius);

            ringProgress = CreateLine("RingProgress", ringColor, false, out ringProgressMaterial);
            ringProgress.positionCount = 2;
            ringProgress.gameObject.SetActive(false);
        }

        private LineRenderer CreateLine(string name, Color color, bool loop, out Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(ringBillboard, false);

            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = loop;
            line.positionCount = loop ? RingSegments : 2;
            line.widthMultiplier = RingWidth;
            line.numCapVertices = 2;
            line.numCornerVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.textureMode = LineTextureMode.Stretch;

            material = RuntimePrimitives.CreateUnlitMaterial(color);
            material.hideFlags = HideFlags.DontSave;
            line.sharedMaterial = material;
            line.startColor = color;
            line.endColor = color;

            return line;
        }

        private static void FillCircle(LineRenderer line, float radius)
        {
            for (int i = 0; i < RingSegments; i++)
            {
                float angle = (Mathf.PI * 2f * i / RingSegments) + Mathf.PI * 0.5f;
                line.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0f));
            }
        }

        private void BuildLabel()
        {
            var canvasObject = new GameObject("Label", typeof(RectTransform), typeof(Canvas));
            canvasObject.transform.SetParent(transform, false);
            canvasObject.transform.localPosition = new Vector3(0f, ringHeight + 0.42f, 0f);
            canvasObject.transform.localScale = Vector3.one * 0.005f;

            labelCanvas = canvasObject.GetComponent<Canvas>();
            labelCanvas.renderMode = RenderMode.WorldSpace;
            labelCanvas.sortingOrder = 6;

            var canvasRect = (RectTransform)canvasObject.transform;
            canvasRect.sizeDelta = new Vector2(360f, 150f);

            // 深色底衬：夜里/亮背景都能读清武器名，不靠「凑近才看得见」
            var backObject = new GameObject("Back", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            backObject.transform.SetParent(canvasObject.transform, false);
            var backRect = (RectTransform)backObject.transform;
            backRect.anchorMin = Vector2.zero;
            backRect.anchorMax = Vector2.one;
            backRect.offsetMin = Vector2.zero;
            backRect.offsetMax = Vector2.zero;

            var background = backObject.GetComponent<UnityEngine.UI.Image>();
            background.color = new Color(0.02f, 0.025f, 0.03f, 0.58f);
            background.raycastTarget = false;

            var accentObject = new GameObject("Accent", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            accentObject.transform.SetParent(canvasObject.transform, false);
            var accentRect = (RectTransform)accentObject.transform;
            accentRect.anchorMin = new Vector2(0f, 0f);
            accentRect.anchorMax = new Vector2(0f, 1f);
            accentRect.pivot = new Vector2(0f, 0.5f);
            accentRect.offsetMin = Vector2.zero;
            accentRect.offsetMax = new Vector2(5f, 0f);

            var accent = accentObject.GetComponent<UnityEngine.UI.Image>();
            accent.color = ringColor;
            accent.raycastTarget = false;

            var textObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(canvasObject.transform, false);

            var textRect = (RectTransform)textObject.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(14f, 8f);
            textRect.offsetMax = new Vector2(-12f, -8f);

            label = textObject.GetComponent<TextMeshProUGUI>();
            label.font = labelFont != null ? labelFont : TMP_Settings.defaultFontAsset;
            label.fontSize = 52f;
            label.lineSpacing = -8f;
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Overflow;
            label.color = labelColor;
            label.text = string.Empty;
        }

        private void ApplyGlow()
        {
            if (glowRenderer == null || glowBlock == null) return;
            if (consumed) return;

            Renderer target = glowRenderer;
            float pulse = (Mathf.Sin(glowTime * 2.2f) + 1f) * 0.5f;
            float intensity = Mathf.Lerp(glowMin, glowMax, pulse);

            target.GetPropertyBlock(glowBlock);
            glowBlock.SetColor("_EmissionColor", AccentGlowColor() * intensity);
            target.SetPropertyBlock(glowBlock);
        }

        /// <summary>呼吸发光的颜色（默认取环形颜色）。</summary>
        protected virtual Color AccentGlowColor() => ringColor;
    }
}
