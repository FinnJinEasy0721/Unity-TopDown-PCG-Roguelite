using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UImage = UnityEngine.UI.Image;

namespace TopDown.UI.Hud
{
    /// <summary>
    /// 左下角生命面板：大号数值 + 分段血条 + 低血脉冲 + 受伤闪红。
    /// 只读取 <see cref="HudModel"/> 的血量属性与事件。
    /// </summary>
    public sealed class HealthHudWidget : HudWidget
    {
        private const int SegmentCount = 24;
        private const float PanelWidth = 360f;
        private const float PanelHeight = 112f;
        private const float BarInset = 16f;
        private const float BarHeight = 12f;
        private const float BarGap = 3f;

        private CanvasGroup group;
        private UImage panelFill;
        private UImage panelBorder;
        private UImage accentLine;
        private TMP_Text label;
        private TMP_Text statusLabel;
        private TMP_Text valueText;
        private UImage[] tracks;
        private UImage[] fills;
        private float segmentWidth;

        private float damageFlash;
        private float pulseTime;
        private float healthNormalized = 1f;

        protected override void Build(RectTransform parent)
        {
            RectTransform root = HudUi.CreateRect(parent, "HealthPanel");
            HudUi.Place(root, Vector2.zero, Vector2.zero, Vector2.zero,
                new Vector2(HudTheme.CornerMargin, HudTheme.CornerMargin), new Vector2(PanelWidth, PanelHeight));

            group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            panelFill = HudUi.CreatePanel(root, "Panel", HudTheme.PanelFill, HudTheme.PanelBorder, out panelBorder);
            panelFill.raycastTarget = false;

            accentLine = HudUi.CreateImage(root, "AccentLine", HudArt.White, HudTheme.Accent);
            HudUi.Place((RectTransform)accentLine.transform,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(112f, 3f));

            label = HudUi.CreateText(root, "Label", Ctx.Font, "生命体征", HudTheme.LabelSize,
                HudTheme.TextDim, TextAlignmentOptions.MidlineLeft);
            label.characterSpacing = 3f;
            HudUi.Place((RectTransform)label.transform,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(BarInset, -12f), new Vector2(180f, 16f));

            statusLabel = HudUi.CreateText(root, "Status", Ctx.Font, "正常", HudTheme.LabelSize,
                HudTheme.TextDim, TextAlignmentOptions.MidlineRight);
            statusLabel.characterSpacing = 2f;
            HudUi.Place((RectTransform)statusLabel.transform,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-BarInset, -12f), new Vector2(160f, 16f));

            valueText = HudUi.CreateText(root, "Value", Ctx.Font, "100", HudTheme.ValueSize,
                HudTheme.TextPrimary, TextAlignmentOptions.BottomLeft);
            HudUi.Place((RectTransform)valueText.transform,
                Vector2.zero, Vector2.zero, Vector2.zero,
                new Vector2(BarInset - 2f, 26f), new Vector2(PanelWidth - BarInset * 2f, 56f));

            BuildBar(root);
        }

        private void BuildBar(RectTransform root)
        {
            int count = SegmentCount;
            segmentWidth = (PanelWidth - BarInset * 2f - BarGap * (count - 1)) / count;

            var barRoot = HudUi.CreateRect(root, "Bar");
            HudUi.Place(barRoot, Vector2.zero, Vector2.zero, Vector2.zero,
                new Vector2(BarInset, 14f), new Vector2(PanelWidth - BarInset * 2f, BarHeight));

            tracks = new UImage[count];
            fills = new UImage[count];

            for (int i = 0; i < count; i++)
            {
                float x = i * (segmentWidth + BarGap);

                tracks[i] = HudUi.CreateImage(barRoot, $"Track{i}", HudArt.White, HudTheme.Track);
                HudUi.Place((RectTransform)tracks[i].transform,
                    Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(x, 0f), new Vector2(segmentWidth, BarHeight));

                fills[i] = HudUi.CreateImage(barRoot, $"Fill{i}", HudArt.White, HudTheme.HealthHigh);
                HudUi.Place((RectTransform)fills[i].transform,
                    Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(x, 0f), new Vector2(segmentWidth, BarHeight));
                fills[i].gameObject.SetActive(false);
            }
        }

