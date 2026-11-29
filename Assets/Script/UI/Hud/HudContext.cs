using TMPro;
using UnityEngine;

namespace TopDown.UI.Hud
{
    /// <summary>面板构建上下文：每个面板只拿得到画布分层、字体与数据源，拿不到玩家组件。</summary>
    public sealed class HudContext
    {
        public HudModel Model;
        public TMP_FontAsset Font;
        public Camera ViewCamera;
        public Transform Player;
        public WeaponThumbnailRenderer Thumbnails;
        public RectTransform PanelLayer;
        public RectTransform EffectLayer;
        public RectTransform OverlayLayer;
    }
}
