using System;
using TMPro;
using TopDown.UI;
using TopDown.UI.Hud;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TopDown.Online.UI
{
    /// <summary>
    /// 房间列表里的一张卡片。整张卡片就是点击区域，悬停/焦点时抬亮。
    /// </summary>
    public sealed class OnlineRoomCard : MonoBehaviour, IMenuRow, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        private Action onClick;
        private Action onHover;
        private Action<int> onKick;
        private int connectionId;
        private bool isMemberRow;

        private Image wash;
        private Image border;
        private Image bar;
        private TextMeshProUGUI nameText;
        private TextMeshProUGUI playersText;
        private TextMeshProUGUI readyText;
        private TextMeshProUGUI pingText;
        private TextMeshProUGUI kickText;
        private bool focused;
        private bool hovered;

        public RectTransform Rect { get; private set; }
        public LanRoomInfo Room { get; private set; }
        public LobbyMember Member { get; private set; }

        /// <summary>动态卡片在创建后才拿得到焦点回调（需要先有自身引用）。</summary>
        public void OnHoverOverride(Action handler) => onHover = handler;

        private void Update()
        {
            float target = focused || hovered ? 1f : 0f;
            float blend = 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime);

            if (wash != null)
            {
                Color color = wash.color;
                color.a = Mathf.Lerp(color.a, Mathf.Lerp(0.02f, 0.075f, target), blend);
                wash.color = color;
            }

            if (border != null)
            {
                Color color = border.color;
                color.a = Mathf.Lerp(color.a, Mathf.Lerp(0.10f, 0.55f, target), blend);
                border.color = color;
            }

            if (bar != null)
            {
                Color color = bar.color;
                color.a = Mathf.Lerp(color.a, Mathf.Lerp(0.25f, 1f, target), blend);
                bar.color = color;
            }

            if (nameText != null) nameText.color = Color.Lerp(MenuTheme.InkSoft, MenuTheme.InkStrong, target);
        }

        // ───────────────────────── 房间卡片 ─────────────────────────

        public static OnlineRoomCard CreateRoom(
            Transform parent,
            LanRoomInfo room,
            float y,
            float width,
            float height,
            Action<LanRoomInfo> join,
            Action hover)
        {
            RectTransform root = MenuUi.Rect(parent, "Room_" + room.roomId, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, y), new Vector2(width, height));

            var card = root.gameObject.AddComponent<OnlineRoomCard>();
            card.Rect = root;
            card.Room = room;
            card.onClick = () => join?.Invoke(room);
            card.onHover = hover;

            card.BuildChrome(root, width, height);

            card.nameText = MenuUi.Text(root, "Name", room.roomName, 30f, MenuTheme.InkSoft,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            card.nameText.enableWordWrapping = false;
            MenuUi.Place(card.nameText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(30f, -26f), new Vector2(width - 620f, 38f));

            TextMeshProUGUI sub = MenuUi.Text(root, "Sub",
                $"{room.DescribePair()} · {LanRoomInfo.DescribeDifficulty(room.difficulty)} · 房主 {room.hostName}",
                18f, MenuUi.WithAlpha(MenuTheme.InkFaint, 0.95f), TextAlignmentOptions.MidlineLeft);
            sub.enableWordWrapping = false;
            MenuUi.Place(sub.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(30f, -62f), new Vector2(width - 620f, 24f));

            TextMeshProUGUI id = MenuUi.Text(root, "Id", "#" + room.roomId, 22f,
                MenuUi.WithAlpha(MenuTheme.InkSoft, 0.9f), TextAlignmentOptions.MidlineRight);
            id.characterSpacing = 2f;
            MenuUi.Place(id.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 0.5f),
                new Vector2(-270f, -26f), new Vector2(200f, 28f));

            TextMeshProUGUI lockTag = MenuUi.Text(root, "Lock",
                room.locked ? "已加密" : "开放加入", 17f,
                room.locked ? MenuTheme.AlertAmber : MenuUi.WithAlpha(MenuTheme.InkFaint, 0.85f),
                TextAlignmentOptions.MidlineRight);
            MenuUi.Place(lockTag.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 0.5f),
                new Vector2(-270f, -60f), new Vector2(200f, 22f));

            card.playersText = MenuUi.Text(root, "Players", room.DescribePlayers(), 30f,
                room.players >= room.maxPlayers ? MenuTheme.StampRedSoft : MenuTheme.Ink,
                TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            MenuUi.Place(card.playersText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 0.5f),
                new Vector2(-120f, -26f), new Vector2(130f, 34f));

            TextMeshProUGUI joinTag = MenuUi.Text(root, "JoinTag", "Enter 加入", 17f,
                MenuUi.WithAlpha(MenuTheme.InkFaint, 0.85f), TextAlignmentOptions.MidlineRight);
            MenuUi.Place(joinTag.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 0.5f),
                new Vector2(-120f, -60f), new Vector2(140f, 22f));

            return card;
        }

        // ───────────────────────── 房间成员行 ─────────────────────────

        public static OnlineRoomCard CreateMember(
            Transform parent,
            LobbyMember member,
            float y,
            float width,
            float height,
            bool canKick,
            Action<int> kick,
            Action hover)
        {
            RectTransform root = MenuUi.Rect(parent, "Member_" + member.connectionId, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, y), new Vector2(width, height));

            var card = root.gameObject.AddComponent<OnlineRoomCard>();
            card.Rect = root;
            card.Member = member;
            card.connectionId = member.connectionId;
            card.isMemberRow = true;
            card.onKick = kick;
            card.onHover = hover;

            card.BuildChrome(root, width, height);

            card.nameText = MenuUi.Text(root, "Name", member.nickname, 28f, MenuTheme.InkSoft,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            card.nameText.enableWordWrapping = false;
            MenuUi.Place(card.nameText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(30f, 0f), new Vector2(width - 520f, 34f));

            if (member.isHost)
            {
                TextMeshProUGUI hostTag = MenuUi.Text(root, "HostTag", "房主", 17f,
                    MenuTheme.StampRedSoft, TextAlignmentOptions.MidlineLeft);
                MenuUi.Place(hostTag.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                    new Vector2(30f + card.nameText.preferredWidth + 18f, 0f), new Vector2(80f, 22f));
            }

            card.pingText = MenuUi.Text(root, "Ping",
                member.isHost ? "—" : $"{member.ping} ms", 20f,
                MenuUi.WithAlpha(MenuTheme.InkSoft, 0.85f), TextAlignmentOptions.MidlineRight);
            MenuUi.Place(card.pingText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 0.5f),
                new Vector2(canKick ? -300f : -24f, 0f), new Vector2(110f, 26f));

            card.readyText = MenuUi.Text(root, "Ready",
                member.isHost ? "指挥" : (member.ready ? "已准备" : "未准备"), 22f,
                member.isHost ? MenuTheme.Ink : (member.ready ? MenuTheme.InkStrong : MenuTheme.AlertAmber),
                TextAlignmentOptions.MidlineRight);
            MenuUi.Place(card.readyText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 0.5f),
                new Vector2(canKick ? -160f : -170f, 0f), new Vector2(130f, 28f));

            if (canKick && !member.isHost)
            {
                card.kickText = MenuUi.Text(root, "Kick", "[ 踢出 ]", 19f,
                    MenuUi.WithAlpha(MenuTheme.StampRedSoft, 0.85f), TextAlignmentOptions.MidlineRight);
                MenuUi.Place(card.kickText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 0.5f),
                    new Vector2(-24f, 0f), new Vector2(120f, 26f));
            }

            return card;
        }

        private void BuildChrome(RectTransform root, float width, float height)
        {
            wash = MenuUi.Image(root, "Wash", HudArt.ChamferFill, new Color(1f, 1f, 1f, 0.02f), Image.Type.Sliced, true);
            MenuUi.Fill(wash.rectTransform);

            border = MenuUi.Image(root, "Border", HudArt.ChamferBorder, MenuUi.WithAlpha(MenuTheme.Ink, 0.10f), Image.Type.Sliced, true);
            MenuUi.Fill(border.rectTransform);

            bar = MenuUi.Image(root, "Bar", null, MenuUi.WithAlpha(MenuTheme.StampRed, 0.25f));
            MenuUi.Place(bar.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                Vector2.zero, new Vector2(3f, height * 0.62f));
        }

        // ───────────────────────── IMenuRow ─────────────────────────

        public void SetFocused(bool value)
        {
            focused = value;
        }

        public void Submit()
        {
            if (isMemberRow)
            {
                if (onKick != null && kickText != null) onKick(connectionId);
                return;
            }

            onClick?.Invoke();
        }

        public void Adjust(int direction)
        {
        }

        // ───────────────────────── 指针 ─────────────────────────

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;

            if (isMemberRow)
            {
                // 成员行只有点右侧「踢出」文字才踢人，点别处不做事
                Vector2 local = eventData.position;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    (RectTransform)transform, local, eventData.pressEventCamera, out Vector2 point);

                if (kickText != null && point.x >= ((RectTransform)transform).rect.width * 0.5f) onKick?.Invoke(connectionId);
                return;
            }

            onClick?.Invoke();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            hovered = true;
            onHover?.Invoke();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
        }
    }
}
