using System;
using System.Collections.Generic;
using TMPro;
using TopDown.Audio;
using TopDown.Core;
using TopDown.Player;
using TopDown.UI.Hud;
using TopDown.UI.Pause;
using TopDown.UI.Radial;
using TopDown.Weapon;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using UImage = UnityEngine.UI.Image;

namespace TopDown.UI.Airdrop
{
    /// <summary>
    /// 空投奖励面板：三选一。
    /// 1) 指定武器（8 把目录武器，沿用现有拾取规则；槽位全满时在本面板内选替换槽）；
    /// 2) 所有持有武器补 3 个弹匣的备弹；
    /// 3) 生命值回满。
    ///
    /// 打开时暂停世界（timeScale = 0、AudioListener 暂停）、锁住玩家操作并抑制暂停菜单；
    /// ESC 可放弃并保留空投箱，选择成功后才消耗空投。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AirdropRewardModal : MonoBehaviour
    {
        public enum Page
        {
            Main,
            Weapons,
            Slots,
        }

        private const float PanelWidth = 1080f;
        private const float PanelHeight = 660f;
        private const int WeaponColumns = 4;
        private const float WeaponCardWidth = 236f;
        private const float WeaponCardHeight = 126f;
        private const float WeaponCardGap = 16f;

        [Header("引用")]
        [Tooltip("界面字体；留空回落到 TMP 默认字体（中文可能缺字）")]
        [SerializeField] private TMP_FontAsset font;
        [Tooltip("武器目录；决定「指定武器」里出现的 8 把枪")]
        [SerializeField] private WeaponCatalog catalog;
        [SerializeField] private PlayerWeaponLoadout loadout;
        [SerializeField] private PlayerWeaponFire fire;
        [SerializeField] private PlayerHealth health;
        [SerializeField] private PlayerInteractionAudio interactionAudio;

        private Canvas canvas;
        private RectTransform content;
        private TMP_Text subtitle;
        private readonly List<GameObject> pageObjects = new List<GameObject>();

        private CanvasGroup panelGroup;
        private RectTransform panelRect;
        private UImage dimImage;
        private RectTransform scanLine;
        private UImage accentDot;
        private readonly List<RevealItem> reveals = new List<RevealItem>();
        private float openStartedAt;
        private float pageStartedAt;

        private sealed class RevealItem
        {
            public CanvasGroup Group;
            public RectTransform Rect;
            public Vector2 BasePosition;
            public float Delay;
        }

        private PauseRoot pauseRoot;
        private HudRoot hudRoot;
        private Action<bool> callback;
        private Page currentPage = Page.Main;
        private WeaponDefinition pendingWeapon;
        private bool open;
        private bool pausedWorld;

        public bool IsOpen => open;
        public Page CurrentPage => currentPage;

        private void Awake()
        {
            Build();
            Hide();
        }

        private void Update()
        {
            if (!open) return;

            AnimateOpen();
            AnimateReveals();
            AnimateDecor();

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame) return;

            if (currentPage == Page.Slots)
            {
                ShowPage(Page.Weapons);
                PlayBack();
                return;
            }

            if (currentPage == Page.Weapons)
            {
                ShowPage(Page.Main);
                PlayBack();
                return;
            }

            // 主页面 ESC：放弃，空投箱保留
            Resolve(false);
        }

        private void OnDisable()
        {
            if (!open) return;

            open = false;
            callback = null;
            Hide();
            ExitPause();
        }

        private void OnDestroy()
        {
            if (!pausedWorld) return;

            pausedWorld = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            GameplayLock.Release(this);
            if (hudRoot != null) hudRoot.SetVisible(true);
        }

        // ───────────────────────── 对外流程 ─────────────────────────

