using System.Collections.Generic;
using TMPro;
using TopDown.Core;
using TopDown.UI.Hud;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UImage = UnityEngine.UI.Image;

namespace TopDown.UI
{
    /// <summary>
    /// 单人游戏入口下的模式选择：三张横排行动卡（单人战役占位未开放、逃离模式、无尽模式）。
    /// 左右/上下都能移动焦点，Enter 或鼠标点击确认，选择结果写入 <see cref="GameModeSelection"/>，
    /// 随后进入地图选择流程。上次选择会记忆并作为默认焦点。
    /// </summary>
    public sealed class ModeSelectPanel : MenuPanelBase
    {
        private const float CardWidth = 480f;
        private const float CardHeight = 462f;
        private const float CardGap = 32f;
        private const float CardsTop = -236f;

        /// <summary>一张模式卡：编号、标题、英文小标、三行说明与底部提示。</summary>
        private sealed class ModeCard : MonoBehaviour, IMenuRow, IPointerEnterHandler, IPointerClickHandler
        {
            private RectTransform root;
            private UImage fill;
            private UImage border;
            private UImage accent;
            private UImage wash;
            private TextMeshProUGUI indexText;
            private TextMeshProUGUI titleText;
            private TextMeshProUGUI codeText;
            private TextMeshProUGUI tagText;
            private TextMeshProUGUI bodyText;
            private TextMeshProUGUI hintText;
            private MenuFocusSweep sweep;

            private Vector2 basePosition;
            private Color fillRest;
            private Color fillDisabled;
            private Color borderRest;
            private float focus;
            private float focusTarget;

            public RectTransform Rect => root;
            public GameMode Mode { get; private set; }
            public bool Interactable { get; private set; }

            private System.Action onConfirm;
            private System.Action onHover;

            public static ModeCard Create(
                RectTransform parent,
                string name,
                string index,
                GameMode mode,
                string code,
                string title,
                string tag,
                string body,
                string hint,
                bool interactable,
                Vector2 position,
                System.Action onConfirm,
                System.Action onHover)
            {
                RectTransform root = MenuUi.Rect(parent, name, new Vector2(0f, 1f), new Vector2(0f, 1f), position,
                    new Vector2(CardWidth, CardHeight));

                var card = root.gameObject.AddComponent<ModeCard>();
                card.root = root;
                card.Mode = mode;
                card.Interactable = interactable;
                card.basePosition = position;
                card.onConfirm = onConfirm;
                card.onHover = onHover;

                // 卡片必须是不透明底：菜单面板里还有一层加色的城市实拍，
                // 半透明卡片会把楼体透上来，把说明文字压得看不清
                card.fillRest = new Color(0.052f, 0.060f, 0.066f, 1f);
                card.fillDisabled = new Color(0.030f, 0.034f, 0.038f, 1f);
                card.borderRest = interactable
                    ? MenuTheme.PanelBorder
                    : MenuUi.WithAlpha(MenuTheme.InkFaint, 0.22f);

                card.fill = MenuUi.Image(root, "Fill", HudArt.ChamferFill, card.fillRest, UImage.Type.Sliced);
                MenuUi.Fill(card.fill.rectTransform);

                card.wash = MenuUi.Image(root, "Wash", HudArt.ChamferFill,
                    MenuUi.WithAlpha(MenuTheme.StampRed, 0f), UImage.Type.Sliced);
                MenuUi.Fill(card.wash.rectTransform);
                // 鼠标事件要靠一个铺满卡片的 Graphic 接住：没有 raycastTarget 时
                // 点击/悬停都打不到这张卡，表现就是"按了没反应"
                card.wash.raycastTarget = true;

                // 焦点扫光压在文字之下
                card.sweep = MenuFocusSweep.Create(root, 300f);

                card.border = MenuUi.Image(root, "Border", HudArt.ChamferBorder, card.borderRest, UImage.Type.Sliced);
                MenuUi.Fill(card.border.rectTransform);

                card.accent = MenuUi.Image(root, "Accent", null,
                    interactable ? MenuUi.WithAlpha(MenuTheme.StampRed, 0.55f) : MenuUi.WithAlpha(MenuTheme.InkFaint, 0.3f));
                MenuUi.Place(card.accent.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(26f, -2f), new Vector2(150f, 3f));

                Color textColor = interactable ? MenuTheme.Ink : MenuUi.WithAlpha(MenuTheme.InkFaint, 0.6f);
                Color softColor = interactable ? MenuTheme.InkSoft : MenuUi.WithAlpha(MenuTheme.InkFaint, 0.55f);

                card.indexText = MenuUi.Text(root, "Index", index, MenuTheme.SmallSize,
                    interactable ? MenuUi.WithAlpha(MenuTheme.StampRedSoft, 0.9f) : MenuUi.WithAlpha(MenuTheme.InkFaint, 0.4f),
                    TextAlignmentOptions.TopLeft);
                card.indexText.characterSpacing = 4f;
                MenuUi.Place(card.indexText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(30f, -26f), new Vector2(120f, 22f));

                card.tagText = MenuUi.Text(root, "Tag", tag, MenuTheme.TinySize,
                    interactable ? MenuTheme.InkType : MenuUi.WithAlpha(MenuTheme.InkFaint, 0.55f),
                    TextAlignmentOptions.TopRight);
                card.tagText.characterSpacing = 3f;
                MenuUi.Place(card.tagText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                    new Vector2(-28f, -26f), new Vector2(180f, 20f));

                card.titleText = MenuUi.Text(root, "Title", title, 36f, textColor,
                    TextAlignmentOptions.TopLeft, FontStyles.Bold);
                card.titleText.characterSpacing = 4f;
                MenuUi.Place(card.titleText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(28f, -62f), new Vector2(CardWidth - 56f, 44f));

                card.codeText = MenuUi.Text(root, "Code", code, MenuTheme.TinySize,
                    interactable ? MenuTheme.InkFaint : MenuUi.WithAlpha(MenuTheme.InkFaint, 0.45f),
                    TextAlignmentOptions.TopLeft);
                card.codeText.characterSpacing = 8f;
                MenuUi.Place(card.codeText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(30f, -108f), new Vector2(CardWidth - 60f, 20f));

                UImage rule = MenuUi.Image(root, "Rule", MenuArt.InkLine,
                    MenuUi.WithAlpha(interactable ? MenuTheme.Ink : MenuTheme.InkFaint, interactable ? 0.28f : 0.12f));
                MenuUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                    new Vector2(28f, -138f), new Vector2(CardWidth - 56f, 7f));

