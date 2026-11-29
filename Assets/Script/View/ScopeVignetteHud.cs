using UnityEngine;
using UnityEngine.UI;
using TopDown.Weapon;

namespace TopDown.View
{
    /// <summary>
    /// 狙击镜筒：以准星为中心的圆形通透区，外侧压黑，孔边画一圈细环。
    /// 纯屏幕空间表现，不改变相机、也不影响弹道；参数来自 <see cref="WeaponScopeData"/>，
    /// 不开镜时完全隐藏。自己搭 Canvas，压在准星（sortingOrder 100）之下。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScopeVignetteHud : MonoBehaviour
    {
        private const string DefaultShaderName = "TopDown/UI/ScopeVignette";

        [Tooltip("自定义镜筒 shader，留空则用 TopDown/UI/ScopeVignette")]
        [SerializeField] private Shader shader;

        private Canvas canvas;
        private Image overlay;
        private Material material;
        private bool hasPointer;
        private Vector2 pointer;
        private float focus;
        private bool focusTarget;
        private float focusSeconds = 0.16f;
        private bool built;
        private bool failed;

        private float radius = 0.34f;
        private float softness = 0.16f;
        private float opacity = 0.92f;
        private Color vignetteColor = Color.black;
        private float ringWidth = 0.006f;
        private Color ringColor = new Color(0.86f, 0.92f, 1f, 0.5f);

        /// <summary>当前开镜程度（0 隐藏，1 完全开镜），用于验证。</summary>
        public float Focus => focus;

        private void Awake() => Build();

        private void OnDestroy()
        {
            if (material != null)
            {
                if (Application.isPlaying) Destroy(material);
                else DestroyImmediate(material);
                material = null;
            }
        }

        /// <summary>由组合根注入本帧的屏幕指针位置（镜筒以它为中心）。</summary>
        public void SetPointer(Vector2 screenPosition)
        {
            pointer = screenPosition;
            hasPointer = true;
        }

        /// <summary>由组合根写入当前武器的开镜参数。</summary>
        public void ApplyScope(WeaponScopeData data)
        {
            if (data == null) return;

            radius = data.VignetteRadius;
            softness = data.VignetteSoftness;
            opacity = data.VignetteOpacity;
            vignetteColor = data.VignetteColor;
            ringWidth = data.RingWidth;
            ringColor = data.RingColor;
        }

        /// <summary>由组合根注入开镜状态；<paramref name="seconds"/> 是淡入/淡出时长。</summary>
        public void SetFocus(bool active, float seconds)
        {
            focusTarget = active;
            focusSeconds = Mathf.Max(0.01f, seconds);
        }

        private void Update()
        {
            if (!built) return;

            focus = Mathf.MoveTowards(focus, focusTarget ? 1f : 0f, Time.deltaTime / focusSeconds);

            bool visible = focus > 0.001f;
            if (overlay.enabled != visible) overlay.enabled = visible;
            if (!visible) return;

            // 尺寸取自遮罩自身（永远等于实际渲染画布），不走 Screen：录制/失焦时
            // Screen 可能短暂报出别的分辨率，用它算宽高比会把圆形压扁成椭圆。
            Vector2 canvasSize = ((RectTransform)overlay.transform).rect.size;
            if (canvasSize.x < 1f || canvasSize.y < 1f)
            {
                canvasSize = new Vector2(Screen.width, Screen.height);
            }

            Vector2 center = hasPointer
                ? pointer
                : new Vector2(canvasSize.x * 0.5f, canvasSize.y * 0.5f);

            material.SetVector("_CenterUV",
                new Vector4(center.x / canvasSize.x, center.y / canvasSize.y, 0f, 0f));
            material.SetFloat("_Aspect", canvasSize.x / Mathf.Max(1f, canvasSize.y));
            material.SetFloat("_Radius", radius);
            material.SetFloat("_Softness", softness);
            material.SetFloat("_Opacity", opacity * focus);
            material.SetColor("_VignetteColor", vignetteColor);
            material.SetFloat("_RingWidth", ringWidth);
            material.SetColor("_RingColor", new Color(ringColor.r, ringColor.g, ringColor.b, ringColor.a * focus));
        }

        private void Build()
        {
            if (built || failed) return;

            Shader shaderAsset = shader != null ? shader : Shader.Find(DefaultShaderName);
            if (shaderAsset == null)
            {
                failed = true;
                Debug.LogWarning($"[{nameof(ScopeVignetteHud)}] 找不到 shader {DefaultShaderName}，镜筒暗角已禁用。", this);
                return;
            }

            var canvasObject = new GameObject("ScopeVignetteCanvas", typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);

            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 90;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = 1f;

            material = new Material(shaderAsset) { name = "ScopeVignette (Runtime)" };

            var overlayObject = new GameObject("Overlay", typeof(RectTransform), typeof(Image));
            overlayObject.transform.SetParent(canvasObject.transform, false);

            var rect = (RectTransform)overlayObject.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            overlay = overlayObject.GetComponent<Image>();
            overlay.material = material;
            overlay.color = Color.white;
            overlay.raycastTarget = false;
            overlay.enabled = false;

            built = true;
        }
    }
}
