using TopDown.Environment;
using UnityEngine;

namespace TopDown.UI
{
    /// <summary>
    /// 主菜单背景：把场景里的几栋建筑用一台专用正交相机渲染到 RenderTexture，
    /// 交给 <see cref="MenuRoot"/> 铺在 UI 背景层（透明底，会透出后面的天际线贴图）。
    /// 同时负责开窗灯与整组楼群的缓慢横移；主相机不渲染这一层，避免重复绘制。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MenuCityBackdrop : MonoBehaviour
    {
        [Header("引用")]
        [Tooltip("渲染楼群的专用相机；留空时在子物体里找")]
        [SerializeField] private Camera renderCamera;
        [Tooltip("会做缓慢横移的楼群容器")]
        [SerializeField] private Transform cityGroup;

        [Header("渲染")]
        [SerializeField] private Vector2Int textureSize = new Vector2Int(1920, 1080);
        [SerializeField, Range(1, 8)] private int antiAliasing = 2;

        [Header("窗灯")]
        [SerializeField] private bool turnOnWindowLights = true;

        [Header("横移")]
        [Tooltip("楼群左右移动的最大距离（米）")]
        [SerializeField, Min(0f)] private float panAmplitude = 7f;
        [Tooltip("一个完整往返的时长（秒）")]
        [SerializeField, Min(1f)] private float panPeriodSeconds = 48f;

        private RenderTexture texture;
        private Vector3 groupBasePosition;

        /// <summary>渲染楼群的透明背景贴图；UI 背景层直接使用。</summary>
        public RenderTexture Texture => texture;

        private void Awake()
        {
            if (renderCamera == null) renderCamera = GetComponentInChildren<Camera>(true);
            if (cityGroup == null) cityGroup = transform;

            groupBasePosition = cityGroup.localPosition;

            BuildTexture();
            if (turnOnWindowLights) SetWindowLights(true);
        }

        private void Start()
        {
            // 本工程关闭了 Scene Reload 时 Awake 不一定重跑，这里再兜一次
            if (turnOnWindowLights) SetWindowLights(true);
        }

        /// <summary>统一开关所有建筑的窗灯（含预制体里未序列化 target 的兜底配置）。</summary>
        public void SetWindowLights(bool on)
        {
            BuildingWindowLights[] lights = GetComponentsInChildren<BuildingWindowLights>(true);
            for (int i = 0; i < lights.Length; i++)
            {
                BuildingWindowLights light = lights[i];
                if (light == null) continue;

                MeshRenderer openings = FindOpeningsRenderer(light.transform);
                if (openings != null) light.Configure(openings);

                light.SetEmissionStrength(2.0f);
                light.SetLightsOn(on);
            }
        }

        private void LateUpdate()
        {
            if (cityGroup == null || panAmplitude <= 0f) return;

            // 用 unscaled 时间：主菜单里 timeScale 可能被别的系统改过
            float phase = Time.unscaledTime * Mathf.PI * 2f / Mathf.Max(1f, panPeriodSeconds);
            float offset = Mathf.Sin(phase) * panAmplitude;
            cityGroup.localPosition = groupBasePosition + new Vector3(offset, 0f, 0f);
        }

        private void OnDestroy()
        {
            if (renderCamera != null) renderCamera.targetTexture = null;

            if (texture != null)
            {
                // 释放前先摘掉 active，否则停止播放时会报 "Releasing render texture that is set to be RenderTexture.active"
                if (RenderTexture.active == texture) RenderTexture.active = null;
                texture.Release();
                Destroy(texture);
                texture = null;
            }
        }

        private void BuildTexture()
        {
            if (renderCamera == null)
            {
                Debug.LogWarning($"[{nameof(MenuCityBackdrop)}] 没有找到渲染相机，主菜单背景不会显示。", this);
                return;
            }

            int width = Mathf.Max(256, textureSize.x);
            int height = Mathf.Max(144, textureSize.y);

            texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                name = "MenuCityBackdrop",
                antiAliasing = Mathf.Max(1, antiAliasing),
                hideFlags = HideFlags.DontSave,
            };
            texture.Create();

            renderCamera.targetTexture = texture;
            renderCamera.enabled = true;
        }

        private static MeshRenderer FindOpeningsRenderer(Transform root)
        {
            MeshRenderer[] renderers = root.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i].name.ToLowerInvariant().Contains("opening")) return renderers[i];
            }

            return null;
        }
    }
}
