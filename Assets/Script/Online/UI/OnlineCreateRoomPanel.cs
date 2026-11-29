using TMPro;
using TopDown.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TopDown.Online.UI
{
    /// <summary>
    /// 创建房间窗：房名、密码、模式、地图、难度、队伤。点创建后由 NetworkLobby 开房。
    /// </summary>
    public sealed class OnlineCreateRoomPanel : MenuPanelBase
    {
        private static readonly int[] ModeValues = { 0, 2, 3 };
        private static readonly string[] ModeNames = { "自由探索", "逃离", "无尽" };
        private static readonly float[] FriendlyFireValues = { 0.5f, 1f, 1.5f, 2f };
        private static readonly string[] FriendlyFireNames = { "0.5 倍", "1.0 倍", "1.5 倍", "2.0 倍" };

        private TMP_InputField nameField;
        private TMP_InputField passwordField;
        private MenuCycleRow modeRow;
        private MenuCycleRow mapRow;
        private MenuCycleRow difficultyRow;
        private MenuToggleRow friendlyFireRow;
        private MenuCycleRow friendlyFireScaleRow;
        private MenuButtonRow createRow;
        private MenuButtonRow backRow;
        private TextMeshProUGUI previewText;
        private TextMeshProUGUI noticeText;

        private int mapIndex;
        private bool switching;
        private bool subscribed;

        public override string PanelTitle => "创建房间";

        protected override void Build()
        {
            mapIndex = MapSelection.Current;

            TextMeshProUGUI kicker = MenuUi.Text(
                Area, "Kicker", "创建房间 // HOST ROOM", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.MidlineLeft);
            kicker.characterSpacing = 9f;
            MenuUi.Place(kicker.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -4f), new Vector2(700f, 22f));

            TextMeshProUGUI title = MenuUi.Text(
                Area, "Title", "作为房主创建房间", 58f, MenuTheme.InkStrong,
                TextAlignmentOptions.TopLeft, FontStyles.Bold);
            title.characterSpacing = 4f;
            MenuUi.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(6f, -22f), new Vector2(900f, 72f));

            Image rule = MenuUi.Image(Area, "Rule", MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.26f));
            MenuUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(12f, -104f), new Vector2(900f, 6f));

            BuildForm();
            BuildPreview();
            BuildActions();
        }

        private void BuildForm()
        {
            OnlineUiKit.Label(Area, "NameLabel", "房间名称", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -126f), new Vector2(400f, 20f));

            nameField = OnlineUiKit.Field(
                Area, "NameField", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -150f), new Vector2(620f, 46f),
                "例如：夜袭商业带", OnlineConfig.MaxRoomNameLength, 26f);

            OnlineUiKit.Label(Area, "PasswordLabel", "密码（留空表示公开房间）", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -214f), new Vector2(400f, 20f));

            passwordField = OnlineUiKit.Field(
                Area, "PasswordField", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -238f), new Vector2(620f, 46f),
                "可不填", OnlineConfig.MaxPasswordLength, 26f);

            modeRow = MenuCycleRow.Create(
                Area, "ModeRow", "行动模式", 620f,
                ModeNames, 1, _ => RefreshPreview(), null);
            PlaceRow(modeRow.Rect, -300f);

            mapRow = MenuCycleRow.Create(
                Area, "MapRow", "行动区域", 620f,
                BuildMapNames(), Mathf.Clamp(mapIndex, 0, Mathf.Max(0, MapTable.Count - 1)),
                index =>
                {
                    mapIndex = index;
                    MapSelection.Set(index);
                    RefreshPreview();
                },
                null);
            PlaceRow(mapRow.Rect, -352f);

            difficultyRow = MenuCycleRow.Create(
                Area, "DifficultyRow", "难度", 620f,
                new[] { "轻松", "标准", "硬核" }, 1,
                _ => RefreshPreview(), null);
            PlaceRow(difficultyRow.Rect, -404f);

            friendlyFireRow = MenuToggleRow.Create(
                Area, "FriendlyFireRow", "队友伤害", 620f, true,
                _ => RefreshPreview(), null);
            PlaceRow(friendlyFireRow.Rect, -456f);

            friendlyFireScaleRow = MenuCycleRow.Create(
                Area, "FriendlyFireScaleRow", "队友伤害倍率", 620f,
                FriendlyFireNames, 1, _ => RefreshPreview(), null);
            PlaceRow(friendlyFireScaleRow.Rect, -508f);
        }

        private void BuildPreview()
        {
            RectTransform card = MenuUi.SectionCard(
                Area, "PreviewCard", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(700f, -126f), new Vector2(740f, 380f), 200f);

            TextMeshProUGUI heading = MenuUi.Text(
                card, "Heading", "行动参数预览", 30f, MenuTheme.InkStrong,
                TextAlignmentOptions.TopLeft, FontStyles.Bold);
            heading.characterSpacing = 3f;
            MenuUi.Place(heading.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(30f, -26f), new Vector2(400f, 40f));

            previewText = MenuUi.Text(
                card, "Preview", string.Empty, MenuTheme.BodySize,
                MenuUi.WithAlpha(MenuTheme.InkSoft, 0.95f), TextAlignmentOptions.TopLeft);
            previewText.lineSpacing = 18f;
            previewText.characterSpacing = 1f;
            MenuUi.Place(previewText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(30f, -80f), new Vector2(676f, 260f));

            TextMeshProUGUI note = MenuUi.Text(
                card, "Note", "房间号会在创建成功后随机生成，请把它报给队友。",
                17f, MenuUi.WithAlpha(MenuTheme.InkFaint, 0.9f), TextAlignmentOptions.BottomLeft);
            MenuUi.Place(note.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(30f, 22f), new Vector2(680f, 24f));
        }

        private void BuildActions()
        {
            createRow = MenuButtonRow.Create(
                Area, "CreateRow", "01", "创建并进入房间", new Vector2(320f, 58f),
                CreateRoom, null, "HOST", MenuTheme.BodySize, 90f);
            PlaceRow(createRow.Rect, -690f);
            createRow.Rect.sizeDelta = new Vector2(320f, 58f);

            backRow = MenuButtonRow.Create(
                Area, "BackRow", "02", "返回", new Vector2(200f, 58f),
                () => Root?.OpenOnlineRoomList(), null, "BACK", MenuTheme.BodySize, 80f);
            PlaceRow(backRow.Rect, -690f, 340f);
            backRow.Rect.sizeDelta = new Vector2(200f, 58f);

            noticeText = MenuUi.Text(
                Area, "Notice", string.Empty, MenuTheme.SmallSize,
                MenuTheme.AlertAmber, TextAlignmentOptions.MidlineLeft);
            MenuUi.Place(noticeText.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(12f, 30f), new Vector2(1200f, 24f));

            TextMeshProUGUI hint = MenuUi.Text(
                Area, "Hint", "Enter 确认　·　W/S 选择项目　·　A/D 修改数值　·　Esc 返回",
                MenuTheme.TinySize, MenuUi.WithAlpha(MenuTheme.InkFaint, 0.9f), TextAlignmentOptions.BottomLeft);
            hint.characterSpacing = 3f;
            MenuUi.Place(hint.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(12f, 4f), new Vector2(1200f, 22f));
        }

        private static void PlaceRow(RectTransform rect, float y, float x = 12f)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, y);
        }

        private static string[] BuildMapNames()
        {
            int count = Mathf.Max(1, MapTable.Count);
            var names = new string[count];

            for (int i = 0; i < count; i++)
            {
                MapEntry entry = MapTable.Get(i);
                names[i] = entry != null ? entry.displayName : "区域 " + (i + 1);
            }

            return names;
        }

        // ───────────────────────── 创建 ─────────────────────────

        private LobbySettings BuildSettings()
        {
            MapEntry map = MapTable.Get(mapIndex);
            string scene = map != null ? map.sceneName : "SampleScene";
            string display = map != null ? map.displayName : "任务区";

            LobbySettings settings = LobbySettings.CreateDefault(scene, display, ModeValues[Mathf.Clamp(modeRow.Index, 0, ModeValues.Length - 1)]);
            LobbySettings.ApplyDifficulty(ref settings, difficultyRow.Index);
            settings.friendlyFire = friendlyFireRow.IsOn;
            settings.friendlyFireMultiplier = FriendlyFireValues[Mathf.Clamp(friendlyFireScaleRow.Index, 0, FriendlyFireValues.Length - 1)];
            return settings;
        }

        private void CreateRoom()
        {
            NetworkLobby lobby = FindObjectOfType<NetworkLobby>();
            if (lobby == null)
            {
                ShowNotice("缺少联机组件（NetworkLobby）");
                return;
            }

            string roomName = nameField != null ? nameField.text : string.Empty;
            if (string.IsNullOrWhiteSpace(roomName))
            {
                ShowNotice("请先给房间起个名字");
                if (nameField != null) nameField.ActivateInputField();
                return;
            }

            switching = true;
            SubscribeLobby(lobby);
            lobby.HostRoom(roomName, passwordField != null ? passwordField.text : string.Empty, BuildSettings());
            ShowNotice("正在创建房间…");
        }

        private void SubscribeLobby(NetworkLobby lobby)
        {
            if (subscribed) return;
            subscribed = true;
            lobby.StateChanged += HandleStateChanged;
            lobby.Notice += ShowNotice;
        }

        private void UnsubscribeLobby()
        {
            if (!subscribed) return;

            NetworkLobby lobby = FindObjectOfType<NetworkLobby>();
            if (lobby != null)
            {
                lobby.StateChanged -= HandleStateChanged;
                lobby.Notice -= ShowNotice;
            }

            subscribed = false;
        }

        private void HandleStateChanged()
        {
            if (!switching) return;

            NetworkLobby lobby = FindObjectOfType<NetworkLobby>();
            if (lobby == null || !lobby.IsHost || lobby.MemberCount <= 0) return;

            switching = false;
            Root?.OpenOnlineRoom();
        }

        // ───────────────────────── 生命周期 ─────────────────────────

        public override void OnShow()
        {
            switching = false;
            if (nameField != null) nameField.SetTextWithoutNotify("夜袭商业带");
            if (passwordField != null) passwordField.SetTextWithoutNotify(string.Empty);
            if (noticeText != null) noticeText.text = string.Empty;

            RefreshPreview();
            RebuildRows();
            base.OnShow();
        }

        public override void OnHide()
        {
            UnsubscribeLobby();
            base.OnHide();
        }

        /// <summary>场景切换会把菜单整棵销毁，必须在这里退订。</summary>
        protected override void OnDestroy()
        {
            UnsubscribeLobby();
            base.OnDestroy();
        }

        private void RebuildRows()
        {
            ClearRows();
            AddRow(modeRow);
            AddRow(mapRow);
            AddRow(difficultyRow);
            AddRow(friendlyFireRow);
            AddRow(friendlyFireScaleRow);
            AddRow(createRow);
            AddRow(backRow);
            SetFocus(0, true);
        }

        private void RefreshPreview()
        {
            if (previewText == null) return;

            LobbySettings settings = BuildSettings();
            previewText.text =
                $"行动模式　{ModeNames[Mathf.Clamp(modeRow.Index, 0, ModeNames.Length - 1)]}\n" +
                $"行动区域　{settings.mapName}\n" +
                $"难度　　　{LanRoomInfo.DescribeDifficulty(settings.difficulty)}\n" +
                $"队友伤害　{(settings.friendlyFire ? $"开启 · {settings.friendlyFireMultiplier:0.0} 倍" : "关闭")}\n" +
                $"波次规模　首波 {settings.baseWaveSize} 只，每波 +{settings.waveSizeGrowth}\n" +
                $"同屏上限　{settings.maxAlive} 只\n" +
                $"倒地时间　{settings.downSeconds:0} 秒　·　救援 {settings.reviveSeconds:0.0} 秒";
        }

        private void ShowNotice(string text)
        {
            if (noticeText != null) noticeText.text = text ?? string.Empty;
        }

        protected override void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;

            if ((nameField != null && nameField.isFocused) || (passwordField != null && passwordField.isFocused))
            {
                if (keyboard.escapeKey.wasPressedThisFrame)
                {
                    if (nameField != null && nameField.isFocused) nameField.DeactivateInputField();
                    if (passwordField != null && passwordField.isFocused) passwordField.DeactivateInputField();
                    return;
                }

                if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
                {
                    // Enter 直接建房，避免用户还要再按一次
                    CreateRoom();
                    return;
                }

                return;
            }

            base.Update();
        }
    }
}
