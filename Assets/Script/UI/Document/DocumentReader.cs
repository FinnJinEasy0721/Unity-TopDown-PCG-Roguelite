using System.Collections;
using TMPro;
using TopDown.Core;
using TopDown.Interaction;
using TopDown.Player;
using TopDown.UI.Hud;
using TopDown.UI.Pause;
using TopDown.View;
using TopDown.Weapon;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using UImage = UnityEngine.UI.Image;
using URawImage = UnityEngine.UI.RawImage;

namespace TopDown.UI.Document
{
    /// <summary>
    /// 全屏文书阅读层。第一次被 <see cref="DocumentPickup"/> 调用时自己创建，
    /// 不要求场景里预先摆任何对象，也不引用具体某张纸：
    /// 打开时接管 <see cref="Time.timeScale"/>、<see cref="AudioListener.pause"/> 与 <see cref="GameplayLock"/>，
    /// 关闭时原样还原，并临时屏蔽暂停菜单与局内 HUD。
    /// </summary>
    [DefaultExecutionOrder(-460)]
    [DisallowMultipleComponent]
    public sealed class DocumentReader : MonoBehaviour
    {
        private const float ReferenceWidth = 1920f;
        private const float ReferenceHeight = 1080f;
        private const float PaperPixelWidth = 1280f;
        private const float PaperPixelHeight = 853f;
        private const float PaperCenterY = 10f;
        private const float PaperTilt = -1.4f;

        private RectTransform root;
        private CanvasGroup group;
        private RectTransform paperRoot;
        private URawImage paper;
        private URawImage paperShadow;
        private TMP_Text kicker;
        private TMP_Text title;
        private TMP_Text subtitle;
        private UImage divider;
        private TMP_Text body;
        private TMP_Text signature;
        private TMP_Text stamp;
        private TMP_Text hint;

        private bool built;
        private bool open;
        private bool closing;
        private int openFrame = -1;
        private Coroutine fadeRoutine;

        private bool sceneResolved;
        private PauseRoot pauseRoot;
        private Canvas[] gameplayCanvases;
        private PlayerController controller;
        private PlayerWeaponLoadout loadout;
        private CameraBlurEffect blurEffect;

        public bool IsOpen => open;

        private void Awake() => Build();

        private void Update()
        {
            if (!open || closing) return;
            if (Time.frameCount == openFrame) return;

            bool close = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                close |= keyboard.fKey.wasPressedThisFrame
                         || keyboard.escapeKey.wasPressedThisFrame
                         || keyboard.spaceKey.wasPressedThisFrame;
            }

            if (close) Close();
        }

        private void OnDestroy()
        {
            if (!open && !closing) return;

            // 场景卸载时也把全局状态还原，避免下一个场景继承 0 倍速或静音。
            RestoreRuntimeState();
        }

        // ───────────────────────── 对外入口 ─────────────────────────

        /// <summary>打开阅读界面；场景里还没有阅读层时自动创建。</summary>
        public static DocumentReader Open(DocumentData data)
        {
            if (data == null) return null;

            DocumentReader reader = FindObjectOfType<DocumentReader>(true);
            if (reader == null)
            {
                var go = new GameObject("DocumentReader");
                reader = go.AddComponent<DocumentReader>();
            }

            if (!reader.open && !reader.closing)
            {
                if (!reader.gameObject.activeSelf) reader.gameObject.SetActive(true);
                if (reader.enabled) reader.Show(data);
            }

            return reader;
        }

        public void Show(DocumentData data)
        {
            if (data == null || open || closing) return;

            open = true;
            openFrame = Time.frameCount;

            ResolveSceneReferences();
            Apply(data);

            if (root != null) root.gameObject.SetActive(true);
            if (fadeRoutine != null) StopCoroutine(fadeRoutine);
            fadeRoutine = StartCoroutine(AnimateIn());

            GameplayLock.Acquire(this);
            Time.timeScale = 0f;
            AudioListener.pause = true;

            if (pauseRoot != null) pauseRoot.SetSuppressed(true);
            SetGameplayHudVisible(false);

            // 半透明遮罩后面是虚化的场景，而不是纯黑。
            if (blurEffect != null) blurEffect.enabled = true;

            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }

