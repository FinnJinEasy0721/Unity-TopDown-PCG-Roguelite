using TMPro;
using TopDown.Core;
using TopDown.Gameplay;
using TopDown.UI.Hud;
using TopDown.UI.Pause;
using TopDown.View;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UImage = UnityEngine.UI.Image;

namespace TopDown.UI
{
    /// <summary>
    /// 行动结算页：撤离成功或行动失败时全屏接管。
    /// 视觉沿用暂停菜单（深色斜切面板 + 骨白字 + 警戒红），画布顺序 160 高于暂停菜单，
    /// 结算期间锁定玩家操作、冻结时间并关掉 HUD/准星，只留「重新开始」与「返回主菜单」两条路。
    /// </summary>
    [DefaultExecutionOrder(-450)]
    [DisallowMultipleComponent]
    public sealed class MissionResultRoot : MonoBehaviour, IMenuNavigator
    {
        [Header("场景")]
        [Tooltip("返回主菜单时加载的场景名，必须已加入 Build Settings")]
        [SerializeField] private string mainMenuSceneName = "MainMenu";

        [Header("资源")]
        [Tooltip("结算页字体；留空回落到 TMP 默认字体（中文走全局 fallback）")]
        [SerializeField] private TMP_FontAsset font;

        [Header("动画")]
        [SerializeField, Min(0f)] private float fadeSeconds = 0.24f;

        private Canvas canvas;
        private RectTransform panelRoot;
        private CanvasGroup overlayGroup;
        private CanvasGroup panelGroup;
        private MissionResultPanel panel;

        private HudRoot hud;
        private CrosshairHud crosshair;
        private ScopeVignetteHud scopeVignette;
        private PauseRoot pauseRoot;
        private Canvas[] gameplayCanvases;

        private bool shown;
        private Coroutine fadeRoutine;

        public bool IsShown => shown;
        public MissionResultPanel Panel => panel;

        private void Awake()
        {
            PauseTheme.UseFont(font);
            BuildCanvas();
            BuildPanel();

            if (panelRoot != null) panelRoot.gameObject.SetActive(false);
            if (overlayGroup != null) overlayGroup.alpha = 0f;
            if (panelGroup != null) panelGroup.alpha = 0f;
        }

        private void Start()
        {
            hud = FindObjectOfType<HudRoot>(true);
            crosshair = FindObjectOfType<CrosshairHud>(true);
            scopeVignette = FindObjectOfType<ScopeVignetteHud>(true);
            pauseRoot = FindObjectOfType<PauseRoot>(true);

            // HUD、准星、开镜暗角都是挂在玩家身上的组件，各自建一块子画布。
            // 这里只关画布而不是 SetActive(false)：停用玩家对象会连刚体、输入、
            // 甚至结算页需要的组件引用一起失效。
            Transform hudOwner = hud != null ? hud.transform : null;
            if (hudOwner == null && crosshair != null) hudOwner = crosshair.transform;
            if (hudOwner != null) gameplayCanvases = hudOwner.GetComponentsInChildren<Canvas>(true);
        }

        /// <summary>显示结算页。</summary>
        public void Show(MissionReport report)
        {
            if (shown) return;
            shown = true;

            // 先把画布层级打开，再让面板播入场动效：面板是 panelRoot 的子节点，
            // 父级未激活时 StartCoroutine 会直接报错
            if (panelRoot != null) panelRoot.gameObject.SetActive(true);

            if (panel != null)
            {
                panel.Apply(report);
                panel.gameObject.SetActive(true);
                panel.OnShow();
            }

            GameplayLock.Acquire(this);
            Time.timeScale = 0f;
            AudioListener.pause = true;

            // 结算期间不许再开暂停菜单
            if (pauseRoot != null) pauseRoot.SetSuppressed(true);
            SetGameplayHudVisible(false);

            if (fadeRoutine != null) StopCoroutine(fadeRoutine);
            fadeRoutine = StartCoroutine(FadeIn());
        }

        public void Back(MenuPanelBase from)
        {
            // 结算页没有「上一级」，按返回键不做事
        }

        public void RequestRestart()
        {
            RestoreRuntimeState();
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        public void RequestMainMenu()
        {
            if (string.IsNullOrEmpty(mainMenuSceneName))
            {
                Debug.LogError($"[{nameof(MissionResultRoot)}] 未设置主菜单场景名，无法返回主菜单。", this);
                return;
            }

            RestoreRuntimeState();
            SceneManager.LoadScene(mainMenuSceneName);
        }

        private void OnDestroy()
        {
            if (shown) RestoreRuntimeState();
        }

        private void RestoreRuntimeState()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            GameplayLock.Release(this);
            shown = false;
        }

