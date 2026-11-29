using UnityEngine;
using UnityEngine.UI;

namespace TopDown.UI
{
    /// <summary>
    /// 黄黑警戒胶带的平铺控制：按 RawImage 的实际宽度换算 uvRect，
    /// 让 1 纹理像素始终等于 1 UI 单位，45° 斜纹在任何宽度/分辨率下都不会被拉歪。
    /// </summary>
    [RequireComponent(typeof(RawImage))]
    public sealed class MenuHazardBand : MonoBehaviour
    {
        private RawImage target;
        private Vector2 appliedSize = new Vector2(-1f, -1f);

        private void Awake()
        {
            target = GetComponent<RawImage>();
        }

        private void OnEnable()
        {
            Apply();
        }

        private void LateUpdate()
        {
            Rect rect = ((RectTransform)transform).rect;
            if (Mathf.Abs(rect.width - appliedSize.x) < 0.5f && Mathf.Abs(rect.height - appliedSize.y) < 0.5f) return;
            Apply();
        }

        private void Apply()
        {
            if (target == null) target = GetComponent<RawImage>();
            if (target == null) return;

            Rect rect = ((RectTransform)transform).rect;
            appliedSize = new Vector2(rect.width, rect.height);
            target.uvRect = new Rect(
                0f,
                0f,
                Mathf.Max(0.01f, rect.width / MenuArt.HazardTileWidth),
                Mathf.Max(0.01f, rect.height / MenuArt.HazardTileHeight));
        }
    }
}