        /// <summary>打开奖励面板。回调参数：是否真的领到了奖励（false 表示放弃）。</summary>
        public void Show(Action<bool> onResolved)
        {
            if (open) return;

            if (catalog == null)
            {
                Debug.LogError($"[{nameof(AirdropRewardModal)}] 未指定 WeaponCatalog，「指定武器」不可用。", this);
            }

            callback = onResolved;
            open = true;
            pendingWeapon = null;

            ShowPage(Page.Main);
            if (canvas != null) canvas.gameObject.SetActive(true);

            openStartedAt = Time.unscaledTime;
            if (panelGroup != null) panelGroup.alpha = 0f;
            if (panelRect != null) panelRect.localScale = new Vector3(0.90f, 0.90f, 1f);
            if (dimImage != null)
            {
                Color color = dimImage.color;
                color.a = 0f;
                dimImage.color = color;
            }

            EnterPause();

            if (interactionAudio == null) interactionAudio = FindObjectOfType<PlayerInteractionAudio>();
            if (interactionAudio != null) interactionAudio.PlayModalOpen();
        }

        /// <summary>放弃本次奖励（ESC 同义），空投箱保留、可以再次打开。</summary>
        public void Cancel() => Resolve(false);

        /// <summary>在「槽位已满」页选择要替换的槽位。</summary>
        public void ReplaceSlotOption(int slotIndex) => ChooseReplaceSlot(slotIndex);

        /// <summary>选择一把指定武器（已拥有 → 折算备弹；有空槽 → 放入；全满 → 显示替换槽）。</summary>
        public void ChooseWeaponOption(WeaponDefinition weapon)
        {
            if (!open || weapon == null) return;

            int owned = FindOwnedSlot(weapon);
            if (owned >= 0)
            {
                fire.AddReserveAmmo(weapon, weapon.Combat.ReserveAmmo);
                if (interactionAudio != null) interactionAudio.PlayPickup();
                Resolve(true);
                return;
            }

            int freeSlot = FindFreeSlot(weapon.Category);
            if (freeSlot >= 0)
            {
                fire.ResetAmmo(weapon);
                loadout.SetSlot(freeSlot, weapon);
                if (interactionAudio != null) interactionAudio.PlayPickup();
                Resolve(true);
                return;
            }

            pendingWeapon = weapon;
            ShowPage(Page.Slots);
        }

        /// <summary>所有持有武器补 3 个弹匣的备弹。</summary>
        public void GrantAmmoOption()
        {
            if (!open) return;

            bool any = false;
            for (int i = 0; i < loadout.SlotCount; i++)
            {
                WeaponDefinition weapon = loadout.GetSlot(i);
                if (weapon == null) continue;

                any = true;
                fire.AddReserveAmmo(weapon, weapon.Combat.MagazineSize * 3);
            }

            if (!any)
            {
                if (subtitle != null) subtitle.text = "当前没有持有武器，无法补充弹药";
                return;
            }

            if (interactionAudio != null) interactionAudio.PlayPickup();
            Resolve(true);
        }

        /// <summary>生命值回满。</summary>
        public void HealOption()
        {
            if (!open) return;

            if (health == null)
            {
                Debug.LogError($"[{nameof(AirdropRewardModal)}] 未指定 PlayerHealth，治疗不可用。", this);
                return;
            }

            if (health.IsFullHealth)
            {
                if (subtitle != null) subtitle.text = "生命值已满，不需要治疗";
                return;
            }

            health.Heal(health.MaxHealth);
            if (interactionAudio != null) interactionAudio.PlayHeal();
            Resolve(true);
        }

        private void Resolve(bool claimed)
        {
            if (!open) return;

            open = false;
            Action<bool> done = callback;
            callback = null;

            Hide();
            ExitPause();

            if (interactionAudio != null) interactionAudio.PlaySelect();
            done?.Invoke(claimed);
        }

        // ───────────────────────── 暂停 ─────────────────────────

