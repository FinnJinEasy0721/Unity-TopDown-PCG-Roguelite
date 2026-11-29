using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TopDown.Online.UI
{
    /// <summary>
    /// 远程玩家头顶的名字与血条（世界空间画布，始终朝向相机）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OnlineNameplate : MonoBehaviour
    {
        [SerializeField] private float height = 2.4f;
        [SerializeField] private float hideDistance = 40f;

        private OnlinePlayer owner;
        private Canvas canvas;
        private TextMeshProUGUI label;
        private Image fill;
        private Image track;

        public void Bind(OnlinePlayer player) => owner = player;

        private void Awake()
        {
            Build();
        }

        private void Build()
        {
            var canvasObject = new GameObject("NameplateCanvas", typeof(Canvas));
            canvasObject.transform.SetParent(transform, false);

            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 10;

            var rect = (RectTransform)canvasObject.transform;
            rect.sizeDelta = new Vector2(220f, 64f);
            rect.localScale = Vector3.one * 0.0088f;

            label = CreateText(rect, "Name", "队友", 26f, new Color(0.92f, 0.95f, 0.9f, 1f));
            Place(label.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(210f, 30f));

            track = CreateImage(rect, "Track", new Color(1f, 1f, 1f, 0.18f));
            Place(track.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(180f, 6f));

            fill = CreateImage(rect, "Fill", new Color(0.82f, 0.88f, 0.84f, 1f));
            Place(fill.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(180f, 6f));
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = 0;
        }

        private void LateUpdate()
        {
            if (owner == null || canvas == null) return;

            Camera camera = Camera.main;
            if (camera == null) return;

            Vector3 position = owner.transform.position + Vector3.up * height;
            float distance = (camera.transform.position - position).magnitude;

            canvas.enabled = distance <= hideDistance;
            if (!canvas.enabled) return;

            transform.position = position;
            transform.rotation = camera.transform.rotation;

            label.text = owner.Nickname;

            float health = owner.HealthNormalized;
            fill.fillAmount = health;
            fill.color = health > 0.5f
                ? new Color(0.82f, 0.88f, 0.84f, 1f)
                : (health > 0.25f ? new Color(0.93f, 0.7f, 0.2f, 1f) : new Color(0.86f, 0.2f, 0.14f, 1f));

            if (owner.IsDowned) label.color = new Color(0.96f, 0.4f, 0.24f, 1f);
            else label.color = new Color(0.92f, 0.95f, 0.9f, 1f);
        }

        private static TextMeshProUGUI CreateText(Transform parent, string name, string content, float size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var text = go.GetComponent<TextMeshProUGUI>();
            text.font = TopDown.UI.MenuTheme.ResolveFont();
            text.text = content;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            text.enableWordWrapping = false;
            return text;
        }

        private static Image CreateImage(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);

            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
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
