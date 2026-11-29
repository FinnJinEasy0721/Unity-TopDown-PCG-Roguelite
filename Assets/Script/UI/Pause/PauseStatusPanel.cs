using System.Collections;
using TopDown.UI.Hud;
using TopDown.Weapon;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TopDown.UI.Pause
{
    /// <summary>
    /// 战况简报：左侧六格行动数据（击杀、命中率、存活、弹匣、时段、天气），
    /// 右侧用与 HUD 武器槽相同的正交相机渲染一张武器缩略图。
    /// 存活时间取 Time.time，暂停（timeScale=0）时不会继续走。
    /// </summary>
    public sealed class PauseStatusPanel : PausePanelBase
    {
        private const float CellWidth = 248f;
        private const float CellHeight = 108f;
        private const float CellGap = 12f;
        private const float WeaponCardX = 524f;
        private const float WeaponCardWidth = 588f;

        private TextMeshProUGUI killsValue;
        private TextMeshProUGUI accuracyValue;
        private TextMeshProUGUI survivedValue;
        private TextMeshProUGUI ammoValue;
        private TextMeshProUGUI timeValue;
        private TextMeshProUGUI weatherValue;

        private RawImage preview;
        private TextMeshProUGUI weaponName;
        private TextMeshProUGUI weaponStats;
        private TextMeshProUGUI weaponHint;

        private WeaponThumbnailRenderer thumbnails;

        private Coroutine countRoutine;
        private int targetKills;
        private float targetAccuracy = -1f;
        private int targetSurvived;

        public override string PanelTitle => "战况简报";

        protected override void Build()
        {
            BuildHeader("SITUATION", "战况简报 // OPERATION RECORD", "本次行动统计");

            killsValue = AddCell("Kills", "击杀", "KILLS", 0f, -96f);
            accuracyValue = AddCell("Accuracy", "命中率", "ACCURACY", CellWidth + CellGap, -96f);
            survivedValue = AddCell("Survived", "存活时间", "SURVIVED", 0f, -96f - CellHeight - CellGap);
            ammoValue = AddCell("Ammo", "弹匣", "AMMO", CellWidth + CellGap, -96f - CellHeight - CellGap);
            timeValue = AddCell("Time", "时段", "TIME", 0f, -96f - (CellHeight + CellGap) * 2f);
            weatherValue = AddCell("Weather", "天气", "WEATHER", CellWidth + CellGap, -96f - (CellHeight + CellGap) * 2f);

            BuildWeaponCard();
            BuildBackHint("ESC  返回主暂停页");
        }

        public override void OnShow()
        {
            base.OnShow();
            Refresh();
        }

        private TextMeshProUGUI AddCell(string name, string label, string kicker, float x, float y)
        {
            RectTransform card = PauseUi.Card(
                Area, "Cell_" + name,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(x, y), new Vector2(CellWidth, CellHeight),
                PauseTheme.CardFillSoft, PauseTheme.Border);

            TextMeshProUGUI kickerLabel = PauseUi.Text(
                card, "Kicker", kicker, PauseTheme.TinySize, PauseTheme.TextFaint,
                TextAlignmentOptions.TopRight);
            kickerLabel.characterSpacing = 3f;
            HudUi.Place(kickerLabel.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-14f, -14f), new Vector2(110f, 18f));

            TextMeshProUGUI labelText = PauseUi.Text(
                card, "Label", label, PauseTheme.SmallSize, PauseTheme.TextDim,
                TextAlignmentOptions.TopLeft);
            labelText.characterSpacing = 2f;
            HudUi.Place(labelText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(16f, -14f), new Vector2(120f, 20f));

            TextMeshProUGUI valueText = PauseUi.Text(
                card, "Value", "—", 34f, PauseTheme.TextPrimary, TextAlignmentOptions.BottomLeft);
            HudUi.Place(valueText.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(16f, 12f), new Vector2(CellWidth - 32f, 44f));

            return valueText;
        }

        private void BuildWeaponCard()
        {
            RectTransform card = PauseUi.Card(
                Area, "WeaponCard",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(WeaponCardX, -96f), new Vector2(WeaponCardWidth, 420f),
                PauseTheme.CardFill, PauseTheme.Border);

            RectTransform stage = HudUi.CreateRect(card, "PreviewStage");
            HudUi.Place(stage, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -18f), new Vector2(WeaponCardWidth - 36f, 200f));

            Image stageFill = HudUi.CreateImage(stage, "StageFill", HudArt.White, new Color(0.085f, 0.095f, 0.104f, 1f));
            HudUi.Stretch((RectTransform)stageFill.transform);

            preview = HudUi.CreateRawImage(stage, "Preview", null, Color.white);
            HudUi.Stretch((RectTransform)preview.transform);

            // 展台四角括号，与 HUD 一致
            AddBracket(stage, "TL", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(8f, -8f), new Vector2(1f, -1f));
            AddBracket(stage, "TR", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-8f, -8f), new Vector2(-1f, -1f));
            AddBracket(stage, "BL", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(8f, 8f), new Vector2(1f, 1f));
            AddBracket(stage, "BR", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-8f, 8f), new Vector2(-1f, 1f));

            weaponName = PauseUi.Text(
                card, "WeaponName", "—", 30f, PauseTheme.TextPrimary,
                TextAlignmentOptions.TopLeft, FontStyles.Bold);
            weaponName.characterSpacing = 2f;
            HudUi.Place(weaponName.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(20f, -232f), new Vector2(WeaponCardWidth - 40f, 38f));

            Image rule = HudUi.CreateImage(card, "Rule", HudArt.White, new Color(1f, 1f, 1f, 0.12f));
            HudUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(20f, -278f), new Vector2(WeaponCardWidth - 40f, 1f));

            weaponStats = PauseUi.Text(
                card, "WeaponStats", "—", PauseTheme.SmallSize, PauseTheme.TextDim,
                TextAlignmentOptions.TopLeft);
            weaponStats.characterSpacing = 1.5f;
            HudUi.Place(weaponStats.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(20f, -292f), new Vector2(WeaponCardWidth - 40f, 22f));

            weaponHint = PauseUi.Text(
                card, "WeaponHint", "", PauseTheme.TinySize, PauseTheme.TextFaint,
                TextAlignmentOptions.TopLeft);
            weaponHint.characterSpacing = 1f;
            HudUi.Place(weaponHint.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(20f, -320f), new Vector2(WeaponCardWidth - 40f, 22f));
        }

        private static void AddBracket(RectTransform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 scale)
        {
            Image image = HudUi.CreateImage(parent, "Bracket" + name, HudArt.Bracket, new Color(0.86f, 0.89f, 0.85f, 0.35f));
            HudUi.Place((RectTransform)image.transform, anchor, pivot, position, new Vector2(34f, 34f));
            image.rectTransform.localScale = new Vector3(scale.x, scale.y, 1f);
        }

        private void Refresh()
        {
            PauseModel model = Pause?.Model;
            if (model == null) return;

            // 统计类数值走一次 0.4s 的数字滚动，弹匣/时段/天气直接显示
            targetKills = model.Kills;
            targetAccuracy = model.Shots > 0 ? model.Accuracy : -1f;
            targetSurvived = Mathf.FloorToInt(model.SurvivedSeconds);
            StartCountUp();

            if (ammoValue != null) ammoValue.text = model.AmmoText;
            if (timeValue != null) timeValue.text = model.TimeOfDayText;
            if (weatherValue != null) weatherValue.text = model.WeatherText;

            WeaponDefinition weapon = model.Weapon;
            if (weaponName != null) weaponName.text = weapon != null ? weapon.DisplayName : "空手";
            if (weaponStats != null)
            {
                weaponStats.text = weapon != null
                    ? $"{CategoryText(weapon.Category)}  ·  伤害 {weapon.Combat.Damage:0}  ·  射速 {weapon.Combat.RoundsPerMinute:0} RPM"
                    : "未持有武器";
            }
            if (weaponHint != null)
            {
                weaponHint.text = weapon != null
                    ? $"弹匣 {weapon.Combat.MagazineSize} 发  ·  {FireModeText(weapon.Combat.FireMode)}"
                    : "按数字键 1-5 在行动中切换装备";
            }

            RefreshPreview(weapon);
        }

        private void StartCountUp()
        {
            if (countRoutine != null) StopCoroutine(countRoutine);
            countRoutine = StartCoroutine(CountUp());
        }

        /// <summary>击杀 / 命中率 / 存活时间从 0 滚到目标值，0.4s，unscaled。</summary>
        private IEnumerator CountUp()
        {
            const float duration = 0.4f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float inverse = 1f - Mathf.Clamp01(elapsed / duration);
                float eased = 1f - inverse * inverse * inverse;

                if (killsValue != null) killsValue.text = Mathf.RoundToInt(targetKills * eased).ToString();
                if (accuracyValue != null)
                    accuracyValue.text = targetAccuracy < 0f ? "—" : Mathf.RoundToInt(targetAccuracy * 100f * eased) + "%";
                if (survivedValue != null)
                    survivedValue.text = PauseModel.FormatDuration(Mathf.FloorToInt(targetSurvived * eased));

                yield return null;
            }

            if (killsValue != null) killsValue.text = targetKills.ToString();
            if (accuracyValue != null)
                accuracyValue.text = targetAccuracy < 0f ? "—" : Mathf.RoundToInt(targetAccuracy * 100f) + "%";
            if (survivedValue != null) survivedValue.text = PauseModel.FormatDuration(targetSurvived);

            countRoutine = null;
        }

        private void RefreshPreview(WeaponDefinition weapon)        {
            if (preview == null) return;

            if (weapon == null)
            {
                preview.texture = null;
                return;
            }

            if (thumbnails == null) thumbnails = new WeaponThumbnailRenderer();
            preview.texture = thumbnails.GetIcon(weapon);
        }

        private static string CategoryText(WeaponCategory category)
        {
            switch (category)
            {
                case WeaponCategory.Pistol: return "手枪";
                case WeaponCategory.Heavy: return "重火力";
                default: return "长枪";
            }
        }

        private static string FireModeText(WeaponFireMode mode)
        {
            switch (mode)
            {
                case WeaponFireMode.Single: return "单发";
                case WeaponFireMode.SemiAuto: return "半自动";
                default: return "全自动";
            }
        }

        protected override void OnDestroy()
        {
            thumbnails?.Dispose();
            thumbnails = null;
            base.OnDestroy();
        }
    }
}
