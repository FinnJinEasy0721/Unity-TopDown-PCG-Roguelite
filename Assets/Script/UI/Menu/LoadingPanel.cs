using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TopDown.UI
{
    /// <summary>
    /// 面板三：加载界面。进度条绑定真正的 <see cref="AsyncOperation"/>，
    /// 提示语来自 JSON，首次随机，A/D 切换上一条/下一条。
    /// </summary>
    public sealed class LoadingPanel : MenuPanelBase
    {
        private const float HoldSeconds = 1.2f;

        [Serializable]
        private sealed class TipPayload
        {
            public string[] tips;
        }

        private static readonly string[] FallbackTips =
        {
            "右键瞄准，1-5 切换列装武器。",
            "打空弹匣后再次扣扳机会自动换弹，R 键可以提前换弹。",
            "靠近固定机枪按 E 上枪，再按 E 离开。",
            "开镜会拉远视野，同时子弹可以穿透多个目标。",
            "夜间丧尸的眼睛会发光，那是它们唯一暴露位置的地方。"
        };

        private string[] tips = FallbackTips;
        private int tipIndex;
        private float tipFade;

        private RectTransform progressFill;
        private TextMeshProUGUI percentText;
        private TextMeshProUGUI tipText;
        private TextMeshProUGUI tipCounter;
        private CanvasGroup tipGroup;
        private float progressWidth = 660f;

        private Coroutine loadRoutine;

        public override string PanelTitle => "加载";

        /// <summary>加载过程中不允许 ESC 返回，避免把正在激活的场景留在半路。</summary>
        public override bool CanGoBack => false;

        protected override void Build()
        {
            RectTransform card = MenuUi.SectionCard(
                Area, "LoadingCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 24f), new Vector2(780f, 476f), 200f);

            TextMeshProUGUI title = MenuUi.Text(
                card, "Title", "正在装填行动档案", 36f, MenuTheme.InkStrong, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            title.characterSpacing = 6f;
            MenuUi.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(46f, -38f), new Vector2(560f, 44f));

            TextMeshProUGUI kicker = MenuUi.Text(
                card, "Kicker", "LOADING // SECTOR-07 · 城区商业带", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.TopLeft);
            kicker.characterSpacing = 5f;
            MenuUi.Place(kicker.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -84f), new Vector2(560f, 20f));

            Image track = MenuUi.Image(card, "Track", null, MenuUi.WithAlpha(MenuTheme.Ink, 0.16f));
            MenuUi.Place(track.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(46f, -150f), new Vector2(progressWidth, 8f));

            Image fill = MenuUi.Image(card, "Fill", null, MenuUi.WithAlpha(MenuTheme.StampRed, 0.82f));
            MenuUi.Place(fill.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(46f, -150f), new Vector2(0f, 8f));
            progressFill = fill.rectTransform;

            percentText = MenuUi.Text(
                card, "Percent", "0%", MenuTheme.BodySize, MenuTheme.InkSoft, TextAlignmentOptions.MidlineRight);
            percentText.characterSpacing = 2f;
            MenuUi.Place(percentText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-46f, -122f), new Vector2(140f, 26f));

            TextMeshProUGUI progressLabel = MenuUi.Text(
                card, "ProgressLabel", "读取中", MenuTheme.TinySize, MenuTheme.InkFaint, TextAlignmentOptions.MidlineLeft);
            progressLabel.characterSpacing = 4f;
            MenuUi.Place(progressLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(46f, -122f), new Vector2(200f, 24f));

            Image rule = MenuUi.Image(card, "Rule", MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.34f));
            MenuUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(46f, -196f), new Vector2(progressWidth + 26f, 7f));

            tipCounter = MenuUi.Text(
                card, "TipCounter", "提示 01 / 01", MenuTheme.TinySize, MenuTheme.InkFaint, TextAlignmentOptions.TopLeft);
            tipCounter.characterSpacing = 5f;
            MenuUi.Place(tipCounter.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -216f), new Vector2(360f, 22f));

            tipText = MenuUi.Text(
                card, "TipText", "", 21f, MenuTheme.InkSoft, TextAlignmentOptions.TopLeft);
            tipText.lineSpacing = 9f;
            tipText.characterSpacing = 1f;
            MenuUi.Place(tipText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -246f), new Vector2(progressWidth + 12f, 130f));

            tipGroup = tipText.gameObject.AddComponent<CanvasGroup>();
            tipGroup.alpha = 1f;

            TextMeshProUGUI hint = MenuUi.Text(
                card, "Hint", "A　上一条　　　D　下一条", MenuTheme.TinySize, MenuTheme.InkFaint, TextAlignmentOptions.BottomLeft);
            hint.characterSpacing = 4f;
            MenuUi.Place(hint.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(48f, 28f), new Vector2(420f, 22f));

            TextMeshProUGUI stamp = MenuUi.Text(
                card, "Stamp", "TOP SECRET", MenuTheme.TinySize, MenuUi.WithAlpha(MenuTheme.StampRed, 0.45f), TextAlignmentOptions.BottomRight);
            stamp.characterSpacing = 6f;
            MenuUi.Place(stamp.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-46f, 28f), new Vector2(280f, 22f));
        }

        public override void OnShow()
        {
            ClearRows();
            LoadTips();
            tipIndex = tips.Length > 0 ? UnityEngine.Random.Range(0, tips.Length) : -1;
            RefreshTip();
            SetProgress(0f);

            if (loadRoutine == null) loadRoutine = StartCoroutine(LoadRoutine());
        }

        private void LoadTips()
        {
            TextAsset asset = Root != null ? Root.LoadingTips : null;
            if (asset == null || string.IsNullOrEmpty(asset.text))
            {
                tips = FallbackTips;
                return;
            }

            try
            {
                TipPayload payload = JsonUtility.FromJson<TipPayload>(asset.text);
                if (payload != null && payload.tips != null && payload.tips.Length > 0)
                {
                    tips = payload.tips;
                    return;
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[{nameof(LoadingPanel)}] 提示语 JSON 解析失败，改用内置提示：{exception.Message}", this);
            }

            tips = FallbackTips;
        }

        private void RefreshTip()
        {
            if (tips == null || tips.Length == 0) return;
            tipIndex = ((tipIndex % tips.Length) + tips.Length) % tips.Length;

            if (tipText != null) tipText.text = tips[tipIndex];
            if (tipCounter != null) tipCounter.text = $"提示　{tipIndex + 1:00} / {tips.Length:00}";
            tipFade = 0f;
        }

        private void StepTip(int direction)
        {
            if (tips == null || tips.Length <= 1) return;
            tipIndex += direction;
            RefreshTip();
        }

        private void SetProgress(float value)
        {
            float t = Mathf.Clamp01(value);
            if (progressFill != null) progressFill.sizeDelta = new Vector2(progressWidth * t, 8f);
            if (percentText != null) percentText.text = Mathf.RoundToInt(t * 100f) + "%";
        }

        private IEnumerator LoadRoutine()
        {
            string sceneName = Root != null ? Root.GameplaySceneName : string.Empty;
            if (string.IsNullOrEmpty(sceneName))
            {
                Debug.LogError($"[{nameof(LoadingPanel)}] 未配置要加载的场景名。", this);
                loadRoutine = null;
                yield break;
            }

            AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName);
            if (operation == null)
            {
                Debug.LogError($"[{nameof(LoadingPanel)}] 场景 \"{sceneName}\" 不在 Build Settings 里，无法加载。", this);
                loadRoutine = null;
                yield break;
            }

            // 先不激活，等进度条与提示都到位
            operation.allowSceneActivation = false;

            while (operation.progress < 0.9f)
            {
                SetProgress(Mathf.Clamp01(operation.progress / 0.9f) * 0.9f);
                yield return null;
            }

            float elapsed = 0f;
            while (elapsed < HoldSeconds)
            {
                elapsed += Time.unscaledDeltaTime;
                SetProgress(Mathf.Lerp(0.9f, 1f, Mathf.Clamp01(elapsed / HoldSeconds)));
                yield return null;
            }

            SetProgress(1f);
            operation.allowSceneActivation = true;
        }

        protected override void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.aKey.wasPressedThisFrame || keyboard.leftArrowKey.wasPressedThisFrame) StepTip(-1);
                else if (keyboard.dKey.wasPressedThisFrame || keyboard.rightArrowKey.wasPressedThisFrame) StepTip(1);
            }

            if (tipGroup != null)
            {
                tipFade = Mathf.MoveTowards(tipFade, 1f, Time.unscaledDeltaTime * 5.5f);
                tipGroup.alpha = Mathf.Lerp(0.15f, 1f, tipFade);
            }
        }
    }
}
