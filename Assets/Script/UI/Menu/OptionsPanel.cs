using TMPro;
using TopDown.Core;
using UnityEngine;
using UnityEngine.UI;

namespace TopDown.UI
{
    /// <summary>
    /// 选项面板：音频三条滑杆、鼠标灵敏度、相机转速、全屏开关、画质档位，
    /// 以及「表现」组里的断肢开关与飙血档位。
    /// 所有改动即时写入 PlayerPrefs 并应用，不需要「保存」按钮。
    /// </summary>
    public sealed class OptionsPanel : MenuPanelBase
    {
        private const float ColumnWidth = 680f;

        public override string PanelTitle => "选项";

        protected override void Build()
        {
            BuildDivider();
            BuildHeader();
            BuildAudioSection();
            BuildInputSection();
            BuildDisplaySection();
            BuildActions();
        }

        /// <summary>两栏之间的细竖线：右栏离得很远，没有它整页会显得松散。</summary>
        private void BuildDivider()
        {
            Image divider = MenuUi.Image(Area, "ColumnDivider", null, MenuUi.WithAlpha(MenuTheme.Ink, 0.10f));
            MenuUi.Place(divider.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -92f), new Vector2(1f, 640f));
        }

        private void BuildHeader()
        {
            TextMeshProUGUI title = MenuUi.Text(
                Area, "Title", "选项", 34f, MenuTheme.Ink, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            title.characterSpacing = 6f;
            MenuUi.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(2f, -6f), new Vector2(420f, 44f));

            TextMeshProUGUI kicker = MenuUi.Text(
                Area, "Kicker", "OPTIONS // 设置保存在本机", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.TopLeft);
            kicker.characterSpacing = 5f;
            MenuUi.Place(kicker.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, -48f), new Vector2(700f, 20f));

