using TMPro;
using UnityEngine;

namespace TopDown.Interaction
{
    /// <summary>
    /// 一份可阅读的文书内容。拾取物只引用这个资产，文案不写死在场景或预制体里：
    /// 新增一份文件时 Create ▸ TopDown ▸ 文档 ▸ 文书，填好文字再让预制体指向它即可。
    /// 排版与纸张也可以逐份覆盖，方便做「手写便条」「打印通告」「军用电报」等不同质感。
    /// </summary>
    [CreateAssetMenu(menuName = "TopDown/文档/文书", fileName = "Document")]
    public sealed class DocumentData : ScriptableObject
    {
        [Header("内容")]
        [SerializeField] private string title = "无标题文书";
        [Tooltip("标题下方的小字，可写签发单位、编号或日期；留空不显示")]
        [SerializeField, TextArea(1, 2)] private string subtitle;
        [Tooltip("正文，支持 TMP 富文本；过长时会自动缩小字号")]
        [SerializeField, TextArea(8, 30)] private string body;
        [Tooltip("右下角署名；留空不显示")]
        [SerializeField] private string signature;

        [Header("纸张与排版")]
        [Tooltip("纸张贴图；留空时用纯色纸面。建议 3:2 左右的带透明边 PNG")]
        [SerializeField] private Texture2D paperTexture;
        [Tooltip("纸张染色，1 为原色；部分发黄或发灰的纸张可以在这里调")]
        [SerializeField] private Color paperTint = Color.white;
        [Tooltip("正文与标题字体；留空使用 TMP 默认字体")]
        [SerializeField] private TMP_FontAsset font;
        [Tooltip("墨水颜色")]
        [SerializeField] private Color inkColor = new Color(0.20f, 0.16f, 0.11f, 1f);
        [Tooltip("右下角盖章文字，例如「已阅」「绝密」；留空不显示")]
        [SerializeField] private string stamp = "已阅";

        public string Title => title;
        public string Subtitle => subtitle;
        public string Body => body;
        public string Signature => signature;
        public Texture2D PaperTexture => paperTexture;
        public Color PaperTint => paperTint;
        public TMP_FontAsset Font => font;
        public Color InkColor => inkColor;
        public string Stamp => stamp;

        public bool HasAnyContent =>
            !string.IsNullOrWhiteSpace(title) ||
            !string.IsNullOrWhiteSpace(body);
    }
}
