using System;
using System.Collections;
using TopDown.Core;
using TopDown.Player;
using TopDown.UI.Hud;
using TopDown.View;
using TopDown.Weapon;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TopDown.UI.Pause
{
    /// <summary>
    /// 局内暂停菜单组合根。放在场景根上，运行时自己建 Canvas（sortingOrder 150，
    /// 高于 HUD 95 与准星 100），只负责四件事：
    /// 1) ESC 开合与 <see cref="Time.timeScale"/> / <see cref="AudioListener.pause"/> 状态；
    /// 2) 通过 <see cref="GameplayLock"/> 让玩家操作停住（世界本身由 timeScale 冻结）；
    /// 3) 暂停时隐藏 HUD、准星与开镜暗角，恢复时原样打开；
    /// 4) 面板切换与重开/返回主菜单/退出三条流程。
    /// 面板本身只认 <see cref="IMenuNavigator"/>，不引用本类之外的游戏系统。
    /// </summary>
    [DefaultExecutionOrder(-500)]
    [DisallowMultipleComponent]
    public sealed class PauseRoot : MonoBehaviour, IMenuNavigator
    {
        [Header("场景")]
        [Tooltip("返回主菜单时加载的场景名，必须已加入 Build Settings")]
        [SerializeField] private string mainMenuSceneName = "MainMenu";

        [Header("资源")]
        [Tooltip("暂停菜单字体；留空时使用 TMP 默认字体（中文走全局 fallback）")]
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private AudioClip hoverClip;
        [SerializeField] private AudioClip clickClip;
        [SerializeField] private AudioClip backClip;
        [SerializeField] private AudioClip openClip;
        [SerializeField] private AudioClip closeClip;

        [Header("动画")]
        [Tooltip("全屏遮罩淡入时长（秒，unscaled）")]
        [SerializeField, Min(0f)] private float overlayFadeSeconds = 0.12f;
        [Tooltip("面板滑入时长（秒，unscaled）")]
        [SerializeField, Min(0f)] private float panelSlideSeconds = 0.22f;
        [Tooltip("面板起始下沉距离（参考分辨率像素）")]
        [SerializeField, Min(0f)] private float panelSlideDistance = 48f;
        [Tooltip("关闭动画时长（秒，unscaled）")]
        [SerializeField, Min(0f)] private float closeSeconds = 0.18f;

        private Canvas canvas;
        private RectTransform canvasRect;
        private RectTransform contentRoot;
        private RectTransform panelRoot;
        private CanvasGroup overlayGroup;
        private CanvasGroup panelGroup;
        private RawImage scanlines;
        private RawImage noise;
        private Vector2 lastCanvasSize;

        private PauseMainPanel mainPanel;
        private PauseStatusPanel statusPanel;
        private PauseOptionsPanel optionsPanel;
        private PauseConfirmPanel confirmPanel;
        private MenuPanelBase current;

        private PauseModel model;
        private PauseAudio menuAudio;
        private HudRoot hud;
        private CrosshairHud crosshair;
        private ScopeVignetteHud scopeVignette;
        private PlayerController controller;
        private PlayerWeaponLoadout loadout;
        private CameraIntroDirector intro;

        private bool open;
        private bool closing;
        private int openFrame = -1;
        private bool suppressed;

        public PauseModel Model => model;
        public bool IsOpen => open;
        public MenuPanelBase Current => current;

        private void Awake()
        {
            PauseTheme.UseFont(font);

            BuildCanvas();
            BuildPanels();

            if (panelRoot != null) panelRoot.gameObject.SetActive(false);
            if (overlayGroup != null) overlayGroup.alpha = 0f;
            if (panelGroup != null) panelGroup.alpha = 0f;
        }

        private void Start()
        {
            hud = FindObjectOfType<HudRoot>(true);
            crosshair = FindObjectOfType<CrosshairHud>(true);
            scopeVignette = FindObjectOfType<ScopeVignetteHud>(true);
            intro = FindObjectOfType<CameraIntroDirector>();
            controller = FindObjectOfType<PlayerController>();
            loadout = FindObjectOfType<PlayerWeaponLoadout>();
            PlayerWeaponFire fire = FindObjectOfType<PlayerWeaponFire>();

            model = new PauseModel(loadout, fire, controller);
            menuAudio = new PauseAudio(transform, hoverClip, clickClip, backClip, openClip, closeClip);
        }

        private void Update()
        {
            if (suppressed) return;

            Keyboard keyboard = Keyboard.current;
            bool escape = keyboard != null && keyboard.escapeKey.wasPressedThisFrame;

            if (!open)
            {
                // 关闭动画期间不再打开；开场运镜期间 ESC 也无效
                if (!closing && escape && CanOpen()) Open();
                return;
            }

            // 打开的那一帧不处理 ESC，避免同一次按键立刻把面板关掉
            if (Time.frameCount == openFrame) return;
            if (!escape) return;

            if (current == mainPanel)
            {
                Close();
            }
            else
            {
                menuAudio?.PlayBack();
                ShowPanel(mainPanel);
            }
        }

        private void LateUpdate()
        {
            if (canvasRect == null) return;

            Vector2 size = canvasRect.rect.size;
            if (!Mathf.Approximately(size.x, lastCanvasSize.x) || !Mathf.Approximately(size.y, lastCanvasSize.y))
            {
                lastCanvasSize = size;
                UpdateTiling(noise, size);
            }

            // 扫描线缓慢向上滚动，给暂停画面一点「终端待机」的感觉
            if (scanlines != null && scanlines.texture != null)
            {
                scanlines.uvRect = new Rect(0f, Time.unscaledTime * 0.06f,
                    size.x / Mathf.Max(1f, scanlines.texture.width),
                    size.y / Mathf.Max(1f, scanlines.texture.height));
            }
        }

        private void OnDestroy()
        {
            // 场景卸载时务必把全局状态还原，否则下一个场景会静音
            if (open || closing)
            {
                Time.timeScale = 1f;
                AudioListener.pause = false;
                GameplayLock.Release(this);
            }

            model?.Dispose();
            model = null;
            menuAudio?.Dispose();
            menuAudio = null;
        }

        // ───────────────────────── 对外流程 ─────────────────────────

        /// <summary>开场运镜期间不允许暂停（运镜自己已经锁了操作，再叠一层会让画面僵住）。</summary>
        private bool CanOpen()
        {
            if (suppressed) return false;
            return intro == null || !intro.IsPlaying;
        }

        /// <summary>
        /// 屏蔽暂停菜单：结算页显示后 ESC 不应该再弹出暂停层。
        /// 只关掉开合逻辑，不影响已经构建好的画布与事件系统。
        /// </summary>
        public void SetSuppressed(bool value)
        {
            suppressed = value;
            if (!value) return;

            if (open) Close();
        }

        public void Open()
        {
            if (open || closing) return;

            open = true;
            openFrame = Time.frameCount;

            GameplayLock.Acquire(this);
            Time.timeScale = 0f;
            AudioListener.pause = true;
            SetGameplayHudVisible(false);

            if (panelRoot != null) panelRoot.gameObject.SetActive(true);

            // 关闭时只隐藏了面板根节点，各子面板的 activeSelf 还留着；
            // 再打开必须清空当前页并全部收起，否则会跳过 OnShow（数据不刷新）或叠出上一个子页。
            HideAllPanels();
            ShowPanel(mainPanel);
            menuAudio?.PlayOpen();
            StartCoroutine(AnimateOpen());
        }

        public void Close()
        {
            if (!open || closing) return;

            open = false;
            closing = true;
            menuAudio?.PlayClose();
            StartCoroutine(AnimateClose());
        }

        public void ShowMain() => ShowPanel(mainPanel);
        public void ShowStatus() => ShowPanel(statusPanel);
        public void ShowOptions() => ShowPanel(optionsPanel);

        public void RequestRestart()
        {
            RequestConfirm(
                "重新开始本关",
                "当前行动进度不会保留：击杀统计、存活时间与场上状态都会重置。",
                ReloadScene);
        }

        public void RequestMainMenu()
        {
            RequestConfirm(
                "返回主菜单",
                "现在返回会放弃本次行动。武器配置与设置已经保存，不受影响。",
                LoadMainMenu);
        }

        public void RequestQuit()
        {
            RequestConfirm(
                "退出游戏",
                "确定要退出到桌面吗？未保存的行动进度会丢失。",
                QuitApplication);
        }

        /// <summary>确认页点「确认执行」后调用：先还原全局状态，再切场景/退出。</summary>
        public void RunConfirmed(Action action)
        {
            if (closing) return;
            RestoreRuntimeState();
            action?.Invoke();
        }

        public void Back(MenuPanelBase from)
        {
            if (!open || from == null) return;
            if (from == mainPanel) return;
            ShowPanel(mainPanel);
        }

        public void ShowPanel(MenuPanelBase panel)
        {
            if (panel == null || panel == current) return;

            if (current != null)
            {
                current.OnHide();
                current.gameObject.SetActive(false);
            }

            current = panel;
            panel.gameObject.SetActive(true);
            panel.OnShow();
        }

        /// <summary>收起全部子面板并清空当前页（重新打开时用，避免叠层或跳过 OnShow）。</summary>
        private void HideAllPanels()
        {
            if (mainPanel != null) mainPanel.gameObject.SetActive(false);
            if (statusPanel != null) statusPanel.gameObject.SetActive(false);
            if (optionsPanel != null) optionsPanel.gameObject.SetActive(false);
            if (confirmPanel != null) confirmPanel.gameObject.SetActive(false);
            current = null;
        }

        public void PlayHover() => menuAudio?.PlayHover();
        public void PlayClick() => menuAudio?.PlayClick();
        public void PlayBack() => menuAudio?.PlayBack();

        // ───────────────────────── 构建 ─────────────────────────

        private void BuildCanvas()
        {
            var canvasObject = new GameObject("PauseCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);

            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 150;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(PauseTheme.ReferenceWidth, PauseTheme.ReferenceHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            scaler.referencePixelsPerUnit = 100f;

            EnsureEventSystem();

            canvasRect = (RectTransform)canvasObject.transform;

            RectTransform overlay = HudUi.CreateRect(canvasRect, "Overlay");
            HudUi.Stretch(overlay);
            overlayGroup = overlay.gameObject.AddComponent<CanvasGroup>();
            overlayGroup.alpha = 0f;

            Image shade = HudUi.CreateImage(overlay, "Shade", HudArt.White, new Color(0.008f, 0.010f, 0.012f, 0.80f));
            HudUi.Stretch((RectTransform)shade.transform);

            Image vignette = HudUi.CreateImage(overlay, "Vignette", HudArt.Vignette, new Color(1f, 1f, 1f, 0.55f));
            HudUi.Stretch((RectTransform)vignette.transform);

            scanlines = HudUi.CreateRawImage(overlay, "Scanlines", HudArt.Scanline, new Color(1f, 1f, 1f, 0.05f));
            HudUi.Stretch((RectTransform)scanlines.transform);

            noise = HudUi.CreateRawImage(overlay, "Noise", HudArt.Noise, new Color(1f, 1f, 1f, 0.03f));
            HudUi.Stretch((RectTransform)noise.transform);

            // 顶部/底部警戒细线 + 四角红色角标
            Image topRule = HudUi.CreateImage(overlay, "TopRule", HudArt.White, PauseTheme.WithAlpha(PauseTheme.Accent, 0.55f));
            HudUi.Place(topRule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -28f), new Vector2(PauseTheme.ReferenceWidth, 3f));

            Image bottomRule = HudUi.CreateImage(overlay, "BottomRule", HudArt.White, PauseTheme.WithAlpha(PauseTheme.Accent, 0.35f));
            HudUi.Place(bottomRule.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(0f, 28f), new Vector2(PauseTheme.ReferenceWidth, 2f));

            Color corner = PauseTheme.WithAlpha(PauseTheme.Accent, 0.75f);
            PauseUi.CornerMark(overlay, "CornerTL", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(34f, -40f), 48f, 2f, corner);
            PauseUi.CornerMark(overlay, "CornerTR_Top", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-34f, -40f), -48f, 2f, corner);
            PauseUi.CornerMark(overlay, "CornerBL", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(34f, 40f), 48f, 2f, corner);
            PauseUi.CornerMark(overlay, "CornerBR_Bottom", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-34f, 40f), -48f, 2f, corner);

            BuildPanelRoot();
        }

        private void BuildPanelRoot()
        {
            panelRoot = HudUi.CreateRect(canvasRect, "PausePanel");
            HudUi.Place(panelRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(PauseTheme.PanelWidth, PauseTheme.PanelHeight));
            panelGroup = panelRoot.gameObject.AddComponent<CanvasGroup>();
            panelGroup.alpha = 0f;

            Image fill = HudUi.CreateImage(panelRoot, "Fill", HudArt.ChamferFill, PauseTheme.PanelFill, true);
            HudUi.Stretch((RectTransform)fill.transform);

            Image border = HudUi.CreateImage(panelRoot, "Border", HudArt.ChamferBorder, PauseTheme.BorderStrong, true);
            HudUi.Stretch((RectTransform)border.transform);

            Image accent = HudUi.CreateImage(panelRoot, "TopAccent", HudArt.White, PauseTheme.Accent);
            HudUi.Place(accent.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(32f, -1f), new Vector2(232f, 3f));

            // 面板底边缓慢横移的扫描线：纯装饰，让静止的暂停画面不显得"死"
            Image sweep = HudUi.CreateImage(panelRoot, "Sweep", HudArt.White, PauseTheme.WithAlpha(PauseTheme.Accent, 0.18f));
            HudUi.Place(sweep.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 1f), new Vector2(140f, 2f));
            sweep.gameObject.AddComponent<PauseSweep>().Configure(PauseTheme.PanelWidth, 140f, 220f);

            contentRoot = HudUi.CreateRect(panelRoot, "Content");
            HudUi.Stretch(contentRoot, 44f, 44f, 44f, 44f);
        }

        private void BuildPanels()
        {
            mainPanel = CreatePanel<PauseMainPanel>("PauseMainPanel");
            statusPanel = CreatePanel<PauseStatusPanel>("PauseStatusPanel");
            optionsPanel = CreatePanel<PauseOptionsPanel>("PauseOptionsPanel");
            confirmPanel = CreatePanel<PauseConfirmPanel>("PauseConfirmPanel");

            // current 保持空：第一次 ShowPanel 才会真正激活面板并调用 OnShow
            current = null;
        }

        private T CreatePanel<T>(string name) where T : MenuPanelBase
        {
            var panelObject = new GameObject(name, typeof(RectTransform));
            panelObject.transform.SetParent(contentRoot, false);
            HudUi.Stretch((RectTransform)panelObject.transform);

            var panel = panelObject.AddComponent<T>();
            panel.Initialize((IMenuNavigator)this, (RectTransform)panelObject.transform);
            return panel;
        }

        private void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;

            var eventSystemObject = new GameObject("PauseEventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            eventSystemObject.transform.SetParent(transform, false);
            eventSystemObject.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }

        // ───────────────────────── 动画 ─────────────────────────

        private IEnumerator AnimateOpen()
        {
            if (panelRoot != null)
                panelRoot.anchoredPosition = new Vector2(0f, -panelSlideDistance);

            float total = Mathf.Max(overlayFadeSeconds, panelSlideSeconds);
            float elapsed = 0f;

            while (elapsed < total)
            {
                elapsed += Time.unscaledDeltaTime;

                if (overlayGroup != null)
                    overlayGroup.alpha = overlayFadeSeconds > 0f ? Mathf.Clamp01(elapsed / overlayFadeSeconds) : 1f;

                if (panelGroup != null)
                    panelGroup.alpha = panelSlideSeconds > 0f ? Mathf.Clamp01(elapsed / panelSlideSeconds) : 1f;

                if (panelRoot != null)
                {
                    float t = panelSlideSeconds > 0f ? Mathf.Clamp01(elapsed / panelSlideSeconds) : 1f;
                    panelRoot.anchoredPosition = Vector2.LerpUnclamped(
                        new Vector2(0f, -panelSlideDistance), Vector2.zero, EaseOut(t));
                }

                yield return null;
            }

            if (overlayGroup != null) overlayGroup.alpha = 1f;
            if (panelGroup != null) panelGroup.alpha = 1f;
            if (panelRoot != null) panelRoot.anchoredPosition = Vector2.zero;
        }

        private IEnumerator AnimateClose()
        {
            float total = Mathf.Max(0.01f, closeSeconds);
            float elapsed = 0f;
            Vector2 from = panelRoot != null ? panelRoot.anchoredPosition : Vector2.zero;
            Vector2 to = new Vector2(0f, -panelSlideDistance);

            while (elapsed < total)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = 1f - Mathf.Clamp01(elapsed / total);

                if (overlayGroup != null) overlayGroup.alpha = t;
                if (panelGroup != null) panelGroup.alpha = t;
                if (panelRoot != null) panelRoot.anchoredPosition = Vector2.LerpUnclamped(to, from, EaseOut(t));

                yield return null;
            }

            if (overlayGroup != null) overlayGroup.alpha = 0f;
            if (panelGroup != null) panelGroup.alpha = 0f;
            if (panelRoot != null) panelRoot.gameObject.SetActive(false);

            RestoreRuntimeState();
            closing = false;
        }

        private static float EaseOut(float t)
        {
            float inverse = 1f - Mathf.Clamp01(t);
            return 1f - inverse * inverse * inverse;
        }

        // ───────────────────────── 状态还原 ─────────────────────────

        private void RestoreRuntimeState()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            GameplayLock.Release(this);
            open = false;

            if (panelRoot != null) panelRoot.gameObject.SetActive(false);
            if (overlayGroup != null) overlayGroup.alpha = 0f;
            if (panelGroup != null) panelGroup.alpha = 0f;

            SetGameplayHudVisible(true);
        }

        private void SetGameplayHudVisible(bool visible)
        {
            if (hud != null) hud.gameObject.SetActive(visible);
            if (crosshair != null) crosshair.gameObject.SetActive(visible);
            if (scopeVignette != null) scopeVignette.gameObject.SetActive(visible);

            // CrosshairHud.OnDisable 会强制显示系统光标；重新启用后它自己的 SetArmed 未必会再触发，
            // 这里按当前持枪状态补一次，避免准星和系统光标同时出现。
            if (visible)
            {
                bool armed = controller != null && controller.IsMounted || loadout != null && loadout.IsArmed;
                Cursor.visible = !armed;
            }
        }

        private void RequestConfirm(string title, string message, Action confirm)        {
            if (confirmPanel == null) return;
            confirmPanel.Configure(title, message, confirm);
            ShowPanel(confirmPanel);
        }

        private void ReloadScene()
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        private void LoadMainMenu()
        {
            if (string.IsNullOrEmpty(mainMenuSceneName))
            {
                Debug.LogError($"[{nameof(PauseRoot)}] 未设置主菜单场景名，无法返回主菜单。", this);
                return;
            }

            SceneManager.LoadScene(mainMenuSceneName);
        }

        private void QuitApplication()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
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