        public void Close()
        {
            if (!open || closing) return;

            closing = true;
            if (fadeRoutine != null) StopCoroutine(fadeRoutine);
            fadeRoutine = StartCoroutine(AnimateOut());
        }

        // ───────────────────────── 内容 ─────────────────────────

        private void Apply(DocumentData data)
        {
            TMP_FontAsset font = data.Font != null ? data.Font : TMP_Settings.defaultFontAsset;
            Color ink = data.InkColor;

            kicker.font = font;
            title.font = font;
            subtitle.font = font;
            body.font = font;
            signature.font = font;
            stamp.font = font;
            hint.font = font;

            kicker.color = WithAlpha(ink, ink.a * 0.45f);
            title.color = ink;
            subtitle.color = WithAlpha(ink, ink.a * 0.62f);
            body.color = ink;
            signature.color = WithAlpha(ink, ink.a * 0.82f);
            stamp.color = new Color(0.62f, 0.12f, 0.08f, 0.60f);
            divider.color = WithAlpha(ink, ink.a * 0.22f);

            title.text = data.Title;
            subtitle.text = data.Subtitle;
            body.text = data.Body;
            signature.text = data.Signature;
            stamp.text = data.Stamp;

            title.gameObject.SetActive(!string.IsNullOrWhiteSpace(data.Title));
            subtitle.gameObject.SetActive(!string.IsNullOrWhiteSpace(data.Subtitle));
            signature.gameObject.SetActive(!string.IsNullOrWhiteSpace(data.Signature));
            stamp.gameObject.SetActive(!string.IsNullOrWhiteSpace(data.Stamp));

            if (data.PaperTexture != null)
            {
                paper.texture = data.PaperTexture;
                paper.color = data.PaperTint;
                paperShadow.texture = data.PaperTexture;
                paperShadow.color = new Color(0f, 0f, 0f, 0.55f);
            }
            else
            {
                paper.texture = null;
                paper.color = data.PaperTint;
                paperShadow.texture = null;
                paperShadow.color = new Color(0f, 0f, 0f, 0.30f);
            }
        }

        // ───────────────────────── 状态 ─────────────────────────

        private void ResolveSceneReferences()
        {
            if (sceneResolved) return;

            pauseRoot = FindObjectOfType<PauseRoot>(true);
            controller = FindObjectOfType<PlayerController>(true);
            loadout = FindObjectOfType<PlayerWeaponLoadout>(true);

            HudRoot hud = FindObjectOfType<HudRoot>(true);
            CrosshairHud crosshair = FindObjectOfType<CrosshairHud>(true);

            Transform owner = hud != null ? hud.transform : crosshair != null ? crosshair.transform : null;
            if (owner != null) gameplayCanvases = owner.GetComponentsInChildren<Canvas>(true);

            Camera mainCamera = Camera.main;
            if (mainCamera == null) mainCamera = FindObjectOfType<Camera>();
            if (mainCamera != null)
            {
                blurEffect = mainCamera.GetComponent<CameraBlurEffect>();
                if (blurEffect == null) blurEffect = mainCamera.gameObject.AddComponent<CameraBlurEffect>();
                blurEffect.enabled = false;
            }

            sceneResolved = true;
        }

        private void SetGameplayHudVisible(bool visible)
        {
            if (gameplayCanvases != null)
            {
                for (int i = 0; i < gameplayCanvases.Length; i++)
                {
                    if (gameplayCanvases[i] != null) gameplayCanvases[i].enabled = visible;
                }
            }

            if (!visible) return;

            // CrosshairHud 在 OnDisable 里会把光标强制打开；这里按当前持枪状态补一次。
            bool armed = controller != null && controller.IsMounted || loadout != null && loadout.IsArmed;
            Cursor.visible = !armed;
        }