        private void SetGameplayHudVisible(bool visible)
        {
            // 只关画布组件：玩家的 GameObject 必须保持激活，否则物理、输入与
            // FindObjectOfType 都会失效，重开场景前也看不到任何数据。
            if (gameplayCanvases != null)
            {
                for (int i = 0; i < gameplayCanvases.Length; i++)
                {
                    if (gameplayCanvases[i] != null) gameplayCanvases[i].enabled = visible;
                }
                return;
            }

            if (hud != null) hud.enabled = visible;
            if (crosshair != null) crosshair.enabled = visible;
            if (scopeVignette != null) scopeVignette.enabled = visible;
        }

        // ───────────────────────── 构建 ─────────────────────────

        private void BuildCanvas()
        {
            var canvasObject = new GameObject("MissionResultCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);

            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 160;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(PauseTheme.ReferenceWidth, PauseTheme.ReferenceHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            scaler.referencePixelsPerUnit = 100f;

            EnsureEventSystem();

            RectTransform root = (RectTransform)canvasObject.transform;

            RectTransform overlay = HudUi.CreateRect(root, "Overlay");
            HudUi.Stretch(overlay);
            overlayGroup = overlay.gameObject.AddComponent<CanvasGroup>();
            overlayGroup.alpha = 0f;

            UImage shade = HudUi.CreateImage(overlay, "Shade", HudArt.White, new Color(0.008f, 0.010f, 0.012f, 0.86f));
            HudUi.Stretch((RectTransform)shade.transform);

            // 暗角用近黑色：HudArt.Vignette 是「中心透明、边缘不透明」的白色贴图，
            // 直接用白色会在四周糊出一圈亮雾，把结算页洗成灰白
            UImage vignette = HudUi.CreateImage(overlay, "Vignette", HudArt.Vignette,
                new Color(0.010f, 0.012f, 0.014f, 0.85f));
            HudUi.Stretch((RectTransform)vignette.transform);

            UImage topRule = HudUi.CreateImage(overlay, "TopRule", HudArt.White, PauseTheme.WithAlpha(PauseTheme.Accent, 0.55f));
            HudUi.Place(topRule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -28f), new Vector2(PauseTheme.ReferenceWidth, 3f));

            panelRoot = HudUi.CreateRect(root, "ResultPanel");
            HudUi.Place(panelRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(PauseTheme.PanelWidth, PauseTheme.PanelHeight));
            panelGroup = panelRoot.gameObject.AddComponent<CanvasGroup>();
            panelGroup.alpha = 0f;
        }

        private void BuildPanel()
        {
            UImage fill = HudUi.CreateImage(panelRoot, "Fill", HudArt.ChamferFill, PauseTheme.PanelFill, true);
            HudUi.Stretch((RectTransform)fill.transform);

            UImage border = HudUi.CreateImage(panelRoot, "Border", HudArt.ChamferBorder, PauseTheme.BorderStrong, true);
            HudUi.Stretch((RectTransform)border.transform);

            RectTransform content = HudUi.CreateRect(panelRoot, "Content");
            HudUi.Stretch(content, 44f, 44f, 44f, 44f);

            var panelObject = new GameObject("MissionResultPanel", typeof(RectTransform));
            panelObject.transform.SetParent(content, false);
            HudUi.Stretch((RectTransform)panelObject.transform);

            panel = panelObject.AddComponent<MissionResultPanel>();
            panel.Initialize((IMenuNavigator)this, (RectTransform)panelObject.transform);
            panel.gameObject.SetActive(false);
        }

        private void EnsureEventSystem()
        {
            if (UnityEngine.EventSystems.EventSystem.current != null) return;

            var eventSystemObject = new GameObject("ResultEventSystem",
                typeof(UnityEngine.EventSystems.EventSystem),
                typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
            eventSystemObject.transform.SetParent(transform, false);
            eventSystemObject.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>().AssignDefaultActions();
        }

        private System.Collections.IEnumerator FadeIn()
        {
            float total = Mathf.Max(0.01f, fadeSeconds);
            float elapsed = 0f;

            while (elapsed < total)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / total);

                if (overlayGroup != null) overlayGroup.alpha = t;
                if (panelGroup != null) panelGroup.alpha = Mathf.SmoothStep(0f, 1f, t);

                yield return null;
            }

            if (overlayGroup != null) overlayGroup.alpha = 1f;
            if (panelGroup != null) panelGroup.alpha = 1f;
            fadeRoutine = null;
        }
    }
}
