using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UImage = UnityEngine.UI.Image;

namespace TopDown.UI.Hud
{
    /// <summary>
    /// 左上角作战状态：存活/上炮台/阵亡，以及死亡后的全屏红幕与重生倒计时。
    /// 死亡遮罩放在 OverlayLayer，盖住所有面板但不参与交互。
    /// </summary>
    public sealed class StatusHudWidget : HudWidget
    {
        private const float PanelWidth = 300f;
        private const float PanelHeight = 86f;
        private const float VeilAlpha = 0.72f;

        private UImage accentBar;
        private UImage indicator;
        private TMP_Text label;
        private TMP_Text stateText;
        private TMP_Text detailText;

        private UImage veil;
        private TMP_Text lostTitle;
        private TMP_Text lostTimer;

        private float currentVeil;
        private float blinkTime;

        protected override void Build(RectTransform parent)
        {
            RectTransform root = HudUi.CreateRect(parent, "StatusPanel");
            HudUi.Place(root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(HudTheme.CornerMargin, -HudTheme.CornerMargin), new Vector2(PanelWidth, PanelHeight));

            UImage border;
            HudUi.CreatePanel(root, "Panel", HudTheme.PanelFill, HudTheme.PanelBorder, out border);

            accentBar = HudUi.CreateImage(root, "AccentBar", HudArt.White, HudTheme.HealthHigh);
            HudUi.Place((RectTransform)accentBar.transform,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0f),
                new Vector2(0f, 0f), new Vector2(3f, 0f));

            indicator = HudUi.CreateImage(root, "Indicator", HudArt.White, HudTheme.HealthHigh);
            HudUi.Place((RectTransform)indicator.transform,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-16f, -14f), new Vector2(6f, 6f));

            label = HudUi.CreateText(root, "Label", Ctx.Font, "作战人员", HudTheme.LabelSize,
                HudTheme.TextDim, TextAlignmentOptions.MidlineLeft);
            label.characterSpacing = 3f;
            HudUi.Place((RectTransform)label.transform,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -12f), new Vector2(200f, 16f));

            stateText = HudUi.CreateText(root, "State", Ctx.Font, "行动中", 26f,
                HudTheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
            stateText.characterSpacing = 2f;
            HudUi.Place((RectTransform)stateText.transform,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(16f, -34f), new Vector2(240f, 32f));

            detailText = HudUi.CreateText(root, "Detail", Ctx.Font, "徒步", HudTheme.SmallSize,
                HudTheme.TextFaint, TextAlignmentOptions.MidlineLeft);
            detailText.characterSpacing = 2f;
            HudUi.Place((RectTransform)detailText.transform,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -62f), new Vector2(260f, 18f));

            BuildDeathOverlay(Ctx.OverlayLayer);
        }

        private void BuildDeathOverlay(RectTransform overlay)
        {
            veil = HudUi.CreateImage(overlay, "DeathVeil", HudArt.White, new Color(0.30f, 0.02f, 0.02f, 0f));
            HudUi.Stretch((RectTransform)veil.transform);

            lostTitle = HudUi.CreateText(overlay, "SignalLost", Ctx.Font, "信号中断", 42f,
                HudTheme.Accent, TextAlignmentOptions.Center);
            lostTitle.characterSpacing = 8f;
            HudUi.Place((RectTransform)lostTitle.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 26f), new Vector2(900f, 60f));

            lostTimer = HudUi.CreateText(overlay, "RespawnTimer", Ctx.Font, "4.0 秒后重生", 16f,
                HudTheme.TextDim, TextAlignmentOptions.Center);
            lostTimer.characterSpacing = 3f;
            HudUi.Place((RectTransform)lostTimer.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -28f), new Vector2(600f, 24f));

            ApplyVeil(0f);
        }

        protected override void Bind()
        {
            Ctx.Model.StatusChanged += RefreshAll;
        }

        public override void Dispose()
        {
            Ctx.Model.StatusChanged -= RefreshAll;
        }

        protected override void RefreshAll()
        {
            if (stateText == null) return;

            bool dead = Ctx.Model.IsDead;
            bool mounted = Ctx.Model.IsMounted;

            if (dead)
            {
                stateText.text = "阵亡";
                stateText.color = HudTheme.Accent;
                detailText.text = "信号中断";
                detailText.color = HudTheme.Accent;
                accentBar.color = HudTheme.Accent;
                indicator.color = HudTheme.Accent;
            }
            else if (mounted)
            {
                stateText.text = "操控机枪";
                stateText.color = HudTheme.Hazard;
                string name = Ctx.Model.ActiveMountedGun != null && Ctx.Model.ActiveMountedGun.Definition != null
                    ? Ctx.Model.ActiveMountedGun.Definition.DisplayName
                    : string.Empty;
                detailText.text = string.IsNullOrEmpty(name) ? "固定机枪" : name;
                detailText.color = HudTheme.TextDim;
                accentBar.color = HudTheme.Hazard;
                indicator.color = HudTheme.Hazard;
            }
            else
            {
                stateText.text = "行动中";
                stateText.color = HudTheme.TextPrimary;
                detailText.text = Ctx.Model.Armed ? "武器就绪" : "徒步";
                detailText.color = HudTheme.TextDim;
                accentBar.color = HudTheme.HealthHigh;
                indicator.color = HudTheme.HealthHigh;
            }
        }

        public override void Tick(float deltaTime)
        {
            blinkTime += deltaTime;

            bool dead = Ctx.Model.IsDead;
            float target = dead ? VeilAlpha : 0f;
            currentVeil = Mathf.MoveTowards(currentVeil, target, deltaTime * (dead ? 2.2f : 3.4f));
            ApplyVeil(currentVeil);

            if (dead)
            {
                float remaining = Ctx.Model.TimeUntilRespawn;
                lostTimer.text = Ctx.Model.RespawnDelay > 0f
                    ? $"{remaining:0.0} 秒后重生"
                    : "等待指令";
            }

            if (indicator != null)
            {
                Color color = indicator.color;
                color.a = 0.55f + 0.45f * Mathf.Sin(blinkTime * 4.5f);
                indicator.color = color;
            }
        }

        private void ApplyVeil(float amount)
        {
            float normalized = Mathf.Clamp01(amount / VeilAlpha);

            if (veil != null)
            {
                Color color = veil.color;
                color.a = amount;
                veil.color = color;
            }

            if (lostTitle != null)
            {
                Color color = lostTitle.color;
                color.a = normalized;
                lostTitle.color = color;
            }

            if (lostTimer != null)
            {
                Color color = lostTimer.color;
                color.a = normalized * 0.85f;
                lostTimer.color = color;
            }
        }
    }
}
