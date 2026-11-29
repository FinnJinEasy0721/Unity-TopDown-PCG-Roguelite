using System;
using System.Collections.Generic;
using TMPro;
using TopDown.Audio;
using TopDown.Core;
using TopDown.UI.Hud;
using TopDown.UI.Pause;
using TopDown.Weapon;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using UImage = UnityEngine.UI.Image;

namespace TopDown.UI
{
    /// <summary>
    /// 武器槽已满时的替换选择框：父级系统只负责决定「哪些槽可以换」，
    /// 这里不碰武器数据，选择结果通过回调交还给调用方。
    ///
    /// 打开时暂停整个游戏（timeScale = 0、AudioListener 暂停）、用 GameplayLock 锁住玩家，
    /// 并抑制暂停菜单的 ESC，避免一次 ESC 同时关掉两层界面。
    /// 数字键 / 鼠标点击选择，ESC 放弃更换。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WeaponSwapModal : MonoBehaviour
    {
        private const float PanelWidth = 820f;
        private const float PanelHeight = 470f;
        private const float RowWidth = 752f;
        private const float RowHeight = 62f;
        private const float RowGap = 12f;
        private const float RowsTop = -160f;

        /// <summary>一个可选槽位：槽号、类别名与槽里现在的武器名。</summary>
        public readonly struct SlotChoice
        {
            public readonly int SlotIndex;
            public readonly string Category;
            public readonly string Current;

            public SlotChoice(int slotIndex, string category, string current)
            {
                SlotIndex = slotIndex;
                Category = category;
                Current = current;
            }
        }

        [Tooltip("弹窗字体；留空回落到 TMP 默认字体（中文可能缺字）")]
        [SerializeField] private TMP_FontAsset font;

        private Canvas canvas;
        private RectTransform rowRoot;
        private TMP_Text titleText;
        private TMP_Text incomingText;
        private readonly List<GameObject> rowObjects = new List<GameObject>();

        private Action<int> callback;
        private int[] candidates = Array.Empty<int>();
        private PlayerInteractionAudio interactionAudio;
        private PauseRoot pauseRoot;
        private bool open;
        private bool pausedWorld;

        public bool IsOpen => open;

        private void Awake()
        {
            Build();
            SetVisible(false);
        }

        /// <summary>打开替换选择。回调参数：选中的槽位下标，-1 表示放弃更换。</summary>
        public void Show(WeaponDefinition incoming, SlotChoice[] choices, Action<int> onChoose)
        {
            if (open || incoming == null || choices == null || choices.Length == 0) return;

            callback = onChoose;
            candidates = new int[choices.Length];
            for (int i = 0; i < choices.Length; i++) candidates[i] = choices[i].SlotIndex;

            RebuildRows(choices);

            titleText.text = "武器槽已满";
            incomingText.text = $"补给箱：{incoming.DisplayName} · {PlayerLoadoutRules.CategoryName(incoming.Category)}";

            open = true;
            SetVisible(true);
            EnterPause();

            if (interactionAudio == null) interactionAudio = FindObjectOfType<PlayerInteractionAudio>();
            if (interactionAudio != null) interactionAudio.PlayModalOpen();
        }

        private void Update()
        {
            if (!open) return;

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.escapeKey.wasPressedThisFrame || keyboard.backspaceKey.wasPressedThisFrame)
            {
                Choose(-1);
                return;
            }

            for (int i = 0; i < candidates.Length; i++)
            {
                int digit = candidates[i] + 1;
                if (digit < 1 || digit > 9) continue;

                Key key = (Key)((int)Key.Digit1 + digit - 1);
                if (keyboard[key].wasPressedThisFrame)
                {
                    Choose(candidates[i]);
                    return;
                }
            }
        }

        private void Choose(int slotIndex)
        {
            if (!open) return;

            Action<int> resolved = callback;
            callback = null;
            candidates = Array.Empty<int>();
            open = false;

            SetVisible(false);
            ExitPause();

            if (interactionAudio != null) interactionAudio.PlaySelect();
            resolved?.Invoke(slotIndex);
        }

        private void OnDisable()
        {
            SetVisible(false);
            if (!open) return;

            open = false;
            callback = null;
            ExitPause();
        }

        private void OnDestroy()
        {
            if (!pausedWorld) return;
            pausedWorld = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            GameplayLock.Release(this);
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
        }

        // ───────────────────────── 构建 ─────────────────────────

