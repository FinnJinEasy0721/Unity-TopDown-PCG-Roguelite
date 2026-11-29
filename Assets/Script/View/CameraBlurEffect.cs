using UnityEngine;

namespace TopDown.View
{
    /// <summary>
    /// 相机后处理：把画面降采样后做两次九宫格高斯模糊。
    /// 阅读文书时由 <c>DocumentReader</c> 临时打开，让半透明遮罩后面是虚化的场景，
    /// 关闭时立即禁用，不参与正常游戏渲染。
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [DisallowMultipleComponent]
    public sealed class CameraBlurEffect : MonoBehaviour
    {
        [Tooltip("模糊半径（降采样后半分辨率像素）")]
        [SerializeField, Range(0f, 8f)] private float blurSize = 2.4f;
        [Tooltip("降采样倍率：2 = 半分辨率，越大越糊也越省")]
        [SerializeField, Range(1, 4)] private int downscale = 2;

        private Material material;

        public float BlurSize
        {
            get => blurSize;
            set => blurSize = Mathf.Max(0f, value);
        }

        private void OnEnable()
        {
            EnsureMaterial();
        }

        private void OnDisable()
        {
            if (material != null) material.SetFloat("_BlurSize", 0f);
        }

        private void OnDestroy()
        {
            if (material != null) Destroy(material);
            material = null;
        }

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (material == null || blurSize <= 0.01f)
            {
                Graphics.Blit(source, destination);
                return;
            }

            int scale = Mathf.Clamp(downscale, 1, 4);
            int width = Mathf.Max(1, source.width / scale);
            int height = Mathf.Max(1, source.height / scale);

            RenderTexture down = RenderTexture.GetTemporary(width, height, 0, source.format);
            RenderTexture horizontal = RenderTexture.GetTemporary(width, height, 0, source.format);
            RenderTexture vertical = RenderTexture.GetTemporary(width, height, 0, source.format);
            down.filterMode = FilterMode.Bilinear;
            horizontal.filterMode = FilterMode.Bilinear;
            vertical.filterMode = FilterMode.Bilinear;

            material.SetFloat("_BlurSize", blurSize);

            Graphics.Blit(source, down);
            Graphics.Blit(down, horizontal, material, 0);
            Graphics.Blit(horizontal, vertical, material, 1);
            Graphics.Blit(vertical, destination);

            RenderTexture.ReleaseTemporary(down);
            RenderTexture.ReleaseTemporary(horizontal);
            RenderTexture.ReleaseTemporary(vertical);
        }

        private void EnsureMaterial()
        {
            if (material != null) return;

            Shader shader = Shader.Find("TopDown/ScreenBlur");
            if (shader == null)
            {
                Debug.LogWarning($"[{nameof(CameraBlurEffect)}] 找不到着色器 TopDown/ScreenBlur，模糊关闭。", this);
                enabled = false;
                return;
            }

            material = new Material(shader)
            {
                name = "ScreenBlur (Runtime)",
                hideFlags = HideFlags.DontSave,
            };
            material.SetFloat("_BlurSize", blurSize);
        }
    }
}
