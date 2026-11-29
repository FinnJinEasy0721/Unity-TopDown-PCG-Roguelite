using TopDown.Core;
using TopDown.UI.Hud;
using TopDown.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TopDown.UI.Pause
{
    /// <summary>
    /// 暂停设置页：与主菜单共用同一套存档键（PlayerPrefs / GameplaySettings），
    /// 因此在这里改完立刻生效，回到主菜单看到的也是同一个值。
    /// 相机转速与反转开关都会即时反映到运行中的相机。
    /// 鼠标悬停与键盘移动走同一条路径（<see cref="Hover"/>），都会有音效与高亮反馈。
    /// </summary>
    public sealed class PauseOptionsPanel : PausePanelBase
    {
        private const float ColumnWidth = 520f;
        private const float LeftX = 0f;
        private const float RightX = 560f;

        private TopDownCameraFollow follow;

        public override string PanelTitle => "设置";

        protected override void Build()
        {
            BuildHeader("OPTIONS", "设置 // 即时生效", "所有改动立即写入本机存档");

            BuildAudioSection();
            BuildInputSection();
            BuildDisplaySection();
            BuildPresentationSection();

            BuildBackHint("ESC  返回主暂停页      W/S  选择      A/D  调整");
        }

        private void BuildAudioSection()
        {
            AddHeading("AUDIO", "音频", LeftX, -92f);

            PauseSliderRow master = null;
            master = PauseSliderRow.Create(
                Area, "MasterVolume", "主音量", ColumnWidth,
                0f, 1f, MenuOptions.MasterVolume,
                value => Mathf.RoundToInt(value * 100f) + "%",
                value => MenuOptions.MasterVolume = value,
                () => Hover(master));
            Place(master.Rect, LeftX, -124f, 54f);
            AddRow(master);

            PauseSliderRow music = null;
            music = PauseSliderRow.Create(
                Area, "MusicVolume", "音乐", ColumnWidth,
                0f, 1f, MenuOptions.MusicVolume,
                value => Mathf.RoundToInt(value * 100f) + "%",
                value => MenuOptions.MusicVolume = value,
                () => Hover(music));
            Place(music.Rect, LeftX, -182f, 54f);
            AddRow(music);

            PauseSliderRow sfx = null;
            sfx = PauseSliderRow.Create(
                Area, "SfxVolume", "音效", ColumnWidth,
                0f, 1f, MenuOptions.SfxVolume,
                value => Mathf.RoundToInt(value * 100f) + "%",
                value => MenuOptions.SfxVolume = value,
                () => Hover(sfx));
            Place(sfx.Rect, LeftX, -240f, 54f);
            AddRow(sfx);
        }

        private void BuildInputSection()
        {
            AddHeading("INPUT", "操作", LeftX, -312f);

            PauseSliderRow sensitivity = null;
            sensitivity = PauseSliderRow.Create(
                Area, "Sensitivity", "鼠标灵敏度", ColumnWidth,
                0.2f, 4f, MenuOptions.MouseSensitivity,
                value => value.ToString("0.00"),
                value => MenuOptions.MouseSensitivity = value,
                () => Hover(sensitivity));
            Place(sensitivity.Rect, LeftX, -344f, 54f);
            AddRow(sensitivity);

            PauseSliderRow yaw = null;
            yaw = PauseSliderRow.Create(
                Area, "CameraYaw", "相机转速", ColumnWidth,
                GameplaySettings.YawMin, GameplaySettings.YawMax, GameplaySettings.CameraYawSpeed,
                value => Mathf.RoundToInt(value) + "°/s",
                ApplyYawSpeed,
                () => Hover(yaw));
            Place(yaw.Rect, LeftX, -402f, 54f);
            AddRow(yaw);

            PauseToggleRow invertRotation = null;
            invertRotation = PauseToggleRow.Create(
                Area, "InvertCameraRotation", "反转镜头旋转", ColumnWidth,
                GameplaySettings.InvertCameraRotation,
                value => GameplaySettings.SetInvertCameraRotation(value),
                () => Hover(invertRotation));
            Place(invertRotation.Rect, LeftX, -462f, 42f);
            AddRow(invertRotation);
        }

        private void BuildDisplaySection()
        {
            AddHeading("DISPLAY", "显示", RightX, -92f);

            PauseToggleRow fullscreen = null;
            fullscreen = PauseToggleRow.Create(
                Area, "Fullscreen", "全屏显示", ColumnWidth,
                MenuOptions.Fullscreen,
                value => MenuOptions.Fullscreen = value,
                () => Hover(fullscreen));
            Place(fullscreen.Rect, RightX, -124f, 42f);
            AddRow(fullscreen);

            PauseCycleRow quality = null;
            quality = PauseCycleRow.Create(
                Area, "Quality", "画质档位", ColumnWidth,
                MenuOptions.QualityNames, MenuOptions.QualityLevel,
                value => MenuOptions.QualityLevel = value,
                () => Hover(quality));
            Place(quality.Rect, RightX, -174f, 42f);
            AddRow(quality);
        }

        private void BuildPresentationSection()
        {
            AddHeading("PRESENTATION", "表现", RightX, -246f);

            PauseToggleRow dismemberment = null;
            dismemberment = PauseToggleRow.Create(
                Area, "Dismemberment", "断肢效果", ColumnWidth,
                GameplaySettings.DismembermentEnabled,
                value => GameplaySettings.SetDismemberment(value),
                () => Hover(dismemberment));
            Place(dismemberment.Rect, RightX, -278f, 42f);
            AddRow(dismemberment);

            PauseCycleRow blood = null;
            blood = PauseCycleRow.Create(
                Area, "BloodLevel", "飙血程度", ColumnWidth,
                GameplaySettings.BloodLevelNames, GameplaySettings.BloodLevel,
                value => GameplaySettings.SetBloodLevel(value),
                () => Hover(blood));
            Place(blood.Rect, RightX, -328f, 42f);
            AddRow(blood);

            TextMeshProUGUI note = PauseUi.Text(
                Area, "BloodNote", "关掉断肢仍会喷血、留血泊；飙血「关」不显示任何血液效果。",
                PauseTheme.TinySize, PauseTheme.TextFaint, TextAlignmentOptions.TopLeft, FontStyles.Normal, true);
            HudUi.Place(note.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(RightX + 2f, -384f), new Vector2(ColumnWidth - 4f, 40f));
        }

        private void AddHeading(string kicker, string title, float x, float y)
        {
            TextMeshProUGUI heading = PauseUi.Text(
                Area, "Heading_" + kicker, title, 18f, PauseTheme.TextPrimary,
                TextAlignmentOptions.TopLeft, FontStyles.Bold);
            heading.characterSpacing = 4f;
            HudUi.Place(heading.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(x + 2f, y), new Vector2(200f, 24f));

            TextMeshProUGUI kickerLabel = PauseUi.Text(
                Area, "Kicker_" + kicker, kicker, PauseTheme.TinySize, PauseTheme.TextFaint,
                TextAlignmentOptions.TopRight);
            kickerLabel.characterSpacing = 4f;
            HudUi.Place(kickerLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(x + ColumnWidth - 160f, y + 2f), new Vector2(160f, 20f));

            PauseUi.Rule(Area, "Rule_" + kicker, new Color(1f, 1f, 1f, 0.12f), 1f);
            Image rule = Area.Find("Rule_" + kicker).GetComponent<Image>();
            HudUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(x + 2f, y - 26f), new Vector2(ColumnWidth - 4f, 1f));
        }

        private static void Place(RectTransform rect, float x, float y, float height)
        {
            HudUi.Place(rect, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(x, y), new Vector2(ColumnWidth, height));
        }

        /// <summary>鼠标悬停：与键盘移动保持一致的音效 + 焦点高亮。</summary>
        private void Hover(IMenuRow row)
        {
            Pause?.PlayHover();
            FocusRow(row);
        }

        private void ApplyYawSpeed(float value)
        {
            GameplaySettings.SetCameraYawSpeed(value);

            if (follow == null) follow = FindObjectOfType<TopDownCameraFollow>();
            if (follow != null) follow.YawSpeedDegreesPerSecond = value;
        }
    }
}