        private void EnterPause()
        {
            pausedWorld = true;
            GameplayLock.Acquire(this);
            Time.timeScale = 0f;
            AudioListener.pause = true;

            if (pauseRoot == null) pauseRoot = FindObjectOfType<PauseRoot>();
            if (pauseRoot != null) pauseRoot.SetSuppressed(true);

            if (hudRoot == null) hudRoot = FindObjectOfType<HudRoot>();
            if (hudRoot != null) hudRoot.SetVisible(false);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void ExitPause()
        {
            if (!pausedWorld) return;

            pausedWorld = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            GameplayLock.Release(this);
            if (pauseRoot != null) pauseRoot.SetSuppressed(false);
            if (hudRoot != null) hudRoot.SetVisible(true);

            Cursor.visible = loadout == null || !loadout.IsArmed;
        }

        // ───────────────────────── 页面 ─────────────────────────

        private void ShowPage(Page page)
        {
            currentPage = page;
            ClearPage();
            pageStartedAt = Time.unscaledTime;

            switch (page)
            {
                case Page.Main:
                    BuildMainPage();
                    break;
                case Page.Weapons:
                    BuildWeaponPage();
                    break;
                case Page.Slots:
                    BuildSlotPage();
                    break;
            }
        }

        private void ClearPage()
        {
            reveals.Clear();

            for (int i = 0; i < pageObjects.Count; i++)
            {
                if (pageObjects[i] == null) continue;
                pageObjects[i].SetActive(false);
                Destroy(pageObjects[i]);
            }

            pageObjects.Clear();
        }

        // ───────────────────────── 动效 ─────────────────────────

        private void RegisterReveal(GameObject item, float delay)
        {
            if (item == null) return;

            var rect = item.transform as RectTransform;
            if (rect == null) return;

            CanvasGroup group = item.GetComponent<CanvasGroup>();
            if (group == null) group = item.AddComponent<CanvasGroup>();
            group.alpha = 0f;

            reveals.Add(new RevealItem
            {
                Group = group,
                Rect = rect,
                BasePosition = rect.anchoredPosition,
                Delay = delay,
            });
        }

        private void AnimateOpen()
        {
            float t = Mathf.Clamp01((Time.unscaledTime - openStartedAt) / 0.32f);
            float eased = 1f - Mathf.Pow(1f - t, 3f);

            if (panelGroup != null) panelGroup.alpha = eased;
            if (panelRect != null)
            {
                float scale = Mathf.Lerp(0.90f, 1f, eased);
                panelRect.localScale = new Vector3(scale, scale, 1f);
            }

            if (dimImage != null)
            {
                Color color = dimImage.color;
                color.a = Mathf.Lerp(0f, 0.72f, eased);
                dimImage.color = color;
            }
        }

        private void AnimateReveals()
        {
            float elapsed = Time.unscaledTime - pageStartedAt;

            for (int i = 0; i < reveals.Count; i++)
            {
                RevealItem item = reveals[i];
                if (item == null) continue;

                float t = Mathf.Clamp01((elapsed - item.Delay) / 0.30f);
                float eased = 1f - Mathf.Pow(1f - t, 3f);

                if (item.Group != null) item.Group.alpha = eased;
                if (item.Rect != null)
                {
                    item.Rect.anchoredPosition = item.BasePosition + new Vector2(0f, -20f * (1f - eased));
                }
            }
        }

        private void AnimateDecor()
        {
            if (scanLine != null)
            {
                float y = -160f - Mathf.Repeat(Time.unscaledTime * 48f, 360f);
                scanLine.anchoredPosition = new Vector2(0f, y);
            }

            if (accentDot != null)
            {
                Color color = accentDot.color;
                color.a = 0.15f + 0.85f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2.4f));
                accentDot.color = color;
            }
        }

        private void BuildMainPage()
        {
            SetHeader("空投补给", "选择一项补给 · 选择后空投消耗");

            RectTransform row = HudUi.CreateRect(content, "Cards");
            HudUi.Stretch(row);
            pageObjects.Add(row.gameObject);

            const float cardWidth = 300f;
            const float gap = 26f;

            bool hasWeapons = AnyWeaponHeld();
            bool canHeal = health != null && !health.IsFullHealth;

            BuildCard(row, new Vector2(-(cardWidth + gap), 6f), "01", "指定武器",
                "从全部 8 把武器中\n挑选一把", "查看清单 →", true,
                () => ShowPage(Page.Weapons), 0f);

            BuildCard(row, new Vector2(0f, 6f), "02", "弹药补给",
                "持有的每把武器\n补 3 个弹匣的备弹", hasWeapons ? "立即领取" : "当前没有武器", hasWeapons,
                GrantAmmoOption, 0.10f);

            BuildCard(row, new Vector2(cardWidth + gap, 6f), "03", "战地治疗",
                "把生命值恢复到上限", canHeal ? "立即领取" : "生命值已满", canHeal,
                HealOption, 0.20f);

            TMP_Text note = HudUi.CreateText(content, "Note", ResolveFont(),
                "空投只能选择一项 · ESC 放弃时空投箱保留", 14f, HudTheme.TextFaint, TextAlignmentOptions.BottomLeft);
            HudUi.Place((RectTransform)note.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(2f, 2f), new Vector2(900f, 22f));
            pageObjects.Add(note.gameObject);
        }

        private void BuildCard(
            RectTransform parent,
            Vector2 position,
            string index,
            string title,
            string description,
            string footer,
            bool enabled,
            Action onClick,
            float revealDelay)
        {
            RectTransform card = HudUi.CreateRect(parent, "Card" + index);
            HudUi.Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                position, new Vector2(300f, 286f));
            pageObjects.Add(card.gameObject);

            Color fillColor = enabled ? HudTheme.PanelFillIdle : new Color(0.035f, 0.042f, 0.048f, 0.40f);
            UImage fill = HudUi.CreateImage(card, "Fill", HudArt.ChamferFill, fillColor, true);
            fill.raycastTarget = enabled;
            HudUi.Stretch(fill.rectTransform);

            UImage border = HudUi.CreateImage(card, "Border", HudArt.ChamferBorder,
                enabled ? HudTheme.PanelBorder : new Color(0.84f, 0.87f, 0.83f, 0.08f), true);
            HudUi.Stretch(border.rectTransform);

            UImage accent = HudUi.CreateImage(card, "Accent", null,
                enabled ? HudTheme.Accent : HudTheme.AccentDim);
            HudUi.Place(accent.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(22f, -20f), new Vector2(48f, 3f));

            TMP_Text indexText = HudUi.CreateText(card, "Index", ResolveFont(), index, 13f,
                enabled ? HudTheme.Accent : HudTheme.TextFaint, TextAlignmentOptions.MidlineLeft);
            indexText.characterSpacing = 4f;
            HudUi.Place((RectTransform)indexText.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(22f, -28f), new Vector2(120f, 20f));

            TMP_Text titleText = HudUi.CreateText(card, "Title", ResolveFont(), title, 28f,
                enabled ? HudTheme.TextPrimary : HudTheme.TextDim, TextAlignmentOptions.TopLeft);
            titleText.fontStyle = FontStyles.Bold;
            titleText.characterSpacing = 1f;
            HudUi.Place((RectTransform)titleText.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(20f, -58f), new Vector2(264f, 40f));

            TMP_Text descText = HudUi.CreateText(card, "Desc", ResolveFont(), description, 17f,
                enabled ? HudTheme.TextDim : HudTheme.TextFaint, TextAlignmentOptions.TopLeft);
            descText.enableWordWrapping = true;
            descText.lineSpacing = 6f;
            HudUi.Place((RectTransform)descText.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(20f, -110f), new Vector2(260f, 90f));

            TMP_Text footerText = HudUi.CreateText(card, "Footer", ResolveFont(), footer, 15f,
                enabled ? HudTheme.Accent : HudTheme.TextFaint, TextAlignmentOptions.BottomLeft);
            footerText.characterSpacing = 1f;
            HudUi.Place((RectTransform)footerText.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(20f, 20f), new Vector2(260f, 24f));

            Button button = card.gameObject.AddComponent<Button>();
            button.targetGraphic = fill;
            button.transition = Selectable.Transition.ColorTint;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.24f, 1.24f, 1.24f, 1f);
            colors.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(1f, 1f, 1f, 1f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            button.interactable = enabled;
            if (enabled && onClick != null) button.onClick.AddListener(() => onClick());

            RegisterReveal(card.gameObject, revealDelay);
            card.gameObject.AddComponent<AirdropHoverScale>();
        }

        private void BuildWeaponPage()
        {
            SetHeader("选择武器", "从目录中挑选一把 · 已拥有的武器会折算成初始备弹");

            if (catalog == null || catalog.Count == 0)
            {
                TMP_Text empty = HudUi.CreateText(content, "Empty", ResolveFont(),
                    "没有配置武器目录", 22f, HudTheme.TextDim, TextAlignmentOptions.Center);
                HudUi.Stretch((RectTransform)empty.transform);
                pageObjects.Add(empty.gameObject);
                BuildBackButton("返回", () => ShowPage(Page.Main), true);
                return;
            }

            RectTransform grid = HudUi.CreateRect(content, "Grid");
            HudUi.Place(grid, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(2f, -44f), new Vector2(1000f, 300f));
            pageObjects.Add(grid.gameObject);

            int count = Mathf.Min(catalog.Count, 8);
            for (int i = 0; i < count; i++)
            {
                WeaponDefinition weapon = catalog.Get(i);
                if (weapon == null) continue;

                int column = i % WeaponColumns;
                int row = i / WeaponColumns;
                float x = column * (WeaponCardWidth + WeaponCardGap);
                float y = -row * (WeaponCardHeight + WeaponCardGap);

                BuildWeaponCard(grid, weapon, i, new Vector2(x, y));
            }

            TMP_Text counter = HudUi.CreateText(content, "Counter", ResolveFont(),
                $"{count:00} 把可用", 15f, HudTheme.TextFaint, TextAlignmentOptions.TopLeft);
            HudUi.Place((RectTransform)counter.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(2f, 0f), new Vector2(300f, 24f));
            pageObjects.Add(counter.gameObject);

            BuildBackButton("返回", () => ShowPage(Page.Main), true);
        }

        private void BuildWeaponCard(RectTransform parent, WeaponDefinition weapon, int index, Vector2 position)
        {
            RectTransform card = HudUi.CreateRect(parent, "Weapon" + index);
            HudUi.Place(card, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                position, new Vector2(WeaponCardWidth, WeaponCardHeight));
            pageObjects.Add(card.gameObject);

            bool owned = FindOwnedSlot(weapon) >= 0;
            int freeSlot = FindFreeSlot(weapon.Category);

            UImage fill = HudUi.CreateImage(card, "Fill", HudArt.ChamferFill, HudTheme.PanelFillIdle, true);
            fill.raycastTarget = true;
            HudUi.Stretch(fill.rectTransform);

            UImage border = HudUi.CreateImage(card, "Border", HudArt.ChamferBorder,
                owned ? new Color(HudTheme.Accent.r, HudTheme.Accent.g, HudTheme.Accent.b, 0.42f) : HudTheme.PanelBorder, true);
            HudUi.Stretch(border.rectTransform);

            UImage accent = HudUi.CreateImage(card, "Accent", null, owned ? HudTheme.Accent : HudTheme.TextFaint);
            HudUi.Place(accent.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -12f), new Vector2(3f, 18f));

            TMP_Text number = HudUi.CreateText(card, "Number", ResolveFont(), (index + 1).ToString("00"), 12f,
                HudTheme.TextFaint, TextAlignmentOptions.TopRight);
            HudUi.Place((RectTransform)number.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-12f, -10f), new Vector2(40f, 18f));

            TMP_Text nameText = HudUi.CreateText(card, "Name", ResolveFont(), weapon.DisplayName, 19f,
                HudTheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
            nameText.fontStyle = FontStyles.Bold;
            HudUi.Place((RectTransform)nameText.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0.5f),
                new Vector2(20f, -44f), new Vector2(-34f, 24f));

            string detail = $"{PlayerLoadoutRules.CategoryName(weapon.Category)} · {weapon.Combat.Damage:0} 伤 · {weapon.Combat.MagazineSize} 发";
            TMP_Text detailText = HudUi.CreateText(card, "Detail", ResolveFont(), detail, 13f,
                HudTheme.TextDim, TextAlignmentOptions.MidlineLeft);
            HudUi.Place((RectTransform)detailText.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0.5f),
                new Vector2(20f, -76f), new Vector2(-34f, 20f));

            TMP_Text stateText = HudUi.CreateText(card, "State", ResolveFont(),
                owned ? "已拥有 · 折算备弹" : (freeSlot >= 0 ? "装备到空槽" : "槽位已满 · 需替换"), 12f,
                owned ? HudTheme.Accent : HudTheme.TextFaint, TextAlignmentOptions.BottomLeft);
            HudUi.Place((RectTransform)stateText.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f),
                new Vector2(20f, 10f), new Vector2(-34f, 18f));

            Button button = card.gameObject.AddComponent<Button>();
            button.targetGraphic = fill;
            button.transition = Selectable.Transition.ColorTint;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.24f, 1.24f, 1.24f, 1f);
            colors.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            colors.selectedColor = Color.white;
            colors.fadeDuration = 0.08f;
            button.colors = colors;

            WeaponDefinition captured = weapon;
            button.onClick.AddListener(() => ChooseWeaponOption(captured));

            RegisterReveal(card.gameObject, index * 0.045f);
            card.gameObject.AddComponent<AirdropHoverScale>();
        }

        private void BuildSlotPage()
        {
            SetHeader("槽位已满", pendingWeapon != null
                ? $"要替换哪个槽位？ {pendingWeapon.DisplayName}"
                : "要替换哪个槽位？");

            if (pendingWeapon == null)
            {
                ShowPage(Page.Weapons);
                return;
            }

            int[] candidates = PlayerLoadoutRules.SlotsForCategory(pendingWeapon.Category);
            string category = PlayerLoadoutRules.CategoryName(pendingWeapon.Category);

            float y = -4f;
            for (int i = 0; i < candidates.Length; i++)
            {
                int slotIndex = candidates[i];
                WeaponDefinition current = loadout.GetSlot(slotIndex);
                BuildSlotRow(slotIndex, category, current, y, i * 0.08f);
                y -= 78f;
            }

            BuildBackButton("返回武器清单", () => ShowPage(Page.Weapons), false);
        }

        private void BuildSlotRow(int slotIndex, string category, WeaponDefinition current, float y, float revealDelay)
        {
            RectTransform row = HudUi.CreateRect(content, "Slot" + slotIndex);
            HudUi.Place(row, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(50f, y), new Vector2(900f, 66f));
            pageObjects.Add(row.gameObject);

            UImage fill = HudUi.CreateImage(row, "Fill", HudArt.ChamferFill, HudTheme.PanelFillIdle, true);
            fill.raycastTarget = true;
            HudUi.Stretch(fill.rectTransform);

            UImage border = HudUi.CreateImage(row, "Border", HudArt.ChamferBorder, HudTheme.PanelBorder, true);
            HudUi.Stretch(border.rectTransform);

            UImage bar = HudUi.CreateImage(row, "Bar", null, HudTheme.Accent);
            HudUi.Place(bar.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(8f, 0f), new Vector2(3f, 42f));

            TMP_Text left = HudUi.CreateText(row, "Left", ResolveFont(),
                $"{slotIndex + 1} 号槽 · {category}", 21f, HudTheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
            left.fontStyle = FontStyles.Bold;
            HudUi.Place((RectTransform)left.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(26f, 0f), new Vector2(430f, 66f));

            TMP_Text right = HudUi.CreateText(row, "Right", ResolveFont(),
                current != null ? $"当前 {current.DisplayName}" : "当前 空", 17f,
                HudTheme.TextDim, TextAlignmentOptions.MidlineRight);
            HudUi.Place((RectTransform)right.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f),
                new Vector2(-26f, 0f), new Vector2(400f, 66f));

            Button button = row.gameObject.AddComponent<Button>();
            button.targetGraphic = fill;
            button.transition = Selectable.Transition.ColorTint;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.24f, 1.24f, 1.24f, 1f);
            colors.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            colors.selectedColor = Color.white;
            colors.fadeDuration = 0.08f;
            button.colors = colors;

            int captured = slotIndex;
            button.onClick.AddListener(() => ChooseReplaceSlot(captured));

            RegisterReveal(row.gameObject, revealDelay);
            row.gameObject.AddComponent<AirdropHoverScale>();
        }

        private void ChooseReplaceSlot(int slotIndex)
        {
            if (!open || pendingWeapon == null) return;

            fire.ResetAmmo(pendingWeapon);
            loadout.SetSlot(slotIndex, pendingWeapon);
            if (interactionAudio != null) interactionAudio.PlayPickup();
            pendingWeapon = null;
            Resolve(true);
        }

        private void BuildBackButton(string label, Action onClick, bool topRight)
        {
            RectTransform rect = HudUi.CreateRect(content, "Back");
            if (topRight)
            {
                HudUi.Place(rect, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                    new Vector2(0f, 0f), new Vector2(150f, 30f));
            }
            else
            {
                HudUi.Place(rect, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                    new Vector2(50f, 0f), new Vector2(240f, 30f));
            }

            pageObjects.Add(rect.gameObject);

            UImage fill = HudUi.CreateImage(rect, "Fill", HudArt.ChamferFill, new Color(0.035f, 0.042f, 0.048f, 0.6f), true);
            fill.raycastTarget = true;
            HudUi.Stretch(fill.rectTransform);

            UImage border = HudUi.CreateImage(rect, "Border", HudArt.ChamferBorder, HudTheme.PanelBorder, true);
            HudUi.Stretch(border.rectTransform);

            TMP_Text text = HudUi.CreateText(rect, "Label", ResolveFont(), "← " + label, 14f,
                HudTheme.TextDim, TextAlignmentOptions.Center);
            HudUi.Stretch((RectTransform)text.transform);

            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = fill;
            button.transition = Selectable.Transition.ColorTint;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.3f, 1.3f, 1.3f, 1f);
            colors.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            button.onClick.AddListener(() => onClick());

            RegisterReveal(rect.gameObject, 0.06f);
            rect.gameObject.AddComponent<AirdropHoverScale>();
        }

        private void SetHeader(string title, string sub)
        {
            if (titleTextRef != null) titleTextRef.text = title;
            if (subtitle != null) subtitle.text = sub;
        }

        // ───────────────────────── 查询 ─────────────────────────

        private bool AnyWeaponHeld()
        {
            for (int i = 0; i < loadout.SlotCount; i++)
            {
                if (loadout.GetSlot(i) != null) return true;
            }

            return false;
        }

        private int FindOwnedSlot(WeaponDefinition weapon)
        {
            if (weapon == null) return -1;

            for (int i = 0; i < loadout.SlotCount; i++)
            {
                if (ReferenceEquals(loadout.GetSlot(i), weapon)) return i;
            }

            return -1;
        }

        private int FindFreeSlot(WeaponCategory category)
        {
            int[] slots = PlayerLoadoutRules.SlotsForCategory(category);
            for (int i = 0; i < slots.Length; i++)
            {
                if (loadout.GetSlot(slots[i]) == null) return slots[i];
            }

            return -1;
        }

        private void PlayBack()
        {
            if (interactionAudio != null) interactionAudio.PlaySelect();
        }

        // ───────────────────────── 构建 ─────────────────────────

        private TMP_Text titleTextRef;

        private void Build()
        {
            EnsureEventSystem();

            var canvasObject = new GameObject("AirdropRewardCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);

            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 145;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            scaler.referencePixelsPerUnit = 100f;

            RectTransform root = (RectTransform)canvasObject.transform;

            UImage dim = HudUi.CreateImage(root, "Dim", null, new Color(0f, 0f, 0f, 0.72f));
            dim.raycastTarget = true;
            HudUi.Stretch(dim.rectTransform);
            dimImage = dim;

            RectTransform panel = HudUi.CreateRect(root, "Panel");
            HudUi.Place(panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(PanelWidth, PanelHeight));
            panelRect = panel;
            panelGroup = panel.gameObject.AddComponent<CanvasGroup>();

            // 实心底：斜切面板贴图本身是半透明的，街道的车辆与补给标签会透上来压掉文字
            UImage solid = HudUi.CreateImage(panel, "Solid", null, new Color(0.012f, 0.016f, 0.020f, 0.96f));
            HudUi.Stretch(solid.rectTransform, 12f, 12f, 12f, 12f);

            UImage fill = HudUi.CreateImage(panel, "Fill", HudArt.ChamferFill,
                new Color(0.028f, 0.034f, 0.040f, 0.985f), true);
            HudUi.Stretch(fill.rectTransform);

            UImage border = HudUi.CreateImage(panel, "Border", HudArt.ChamferBorder, HudTheme.PanelBorderActive, true);
            HudUi.Stretch(border.rectTransform);

            UImage accent = HudUi.CreateImage(panel, "Accent", null, HudTheme.Accent);
            HudUi.Place(accent.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(40f, -24f), new Vector2(240f, 3f));

            TMP_Text kicker = HudUi.CreateText(panel, "Kicker", ResolveFont(), "AIRDROP SUPPLY", 12f,
                HudTheme.Accent, TextAlignmentOptions.MidlineLeft);
            kicker.characterSpacing = 6f;
            HudUi.Place((RectTransform)kicker.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(40f, -32f), new Vector2(420f, 18f));

            accentDot = HudUi.CreateImage(panel, "AccentDot", RadialMenuArt.CircleFill, HudTheme.Accent);
            HudUi.Place(accentDot.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f),
                new Vector2(238f, -41f), new Vector2(10f, 10f));

            titleTextRef = HudUi.CreateText(panel, "Title", ResolveFont(), "空投补给", 36f,
                HudTheme.TextPrimary, TextAlignmentOptions.TopLeft);
            titleTextRef.fontStyle = FontStyles.Bold;
            titleTextRef.characterSpacing = 3f;
            HudUi.Place((RectTransform)titleTextRef.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(38f, -56f), new Vector2(760f, 46f));

            subtitle = HudUi.CreateText(panel, "Subtitle", ResolveFont(),
                "选择一项补给 · 选择后空投消耗", 17f, HudTheme.TextDim, TextAlignmentOptions.MidlineLeft);
            HudUi.Place((RectTransform)subtitle.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(40f, -112f), new Vector2(940f, 24f));

            UImage rule = HudUi.CreateImage(panel, "Rule", null, HudTheme.PanelBorder);
            HudUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(40f, -148f), new Vector2(PanelWidth - 80f, 1f));

            // 缓慢下滑的扫描线：面板静止在 timeScale=0 下也有一点「在线」的呼吸感
            scanLine = HudUi.CreateRect(panel, "ScanLine");
            HudUi.Place(scanLine, new Vector2(0.04f, 1f), new Vector2(0.96f, 1f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -160f), new Vector2(0f, 16f));

            UImage scanBand = HudUi.CreateImage(scanLine, "Band", null, new Color(0.84f, 0.19f, 0.09f, 0.05f));
            HudUi.Stretch(scanBand.rectTransform);

            RectTransform scanCore = HudUi.CreateRect(scanLine, "Core");
            HudUi.Place(scanCore, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(0f, 2f));
            UImage scanCoreImage = HudUi.CreateImage(scanCore, "Image", null, new Color(0.95f, 0.35f, 0.20f, 0.24f));
            HudUi.Stretch(scanCoreImage.rectTransform);

            content = HudUi.CreateRect(panel, "Content");
            HudUi.Stretch(content, 40f, 40f, 172f, 82f);

            TMP_Text hint = HudUi.CreateText(panel, "Hint", ResolveFont(),
                "左键选择　·　ESC 返回 / 放弃", 13f, HudTheme.TextFaint, TextAlignmentOptions.BottomLeft);
            hint.characterSpacing = 2f;
            HudUi.Place((RectTransform)hint.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(40f, 26f), new Vector2(700f, 20f));
        }

        private TMP_FontAsset ResolveFont() => font != null ? font : TMP_Settings.defaultFontAsset;

        private void Hide()
        {
            if (canvas != null) canvas.gameObject.SetActive(false);
        }

        private void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;

            var eventSystemObject = new GameObject("AirdropRewardEventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            eventSystemObject.transform.SetParent(transform, false);
            eventSystemObject.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }
    }
}
