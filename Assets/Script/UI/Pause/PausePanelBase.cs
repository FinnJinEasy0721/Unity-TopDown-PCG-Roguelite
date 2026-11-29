using System.Collections;
using System.Collections.Generic;
using TMPro;
using TopDown.UI.Hud;
using UnityEngine;
using UnityEngine.UI;

namespace TopDown.UI.Pause
{
    /// <summary>
    /// 暂停菜单面板基类。导航复用 <see cref="MenuPanelBase"/>，这里补三件事：
    /// 统一标题区版式、把 ESC 交给 <see cref="PauseRoot"/> 统一处理（顶层关闭 / 子页返回）、
    /// 以及一组 unscaled 的入场动效（整页淡入，或按元素阶梯滑入）。
    /// </summary>
    public abstract class PausePanelBase : MenuPanelBase
    {
        /// <summary>内容区宽度（面板 1200 减去左右各 44 的内边距）。</summary>
        protected const float ContentWidth = PauseTheme.PanelWidth - 88f;

        private sealed class IntroItem
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            public Vector2 BasePosition;
            public float OffsetX;
            public float Delay;
        }

        private readonly List<IntroItem> introItems = new List<IntroItem>();
        private CanvasGroup selfGroup;
        private Coroutine introRoutine;

        protected PauseRoot Pause => Navigator as PauseRoot;

        protected override bool HandleEscape => false;

        public override void OnShow()
        {
            base.OnShow();
            PlayIntro();
        }

        public override void OnHide()
        {
            base.OnHide();
            StopIntro();
        }

        /// <summary>
        /// 注册一个入场元素：出现时从 <paramref name="offsetX"/> 处滑到原位并淡入。
        /// delay 小于 0 时按注册顺序自动错开 0.035s。
        /// 必须在元素摆好位置之后调用（会记录当前 anchoredPosition 作为终点）。
        /// </summary>
        protected void AddIntroItem(RectTransform rect, float offsetX = 0f, float delay = -1f)
        {
            if (rect == null) return;
            if (delay < 0f) delay = introItems.Count * 0.035f;

            CanvasGroup group = rect.GetComponent<CanvasGroup>();
            if (group == null) group = rect.gameObject.AddComponent<CanvasGroup>();

            introItems.Add(new IntroItem
            {
                Rect = rect,
                Group = group,
                BasePosition = rect.anchoredPosition,
                OffsetX = offsetX,
                Delay = delay,
            });
        }

        /// <summary>标题 + 右上角英文小标 + 可选副标题 + 一条分隔线。</summary>
        protected void BuildHeader(string title, string kicker, string subtitle = null)
        {
            TextMeshProUGUI heading = PauseUi.Text(
                Area, "Title", title, PauseTheme.HeadingSize, PauseTheme.TextPrimary,
                TextAlignmentOptions.TopLeft, FontStyles.Bold);
            heading.characterSpacing = 6f;
            HudUi.Place(heading.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -2f), new Vector2(520f, 40f));

            TextMeshProUGUI kickerLabel = PauseUi.Text(
                Area, "Kicker", kicker, PauseTheme.TinySize, PauseTheme.TextFaint,
                TextAlignmentOptions.TopRight);
            kickerLabel.characterSpacing = 4f;
            HudUi.Place(kickerLabel.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -8f), new Vector2(560f, 22f));

            if (!string.IsNullOrEmpty(subtitle))
            {
                TextMeshProUGUI sub = PauseUi.Text(
                    Area, "Subtitle", subtitle, PauseTheme.SmallSize, PauseTheme.TextDim,
                    TextAlignmentOptions.TopLeft);
                sub.characterSpacing = 1.5f;
                HudUi.Place(sub.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(2f, -44f), new Vector2(ContentWidth, 22f));
            }

            Image rule = HudUi.CreateImage(Area, "Rule", HudArt.White, new Color(1f, 1f, 1f, 0.16f));
            HudUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -72f), new Vector2(ContentWidth, 2f));
        }

        /// <summary>底部「ESC 返回」提示，统一贴在内容区左下角。</summary>
        protected void BuildBackHint(string text = "ESC  返回")
        {
            TextMeshProUGUI hint = PauseUi.KeyHint(Area, "BackHint", text);
            HudUi.Place(hint.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(2f, 0f), new Vector2(520f, 20f));
        }

        protected override void MoveFocus(int delta)
        {
            base.MoveFocus(delta);
            Pause?.PlayHover();
        }

        // ───────────────────────── 入场动效 ─────────────────────────

        private void PlayIntro()
        {
            if (selfGroup == null)
            {
                selfGroup = GetComponent<CanvasGroup>();
                if (selfGroup == null) selfGroup = gameObject.AddComponent<CanvasGroup>();
            }

            StopIntro();

            if (introItems.Count == 0)
            {
                selfGroup.alpha = 0f;
            }
            else
            {
                selfGroup.alpha = 1f;
                for (int i = 0; i < introItems.Count; i++)
                {
                    IntroItem item = introItems[i];
                    item.Group.alpha = 0f;
                    item.Rect.anchoredPosition = item.BasePosition + new Vector2(item.OffsetX, 0f);
                }
            }

            introRoutine = StartCoroutine(IntroRoutine());
        }

        private IEnumerator IntroRoutine()
        {
            const float duration = 0.18f;
            float total = 0.14f;
            for (int i = 0; i < introItems.Count; i++)
                total = Mathf.Max(total, introItems[i].Delay + duration);

            float elapsed = 0f;
            while (elapsed < total)
            {
                elapsed += Time.unscaledDeltaTime;

                if (introItems.Count == 0)
                {
                    if (selfGroup != null) selfGroup.alpha = Mathf.Clamp01(elapsed / 0.14f);
                }
                else
                {
                    for (int i = 0; i < introItems.Count; i++)
                    {
                        IntroItem item = introItems[i];
                        float t = Mathf.Clamp01((elapsed - item.Delay) / duration);
                        float eased = EaseOut(t);
                        item.Group.alpha = eased;
                        item.Rect.anchoredPosition = item.BasePosition + new Vector2(item.OffsetX * (1f - eased), 0f);
                    }
                }

                yield return null;
            }

            FinishIntro();
            introRoutine = null;
        }

        private void StopIntro()
        {
            if (introRoutine != null)
            {
                StopCoroutine(introRoutine);
                introRoutine = null;
            }

            FinishIntro();
        }

        private void FinishIntro()
        {
            for (int i = 0; i < introItems.Count; i++)
            {
                IntroItem item = introItems[i];
                item.Group.alpha = 1f;
                item.Rect.anchoredPosition = item.BasePosition;
            }

            if (selfGroup != null) selfGroup.alpha = 1f;
        }

        private static float EaseOut(float t)
        {
            float inverse = 1f - Mathf.Clamp01(t);
            return 1f - inverse * inverse * inverse;
        }
    }
}
