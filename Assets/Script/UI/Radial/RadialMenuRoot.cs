using TMPro;
using TopDown.Controls;
using TopDown.Core;
using TopDown.Gameplay;
using TopDown.Player;
using TopDown.UI.Hud;
using TopDown.UI.Pause;
using TopDown.View;
using TopDown.Weapon;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UImage = UnityEngine.UI.Image;

namespace TopDown.UI.Radial
{
    /// <summary>轮盘槽位功能。目前只实现了呼叫空投，其余槽位留白给后续内容。</summary>
    public enum RadialAction
    {
        None = 0,
        Airstrike = 1,
    }

    /// <summary>
    /// 长按 V 唤出的 8 槽轮盘。
    ///
    /// 交互约定（与需求一致）：
    /// · 按住 V 显示，松开隐藏；期间 timeScale = 0.5、锁住玩家操作、抑制暂停菜单；
    /// · 轮盘固定在屏幕正中，鼠标相对中心的偏移方向决定高亮扇区；
    /// · 左键点击可用槽位立即执行并自动关闭；空白/冷却中的槽位不可点击；
    /// · 执行空投后进入选点阶段，由 <see cref="AirstrikeController"/> 接管鼠标。
    /// </summary>
    [DefaultExecutionOrder(60)]
    [DisallowMultipleComponent]
    public sealed class RadialMenuRoot : MonoBehaviour
    {
        private const int SlotCount = 8;
        private const float OpenTimeScale = 0.5f;
        private const float LabelRadius = 232f;
        private const float MouseDeadzone = 58f;
        private const int CanvasSortingOrder = 130;

        [Header("引用")]
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private PlayerInputReader inputReader;
        [SerializeField] private PlayerWeaponLoadout loadout;
        [SerializeField] private AirstrikeController airstrike;
        [SerializeField] private PlayerHealth health;

        [Header("槽位功能")]
        [Tooltip("8 个槽位依次对应的功能；None 显示为空白槽位")]
        [SerializeField] private RadialAction[] actions =
        {
            RadialAction.Airstrike, RadialAction.None, RadialAction.None, RadialAction.None,
            RadialAction.None, RadialAction.None, RadialAction.None, RadialAction.None,
        };

        private Canvas canvas;
        private CanvasGroup canvasGroup;
        private RectTransform canvasRect;
        private RectTransform slotRoot;
        private RectTransform tickRoot;
        private RectTransform hubRect;
        private RectTransform cursorDot;
        private TMP_Text centerTitle;
        private TMP_Text centerHint;
        private float openedAt;

        private readonly UImage[] slotFill = new UImage[SlotCount];
        private readonly UImage[] slotEdge = new UImage[SlotCount];
        private readonly TMP_Text[] slotLabel = new TMP_Text[SlotCount];
        private readonly TMP_Text[] slotSub = new TMP_Text[SlotCount];

        private PauseRoot pauseRoot;
        private CameraIntroDirector intro;
        private HudRoot hudRoot;
        private bool isOpen;
        private bool openedByInput;
        private int hovered = -1;
        private int openFrame = -1;
        private bool suppressUntilRelease;
        private float fadeAlpha;
        private int lastCooldownSecond = -1;

        public bool IsOpen => isOpen;

        /// <summary>当前鼠标高亮的槽位（-1 表示在中心死区内）。</summary>
        public int HoveredSlot => hovered;

        /// <summary>轮盘当前是否可打开（死亡、操作锁、开场运镜、空投选点时都不行）。</summary>
        public bool CanOpen
        {
            get
            {
                if (GameplayLock.IsLocked) return false;
                if (health != null && health.IsDead) return false;
                if (airstrike != null && airstrike.IsTargeting) return false;
                if (intro != null && intro.IsPlaying) return false;
                return true;
            }
        }

        private void Awake()
        {
            if (inputReader == null) inputReader = GetComponent<PlayerInputReader>();
            if (loadout == null) loadout = GetComponent<PlayerWeaponLoadout>();
            if (airstrike == null) airstrike = GetComponent<AirstrikeController>();
            if (health == null) health = GetComponent<PlayerHealth>();

            Build();
            Hide();
        }

        private void Start()
        {
            pauseRoot = FindObjectOfType<PauseRoot>();
            intro = FindObjectOfType<CameraIntroDirector>();
            hudRoot = FindObjectOfType<HudRoot>();
        }