        private void Build()
        {
            EnsureEventSystem();

            var canvasObject = new GameObject("WeaponSwapCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);

            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 140;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            scaler.referencePixelsPerUnit = 100f;

            UImage dim = HudUi.CreateImage(canvasObject.transform, "Dim", null, new Color(0f, 0f, 0f, 0.62f));
            dim.raycastTarget = true;
            HudUi.Stretch(dim.rectTransform);

            RectTransform panel = HudUi.CreateRect(canvasObject.transform, "Panel");
            HudUi.Place(panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(PanelWidth, PanelHeight));

            UImage fill = HudUi.CreateImage(panel, "Fill", HudArt.ChamferFill, HudTheme.PanelFill, true);
            HudUi.Stretch(fill.rectTransform);

            UImage border = HudUi.CreateImage(panel, "Border", HudArt.ChamferBorder, HudTheme.PanelBorderActive, true);
            HudUi.Stretch(border.rectTransform);

            UImage accent = HudUi.CreateImage(panel, "Accent", null, HudTheme.Accent);
            HudUi.Place(accent.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(34f, -22f), new Vector2(240f, 3f));

            TMP_Text kicker = HudUi.CreateText(panel, "Kicker", ResolveFont(), "补给替换", 12f,
                HudTheme.Accent, TextAlignmentOptions.MidlineLeft);
            kicker.characterSpacing = 6f;
            HudUi.Place((RectTransform)kicker.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(34f, -30f), new Vector2(420f, 18f));

            titleText = HudUi.CreateText(panel, "Title", ResolveFont(), "武器槽已满", 34f,
                HudTheme.TextPrimary, TextAlignmentOptions.TopLeft);
            titleText.fontStyle = FontStyles.Bold;
            titleText.characterSpacing = 4f;
            HudUi.Place((RectTransform)titleText.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(32f, -54f), new Vector2(600f, 44f));

            incomingText = HudUi.CreateText(panel, "Incoming", ResolveFont(), string.Empty, 22f,
                HudTheme.TextDim, TextAlignmentOptions.MidlineLeft);
            HudUi.Place((RectTransform)incomingText.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(34f, -104f), new Vector2(720f, 30f));

            UImage rule = HudUi.CreateImage(panel, "Rule", null, HudTheme.PanelBorder);
            HudUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(34f, -138f), new Vector2(PanelWidth - 68f, 1f));

            rowRoot = HudUi.CreateRect(panel, "Rows");
            HudUi.Stretch(rowRoot);

            TMP_Text hint = HudUi.CreateText(panel, "Hint", ResolveFont(), "数字键 / 鼠标选择　·　ESC 放弃更换",
                13f, HudTheme.TextFaint, TextAlignmentOptions.BottomLeft);
            hint.characterSpacing = 2f;
            HudUi.Place((RectTransform)hint.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(34f, 24f), new Vector2(700f, 20f));
        }

        private TMP_FontAsset ResolveFont() => font != null ? font : TMP_Settings.defaultFontAsset;

        private void RebuildRows(SlotChoice[] choices)
        {
            for (int i = 0; i < rowObjects.Count; i++)
            {
                if (rowObjects[i] != null) Destroy(rowObjects[i]);
            }

            rowObjects.Clear();

            for (int i = 0; i < choices.Length; i++)
            {
                SlotChoice choice = choices[i];
                float y = RowsTop - (RowHeight + RowGap) * i;
                rowObjects.Add(CreateRow(
                    $"{choice.SlotIndex + 1} 号槽 · {choice.Category}",
                    $"当前 {choice.Current}",
                    y,
                    choice.SlotIndex));
            }

            float declineY = RowsTop - (RowHeight + RowGap) * choices.Length;
            rowObjects.Add(CreateRow("放弃更换", "ESC", declineY, -1));
        }

        private GameObject CreateRow(string left, string right, float y, int slotIndex)
        {
            RectTransform row = HudUi.CreateRect(rowRoot, "Row" + (slotIndex + 1));
            HudUi.Place(row, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2((PanelWidth - RowWidth) * 0.5f, y), new Vector2(RowWidth, RowHeight));

            UImage background = HudUi.CreateImage(row, "Fill", HudArt.ChamferFill, HudTheme.PanelFillIdle, true);
            background.raycastTarget = true;
            HudUi.Stretch(background.rectTransform);

            UImage border = HudUi.CreateImage(row, "Border", HudArt.ChamferBorder, HudTheme.PanelBorder, true);
            HudUi.Stretch(border.rectTransform);

            UImage bar = HudUi.CreateImage(row, "Bar", null, HudTheme.Accent);
            HudUi.Place(bar.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(6f, 0f), new Vector2(3f, RowHeight - 20f));

            TMP_Text label = HudUi.CreateText(row, "Left", ResolveFont(), left, 24f,
                HudTheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
            label.characterSpacing = 1f;
            HudUi.Place((RectTransform)label.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(24f, 0f), new Vector2(420f, RowHeight));

            TMP_Text value = HudUi.CreateText(row, "Right", ResolveFont(), right, 20f,
                HudTheme.TextDim, TextAlignmentOptions.MidlineRight);
            HudUi.Place((RectTransform)value.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f),
                new Vector2(-24f, 0f), new Vector2(300f, RowHeight));

            Button button = row.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.transition = Selectable.Transition.ColorTint;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.22f, 1.22f, 1.22f, 1f);
            colors.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            colors.selectedColor = Color.white;
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            button.onClick.AddListener(() => Choose(slotIndex));

            return row.gameObject;
        }

        private void SetVisible(bool visible)
        {
            if (canvas != null) canvas.gameObject.SetActive(visible);
        }

        private void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;

            var eventSystemObject = new GameObject("WeaponSwapEventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            eventSystemObject.transform.SetParent(transform, false);
            eventSystemObject.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }
    }
}
