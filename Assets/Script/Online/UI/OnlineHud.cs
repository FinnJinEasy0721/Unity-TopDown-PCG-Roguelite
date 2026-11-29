using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TopDown.Online.UI
{
    /// <summary>
    /// 联机专属 HUD：右侧队友列表（名字/血量/延迟/倒地）+ 中上事件提示。
    /// 只读 OnlinePlayer 的同步状态，不参与任何玩法判定。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OnlineHud : MonoBehaviour
    {
        private Canvas canvas;
        private RectTransform allyRoot;
        private TextMeshProUGUI feed;

        private readonly List<AllyRow> rows = new List<AllyRow>();
        private readonly Dictionary<int, bool> lastDowned = new Dictionary<int, bool>();
        private float feedUntil;

        private sealed class AllyRow
        {
            public RectTransform Root;
            public TextMeshProUGUI Name;
            public Image Fill;
            public Image Track;
            public TextMeshProUGUI Status;
            public TextMeshProUGUI Ping;
        }

        private void Awake()
        {
            Build();
        }

        private void Build()
        {
            var canvasObject = new GameObject("OnlineHudCanvas", typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);

            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 96;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            allyRoot = Node(canvasObject.transform, "Allies");
            allyRoot.anchorMin = new Vector2(1f, 0.5f);
            allyRoot.anchorMax = new Vector2(1f, 0.5f);
            allyRoot.pivot = new Vector2(1f, 0.5f);
            allyRoot.anchoredPosition = new Vector2(-26f, 40f);
            allyRoot.sizeDelta = new Vector2(300f, 320f);

            feed = Text(canvasObject.transform, "Feed", string.Empty, 24f,
                new Color(0.96f, 0.86f, 0.32f, 1f), TextAlignmentOptions.Top);

            RectTransform feedRect = feed.rectTransform;
            feedRect.anchorMin = new Vector2(0.5f, 1f);
            feedRect.anchorMax = new Vector2(0.5f, 1f);
            feedRect.pivot = new Vector2(0.5f, 1f);
            feedRect.anchoredPosition = new Vector2(0f, -218f);
            feedRect.sizeDelta = new Vector2(900f, 44f);
        }

        private void Update()
        {
            bool show = OnlineSession.IsMatchActive;
            if (canvas != null) canvas.enabled = show;
            if (!show) return;

            RefreshAllies();

            if (feedUntil > 0f && Time.unscaledTime > feedUntil)
            {
                feed.text = string.Empty;
                feedUntil = 0f;
            }
        }

        private void RefreshAllies()
        {
            OnlinePlayer[] players = FindObjectsOfType<OnlinePlayer>(true);
            int index = 0;

            for (int i = 0; i < players.Length; i++)
            {
                OnlinePlayer player = players[i];
                if (player == null || player.isLocalPlayer) continue;

                if (index >= rows.Count) rows.Add(CreateRow(index));
                AllyRow row = rows[index];

                row.Root.gameObject.SetActive(true);
                row.Name.text = player.Nickname;

                float health = player.HealthNormalized;
                row.Fill.fillAmount = health;
                row.Fill.color = health > 0.5f
                    ? new Color(0.82f, 0.88f, 0.84f, 1f)
                    : (health > 0.25f ? new Color(0.93f, 0.7f, 0.2f, 1f) : new Color(0.86f, 0.2f, 0.14f, 1f));

                bool downed = player.IsDowned;
                row.Status.text = downed ? "倒地 · 待救援" : $"{Mathf.RoundToInt(health * 100f)}";
                row.Status.color = downed ? new Color(0.95f, 0.35f, 0.2f, 1f) : new Color(0.62f, 0.67f, 0.62f, 1f);

                int netId = (int)player.netId;
                lastDowned.TryGetValue(netId, out bool wasDowned);
                if (downed && !wasDowned) PushFeed($"队友 {player.Nickname} 倒地 · 靠近并按住 F 救援");
                lastDowned[netId] = downed;

                index++;
            }

            for (int i = index; i < rows.Count; i++) rows[i].Root.gameObject.SetActive(false);
        }

        private AllyRow CreateRow(int index)
        {
            float y = -index * 78f;

            RectTransform root = Node(allyRoot, "Ally_" + index);
            root.anchorMin = new Vector2(0f, 1f);
            root.anchorMax = new Vector2(0f, 1f);
            root.pivot = new Vector2(0f, 1f);
            root.anchoredPosition = new Vector2(0f, y);
            root.sizeDelta = new Vector2(300f, 70f);

            Image wash = MakeImage(root, "Wash", new Color(0.02f, 0.024f, 0.028f, 0.72f));
            Fill(wash.rectTransform);

            var row = new AllyRow { Root = root };

            row.Name = Text(root, "Name", "队友", 22f, new Color(0.9f, 0.93f, 0.89f, 1f), TextAlignmentOptions.MidlineLeft);
            Place(row.Name.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, -6f), new Vector2(180f, 26f));

            row.Ping = Text(root, "Ping", string.Empty, 15f, new Color(0.55f, 0.6f, 0.55f, 1f), TextAlignmentOptions.MidlineRight);
            Place(row.Ping.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-12f, -6f), new Vector2(90f, 22f));

            row.Track = MakeImage(root, "Track", new Color(1f, 1f, 1f, 0.12f));
            Place(row.Track.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, -38f), new Vector2(276f, 6f));

            row.Fill = MakeImage(root, "Fill", new Color(0.82f, 0.88f, 0.84f, 1f));
            Place(row.Fill.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, -38f), new Vector2(276f, 6f));
            row.Fill.type = Image.Type.Filled;
            row.Fill.fillMethod = Image.FillMethod.Horizontal;
            row.Fill.fillOrigin = 0;

            row.Status = Text(root, "Status", "100", 16f, new Color(0.62f, 0.67f, 0.62f, 1f), TextAlignmentOptions.MidlineLeft);
            Place(row.Status.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(12f, 6f), new Vector2(240f, 20f));

            return row;
        }

        public void PushFeed(string text)
        {
            if (feed == null) return;
            feed.text = text;
            feedUntil = Time.unscaledTime + 3.2f;
        }

        private static RectTransform Node(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static TextMeshProUGUI Text(Transform parent, string name, string content, float size, Color color, TextAlignmentOptions alignment)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var text = go.GetComponent<TextMeshProUGUI>();
            text.font = TopDown.UI.MenuTheme.ResolveFont();
            text.text = content;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false;
            text.enableWordWrapping = false;
            return text;
        }

        private static Image MakeImage(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);

            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static void Fill(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
