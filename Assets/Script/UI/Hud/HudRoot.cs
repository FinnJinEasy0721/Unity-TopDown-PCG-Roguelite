using System.Collections.Generic;
using TMPro;
using TopDown.Player;
using TopDown.Weapon;
using UnityEngine;
using UnityEngine.UI;

namespace TopDown.UI.Hud
{
    /// <summary>
    /// 局内 HUD 组合根：建一块共享 Canvas，把数据源（<see cref="HudModel"/>）交给各个面板。
    /// 面板本身不是 MonoBehaviour，也不认识玩家组件，预制体上只有这一个 HUD 组件。
    /// 画布顺序 95：位于开镜暗角（90）之上、准星（100）之下。
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(50)]
    public sealed class HudRoot : MonoBehaviour
    {
        [Header("数据源（留空自动从本物体查找）")]
        [SerializeField] private PlayerHealth health;
        [SerializeField] private PlayerWeaponLoadout loadout;
        [SerializeField] private PlayerWeaponFire fire;
        [SerializeField] private PlayerController controller;
        [SerializeField] private Camera viewCamera;
        [Tooltip("HUD 专用 SDF 字体，留空回落到 TMP 默认字体")]
        [SerializeField] private TMP_FontAsset font;

        [Header("屏幕装饰")]
        [SerializeField] private bool screenDecorations = true;
        [SerializeField, Range(0f, 0.2f)] private float scanlineOpacity = 0.05f;
        [SerializeField, Range(0f, 0.12f)] private float noiseOpacity = 0.022f;
        [SerializeField] private bool cornerBrackets = true;

        private RectTransform canvasRect;
        private Canvas hudCanvas;
        private RectTransform effectLayer;
        private RectTransform panelLayer;
        private RectTransform decorationLayer;
        private RectTransform overlayLayer;
        private RawImage scanlineImage;
        private RawImage noiseImage;
        private Vector2 lastCanvasSize;

        private HudModel model;
        private WeaponThumbnailRenderer thumbnails;
        private readonly List<HudWidget> widgets = new List<HudWidget>();

        private void Awake()
        {
            if (health == null) health = GetComponent<PlayerHealth>();
            if (loadout == null) loadout = GetComponent<PlayerWeaponLoadout>();
            if (fire == null) fire = GetComponent<PlayerWeaponFire>();
            if (controller == null) controller = GetComponent<PlayerController>();
            if (font == null) font = TMP_Settings.defaultFontAsset;

            BuildCanvas();
        }

        private void Start()
        {
            if (viewCamera == null) viewCamera = Camera.main;

            model = new HudModel(health, loadout, fire, controller);
            thumbnails = new WeaponThumbnailRenderer();

            var context = new HudContext
            {
                Model = model,
                Font = font,
                ViewCamera = viewCamera,
                Player = health != null ? health.transform : transform,
                Thumbnails = thumbnails,
                PanelLayer = panelLayer,
                EffectLayer = effectLayer,
                OverlayLayer = overlayLayer,
            };

            AddWidget(new DamageFeedbackHudWidget());
            AddWidget(new HealthHudWidget());
            AddWidget(new WeaponSlotsHudWidget());
            AddWidget(new AmmoHudWidget());
            AddWidget(new StatusHudWidget());
            AddWidget(new MountedPromptHudWidget());
            // 逃离/无尽模式的目标条：自由模式下会自动隐藏自己
            AddWidget(new ObjectiveHudWidget());

            foreach (HudWidget widget in widgets) widget.Initialize(context);
        }

        private void AddWidget(HudWidget widget) => widgets.Add(widget);

        /// <summary>
        /// 显示/隐藏整个局内 HUD。只关 Canvas 组件，不关玩家对象——
        /// 玩家身上还挂着输入、血量与武器组件，SetActive 会把整套玩法一起停掉。
        /// </summary>
        public void SetVisible(bool visible)
        {
            if (hudCanvas != null) hudCanvas.enabled = visible;
        }

        private void Update()
        {
            if (model == null) return;

            float deltaTime = Time.unscaledDeltaTime;
            model.Tick(deltaTime);

            for (int i = 0; i < widgets.Count; i++)
            {
                widgets[i].Tick(deltaTime);
            }
        }

        private void LateUpdate()
        {
            if (canvasRect == null) return;

            Vector2 size = canvasRect.rect.size;
            if (Mathf.Approximately(size.x, lastCanvasSize.x) && Mathf.Approximately(size.y, lastCanvasSize.y)) return;

            lastCanvasSize = size;
            UpdateTiling(scanlineImage, size);
            UpdateTiling(noiseImage, size);
        }

        private void OnDestroy()
        {
            for (int i = 0; i < widgets.Count; i++) widgets[i].Dispose();
            widgets.Clear();

            model?.Dispose();
            model = null;

            thumbnails?.Dispose();
            thumbnails = null;
        }

        private void BuildCanvas()
        {
            var canvasObject = new GameObject("HudCanvas", typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);

            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 95;
            hudCanvas = canvas;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            scaler.referencePixelsPerUnit = 100f;

            canvasRect = (RectTransform)canvasObject.transform;

            effectLayer = CreateLayer(canvasRect, "EffectLayer");
            panelLayer = CreateLayer(canvasRect, "PanelLayer");
            decorationLayer = CreateLayer(canvasRect, "DecorationLayer");
            overlayLayer = CreateLayer(canvasRect, "OverlayLayer");

            BuildDecoration();
        }

        private static RectTransform CreateLayer(RectTransform parent, string name)
        {
            RectTransform layer = HudUi.CreateRect(parent, name);
            HudUi.Stretch(layer);
            return layer;
        }

        private void BuildDecoration()
        {
            if (!screenDecorations) return;

            if (cornerBrackets)
            {
                CreateBracket(decorationLayer, "BracketTL", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -18f), new Vector2(1f, -1f));
                CreateBracket(decorationLayer, "BracketTR", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -18f), new Vector2(-1f, -1f));
                CreateBracket(decorationLayer, "BracketBL", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(18f, 18f), new Vector2(1f, 1f));
                CreateBracket(decorationLayer, "BracketBR", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-18f, 18f), new Vector2(-1f, 1f));
            }

            scanlineImage = HudUi.CreateRawImage(decorationLayer, "Scanlines", HudArt.Scanline,
                new Color(1f, 1f, 1f, scanlineOpacity));
            HudUi.Stretch((RectTransform)scanlineImage.transform);

            noiseImage = HudUi.CreateRawImage(decorationLayer, "Noise", HudArt.Noise,
                new Color(1f, 1f, 1f, noiseOpacity));
            HudUi.Stretch((RectTransform)noiseImage.transform);
        }

        private static void CreateBracket(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 scale)
        {
            Image image = HudUi.CreateImage(parent, name, HudArt.Bracket, new Color(0.86f, 0.89f, 0.85f, 0.42f));
            var rect = (RectTransform)image.transform;
            HudUi.Place(rect, anchor, anchor, pivot, position, new Vector2(52f, 52f));
            rect.localScale = new Vector3(scale.x, scale.y, 1f);
        }

        private static void UpdateTiling(RawImage image, Vector2 size)
        {
            if (image == null || image.texture == null) return;

            image.uvRect = new Rect(0f, 0f,
                size.x / Mathf.Max(1f, image.texture.width),
                size.y / Mathf.Max(1f, image.texture.height));
        }
    }
}