        private void Update()
        {
            if (!isOpen)
            {
                if (suppressUntilRelease && inputReader != null && !inputReader.RadialMenuHeld)
                {
                    suppressUntilRelease = false;
                }

                if (inputReader != null && inputReader.RadialMenuHeld && !suppressUntilRelease && CanOpen)
                {
                    OpenMenu();
                }

                return;
            }

            // 世界状态把轮盘顶掉时（例如被丧尸打死）立刻收回
            if (health != null && health.IsDead)
            {
                CloseMenu();
                return;
            }

            // 松开 V 关闭：这是「取消」的主路径。
            // 通过公开 API 打开（手柄/脚本）时没有按住 V，不能用这条规则把菜单立刻关掉。
            if (openedByInput && inputReader != null && !inputReader.RadialMenuHeld)
            {
                CloseMenu();
                return;
            }

            UpdatePointer();
            UpdateCooldownLabel();

            // 轮盘自己画一个准点光标，系统箭头在这里只会变成「两个指针」
            Cursor.visible = false;

            if (canvasGroup != null)
            {
                fadeAlpha = Mathf.MoveTowards(fadeAlpha, 1f, Time.unscaledDeltaTime * 16f);
                canvasGroup.alpha = fadeAlpha;
            }

            AnimateWheel();

            if (Time.frameCount == openFrame) return;

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.rightButton.wasPressedThisFrame)
                {
                    CloseMenu();
                    return;
                }