                card.bodyText = MenuUi.Text(root, "Body", body, MenuTheme.SmallSize, softColor,
                    TextAlignmentOptions.TopLeft);
                card.bodyText.lineSpacing = 10f;
                card.bodyText.characterSpacing = 1.2f;
                MenuUi.Place(card.bodyText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(30f, -158f), new Vector2(CardWidth - 60f, 168f));

                card.hintText = MenuUi.Text(root, "Hint", hint, MenuTheme.TinySize,
                    interactable ? MenuTheme.StampRedSoft : MenuUi.WithAlpha(MenuTheme.InkFaint, 0.55f),
                    TextAlignmentOptions.BottomLeft);
                card.hintText.characterSpacing = 3f;
                MenuUi.Place(card.hintText.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                    new Vector2(30f, 24f), new Vector2(CardWidth - 60f, 20f));

                card.focus = 0f;
                card.focusTarget = 0f;
                card.Apply();
                return card;
            }

            public void SetFocused(bool focused)
            {
                bool wasFocused = focusTarget > 0.5f;
                focusTarget = focused ? 1f : 0f;
                if (focused && !wasFocused) sweep?.Play();
            }

            public void Tick(float deltaTime)
            {
                if (Mathf.Approximately(focus, focusTarget)) return;
                focus = Mathf.MoveTowards(focus, focusTarget, deltaTime * 9f);
                Apply();
            }

            public void Submit()
            {
                if (!Interactable) return;
                onConfirm?.Invoke();
            }

            public void Adjust(int direction)
            {
            }

            public void OnPointerEnter(PointerEventData eventData)
            {
                onHover?.Invoke();
            }

            public void OnPointerClick(PointerEventData eventData)
            {
                Submit();
            }

            private void Apply()
            {
                float t = Mathf.Clamp01(focus);

                if (fill != null)
                {
                    fill.color = Interactable ? fillRest : fillDisabled;
                }

                if (wash != null)
                {
                    // 线性色彩空间下 0.032 的红色已经能读成明确的选中态，再高会压掉正文
                    wash.color = MenuUi.WithAlpha(MenuTheme.StampRed, Interactable ? 0.032f * t : 0f);
                }

                if (border != null)
                {
                    Color hot = MenuUi.WithAlpha(MenuTheme.StampRedSoft, 0.9f);
                    border.color = Interactable ? Color.Lerp(borderRest, hot, t) : borderRest;
                }

                if (accent != null)
                {
                    Color hot = MenuTheme.StampRedSoft;
                    Color rest = MenuUi.WithAlpha(MenuTheme.StampRed, 0.5f);
                    accent.color = Interactable ? Color.Lerp(rest, hot, t) : MenuUi.WithAlpha(MenuTheme.InkFaint, 0.3f);
                    RectTransform rect = accent.rectTransform;
                    rect.sizeDelta = new Vector2(Mathf.Lerp(150f, 240f, t), 3f);
                }

                if (titleText != null)
                {
                    titleText.color = Interactable
                        ? Color.Lerp(MenuTheme.InkSoft, MenuTheme.Ink, t)
                        : MenuUi.WithAlpha(MenuTheme.InkFaint, 0.6f);
                }

                if (hintText != null && Interactable)
                {
                    hintText.color = Color.Lerp(
                        MenuUi.WithAlpha(MenuTheme.StampRedSoft, 0.65f),
                        MenuTheme.StampRedSoft, t);
                }

                if (root != null)
                {
                    root.anchoredPosition = basePosition + new Vector2(0f, -6f * t);
                }
            }
        }

        private readonly List<ModeCard> cards = new List<ModeCard>();

        public override string PanelTitle => "选择模式";

