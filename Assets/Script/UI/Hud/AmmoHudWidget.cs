using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UImage = UnityEngine.UI.Image;

namespace TopDown.UI.Hud
{
    /// <summary>
    /// 右下角弹药面板：弹匣余量 / 容量、余弹刻度、换弹进度与有限备弹。
    /// 弹匣与备弹都打空时显示「弹药耗尽」；空手时整块淡出。
    /// </summary>
    public sealed class AmmoHudWidget : HudWidget
    {
        private const int TickCount = 24;
        private const float PanelWidth = 330f;
        private const float PanelHeight = 112f;
        private const float Inset = 18f;
        private const float TickHeight = 8f;
        private const float TickWidth = 5f;

        private CanvasGroup group;
        private UImage panelBorder;
        private UImage accentLine;
        private TMP_Text label;
        private TMP_Text valueText;
        private UImage[] ticks;
        private float tickGap;
        private float visibleTarget;
        private float pulseTime;

        protected override void Build(RectTransform parent)
        {
            RectTransform root = HudUi.CreateRect(parent, "AmmoPanel");
            HudUi.Place(root, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-HudTheme.CornerMargin, HudTheme.CornerMargin), new Vector2(PanelWidth, PanelHeight));

            group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            group.alpha = 0f;

            HudUi.CreatePanel(root, "Panel", HudTheme.PanelFill, HudTheme.PanelBorder, out panelBorder);

            accentLine = HudUi.CreateImage(root, "AccentLine", HudArt.White, HudTheme.Hazard);
            HudUi.Place((RectTransform)accentLine.transform,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(72f, 3f));

            label = HudUi.CreateText(root, "Label", Ctx.Font, "弹药", HudTheme.LabelSize,
                HudTheme.TextDim, TextAlignmentOptions.MidlineLeft);
            label.characterSpacing = 3f;
            HudUi.Place((RectTransform)label.transform,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(Inset, -12f), new Vector2(200f, 16f));

            valueText = HudUi.CreateText(root, "Value", Ctx.Font, "0", 46f,
                HudTheme.TextPrimary, TextAlignmentOptions.MidlineRight);
            HudUi.Place((RectTransform)valueText.transform,
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-Inset, 26f), new Vector2(PanelWidth - Inset * 2f, 54f));

            BuildTicks(root);
        }

        private void BuildTicks(RectTransform root)
        {
            float available = PanelWidth - Inset * 2f;
            tickGap = (available - TickWidth * TickCount) / (TickCount - 1);

            var tickRoot = HudUi.CreateRect(root, "Ticks");
            HudUi.Place(tickRoot, Vector2.zero, Vector2.zero, Vector2.zero,
                new Vector2(Inset, 14f), new Vector2(available, TickHeight));

            ticks = new UImage[TickCount];
            for (int i = 0; i < TickCount; i++)
            {
                ticks[i] = HudUi.CreateImage(tickRoot, $"Tick{i}", HudArt.White, HudTheme.Track);
                HudUi.Place((RectTransform)ticks[i].transform,
                    Vector2.zero, Vector2.zero, Vector2.zero,
                    new Vector2(i * (TickWidth + tickGap), 0f), new Vector2(TickWidth, TickHeight));
            }
        }

        protected override void Bind()
        {
            Ctx.Model.AmmoChanged += RefreshAll;
            Ctx.Model.StatusChanged += RefreshAll;
        }

        public override void Dispose()
        {
            Ctx.Model.AmmoChanged -= RefreshAll;
            Ctx.Model.StatusChanged -= RefreshAll;
        }

        protected override void RefreshAll()
        {
            if (valueText == null) return;

            bool armed = Ctx.Model.Armed || Ctx.Model.IsMounted;
            visibleTarget = armed ? 1f : 0f;

            int current = Mathf.Clamp(Ctx.Model.AmmoInMagazine, 0, Ctx.Model.MagazineSize);
            int size = Ctx.Model.MagazineSize;
            bool reloading = Ctx.Model.IsReloading;
            int reserve = Mathf.Max(0, Ctx.Model.ReserveAmmo);
            bool outOfAmmo = current <= 0 && reserve <= 0;

            // 显示口径：弹匣内子弹 / 全部备用弹药
            string dim = ColorUtility.ToHtmlStringRGB(HudTheme.TextDim);
            valueText.text = $"{current}<size=17><color=#{dim}>  / {reserve}</color></size>";

            float ratio = size > 0 ? current / (float)size : 0f;
            bool low = !reloading && ratio <= 0.25f;

            Color valueColor = HudTheme.TextPrimary;
            if (reloading) valueColor = HudTheme.TextDim;
            else if (low) valueColor = HudTheme.HealthLow;
            if (low) valueColor.a = 0.75f + 0.25f * Mathf.Sin(pulseTime * 8f);
            valueText.color = valueColor;

            label.text = outOfAmmo ? "弹药耗尽" : reloading ? "换弹中" : "弹药";
            label.color = outOfAmmo ? HudTheme.HealthLow
                : reloading ? HudTheme.Hazard
                : HudTheme.TextDim;

            RefreshTicks(ratio, reloading ? Ctx.Model.ReloadProgress : 0f, reloading, low);
        }

        private void RefreshTicks(float ratio, float reloadProgress, bool reloading, bool low)
        {
            if (ticks == null) return;

            float fill = reloading ? reloadProgress : ratio;
            float filled = Mathf.Clamp01(fill) * TickCount;
            Color fillColor = reloading ? HudTheme.Hazard : low ? HudTheme.HealthLow : HudTheme.Hazard;

            for (int i = 0; i < ticks.Length; i++)
            {
                float amount = Mathf.Clamp01(filled - i);
                if (amount <= 0.01f)
                {
                    ticks[i].color = HudTheme.Track;
                    ((RectTransform)ticks[i].transform).sizeDelta = new Vector2(TickWidth, TickHeight);
                    continue;
                }

                Color color = fillColor;
                color.a = Mathf.Lerp(0.45f, 1f, amount);
                ticks[i].color = color;
                ((RectTransform)ticks[i].transform).sizeDelta =
                    new Vector2(Mathf.Max(1f, TickWidth * amount), TickHeight);
            }
        }

        public override void Tick(float deltaTime)
        {
            pulseTime += deltaTime;
            group.alpha = Mathf.MoveTowards(group.alpha, visibleTarget, deltaTime * 6f);

            if (group.alpha <= 0.001f)
            {
                group.alpha = 0f;
                return;
            }

            if (Ctx.Model.IsReloading || (Ctx.Model.MagazineSize > 0 &&
                Ctx.Model.AmmoInMagazine <= Ctx.Model.MagazineSize * 0.25f))
            {
                RefreshAll();
            }
        }
    }
}
