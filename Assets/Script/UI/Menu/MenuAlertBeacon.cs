using UnityEngine;
using UnityEngine.UI;

namespace TopDown.UI
{
    /// <summary>
    /// 通告纸上的红色警灯洗光：快速亮起、缓慢衰减、再暗一段，模拟封锁区外扫过的警报灯。
    /// 只改 Image 的 alpha，不碰任何布局或材质。
    /// </summary>
    [RequireComponent(typeof(Image))]
    public sealed class MenuAlertBeacon : MonoBehaviour
    {
        [SerializeField] private float minAlpha = 0.04f;
        [SerializeField] private float maxAlpha = 0.10f;
        [SerializeField] private float cycleSeconds = 3.4f;

        private Image target;
        private Color baseColor;

        private void Awake()
        {
            target = GetComponent<Image>();
            if (target != null) baseColor = target.color;
        }

        private void Update()
        {
            if (target == null) return;

            float cycle = Mathf.Max(0.1f, cycleSeconds);
            float t = Mathf.Repeat(Time.unscaledTime / cycle, 1f);

            float k;
            if (t < 0.12f) k = t / 0.12f;
            else if (t < 0.75f) k = 1f - (t - 0.12f) / 0.63f;
            else k = 0f;

            Color c = baseColor;
            c.a = Mathf.Lerp(minAlpha, maxAlpha, Mathf.SmoothStep(0f, 1f, k));
            target.color = c;
        }
    }
}
