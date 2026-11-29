using System.Collections.Generic;
using TMPro;
using TopDown.UI;
using TopDown.UI.Hud;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TopDown.Online.UI
{
    /// <summary>
    /// 多人游戏主页：联网模式切换、搜索、刷新、房间卡片列表、建房入口。
    /// 房间来自局域网 UDP 广播；点卡片即加入（加密房先弹密码框）。
    /// </summary>
    public sealed class OnlineRoomListPanel : MenuPanelBase
    {
        private const float CardWidth = 1440f;
        private const float CardHeight = 88f;
        private const float CardGap = 8f;
        private const int MaxVisibleRooms = 5;

        private MenuCycleRow modeRow;
        private MenuButtonRow refreshRow;
        private MenuButtonRow createRow;
        private TMP_InputField searchField;
        private RectTransform listRoot;
        private TextMeshProUGUI countText;
        private TextMeshProUGUI emptyText;
        private TextMeshProUGUI noticeText;

        private RectTransform passwordOverlay;
        private TMP_InputField passwordField;
        private TextMeshProUGUI passwordError;

        private LanDiscoveryBrowser browser;
        private LanRoomInfo pendingRoom;
        private readonly List<OnlineRoomCard> cards = new List<OnlineRoomCard>();
        private bool rebuildRequested;
        private float noticeUntil;
        private bool subscribed;

        public override string PanelTitle => "多人游戏";

        protected override void Build()
        {
            TextMeshProUGUI kicker = MenuUi.Text(
                Area, "Kicker", "联机作战 // MULTIPLAYER", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.MidlineLeft);
            kicker.characterSpacing = 9f;
            MenuUi.Place(kicker.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -4f), new Vector2(700f, 22f));

            TextMeshProUGUI title = MenuUi.Text(
                Area, "Title", PanelTitle, 68f, MenuTheme.InkStrong,
                TextAlignmentOptions.TopLeft, FontStyles.Bold);
            title.characterSpacing = 6f;
            MenuUi.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(6f, -22f), new Vector2(900f, 82f));

            Image rule = MenuUi.Image(Area, "Rule", MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.28f));
            MenuUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(12f, -112f), new Vector2(1440f, 6f));

            BuildToolbar();
            BuildListHeader();
            BuildList();
            BuildFooter();
            BuildPasswordOverlay();
        }

        // ───────────────────────── 工具条 ─────────────────────────

        private void BuildToolbar()
        {
            modeRow = MenuCycleRow.Create(
                Area, "ModeRow", "联网模式", 420f,
                new[] { "局域网", "线上" },
                (int)OnlineModeSelection.Current,
                OnModeChanged,
                null);

            RectTransform modeRect = modeRow.Rect;
            modeRect.anchorMin = new Vector2(0f, 1f);
            modeRect.anchorMax = new Vector2(0f, 1f);
            modeRect.pivot = new Vector2(0f, 1f);
            modeRect.anchoredPosition = new Vector2(12f, -132f);
            modeRect.sizeDelta = new Vector2(420f, 44f);

            searchField = OnlineUiKit.Field(
                Area, "SearchField",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(460f, -132f), new Vector2(480f, 44f),
                "搜索房间名或房间号…", 24, 22f);

            searchField.onValueChanged.AddListener(_ => rebuildRequested = true);

            refreshRow = MenuButtonRow.Create(
                Area, "RefreshRow", "R", "刷新", new Vector2(160f, 44f),
                RefreshNow, null, null, MenuTheme.SmallSize, 0f);
            PlaceToolbarRow(refreshRow, 960f);

            createRow = MenuButtonRow.Create(
                Area, "CreateRow", "+", "作为房主创建房间", new Vector2(320f, 44f),
                () => Root?.OpenOnlineCreate(), null, null, MenuTheme.SmallSize, 0f);
            PlaceToolbarRow(createRow, 1132f);
        }

        private static void PlaceToolbarRow(MenuButtonRow row, float x)
        {
            RectTransform rect = row.Rect;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -132f);
        }

        private void OnModeChanged(int index)
        {
            if (index == (int)NetworkMode.Online && !OnlineModeSelection.OnlineAvailable)
            {
                ShowNotice("线上模式即将开放，先玩局域网吧");
                modeRow.SetIndex((int)NetworkMode.Lan, false);
                return;
            }

            OnlineModeSelection.Set((NetworkMode)index);
            if (browser != null) browser.Clear();
            rebuildRequested = true;
        }

        private void RefreshNow()
        {
            if (browser != null) browser.Clear();
            rebuildRequested = true;
            ShowNotice("已刷新房间列表");
        }

        // ───────────────────────── 列表 ─────────────────────────

        private void BuildListHeader()
        {
            TextMeshProUGUI heading = MenuUi.Text(
                Area, "ListHeading", "可用房间", MenuTheme.BodySize,
                MenuUi.WithAlpha(MenuTheme.InkSoft, 0.95f), TextAlignmentOptions.MidlineLeft);
            heading.characterSpacing = 3f;
            MenuUi.Place(heading.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -196f), new Vector2(300f, 26f));

            countText = MenuUi.Text(
                Area, "Count", "0 个房间", MenuTheme.SmallSize,
                MenuUi.WithAlpha(MenuTheme.InkFaint, 0.9f), TextAlignmentOptions.MidlineRight);
            MenuUi.Place(countText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-12f, -196f), new Vector2(300f, 26f));
        }

        private void BuildList()
        {
            listRoot = MenuUi.Rect(Area, "List", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -232f), new Vector2(CardWidth, MaxVisibleRooms * (CardHeight + CardGap)));

            emptyText = MenuUi.Text(
                Area, "Empty",
                "暂未发现房间。\n让房主点「作为房主创建房间」，同一局域网内的房间会自动出现在这里。",
                22f, MenuUi.WithAlpha(MenuTheme.InkFaint, 0.9f), TextAlignmentOptions.TopLeft);
            emptyText.lineSpacing = 14f;
            MenuUi.Place(emptyText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(16f, -246f), new Vector2(1200f, 70f));
        }

        private void BuildFooter()
        {
            noticeText = MenuUi.Text(
                Area, "Notice", string.Empty, MenuTheme.SmallSize,
                MenuTheme.AlertAmber, TextAlignmentOptions.MidlineLeft);
            noticeText.characterSpacing = 2f;
            MenuUi.Place(noticeText.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(12f, 34f), new Vector2(1000f, 24f));

            TextMeshProUGUI hint = MenuUi.Text(
                Area, "Hint", "W/S 选择房间　·　Enter 加入　·　Esc 返回　·　点击卡片的房间名即可直接加入",
                MenuTheme.TinySize, MenuUi.WithAlpha(MenuTheme.InkFaint, 0.9f), TextAlignmentOptions.BottomLeft);
            hint.characterSpacing = 3f;
            MenuUi.Place(hint.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(12f, 4f), new Vector2(1200f, 22f));
        }

        // ───────────────────────── 密码框 ─────────────────────────

        private void BuildPasswordOverlay()
        {
            passwordOverlay = MenuUi.Stretch(Area, "PasswordOverlay");

            Image dim = MenuUi.Image(passwordOverlay, "Dim", null, new Color(0.004f, 0.005f, 0.007f, 0.96f),
                Image.Type.Simple, true);
            MenuUi.Fill(dim.rectTransform);

            RectTransform card = MenuUi.SectionCard(
                passwordOverlay, "Card", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 0f), new Vector2(620f, 300f), 220f);

            TextMeshProUGUI heading = MenuUi.Text(
                card, "Heading", "房间已加密", 40f, MenuTheme.InkStrong,
                TextAlignmentOptions.TopLeft, FontStyles.Bold);
            heading.characterSpacing = 3f;
            MenuUi.Place(heading.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(32f, -34f), new Vector2(420f, 50f));

            TextMeshProUGUI sub = MenuUi.Text(
                card, "Sub", "输入房主设置的密码即可加入", MenuTheme.SmallSize,
                MenuUi.WithAlpha(MenuTheme.InkSoft, 0.9f), TextAlignmentOptions.MidlineLeft);
            MenuUi.Place(sub.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(32f, -96f), new Vector2(500f, 24f));

            passwordField = OnlineUiKit.Field(
                card, "Password",
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(32f, -136f), new Vector2(556f, 48f),
                "房间密码", OnlineConfig.MaxPasswordLength, 26f);

            passwordError = MenuUi.Text(
                card, "Error", string.Empty, MenuTheme.SmallSize,
                MenuTheme.StampRedSoft, TextAlignmentOptions.MidlineLeft);
            MenuUi.Place(passwordError.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(34f, -196f), new Vector2(500f, 24f));

            TextMeshProUGUI hint = MenuUi.Text(
                card, "Hint", "Enter 加入　·　Esc 取消", MenuTheme.TinySize,
                MenuUi.WithAlpha(MenuTheme.InkFaint, 0.9f), TextAlignmentOptions.BottomLeft);
            hint.characterSpacing = 3f;
            MenuUi.Place(hint.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(34f, 24f), new Vector2(400f, 22f));

            passwordOverlay.gameObject.SetActive(false);
        }

        private void OpenPasswordOverlay(LanRoomInfo room)
        {
            pendingRoom = room;
            if (passwordField != null) passwordField.SetTextWithoutNotify(string.Empty);
            if (passwordError != null) passwordError.text = string.Empty;
            passwordOverlay.gameObject.SetActive(true);
            StartCoroutine(FocusPasswordNextFrame());
        }

        private System.Collections.IEnumerator FocusPasswordNextFrame()
        {
            yield return null;
            if (passwordField != null && passwordOverlay.gameObject.activeInHierarchy)
            {
                passwordField.ActivateInputField();
            }
        }

        private void ClosePasswordOverlay()
        {
            pendingRoom = null;
            if (passwordField != null && passwordField.isFocused) passwordField.DeactivateInputField();
            if (passwordOverlay != null) passwordOverlay.gameObject.SetActive(false);
        }

        private void SubmitPassword()
        {
            if (pendingRoom == null) return;

            string value = passwordField != null ? passwordField.text : string.Empty;
            if (string.IsNullOrEmpty(value))
            {
                if (passwordError != null) passwordError.text = "请输入密码";
                return;
            }

            LanRoomInfo room = pendingRoom;
            ClosePasswordOverlay();
            JoinRoom(room, value);
        }

        // ───────────────────────── 加入 ─────────────────────────

        private void TryJoin(LanRoomInfo room)
        {
            if (room == null) return;

            if (room.players >= room.maxPlayers)
            {
                ShowNotice("房间已满");
                return;
            }

            if (room.locked)
            {
                OpenPasswordOverlay(room);
                return;
            }

            JoinRoom(room, string.Empty);
        }

        private void JoinRoom(LanRoomInfo room, string password)
        {
            NetworkLobby lobby = FindObjectOfType<NetworkLobby>();
            if (lobby == null)
            {
                ShowNotice("缺少联机组件（NetworkLobby）");
                return;
            }

            lobby.JoinRoom(room.address, password);
            ShowNotice($"正在加入「{room.roomName}」…");
        }

        // ───────────────────────── 生命周期 ─────────────────────────

        public override void OnShow()
        {
            StartListening();
            SubscribeLobby();

            if (passwordOverlay != null) passwordOverlay.gameObject.SetActive(false);
            if (searchField != null) searchField.SetTextWithoutNotify(string.Empty);

            rebuildRequested = true;
            RebuildList();
            base.OnShow();
        }

        public override void OnHide()
        {
            StopListening();
            UnsubscribeLobby();
            ClosePasswordOverlay();
            base.OnHide();
        }

        /// <summary>场景切换会把菜单整棵销毁，必须在这里退订，否则 NetworkLobby 会调到已销毁对象。</summary>
        protected override void OnDestroy()
        {
            UnsubscribeLobby();
            base.OnDestroy();
        }

        private void StartListening()
        {
            if (browser == null) browser = FindObjectOfType<LanDiscoveryBrowser>();

            if (browser == null)
            {
                var host = new GameObject("OnlineDiscovery");
                browser = host.AddComponent<LanDiscoveryBrowser>();
                DontDestroyOnLoad(host);
            }

            browser.Changed -= HandleRoomsChanged;
            browser.Changed += HandleRoomsChanged;
            browser.StartListening();

            // 房主回到列表时忽略自己的房间
            NetworkLobby lobby = FindObjectOfType<NetworkLobby>();
            if (lobby != null && lobby.IsHost) browser.IgnoredRoomId = lobby.RoomId;
        }

        private void StopListening()
        {
            if (browser == null) return;
            browser.Changed -= HandleRoomsChanged;
            browser.StopListening();
        }

        private void HandleRoomsChanged() => rebuildRequested = true;

        private void SubscribeLobby()
        {
            if (subscribed) return;

            NetworkLobby lobby = FindObjectOfType<NetworkLobby>();
            if (lobby == null) return;

            subscribed = true;
            lobby.JoinResolved += HandleJoinResolved;
            lobby.Notice += ShowNotice;
            lobby.ConnectionLost += HandleConnectionLost;
        }

        private void UnsubscribeLobby()
        {
            if (!subscribed) return;

            NetworkLobby lobby = FindObjectOfType<NetworkLobby>();
            if (lobby != null)
            {
                lobby.JoinResolved -= HandleJoinResolved;
                lobby.Notice -= ShowNotice;
                lobby.ConnectionLost -= HandleConnectionLost;
            }

            subscribed = false;
        }

        private void HandleJoinResolved(bool accepted, string reason)
        {
            if (accepted) Root?.OpenOnlineRoom();
            else ShowNotice(reason);
        }

        private void HandleConnectionLost() => ShowNotice("与房主的连接已断开");

        // ───────────────────────── 每帧 ─────────────────────────

        protected override void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (passwordOverlay != null && passwordOverlay.gameObject.activeSelf)
            {
                if (keyboard.escapeKey.wasPressedThisFrame)
                {
                    ClosePasswordOverlay();
                    return;
                }

                if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
                {
                    SubmitPassword();
                    return;
                }

                return;
            }

            if (searchField != null && searchField.isFocused)
            {
                if (keyboard.escapeKey.wasPressedThisFrame)
                {
                    searchField.DeactivateInputField();
                    return;
                }

                if (rebuildRequested) RebuildList();
                return;
            }

            if (noticeUntil > 0f && Time.unscaledTime > noticeUntil && noticeText != null)
            {
                noticeText.text = string.Empty;
                noticeUntil = 0f;
            }

            if (rebuildRequested) RebuildList();

            base.Update();
        }

        // ───────────────────────── 重建列表 ─────────────────────────

        private void RebuildList()
        {
            rebuildRequested = false;

            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i] != null) Destroy(cards[i].gameObject);
            }

            cards.Clear();
            ClearRows();

            AddRow(modeRow);
            AddRow(refreshRow);
            AddRow(createRow);

            List<LanRoomInfo> rooms = CollectRooms();

            if (countText != null) countText.text = $"{rooms.Count} 个房间";
            if (emptyText != null) emptyText.gameObject.SetActive(rooms.Count == 0);

            int shown = Mathf.Min(rooms.Count, MaxVisibleRooms);
            for (int i = 0; i < shown; i++)
            {
                LanRoomInfo room = rooms[i];
                float y = -i * (CardHeight + CardGap);

                OnlineRoomCard card = OnlineRoomCard.CreateRoom(
                    listRoot, room, y, CardWidth, CardHeight, TryJoin, null);

                OnlineRoomCard captured = card;
                card.OnHoverOverride(() => FocusRow(captured));

                cards.Add(card);
                AddRow(card);
            }

            SetFocus(FocusIndex < 0 ? 0 : Mathf.Clamp(FocusIndex, 0, RowCount - 1), true);
        }

        private List<LanRoomInfo> CollectRooms()
        {
            var result = new List<LanRoomInfo>();
            if (browser == null) return result;

            string filter = searchField != null ? searchField.text?.Trim() : string.Empty;

            foreach (LanRoomInfo room in browser.Rooms)
            {
                if (room == null) continue;

                if (!string.IsNullOrEmpty(filter))
                {
                    bool match = room.roomName.IndexOf(filter, System.StringComparison.OrdinalIgnoreCase) >= 0
                                 || room.roomId.IndexOf(filter, System.StringComparison.OrdinalIgnoreCase) >= 0
                                 || room.hostName.IndexOf(filter, System.StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!match) continue;
                }

                result.Add(room);
            }

            result.Sort((a, b) =>
            {
                int byPlayers = b.players.CompareTo(a.players);
                return byPlayers != 0 ? byPlayers : string.CompareOrdinal(a.roomName, b.roomName);
            });

            return result;
        }

        private void ShowNotice(string text)
        {
            if (noticeText == null) return;

            noticeText.text = text ?? string.Empty;
            noticeUntil = string.IsNullOrEmpty(text) ? 0f : Time.unscaledTime + 3.5f;
        }
    }
}