            Image rule = MenuUi.Image(Area, "Rule", MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.4f));
            MenuUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(4f, -76f), new Vector2(560f, 7f));
        }

        private void BuildAudioSection()
        {
            RectTransform column = MenuUi.Rect(
                Area, "AudioColumn", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(2f, -104f), new Vector2(ColumnWidth, 420f));

            AddSectionHeading(column, "音频", "AUDIO", 0f);

            MenuSliderRow master = MenuSliderRow.Create(
                column, "Master", "主音量", ColumnWidth,
                0f, 1f, MenuOptions.MasterVolume,
                value => Mathf.RoundToInt(value * 100f) + "%",
                value => MenuOptions.MasterVolume = value,
                null);
            MenuUi.Place(master.Rect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -52f), new Vector2(ColumnWidth, 56f));
            AddRow(master);

            MenuSliderRow music = MenuSliderRow.Create(
                column, "Music", "音乐", ColumnWidth,
                0f, 1f, MenuOptions.MusicVolume,
                value => Mathf.RoundToInt(value * 100f) + "%",
                value => MenuOptions.MusicVolume = value,
                null);
            MenuUi.Place(music.Rect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -116f), new Vector2(ColumnWidth, 56f));
            AddRow(music);

            MenuSliderRow sfx = MenuSliderRow.Create(
                column, "Sfx", "音效", ColumnWidth,
                0f, 1f, MenuOptions.SfxVolume,
                value => Mathf.RoundToInt(value * 100f) + "%",
                value => MenuOptions.SfxVolume = value,
                null);
            MenuUi.Place(sfx.Rect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -180f), new Vector2(ColumnWidth, 56f));
            AddRow(sfx);

            TextMeshProUGUI note = MenuUi.Text(
                column, "Note", "音乐与音效分轨已记录数值，接入 AudioMixer 后即可生效。", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.TopLeft);
            note.characterSpacing = 1f;
            MenuUi.Place(note.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, -246f), new Vector2(ColumnWidth, 22f));
        }

        private void BuildInputSection()
        {
            RectTransform column = MenuUi.Rect(
                Area, "InputColumn", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(2f, -470f), new Vector2(ColumnWidth, 220f));

            AddSectionHeading(column, "操作", "INPUT", 0f);

            MenuSliderRow sensitivity = MenuSliderRow.Create(
                column, "Sensitivity", "鼠标灵敏度", ColumnWidth,
                0.2f, 4f, MenuOptions.MouseSensitivity,
                value => value.ToString("0.00"),
                value => MenuOptions.MouseSensitivity = value,
                null);
            MenuUi.Place(sensitivity.Rect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -52f), new Vector2(ColumnWidth, 56f));
            AddRow(sensitivity);

            MenuSliderRow rotation = MenuSliderRow.Create(
                column, "CameraRotation", "相机转速", ColumnWidth,
                GameplaySettings.YawMin, GameplaySettings.YawMax, GameplaySettings.CameraYawSpeed,
                value => Mathf.RoundToInt(value) + "°/s",
                value => GameplaySettings.SetCameraYawSpeed(value),
                null);
            MenuUi.Place(rotation.Rect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -116f), new Vector2(ColumnWidth, 56f));
            AddRow(rotation);

            MenuToggleRow invertRotation = MenuToggleRow.Create(
                column, "InvertCameraRotation", "反转镜头旋转", ColumnWidth,
                GameplaySettings.InvertCameraRotation,
                value => GameplaySettings.SetInvertCameraRotation(value),
                null);
            MenuUi.Place(invertRotation.Rect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -176f), new Vector2(ColumnWidth, 44f));
            AddRow(invertRotation);
        }

        private void BuildDisplaySection()
        {
            RectTransform column = MenuUi.Rect(
                Area, "DisplayColumn", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-2f, -104f), new Vector2(ColumnWidth, 700f));

            AddSectionHeading(column, "显示", "DISPLAY", 0f);

            MenuToggleRow fullscreen = MenuToggleRow.Create(
                column, "Fullscreen", "全屏显示", ColumnWidth,
                MenuOptions.Fullscreen,
                value => MenuOptions.Fullscreen = value,
                null);
            MenuUi.Place(fullscreen.Rect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -52f), new Vector2(ColumnWidth, 44f));
            AddRow(fullscreen);

            MenuCycleRow quality = MenuCycleRow.Create(
                column, "Quality", "画质档位", ColumnWidth,
                MenuOptions.QualityNames,
                MenuOptions.QualityLevel,
                value => MenuOptions.QualityLevel = value,
                null);
            MenuUi.Place(quality.Rect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -112f), new Vector2(ColumnWidth, 44f));
            AddRow(quality);

            TextMeshProUGUI note = MenuUi.Text(
                column, "Note", "左右键调整数值，Enter 切换开关。", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.TopLeft);
            note.characterSpacing = 1f;
            MenuUi.Place(note.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, -176f), new Vector2(ColumnWidth, 22f));

            BuildPresentationSection(column);
        }

        /// <summary>表现组：断肢开关与飙血档位。两者都直接写进 GameplaySettings，进场景即生效。</summary>
        private void BuildPresentationSection(RectTransform column)
        {
            AddSectionHeading(column, "表现", "PRESENTATION", -216f);

            MenuToggleRow dismemberment = MenuToggleRow.Create(
                column, "Dismemberment", "断肢效果", ColumnWidth,
                GameplaySettings.DismembermentEnabled,
                value => GameplaySettings.SetDismemberment(value),
                null);
            MenuUi.Place(dismemberment.Rect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -268f), new Vector2(ColumnWidth, 44f));
            AddRow(dismemberment);

            MenuCycleRow blood = MenuCycleRow.Create(
                column, "Blood", "飙血程度", ColumnWidth,
                GameplaySettings.BloodLevelNames,
                GameplaySettings.BloodLevel,
                value => GameplaySettings.SetBloodLevel(value),
                null);
            MenuUi.Place(blood.Rect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -328f), new Vector2(ColumnWidth, 44f));
            AddRow(blood);

            TextMeshProUGUI note = MenuUi.Text(
                column, "BloodNote", "关掉断肢仍会喷血、留血泊；飙血「关」不显示任何血液效果。", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.TopLeft);
            note.characterSpacing = 1f;
            MenuUi.Place(note.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, -392f), new Vector2(ColumnWidth, 22f));
        }

        private void AddSectionHeading(RectTransform parent, string title, string kicker, float y)
        {
            TextMeshProUGUI heading = MenuUi.Text(
                parent, "Heading_" + title, title, 26f, MenuTheme.Ink, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            heading.characterSpacing = 4f;
            MenuUi.Place(heading.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(2f, y), new Vector2(300f, 32f));

            TextMeshProUGUI kickerLabel = MenuUi.Text(
                parent, "Kicker_" + title, kicker, MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.TopRight);
            kickerLabel.characterSpacing = 6f;
            MenuUi.Place(kickerLabel.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-2f, y), new Vector2(200f, 32f));

            Image rule = MenuUi.Image(parent, "Rule_" + title, MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.3f));
            MenuUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(2f, y - 28f), new Vector2(ColumnWidth - 4f, 7f));
        }

        private void BuildActions()
        {
            MenuButtonRow backRow = null;
            backRow = MenuButtonRow.Create(
                Area, "BackRow", "ESC", "返回主菜单",
                new Vector2(420f, 54f), Back, () => FocusRow(backRow));
            MenuUi.Place(backRow.Rect, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(2f, 2f), new Vector2(420f, 54f));
            AddRow(backRow);
        }
    }
}