        private void RestoreRuntimeState()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            GameplayLock.Release(this);

            open = false;
            closing = false;

            if (blurEffect != null) blurEffect.enabled = false;

            if (pauseRoot != null) pauseRoot.SetSuppressed(false);
            SetGameplayHudVisible(true);
        }

        // ───────────────────────── 动画 ─────────────────────────

        private IEnumerator AnimateIn()
        {
            const float duration = 0.18f;
            float elapsed = 0f;

            if (group != null) group.alpha = 0f;
            if (paperRoot != null) paperRoot.localScale = Vector3.one * 0.985f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));

                if (group != null) group.alpha = t;
                if (paperRoot != null) paperRoot.localScale = Vector3.one * Mathf.Lerp(0.985f, 1f, t);

                yield return null;
            }

            if (group != null) group.alpha = 1f;
            if (paperRoot != null) paperRoot.localScale = Vector3.one;
            fadeRoutine = null;
        }

        private IEnumerator AnimateOut()
        {
            const float duration = 0.14f;
            float elapsed = 0f;
            float from = group != null ? group.alpha : 1f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                if (group != null) group.alpha = Mathf.Lerp(from, 0f, t);
                yield return null;
            }

            if (group != null) group.alpha = 0f;
            if (root != null) root.gameObject.SetActive(false);

            RestoreRuntimeState();
            fadeRoutine = null;
        }

        // ───────────────────────── 构建 ─────────────────────────

        private void Build()
        {
            if (built) return;
            built = true;

            var canvasObject = new GameObject("DocumentCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);

            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 158;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            scaler.referencePixelsPerUnit = 100f;

            EnsureEventSystem();

            root = HudUi.CreateRect((RectTransform)canvasObject.transform, "Root");
            HudUi.Stretch(root);
            group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;

            // 线性色彩空间下纯黑遮罩会完全吃掉场景；这里保留 38% 的观感，让玩家仍能认出自己在哪。
            UImage shade = HudUi.CreateImage(root, "Shade", HudArt.White, new Color(0.006f, 0.008f, 0.012f, 0.62f));
            HudUi.Stretch((RectTransform)shade.transform);

            // HudArt.Vignette 是「中心透明、边缘不透明」的白色贴图，必须给近黑色，否则四周会发亮。
            UImage vignette = HudUi.CreateImage(root, "Vignette", HudArt.Vignette,
                new Color(0.010f, 0.012f, 0.014f, 0.88f));
            HudUi.Stretch((RectTransform)vignette.transform);

            UImage topRule = HudUi.CreateImage(root, "TopRule", HudArt.White, new Color(0.84f, 0.19f, 0.09f, 0.55f));
            HudUi.Place(topRule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -30f), new Vector2(ReferenceWidth, 3f));

            UImage bottomRule = HudUi.CreateImage(root, "BottomRule", HudArt.White, new Color(0.84f, 0.19f, 0.09f, 0.30f));
            HudUi.Place(bottomRule.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(0f, 30f), new Vector2(ReferenceWidth, 2f));

            BuildPaper();
            BuildHint();

            root.gameObject.SetActive(false);
        }

        private void BuildPaper()
        {
            paperRoot = HudUi.CreateRect(root, "Paper");
            HudUi.Place(paperRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, PaperCenterY), new Vector2(PaperPixelWidth, PaperPixelHeight));
            paperRoot.localRotation = Quaternion.Euler(0f, 0f, PaperTilt);

            paperShadow = HudUi.CreateRawImage(paperRoot, "Shadow", null, new Color(0f, 0f, 0f, 0.55f));
            HudUi.Place(paperShadow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(18f, -22f), new Vector2(PaperPixelWidth, PaperPixelHeight));

            paper = HudUi.CreateRawImage(paperRoot, "Sheet", null, Color.white);
            HudUi.Stretch(paper.rectTransform);

            RectTransform content = HudUi.CreateRect(paperRoot, "Content");
            // 左侧留到 0.225：贴图在正文第一行高度有一处明显的撕裂缺口，再往左会压到毛边。
            content.anchorMin = new Vector2(0.225f, 0.17f);
            content.anchorMax = new Vector2(0.835f, 0.815f);
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;

            kicker = CreateInkText(content, "Kicker", "档案 // DOCUMENT", 16f, TextAlignmentOptions.Left);
            PlaceTop(kicker.rectTransform, 0f, 22f);

            title = CreateInkText(content, "Title", string.Empty, 46f, TextAlignmentOptions.TopLeft);
            title.fontStyle = FontStyles.Bold;
            title.enableAutoSizing = true;
            title.fontSizeMin = 30f;
            title.fontSizeMax = 46f;
            title.overflowMode = TextOverflowModes.Ellipsis;
            PlaceTop(title.rectTransform, 26f, 72f);

            subtitle = CreateInkText(content, "Subtitle", string.Empty, 19f, TextAlignmentOptions.TopLeft);
            PlaceTop(subtitle.rectTransform, 102f, 30f);

            divider = HudUi.CreateImage(content, "Divider", HudArt.White, Color.black);
            PlaceTop(divider.rectTransform, 140f, 2f);

            body = CreateInkText(content, "Body", string.Empty, 25f, TextAlignmentOptions.TopLeft);
            body.lineSpacing = 10f;
            body.enableAutoSizing = true;
            body.fontSizeMin = 11f;
            body.fontSizeMax = 25f;
            body.overflowMode = TextOverflowModes.Ellipsis;

            RectTransform bodyRect = body.rectTransform;
            bodyRect.anchorMin = Vector2.zero;
            bodyRect.anchorMax = Vector2.one;
            bodyRect.offsetMin = new Vector2(0f, 120f);
            bodyRect.offsetMax = new Vector2(0f, -164f);

            signature = CreateInkText(content, "Signature", string.Empty, 20f, TextAlignmentOptions.MidlineRight);
            HudUi.Place(signature.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f),
                Vector2.zero, new Vector2(520f, 30f));

            stamp = CreateInkText(content, "Stamp", string.Empty, 46f, TextAlignmentOptions.Center);
            stamp.fontStyle = FontStyles.Bold;
            stamp.characterSpacing = 6f;
            HudUi.Place(stamp.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-6f, 44f), new Vector2(180f, 76f));
            stamp.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -8f);
        }

        private void BuildHint()
        {
            hint = HudUi.CreateText(root, "Hint", null, "F / ESC / 左键  关闭", 20f,
                new Color(0.90f, 0.92f, 0.88f, 0.70f), TextAlignmentOptions.Center);
            HudUi.Place(hint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, PaperCenterY - PaperPixelHeight * 0.5f - 46f), new Vector2(720f, 30f));
        }

        private static TMP_Text CreateInkText(Transform parent, string name, string content, float size,
            TextAlignmentOptions alignment)
        {
            TMP_Text text = HudUi.CreateText(parent, name, null, content, size, Color.black, alignment);
            text.enableWordWrapping = true;
            text.overflowMode = TextOverflowModes.Ellipsis;
            return text;
        }

        private static void PlaceTop(RectTransform rect, float top, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMax = new Vector2(0f, -top);
            rect.offsetMin = new Vector2(0f, -top - height);
        }

        private void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;

            var eventSystemObject = new GameObject("DocumentEventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            eventSystemObject.transform.SetParent(transform, false);
            eventSystemObject.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }

        private static Color WithAlpha(Color color, float alpha)
        {
            color.a = Mathf.Clamp01(alpha);
            return color;
        }
    }
}