        protected override void Build()
        {
            BuildHeader();
            BuildCards();
            BuildFooter();
        }

        private void BuildHeader()
        {
            TextMeshProUGUI kicker = MenuUi.Text(
                Area, "Kicker", "MODE SELECT // 行动模式", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.TopLeft);
            kicker.characterSpacing = 8f;
            MenuUi.Place(kicker.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(10f, -6f), new Vector2(700f, 24f));

            TextMeshProUGUI title = MenuUi.Text(
                Area, "Title", "选择模式", 56f, MenuTheme.Ink, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            title.characterSpacing = 10f;
            MenuUi.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(6f, -34f), new Vector2(700f, 72f));

            TextMeshProUGUI subtitle = MenuUi.Text(
                Area, "Subtitle", "本次行动采用单人编制。选定模式后进入作战地图。", MenuTheme.SmallSize,
                MenuTheme.InkSoft, TextAlignmentOptions.TopLeft);
            subtitle.characterSpacing = 3f;
            MenuUi.Place(subtitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(10f, -116f), new Vector2(1100f, 26f));

            RawImage band = MenuUi.HazardBand(Area, "HazardRule");
            MenuUi.Place(band.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(10f, -168f), new Vector2(520f, 12f));
        }

        private void BuildCards()
        {
            // 内容区固定 1604×834（面板 1780×976 各减去左右 88、上下 71 的内边距），
            // 不读 Area.rect：Awake 阶段 Canvas 还没布局，rect 可能还是 0。
            const float contentWidth = MenuTheme.ReferenceWidth - 2f * 70f - 2f * 88f;

            float totalWidth = CardWidth * 3f + CardGap * 2f;
            float startX = Mathf.Round((contentWidth - totalWidth) * 0.5f);

            AddCard("Card_Campaign", "01", GameMode.Campaign, "CAMPAIGN",
                "单人战役", "未开放",
                "线性关卡与剧情推进。\n当前版本仅保留入口，\n关卡内容尚未接入。",
                "开发中", false, startX + 0f);

            AddCard("Card_Escape", "02", GameMode.Escape, "ESCAPE",
                "逃离模式", "可选",
                "前往撤离点并驻守 20 秒。\n离开区域会暂停计时。\n丧尸每 15 秒刷一波。",
                "ENTER 开始行动", true, startX + CardWidth + CardGap);

            AddCard("Card_Endless", "03", GameMode.Endless, "ENDLESS",
                "无尽模式", "可选",
                "一波接一波，数量与强度递增。\n清空场上丧尸后 3 秒进下一波，\n最迟 20 秒强制推进。",
                "ENTER 开始行动", true, startX + (CardWidth + CardGap) * 2f);
        }

        private void AddCard(
            string name,
            string index,
            GameMode mode,
            string code,
            string title,
            string tag,
            string body,
            string hint,
            bool interactable,
            float x)
        {
            ModeCard card = null;
            card = ModeCard.Create(
                Area, name, index, mode, code, title, tag, body, hint, interactable,
                new Vector2(x, CardsTop),
                () => Confirm(card),
                () =>
                {
                    if (card != null && card.Interactable) FocusRow(card);
                });

            cards.Add(card);
            if (interactable) AddRow(card);
        }

        private void BuildFooter()
        {
            TextMeshProUGUI hint = MenuUi.Text(
                Area, "Hint", "A / D 或 ← / → 切换　·　ENTER 确认　·　ESC 返回主菜单",
                MenuTheme.TinySize, MenuTheme.InkFaint, TextAlignmentOptions.BottomLeft);
            hint.characterSpacing = 3f;
            MenuUi.Place(hint.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(10f, 4f), new Vector2(900f, 22f));
        }

        public override void OnShow()
        {
            base.OnShow();

            // 默认焦点落在上次选择的模式上；没有记录（或选了未开放的模式）时落在第一张可选卡
            FocusSelectedMode();
        }

        private void FocusSelectedMode()
        {
            GameMode saved = GameModeSelection.Current;

            for (int i = 0; i < cards.Count; i++)
            {
                if (!cards[i].Interactable || cards[i].Mode != saved) continue;
                FocusRow(cards[i]);
                return;
            }
        }

        private void Confirm(ModeCard card)
        {
            if (card == null || !card.Interactable) return;

            GameModeSelection.Set(card.Mode);
            Root?.OpenMapSelect();
        }

        protected override void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.escapeKey.wasPressedThisFrame)
                {
                    Back();
                }
                else if (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame) MoveFocus(-1);
                else if (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame) MoveFocus(1);
                else if (keyboard.upArrowKey.wasPressedThisFrame || keyboard.wKey.wasPressedThisFrame) MoveFocus(-1);
                else if (keyboard.downArrowKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame) MoveFocus(1);
                else if (keyboard.enterKey.wasPressedThisFrame
                         || keyboard.numpadEnterKey.wasPressedThisFrame
                         || keyboard.spaceKey.wasPressedThisFrame) SubmitFocused();
            }

            float deltaTime = Time.unscaledDeltaTime;
            for (int i = 0; i < cards.Count; i++) cards[i].Tick(deltaTime);
        }
    }
}
