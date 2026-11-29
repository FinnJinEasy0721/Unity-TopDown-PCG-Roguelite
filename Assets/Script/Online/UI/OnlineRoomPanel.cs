using System.Collections.Generic;
using TMPro;
using TopDown.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TopDown.Online.UI
{
    /// <summary>
    /// 房间内页：成员列表（名字/延迟/准备）、房间号与参数、准备或开始、踢人、离开。
    /// 房主可以改房间名；其余参数在创建窗里定，这里只做只读展示。
    /// </summary>
    public sealed class OnlineRoomPanel : MenuPanelBase
    {
        private const float MemberWidth = 940f;
        private const float MemberHeight = 64f;
        private const float MemberGap = 8f;

        private TMP_InputField nameField;
        private TextMeshProUGUI roomIdText;
        private TextMeshProUGUI countText;
        private TextMeshProUGUI settingsText;
        private TextMeshProUGUI statusText;
        private TextMeshProUGUI noticeText;
        private RectTransform memberRoot;
        private MenuButtonRow actionRow;
        private MenuButtonRow leaveRow;

        private readonly List<OnlineRoomCard> memberCards = new List<OnlineRoomCard>();
        private NetworkLobby lobby;
        private bool subscribed;
        private bool rebuilding;
        private float noticeUntil;

        public override string PanelTitle => "行动房间";

        protected override void Build()
        {
            TextMeshProUGUI kicker = MenuUi.Text(
                Area, "Kicker", "行动房间 // ROOM", MenuTheme.TinySize,
                MenuTheme.InkFaint, TextAlignmentOptions.MidlineLeft);
            kicker.characterSpacing = 9f;
            MenuUi.Place(kicker.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -4f), new Vector2(700f, 22f));

            nameField = OnlineUiKit.Field(
                Area, "NameField", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -24f), new Vector2(760f, 62f), "房间名", OnlineConfig.MaxRoomNameLength, 42f);

            nameField.onEndEdit.AddListener(_ => CommitRoomName());

            roomIdText = MenuUi.Text(
                Area, "RoomId", "#------", MenuTheme.HeadingSize,
                MenuUi.WithAlpha(MenuTheme.InkSoft, 0.9f), TextAlignmentOptions.MidlineRight);
            roomIdText.characterSpacing = 4f;
            MenuUi.Place(roomIdText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-12f, -30f), new Vector2(500f, 44f));

            TextMeshProUGUI idHint = MenuUi.Text(
                Area, "RoomIdHint", "房间号（报给队友）", MenuTheme.TinySize,
                MenuUi.WithAlpha(MenuTheme.InkFaint, 0.9f), TextAlignmentOptions.MidlineRight);
            idHint.characterSpacing = 3f;
            MenuUi.Place(idHint.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-12f, -70f), new Vector2(500f, 20f));

            Image rule = MenuUi.Image(Area, "Rule", MenuArt.InkLine, MenuUi.WithAlpha(MenuTheme.Ink, 0.26f));
            MenuUi.Place(rule.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(12f, -106f), new Vector2(1440f, 6f));

            BuildMembers();
            BuildSettingsCard();
            BuildActions();
        }

        private void BuildMembers()
        {
            TextMeshProUGUI heading = MenuUi.Text(
                Area, "MemberHeading", "房间成员", MenuTheme.BodySize,
                MenuUi.WithAlpha(MenuTheme.InkSoft, 0.95f), TextAlignmentOptions.MidlineLeft);
            heading.characterSpacing = 3f;
            MenuUi.Place(heading.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -128f), new Vector2(300f, 26f));

            countText = MenuUi.Text(
                Area, "MemberCount", "0/4", MenuTheme.SmallSize,
                MenuUi.WithAlpha(MenuTheme.InkFaint, 0.9f), TextAlignmentOptions.MidlineRight);
            MenuUi.Place(countText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(952f, -128f), new Vector2(200f, 26f));

            memberRoot = MenuUi.Rect(Area, "Members", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(12f, -178f), new Vector2(MemberWidth, 4 * (MemberHeight + MemberGap)));

            TextMeshProUGUI empty = MenuUi.Text(
                memberRoot, "Empty", "等待成员加入…", 22f,
                MenuUi.WithAlpha(MenuTheme.InkFaint, 0.85f), TextAlignmentOptions.MidlineLeft);
            MenuUi.Place(empty.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(30f, 0f), new Vector2(600f, MemberHeight));
            empty.tag = "EmptyHint";
        }

        private void BuildSettingsCard()
        {
            RectTransform card = MenuUi.SectionCard(
                Area, "SettingsCard", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(980f, -128f), new Vector2(460f, 520f), 200f);

            TextMeshProUGUI heading = MenuUi.Text(
                card, "Heading", "行动参数", 30f, MenuTheme.InkStrong,
                TextAlignmentOptions.TopLeft, FontStyles.Bold);
            heading.characterSpacing = 3f;
            MenuUi.Place(heading.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(28f, -24f), new Vector2(300f, 40f));

            settingsText = MenuUi.Text(
                card, "Settings", string.Empty, 21f,
                MenuUi.WithAlpha(MenuTheme.InkSoft, 0.95f), TextAlignmentOptions.TopLeft);
            settingsText.lineSpacing = 16f;
            MenuUi.Place(settingsText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(28f, -78f), new Vector2(404f, 300f));

            statusText = MenuUi.Text(
                card, "Status", string.Empty, 19f, MenuTheme.AlertAmber,
                TextAlignmentOptions.BottomLeft);
            statusText.characterSpacing = 2f;
            MenuUi.Place(statusText.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(28f, 22f), new Vector2(400f, 40f));
        }

        private void BuildActions()
        {
            actionRow = MenuButtonRow.Create(
                Area, "ActionRow", "01", "开始行动", new Vector2(340f, 58f),
                OnAction, null, null, MenuTheme.BodySize, 0f);
            actionRow.Rect.anchorMin = new Vector2(0f, 0f);
            actionRow.Rect.anchorMax = new Vector2(0f, 0f);
            actionRow.Rect.pivot = new Vector2(0f, 0f);
            actionRow.Rect.anchoredPosition = new Vector2(12f, 44f);
            actionRow.Rect.sizeDelta = new Vector2(340f, 58f);

            leaveRow = MenuButtonRow.Create(
                Area, "LeaveRow", "02", "离开房间", new Vector2(220f, 58f),
                LeaveRoom, null, null, MenuTheme.BodySize, 0f);
            leaveRow.Rect.anchorMin = new Vector2(0f, 0f);
            leaveRow.Rect.anchorMax = new Vector2(0f, 0f);
            leaveRow.Rect.pivot = new Vector2(0f, 0f);
            leaveRow.Rect.anchoredPosition = new Vector2(372f, 44f);
            leaveRow.Rect.sizeDelta = new Vector2(220f, 58f);

            noticeText = MenuUi.Text(
                Area, "Notice", string.Empty, MenuTheme.SmallSize,
                MenuTheme.AlertAmber, TextAlignmentOptions.MidlineLeft);
            MenuUi.Place(noticeText.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(620f, 56f), new Vector2(800f, 26f));

            TextMeshProUGUI hint = MenuUi.Text(
                Area, "Hint", "W/S 选择　·　Enter 确认　·　Esc 离开房间",
                MenuTheme.TinySize, MenuUi.WithAlpha(MenuTheme.InkFaint, 0.9f), TextAlignmentOptions.BottomRight);
            hint.characterSpacing = 3f;
            MenuUi.Place(hint.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-12f, 4f), new Vector2(700f, 22f));
        }

        // ───────────────────────── 生命周期 ─────────────────────────

        public override void OnShow()
        {
            lobby = FindObjectOfType<NetworkLobby>();
            Subscribe();

            if (nameField != null) nameField.interactable = lobby != null && lobby.IsHost;

            Rebuild();
            ClearRows();
            AddRow(actionRow);
            AddRow(leaveRow);
            SetFocus(0, true);

            base.OnShow();
        }

        public override void OnHide()
        {
            Unsubscribe();
            base.OnHide();
        }

        /// <summary>场景切换会把菜单整棵销毁，必须在这里退订。</summary>
        protected override void OnDestroy()
        {
            Unsubscribe();
            base.OnDestroy();
        }

        private void Subscribe()
        {
            if (subscribed || lobby == null) return;

            subscribed = true;
            lobby.StateChanged += HandleStateChanged;
            lobby.Notice += ShowNotice;
            lobby.Kicked += HandleKicked;
            lobby.ConnectionLost += HandleConnectionLost;
            lobby.GameStarting += HandleGameStarting;
        }

        private void Unsubscribe()
        {
            if (!subscribed || lobby == null)
            {
                subscribed = false;
                return;
            }

            lobby.StateChanged -= HandleStateChanged;
            lobby.Notice -= ShowNotice;
            lobby.Kicked -= HandleKicked;
            lobby.ConnectionLost -= HandleConnectionLost;
            lobby.GameStarting -= HandleGameStarting;
            subscribed = false;
        }

        private void HandleStateChanged()
        {
            if (rebuilding) return;
            Rebuild();
        }

        private void HandleKicked()
        {
            ShowNotice("你已被房主移出房间");
            LeaveRoom();
        }

        private void HandleConnectionLost()
        {
            ShowNotice("与房主的连接已断开");
            LeaveRoom();
        }

        private void HandleGameStarting()
        {
            ShowNotice("正在进入行动…");
        }

        // ───────────────────────── 刷新 ─────────────────────────

        private void Rebuild()
        {
            if (lobby == null) return;

            rebuilding = true;

            for (int i = 0; i < memberCards.Count; i++)
            {
                if (memberCards[i] != null) Destroy(memberCards[i].gameObject);
            }
            memberCards.Clear();

            var members = new List<LobbyMember>(lobby.Members);
            members.Sort((a, b) => a.isHost == b.isHost ? a.connectionId.CompareTo(b.connectionId) : (a.isHost ? -1 : 1));

            bool amHost = lobby.IsHost;
            int localId = lobby.LocalConnectionId;

            for (int i = 0; i < members.Count; i++)
            {
                LobbyMember member = members[i];
                float y = -i * (MemberHeight + MemberGap);

                OnlineRoomCard card = OnlineRoomCard.CreateMember(
                    memberRoot, member, y, MemberWidth, MemberHeight,
                    amHost, id => lobby.Kick(id), null);

                memberCards.Add(card);
            }

            Transform emptyHint = memberRoot.Find("Empty");
            if (emptyHint != null) emptyHint.gameObject.SetActive(members.Count == 0);

            if (nameField != null) nameField.SetTextWithoutNotify(lobby.RoomName);
            if (roomIdText != null) roomIdText.text = "#" + lobby.RoomId;
            if (countText != null) countText.text = $"{lobby.MemberCount}/{lobby.MaxPlayers}";

            RefreshSettings(localId);
            RefreshAction(amHost, members, localId);

            rebuilding = false;
        }

        private void RefreshSettings(int localId)
        {
            if (settingsText == null) return;

            LobbySettings settings = lobby.Settings;
            settingsText.text =
                $"模式　　{LanRoomInfo.DescribeMode(settings.gameMode)}\n" +
                $"区域　　{settings.mapName}\n" +
                $"难度　　{LanRoomInfo.DescribeDifficulty(settings.difficulty)}\n" +
                $"队友伤害　　{(settings.friendlyFire ? $"开 · {settings.friendlyFireMultiplier:0.0} 倍" : "关")}\n" +
                $"倒地 / 救援　{settings.downSeconds:0}s / {settings.reviveSeconds:0.0}s\n" +
                $"波次规模　　{settings.baseWaveSize} + {settings.waveSizeGrowth}\n" +
                $"同屏上限　　{settings.maxAlive}";
        }

        private void RefreshAction(bool amHost, List<LobbyMember> members, int localId)
        {
            if (actionRow == null) return;

            if (amHost)
            {
                bool canStart = members.Count >= 2 && lobby.AllReady;
                actionRow.SetText("开始行动");
                actionRow.SetInteractable(canStart);

                if (statusText != null)
                {
                    statusText.text = members.Count < 2
                        ? "等待至少 1 名玩家加入"
                        : (lobby.AllReady ? "全员已准备，可以开始" : "等待队友准备");
                    statusText.color = canStart ? MenuTheme.Ink : MenuTheme.AlertAmber;
                }

                return;
            }

            LobbyMember me = null;
            for (int i = 0; i < members.Count; i++)
            {
                if (members[i].connectionId == localId) { me = members[i]; break; }
            }

            bool ready = me != null && me.ready;
            actionRow.SetText(ready ? "取消准备" : "准备");
            actionRow.SetInteractable(true);

            if (statusText != null)
            {
                statusText.text = lobby.AllReady ? "全员已准备，等待房主开始" : "准备好后等待房主开始";
                statusText.color = MenuTheme.InkSoft;
            }
        }

        // ───────────────────────── 操作 ─────────────────────────

        private void OnAction()
        {
            if (lobby == null) return;

            if (lobby.IsHost)
            {
                lobby.StartGame();
                return;
            }

            LobbyMember me = FindLocalMember();
            lobby.SetReady(me == null || !me.ready);
        }

        private LobbyMember FindLocalMember()
        {
            if (lobby == null) return null;

            int localId = lobby.LocalConnectionId;
            foreach (LobbyMember member in lobby.Members)
            {
                if (member.connectionId == localId) return member;
            }

            return null;
        }

        private void CommitRoomName()
        {
            if (lobby == null || !lobby.IsHost || nameField == null) return;

            string value = nameField.text;
            if (string.IsNullOrWhiteSpace(value) || value == lobby.RoomName) return;

            lobby.UpdateRoomSettings(value, lobby.Settings);
            ShowNotice("房间名已更新");
        }

        private void LeaveRoom()
        {
            lobby?.LeaveRoom();
            Root?.OpenOnlineRoomList();
        }

        private void ShowNotice(string text)
        {
            if (noticeText == null) return;

            noticeText.text = text ?? string.Empty;
            noticeUntil = string.IsNullOrEmpty(text) ? 0f : Time.unscaledTime + 3.5f;
        }

        // ───────────────────────── 每帧 ─────────────────────────

        protected override void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (nameField != null && nameField.isFocused)
            {
                if (keyboard.escapeKey.wasPressedThisFrame)
                {
                    nameField.DeactivateInputField();
                    return;
                }

                if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
                {
                    CommitRoomName();
                    nameField.DeactivateInputField();
                    return;
                }

                return;
            }

            if (noticeUntil > 0f && Time.unscaledTime > noticeUntil && noticeText != null)
            {
                noticeText.text = string.Empty;
                noticeUntil = 0f;
            }

            base.Update();
        }
    }
}
