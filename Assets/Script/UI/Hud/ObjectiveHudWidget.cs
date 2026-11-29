using TopDown.Core;
using TopDown.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UImage = UnityEngine.UI.Image;

namespace TopDown.UI.Hud
{
    /// <summary>
    /// 屏幕正上方的模式目标条。
    /// 逃离：圈外显示到撤离点圆心的距离（救援信号距离），进圈后切回驻留秒数，底部始终是驻留进度；
    /// 无尽：显示波次与场上数量。
    /// 只有逃离/无尽模式在跑时才出现；自由模式下整个控件隐藏，不影响原有 HUD。
    /// </summary>
    public sealed class ObjectiveHudWidget : HudWidget
    {
        private const float PanelWidth = 460f;
        private const float PanelHeight = 118f;
        private const float BarWidth = 392f;

        private RectTransform root;
        private TMP_Text kicker;
        private TMP_Text distanceLabel;
        private TMP_Text mainValue;
        private TMP_Text detail;
        private RectTransform barFill;
        private UImage barFillImage;

        private GameModeDirector director;
        private float barWidthCurrent = -1f;

        protected override void Build(RectTransform parent)
        {
            root = HudUi.CreateRect(parent, "ObjectivePanel");
            HudUi.Place(root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -20f), new Vector2(PanelWidth, PanelHeight));

            UImage border;
            HudUi.CreatePanel(root, "Panel", HudTheme.PanelFill, HudTheme.PanelBorder, out border);

            // 顶部警戒红短条：与暂停菜单/主菜单同一套语言
            UImage accent = HudUi.CreateImage(root, "Accent", HudArt.White, HudTheme.Accent);
            HudUi.Place((RectTransform)accent.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -1f), new Vector2(96f, 2f));

            kicker = HudUi.CreateText(root, "Kicker", Ctx.Font, "逃离", 12f,
                HudTheme.TextDim, TextAlignmentOptions.Top);
            ((TextMeshProUGUI)kicker).characterSpacing = 4f;
            HudUi.Place((RectTransform)kicker.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -12f), new Vector2(PanelWidth - 24f, 14f));

            // 「救援信号距离你」这类说明：小字单独一行，让下面的大数字更跳
            distanceLabel = HudUi.CreateText(root, "DistanceLabel", Ctx.Font, "救援信号距离你", 14f,
                HudTheme.TextDim, TextAlignmentOptions.Top);
            ((TextMeshProUGUI)distanceLabel).characterSpacing = 3f;
            HudUi.Place((RectTransform)distanceLabel.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -28f), new Vector2(PanelWidth - 24f, 16f));

            mainValue = HudUi.CreateText(root, "Main", Ctx.Font, "0.0 米", 40f,
                HudTheme.TextPrimary, TextAlignmentOptions.Top);
            HudUi.Place((RectTransform)mainValue.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -44f), new Vector2(PanelWidth - 24f, 46f));

            detail = HudUi.CreateText(root, "Detail", Ctx.Font, "", HudTheme.SmallSize,
                HudTheme.TextDim, TextAlignmentOptions.Top);
            ((TextMeshProUGUI)detail).characterSpacing = 2f;
            HudUi.Place((RectTransform)detail.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -92f), new Vector2(PanelWidth - 24f, 16f));

            UImage track = HudUi.CreateImage(root, "BarTrack", HudArt.White, HudTheme.Track);
            HudUi.Place((RectTransform)track.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 10f), new Vector2(BarWidth, 3f));

            barFillImage = HudUi.CreateImage(root, "BarFill", HudArt.White, HudTheme.Accent);
            barFill = (RectTransform)barFillImage.transform;
            HudUi.Place(barFill, new Vector2(0.5f, 0f), new Vector2(0f, 0f),
                new Vector2(-BarWidth * 0.5f, 10f), new Vector2(0f, 3f));

            root.gameObject.SetActive(false);
        }

        public override void Tick(float deltaTime)
        {
            if (director == null)
            {
                director = Object.FindObjectOfType<GameModeDirector>();
            }

            if (director == null || !director.IsRunning)
            {
                if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
                return;
            }

            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);

            if (director.Mode == GameMode.Escape) TickEscape();
            else TickEndless();
        }

        private void TickEscape()
        {
            EvacuationZone zone = director.Zone;
            bool inside = director.PlayerInZone;

            // 逃离用「小标 + 大数字」两行版式
            ApplyLayout(true);
            kicker.text = "逃离 // 救援信号";

            if (inside)
            {
                // 进圈后不再需要找路，切回驻留秒数（进度条同步显示驻留进度）
                distanceLabel.text = "撤离驻留";
                mainValue.text = $"{director.EscapeSeconds:0.0} / {director.EscapeGoal:0}s";
                mainValue.color = HudTheme.Hazard;
                detail.text = "撤离中，保持在范围内";
            }
            else
            {
                distanceLabel.text = "救援信号距离你";
                mainValue.text = $"{director.DistanceToZoneCenter:0.0} 米";
                mainValue.color = HudTheme.TextPrimary;
                detail.text = "持有救援信号";
            }

            SetBar(zone != null ? zone.Progress01 : 0f, inside ? HudTheme.Hazard : HudTheme.Accent);
        }

        private void TickEndless()
        {
            // 无尽维持原来的单行大字版式
            ApplyLayout(false);
            kicker.text = "无尽模式 // 波次生存";
            mainValue.text = $"第 {director.WaveIndex:00} 波";
            mainValue.color = HudTheme.TextPrimary;

            int remaining = director.WaveRemaining;
            if (remaining > 0)
            {
                detail.text = $"存活 {director.AliveCount:00} · 待出场 {Mathf.Max(0, remaining - director.AliveCount):00} · 击杀 {director.Kills:00}";
            }
            else
            {
                detail.text = $"下一波 {director.SecondsUntilNextWave:0.0}s · 击杀 {director.Kills:00}";
            }

            float total = Mathf.Max(1f, director.WaveTotal);
            float progress = Mathf.Clamp01(1f - remaining / total);
            SetBar(progress, HudTheme.Accent);
        }

        /// <summary>两种模式共用一块面板，但版式不同：逃离有小标行，无尽没有。</summary>
        private void ApplyLayout(bool withLabel)
        {
            if (distanceLabel != null)
            {
                distanceLabel.gameObject.SetActive(withLabel);
            }

            float mainY = withLabel ? -44f : -30f;
            float detailY = withLabel ? -92f : -70f;

            if (mainValue != null)
            {
                mainValue.fontSize = withLabel ? 40f : 30f;
                var rect = (RectTransform)mainValue.transform;
                rect.anchoredPosition = new Vector2(0f, mainY);
            }

            if (detail != null)
            {
                var rect = (RectTransform)detail.transform;
                rect.anchoredPosition = new Vector2(0f, detailY);
            }
        }

        private void SetBar(float value01, Color color)
        {
            float width = Mathf.Clamp01(value01) * BarWidth;
            if (!Mathf.Approximately(width, barWidthCurrent))
            {
                barWidthCurrent = width;
                barFill.sizeDelta = new Vector2(width, 3f);
            }

            barFillImage.color = color;
        }
    }
}