                if (mouse.leftButton.wasPressedThisFrame)
                {
                    SelectSlot(hovered);
                }
            }
        }

        private void OnDisable()
        {
            if (isOpen) CloseMenu();
        }

        private void OnDestroy()
        {
            if (isOpen)
            {
                Time.timeScale = 1f;
                GameplayLock.Release(this);
                if (pauseRoot != null) pauseRoot.SetSuppressed(false);
                if (hudRoot != null) hudRoot.SetVisible(true);
                Cursor.visible = loadout == null || !loadout.IsArmed;
            }
        }

        // ───────────────────────── 对外 API ─────────────────────────

        public void OpenMenu()
        {
            if (isOpen) return;
            if (!CanOpen) return;

            isOpen = true;
            openedByInput = inputReader != null && inputReader.RadialMenuHeld;
            openFrame = Time.frameCount;
            openedAt = Time.unscaledTime;
            if (slotRoot != null) slotRoot.localScale = Vector3.one * 0.92f;
            hovered = -1;
            lastCooldownSecond = -1;

            Time.timeScale = OpenTimeScale;
            GameplayLock.Acquire(this);
            if (pauseRoot != null) pauseRoot.SetSuppressed(true);
            if (hudRoot != null) hudRoot.SetVisible(false);

            Cursor.visible = false;
            Cursor.lockState = CursorLockMode.None;

            fadeAlpha = 0f;
            if (canvasGroup != null) canvasGroup.alpha = 0f;
            if (canvas != null) canvas.gameObject.SetActive(true);

            RefreshStaticLabels();
            RefreshVisuals();
            ApplyCenterText();
        }

        public void CloseMenu()
        {
            if (!isOpen) return;

            isOpen = false;
            openedByInput = false;
            hovered = -1;

            Time.timeScale = 1f;
            GameplayLock.Release(this);
            bool anotherUiHoldsLock = GameplayLock.IsLocked;
            if (pauseRoot != null) pauseRoot.SetSuppressed(false);
            if (hudRoot != null && !anotherUiHoldsLock) hudRoot.SetVisible(true);

            Hide();

            // 手持武器时游戏内隐藏系统光标（准星负责指向）；空手时保持可见
            Cursor.visible = loadout == null || !loadout.IsArmed;

            // 点击执行后仍按着 V：等松开再允许下一次唤出，避免瞬间重新弹出
            suppressUntilRelease = inputReader != null && inputReader.RadialMenuHeld;
        }

        /// <summary>执行指定槽位（鼠标左键、测试或未来的手柄都用这一条路径）。</summary>
        public void SelectSlot(int index)
        {
            if (!isOpen || index < 0 || index >= SlotCount) return;

            RadialAction action = ActionAt(index);
            if (action == RadialAction.None) return;
            if (action == RadialAction.Airstrike && airstrike != null && airstrike.IsOnCooldown) return;

            CloseMenu();

            if (action == RadialAction.Airstrike && airstrike != null)
            {
                airstrike.BeginTargeting();
            }
        }

        // ───────────────────────── 鼠标 ─────────────────────────

        private void UpdatePointer()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || canvasRect == null)
            {
                hovered = -1;
                RefreshVisuals();
                ApplyCenterText();
                return;
            }

            Vector2 screen = mouse.position.ReadValue();
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out Vector2 local);

            if (cursorDot != null)
            {
                cursorDot.anchoredPosition = local;
                cursorDot.gameObject.SetActive(true);
            }

            float distance = local.magnitude;
            int next = -1;

            if (distance > MouseDeadzone)
            {
                float angle = Mathf.Atan2(local.y, local.x) * Mathf.Rad2Deg;
                float shifted = Mathf.Repeat(90f - angle + 22.5f, 360f);
                next = Mathf.FloorToInt(shifted / 45f);
                if (next < 0) next = 0;
                if (next > SlotCount - 1) next = SlotCount - 1;
            }

            if (next == hovered) return;

            hovered = next;
            RefreshVisuals();
            ApplyCenterText();
        }

        private void UpdateCooldownLabel()
        {
            if (airstrike == null) return;

            int seconds = Mathf.CeilToInt(airstrike.CooldownRemaining);
            if (seconds == lastCooldownSecond) return;

            lastCooldownSecond = seconds;
            RefreshStaticLabels();
            RefreshVisuals();
            ApplyCenterText();
        }

        // ───────────────────────── 视觉 ─────────────────────────

        private void RefreshStaticLabels()
        {
            for (int i = 0; i < SlotCount; i++)
            {
                if (slotLabel[i] == null) continue;

                RadialAction action = ActionAt(i);
                if (action == RadialAction.None)
                {
                    slotLabel[i].text = (i + 1).ToString("00");
                    slotLabel[i].fontSize = 22f;
                    if (slotSub[i] != null) slotSub[i].text = string.Empty;
                    continue;
                }

                slotLabel[i].text = ActionName(action);
                slotLabel[i].fontSize = 26f;

                if (slotSub[i] == null) continue;
                if (action == RadialAction.Airstrike && airstrike != null && airstrike.IsOnCooldown)
                {
                    slotSub[i].text = $"冷却 {Mathf.CeilToInt(airstrike.CooldownRemaining)}s";
                }
                else
                {
                    slotSub[i].text = ActionSubtitle(action);
                }
            }
        }

        private void RefreshVisuals()
        {
            for (int i = 0; i < SlotCount; i++)
            {
                if (slotFill[i] == null) continue;

                RadialAction action = ActionAt(i);
                bool configured = action != RadialAction.None;
                bool selectable = IsSelectable(i);
                bool active = selectable && i == hovered;

                if (active)
                {
                    slotFill[i].color = new Color(HudTheme.Accent.r, HudTheme.Accent.g, HudTheme.Accent.b, 0.24f);
                    slotEdge[i].color = new Color(HudTheme.Accent.r, HudTheme.Accent.g, HudTheme.Accent.b, 0.95f);
                    slotLabel[i].color = HudTheme.TextPrimary;
                    slotLabel[i].fontStyle = FontStyles.Bold;
                    if (slotSub[i] != null) slotSub[i].color = HudTheme.TextPrimary;
                }
                else
                {
                    slotFill[i].color = configured
                        ? new Color(0.22f, 0.25f, 0.27f, 0.62f)
                        : new Color(0.17f, 0.19f, 0.21f, 0.34f);
                    slotEdge[i].color = new Color(1f, 1f, 1f, configured ? 0.26f : 0.12f);
                    slotLabel[i].color = configured
                        ? new Color(0.78f, 0.81f, 0.78f, 1f)
                        : new Color(0.55f, 0.58f, 0.56f, 1f);
                    slotLabel[i].fontStyle = FontStyles.Normal;
                    slotLabel[i].rectTransform.localScale = Vector3.one;
                    if (slotSub[i] != null)
                    {
                        slotSub[i].color = configured && !selectable
                            ? HudTheme.Accent
                            : new Color(0.46f, 0.49f, 0.47f, 1f);
                    }
                }
            }
        }

        private void AnimateWheel()
        {
            float t = Mathf.Clamp01((Time.unscaledTime - openedAt) / 0.24f);
            float eased = 1f - Mathf.Pow(1f - t, 3f);

            if (slotRoot != null) slotRoot.localScale = Vector3.one * Mathf.Lerp(0.92f, 1f, eased);
            if (tickRoot != null) tickRoot.localRotation = Quaternion.Euler(0f, 0f, -Time.unscaledTime * 10f);
            if (cursorDot != null) cursorDot.localScale = Vector3.one * (1f + Mathf.Sin(Time.unscaledTime * 5f) * 0.10f);
            if (hubRect != null) hubRect.localScale = Vector3.one * (1f + Mathf.Sin(Time.unscaledTime * 2.2f) * 0.008f);

            if (hovered < 0 || !IsSelectable(hovered)) return;
            if (slotEdge[hovered] == null) return;

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4.2f);

            Color edge = HudTheme.Accent;
            edge.a = Mathf.Lerp(0.55f, 1f, pulse);
            slotEdge[hovered].color = edge;

            Color fill = HudTheme.Accent;
            fill.a = Mathf.Lerp(0.14f, 0.34f, pulse);
            slotFill[hovered].color = fill;

            // 标签轻微放大：扇区颜色的呼吸在亮背景下不够明显，加一点尺寸变化更好读
            if (slotLabel[hovered] != null)
            {
                float scale = 1f + 0.035f * pulse;
                slotLabel[hovered].rectTransform.localScale = new Vector3(scale, scale, 1f);
            }
        }

        private void ApplyCenterText()
        {
            if (centerTitle == null) return;

            if (hovered < 0)
            {
                centerTitle.text = "行动轮盘";
                centerHint.text = "按住 V　·　松开取消";
                return;
            }

            RadialAction action = ActionAt(hovered);
            if (action == RadialAction.None)
            {
                centerTitle.text = "空白槽位";
                centerHint.text = "此槽位尚未配置";
                return;
            }

            if (action == RadialAction.Airstrike && airstrike != null && airstrike.IsOnCooldown)
            {
                centerTitle.text = "呼叫空投";
                centerHint.text = $"冷却中 {Mathf.CeilToInt(airstrike.CooldownRemaining)}s";
                return;
            }

            centerTitle.text = ActionName(action);
            centerHint.text = "左键确认";
        }

        private bool IsSelectable(int index)
        {
            if (index < 0 || index >= SlotCount) return false;

            RadialAction action = ActionAt(index);
            if (action == RadialAction.None) return false;
            if (action == RadialAction.Airstrike && airstrike != null && airstrike.IsOnCooldown) return false;
            return true;
        }

        private RadialAction ActionAt(int index)
        {
            if (actions == null || index < 0 || index >= actions.Length) return RadialAction.None;
            return actions[index];
        }

        private static string ActionName(RadialAction action)
        {
            return action == RadialAction.Airstrike ? "呼叫空投" : string.Empty;
        }

        private static string ActionSubtitle(RadialAction action)
        {
            return action == RadialAction.Airstrike ? "AIRDROP" : string.Empty;
        }

        // ───────────────────────── 构建 ─────────────────────────

        private void Build()
        {
            var canvasObject = new GameObject("RadialMenuCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            canvasObject.transform.SetParent(transform, false);

            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = CanvasSortingOrder;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            scaler.referencePixelsPerUnit = 100f;

            canvasGroup = canvasObject.GetComponent<CanvasGroup>();
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;

            canvasRect = (RectTransform)canvasObject.transform;

            UImage dim = HudUi.CreateImage(canvasRect, "Dim", null, new Color(0f, 0f, 0f, 0.58f));
            HudUi.Stretch(dim.rectTransform);

            slotRoot = HudUi.CreateRect(canvasRect, "Slots");
            HudUi.Place(slotRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(RadialMenuArt.SlotSize, RadialMenuArt.SlotSize));

            // 深色底盘：把轮盘从街道背景里「压」出来，否则浅色路面上的扇区几乎看不见
            UImage backdrop = HudUi.CreateImage(slotRoot, "Backdrop", RadialMenuArt.CircleFill,
                new Color(0.015f, 0.02f, 0.025f, 0.66f));
            HudUi.Place((RectTransform)backdrop.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(724f, 724f));

            UImage outerRing = HudUi.CreateImage(slotRoot, "OuterRing", RadialMenuArt.CircleOutline,
                new Color(1f, 1f, 1f, 0.16f));
            HudUi.Place((RectTransform)outerRing.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(712f, 712f));

            // 缓慢旋转的红色虚线环：给静止在 timeScale=0.5 的轮盘一点持续动感
            tickRoot = HudUi.CreateRect(slotRoot, "DashedRing");
            HudUi.Place(tickRoot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(760f, 760f));

            UImage dashed = HudUi.CreateImage(tickRoot, "Ring", RadialMenuArt.DashedRing,
                new Color(0.84f, 0.19f, 0.09f, 0.52f));
            HudUi.Stretch(dashed.rectTransform);

            for (int i = 0; i < SlotCount; i++)
            {
                BuildSlot(i);
            }

            RectTransform hub = HudUi.CreateRect(slotRoot, "Hub");
            HudUi.Place(hub, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(190f, 190f));
            hubRect = hub;
            UImage hubFill = HudUi.CreateImage(hub, "Fill", RadialMenuArt.CircleFill, new Color(0.03f, 0.035f, 0.04f, 0.92f));
            HudUi.Stretch(hubFill.rectTransform);

            UImage hubRing = HudUi.CreateImage(hub, "Ring", RadialMenuArt.CircleOutline, new Color(1f, 1f, 1f, 0.16f));
            HudUi.Stretch(hubRing.rectTransform);

            centerTitle = HudUi.CreateText(hub, "Title", font, "行动轮盘", 27f,
                HudTheme.TextPrimary, TextAlignmentOptions.Center);
            centerTitle.fontStyle = FontStyles.Bold;
            centerTitle.characterSpacing = 2f;
            HudUi.Place((RectTransform)centerTitle.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 14f), new Vector2(270f, 34f));

            centerHint = HudUi.CreateText(hub, "Hint", font, "按住 V　·　松开取消", 14f,
                HudTheme.TextFaint, TextAlignmentOptions.Center);
            centerHint.characterSpacing = 1f;
            HudUi.Place((RectTransform)centerHint.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -20f), new Vector2(300f, 22f));

            UImage footerBack = HudUi.CreateImage(canvasRect, "FooterBack", HudArt.ChamferFill,
                new Color(0.02f, 0.025f, 0.03f, 0.74f), true);
            HudUi.Place((RectTransform)footerBack.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 92f), new Vector2(980f, 36f));

            TMP_Text footer = HudUi.CreateText(canvasRect, "Footer", font,
                "按住 V 显示轮盘　·　左键使用　·　松开或右键取消", 18f,
                new Color(0.88f, 0.90f, 0.88f, 1f), TextAlignmentOptions.Center);
            footer.characterSpacing = 1f;
            HudUi.Place((RectTransform)footer.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 96f), new Vector2(900f, 26f));

            cursorDot = HudUi.CreateRect(canvasRect, "Cursor");
            HudUi.Place(cursorDot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(16f, 16f));
            UImage dot = HudUi.CreateImage(cursorDot, "Dot", RadialMenuArt.CircleFill, HudTheme.Accent);
            HudUi.Stretch(dot.rectTransform);
            UImage dotEdge = HudUi.CreateImage(cursorDot, "Edge", RadialMenuArt.CircleOutline, HudTheme.TextPrimary);
            HudUi.Stretch(dotEdge.rectTransform);
        }

        private void BuildSlot(int index)
        {
            RectTransform slot = HudUi.CreateRect(slotRoot, "Slot" + index);
            HudUi.Place(slot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(RadialMenuArt.SlotSize, RadialMenuArt.SlotSize));
            slot.localRotation = Quaternion.Euler(0f, 0f, -45f * index);

            slotFill[index] = HudUi.CreateImage(slot, "Fill", RadialMenuArt.SectorFill, new Color(1f, 1f, 1f, 0.05f));
            HudUi.Stretch(slotFill[index].rectTransform);

            slotEdge[index] = HudUi.CreateImage(slot, "Edge", RadialMenuArt.SectorOutline, new Color(1f, 1f, 1f, 0.08f));
            HudUi.Stretch(slotEdge[index].rectTransform);

            // 槽位整体已经按 -45° × index 旋转，文字只需沿本地正上方摆放；
            // 之前再按世界角度算一次会双重旋转，标签会跑到错误的扇区。
            Vector2 direction = Vector2.up;

            RectTransform labelRect = HudUi.CreateRect(slot, "Label");
            HudUi.Place(labelRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                direction * LabelRadius, new Vector2(210f, 30f));
            // 扇区整体旋转过，文字再转回来保持水平
            labelRect.localRotation = Quaternion.Euler(0f, 0f, 45f * index);

            slotLabel[index] = HudUi.CreateText(labelRect, "Text", font, string.Empty, 26f,
                HudTheme.TextDim, TextAlignmentOptions.Center);
            slotLabel[index].characterSpacing = 1f;
            HudUi.Stretch((RectTransform)slotLabel[index].transform);

            RectTransform subRect = HudUi.CreateRect(slot, "Sub");
            HudUi.Place(subRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                direction * (LabelRadius - 26f), new Vector2(210f, 22f));
            subRect.localRotation = Quaternion.Euler(0f, 0f, 45f * index);

            slotSub[index] = HudUi.CreateText(subRect, "Text", font, string.Empty, 14f,
                HudTheme.TextFaint, TextAlignmentOptions.Center);
            slotSub[index].characterSpacing = 2f;
            HudUi.Stretch((RectTransform)slotSub[index].transform);
        }

        private void Hide()
        {
            if (canvas != null) canvas.gameObject.SetActive(false);
            if (cursorDot != null) cursorDot.gameObject.SetActive(false);
            hovered = -1;
        }
    }
}