        protected override void Bind()
        {
            Ctx.Model.HealthChanged += RefreshAll;
            Ctx.Model.StatusChanged += HandleStatusChanged;
            Ctx.Model.Damaged += HandleDamaged;
        }

        public override void Dispose()
        {
            Ctx.Model.HealthChanged -= RefreshAll;
            Ctx.Model.StatusChanged -= HandleStatusChanged;
            Ctx.Model.Damaged -= HandleDamaged;
        }

        private void HandleStatusChanged() => RefreshText();

        private void HandleDamaged(TopDown.Core.DamageInfo info)
        {
            damageFlash = 1f;
        }

        protected override void RefreshAll()
        {
            healthNormalized = Mathf.Clamp01(Ctx.Model.HealthNormalized);
            RefreshText();
            RefreshBar();
        }

        private void RefreshText()
        {
            if (valueText == null) return;

            bool dead = Ctx.Model.IsDead;
            int current = Mathf.CeilToInt(Ctx.Model.HealthCurrent);
            int max = Mathf.RoundToInt(Ctx.Model.HealthMax);

            string dim = ColorUtility.ToHtmlStringRGB(HudTheme.TextDim);
            valueText.text = dead
                ? "0" + $"<size=17><color=#{dim}>  / {max}</color></size>"
                : $"{current}<size=17><color=#{dim}>  / {max}</color></size>";

            Color valueColor = dead ? HudTheme.Accent : HudTheme.TextPrimary;
            valueText.color = valueColor;

            string status;
            Color statusColor;
            if (dead)
            {
                status = "已阵亡";
                statusColor = HudTheme.Accent;
            }
            else if (healthNormalized <= 0.3f)
            {
                status = "危急";
                statusColor = HudTheme.HealthLow;
            }
            else if (healthNormalized <= 0.6f)
            {
                status = "受伤";
                statusColor = HudTheme.HealthMid;
            }
            else
            {
                status = "正常";
                statusColor = HudTheme.TextDim;
            }

            statusLabel.text = status;
            statusLabel.color = statusColor;
        }

        private void RefreshBar()
        {
            if (fills == null) return;

            Color color = HudTheme.HealthColor(healthNormalized);
            float filled = healthNormalized * SegmentCount;

            for (int i = 0; i < fills.Length; i++)
            {
                float amount = Mathf.Clamp01(filled - i);
                bool visible = amount > 0.01f;
                fills[i].gameObject.SetActive(visible);
                if (!visible) continue;

                RectTransform rect = (RectTransform)fills[i].transform;
                rect.sizeDelta = new Vector2(Mathf.Max(1f, segmentWidth * amount), BarHeight);

                Color segmentColor = color;
                if (healthNormalized <= 0.3f && !Ctx.Model.IsDead)
                {
                    float pulse = 0.68f + 0.32f * Mathf.Sin(pulseTime * 7.5f);
                    segmentColor.a = pulse;
                }

                fills[i].color = segmentColor;
            }
        }

        public override void Tick(float deltaTime)
        {
            pulseTime += deltaTime;

            if (healthNormalized <= 0.3f && !Ctx.Model.IsDead)
            {
                RefreshBar();
            }

            if (damageFlash > 0f)
            {
                damageFlash = Mathf.MoveTowards(damageFlash, 0f, deltaTime * 4.5f);
                float t = damageFlash * damageFlash;

                Color borderColor = Color.Lerp(HudTheme.PanelBorder, HudTheme.Accent, t);
                borderColor.a = Mathf.Lerp(HudTheme.PanelBorder.a, 0.95f, t);
                panelBorder.color = borderColor;

                Color accentColor = Color.Lerp(HudTheme.Accent, Color.white, t * 0.35f);
                accentLine.color = accentColor;

                group.alpha = Mathf.Lerp(1f, 0.82f, t);
            }
            else
            {
                panelBorder.color = HudTheme.PanelBorder;
                accentLine.color = HudTheme.Accent;
                group.alpha = 1f;
            }
        }
    }
}
