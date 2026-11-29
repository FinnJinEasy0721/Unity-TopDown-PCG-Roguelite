using UnityEngine;
using TopDown.Core;

namespace TopDown.Environment
{
    /// <summary>
    /// 玩家周围雾：用深度纹理把每个像素还原到世界空间，按「到玩家的水平距离」叠加雾色。
    /// 近处几乎无雾、远处逐渐加浓，过渡范围与浓度由外部（TimeWeatherController）下发；
    /// 参数或开关变化时按 fadeSeconds 淡入淡出。只在运行时生效，编辑期不渲染，避免污染场景。
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [DisallowMultipleComponent]
    public sealed class PlayerRadiusFog : MonoBehaviour
    {
        private static readonly int FogColorId = Shader.PropertyToID("_FogColor");
        private static readonly int NearDistanceId = Shader.PropertyToID("_NearDistance");
        private static readonly int FarDistanceId = Shader.PropertyToID("_FarDistance");
        private static readonly int FalloffId = Shader.PropertyToID("_Falloff");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int CenterId = Shader.PropertyToID("_Center");
        private static readonly int CamPosId = Shader.PropertyToID("_CamPos");
        private static readonly int CamRightId = Shader.PropertyToID("_CamRight");
        private static readonly int CamUpId = Shader.PropertyToID("_CamUp");
        private static readonly int CamForwardId = Shader.PropertyToID("_CamForward");
        private static readonly int HalfHeightId = Shader.PropertyToID("_HalfHeight");
        private static readonly int TanHalfFovId = Shader.PropertyToID("_TanHalfFov");
        private static readonly int OrthographicId = Shader.PropertyToID("_Orthographic");
        private static readonly int AspectId = Shader.PropertyToID("_Aspect");

        [Tooltip("雾的着色器；留空时按名字查找 TopDown/PlayerRadiusFog")]
        [SerializeField] private Shader fogShader;
        [Tooltip("雾的中心；留空时跟随 PlayerTarget.Current（玩家）")]
        [SerializeField] private Transform centerTarget;

        private Camera targetCamera;
        private Material material;

        private float currentOpacity;
        private float targetOpacity;
        private float fadeSeconds = 0.8f;
        private float nearDistance = 14f;
        private float farDistance = 48f;
        private float falloff = 1.4f;
        private Color fogColor = new Color(0.64f, 0.68f, 0.74f, 1f);

        /// <summary>当前实际生效的雾浓度（淡入淡出过程中的值）。</summary>
        public float CurrentOpacity => currentOpacity;

        /// <summary>当前雾中心（世界坐标，跟随玩家）。</summary>
        public Vector3 CurrentCenter { get; private set; }

        /// <summary>此刻是否真的在渲染雾。</summary>
        public bool IsActive => currentOpacity > 0.001f;

        /// <summary>由控制器下发：是否开启、起雾距离、满浓度距离、过渡曲线、浓度、雾色、淡入淡出时长。</summary>
        public void Configure(bool active, float near, float far, float falloffPower, float opacity, Color color, float fade)
        {
            targetOpacity = active ? Mathf.Clamp01(opacity) : 0f;

            nearDistance = Mathf.Max(0f, near);
            farDistance = Mathf.Max(nearDistance + 0.1f, far);
            falloff = Mathf.Clamp(falloffPower, 0.2f, 4f);
            fogColor = color;
            fadeSeconds = Mathf.Max(0f, fade);
        }

        private void OnEnable()
        {
            targetCamera = GetComponent<Camera>();

            if (Application.isPlaying) EnsureMaterial();
        }

        private void OnDisable()
        {
            if (material == null) return;

            if (Application.isPlaying) Destroy(material);
            else DestroyImmediate(material);

            material = null;
        }

        private void LateUpdate()
        {
            if (material == null) return;

            currentOpacity = fadeSeconds <= 0.001f
                ? targetOpacity
                : Mathf.MoveTowards(currentOpacity, targetOpacity, Time.deltaTime / fadeSeconds);

            Transform center = centerTarget != null ? centerTarget : PlayerTarget.Current;
            Vector3 position = center != null
                ? center.position
                : (targetCamera != null ? targetCamera.transform.position : Vector3.zero);

            material.SetVector(CenterId, position);
            CurrentCenter = position;
        }

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            // 编辑期不加雾：Game View 的预览交给时间/天气的光照，避免和场景保存的观感相互干扰
            if (!Application.isPlaying || material == null || targetCamera == null || currentOpacity <= 0.001f)
            {
                Graphics.Blit(source, destination);
                return;
            }

            material.SetColor(FogColorId, fogColor);
            material.SetFloat(NearDistanceId, nearDistance);
            material.SetFloat(FarDistanceId, farDistance);
            material.SetFloat(FalloffId, falloff);
            material.SetFloat(OpacityId, currentOpacity);

            // 每个屏幕像素还原成一条视线再与 y=0 求交得到地面点：正交是平行射线，透视从相机位置发散
            Transform cameraTransform = targetCamera.transform;
            material.SetVector(CamPosId, cameraTransform.position);
            material.SetVector(CamRightId, cameraTransform.right);
            material.SetVector(CamUpId, cameraTransform.up);
            material.SetVector(CamForwardId, cameraTransform.forward);
            material.SetFloat(OrthographicId, targetCamera.orthographic ? 1f : 0f);
            material.SetFloat(HalfHeightId, targetCamera.orthographicSize);
            material.SetFloat(TanHalfFovId, Mathf.Tan(0.5f * targetCamera.fieldOfView * Mathf.Deg2Rad));
            material.SetFloat(AspectId, targetCamera.aspect);

            Graphics.Blit(source, destination, material);
        }

        private void EnsureMaterial()
        {
            if (material != null) return;

            Shader shader = fogShader != null ? fogShader : Shader.Find("TopDown/PlayerRadiusFog");
            if (shader == null)
            {
                Debug.LogWarning("PlayerRadiusFog：找不到 TopDown/PlayerRadiusFog 着色器，玩家周围雾已停用。", this);
                enabled = false;
                return;
            }

            material = new Material(shader)
            {
                name = "PlayerRadiusFog (Runtime)",
                hideFlags = HideFlags.DontSave,
            };
        }
    }
}
