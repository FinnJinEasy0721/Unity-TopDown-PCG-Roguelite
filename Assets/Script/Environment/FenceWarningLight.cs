using System;
using UnityEngine;
using UnityEngine.Rendering;
using TopDown.View;

namespace TopDown.Environment
{
    /// <summary>铁丝网警灯的闪烁方式。</summary>
    public enum FenceLightPattern
    {
        /// <summary>关闭。</summary>
        Off = 0,

        /// <summary>常亮。</summary>
        Steady = 1,

        /// <summary>按频率均匀亮灭。</summary>
        Blink = 2,

        /// <summary>连闪两下再停顿（警戒灯观感）。</summary>
        DoubleFlash = 3,
    }

    /// <summary>警灯的配置快照：由 <see cref="ProceduralFence"/> 统一下发，每段各自保存一份。</summary>
    [Serializable]
    public struct FenceLightConfig
    {
        [Tooltip("这一段是否安装了警灯")]
        public bool installed;

        [Tooltip("警灯是否点亮")]
        public bool lit;

        public FenceLightPattern pattern;

        public Color color;

        [Tooltip("闪烁频率（次/秒）")]
        public float blinkHz;

        [Tooltip("点光源范围（米）")]
        public float range;

        [Tooltip("点光源强度")]
        public float intensity;

        [Tooltip("灯箱自发光强度（HDR）")]
        public float emissionIntensity;

        [Tooltip("光晕面片直径（米），0 关闭")]
        public float glowSize;

        [Tooltip("光晕亮度")]
        public float glowIntensity;
    }

    /// <summary>
    /// 铁丝网上的警示灯：驱动灯箱网格的自发光、点光源与 billboard 光晕。
    /// 灯箱几何由 <see cref="ProceduralFence"/> 生成，这里只负责开关与闪烁，
    /// 所以在 Inspector 里改这一段的状态、或者运行时统一开关都只走这一处。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FenceWarningLight : MonoBehaviour
    {
        [SerializeField] private Renderer lampRenderer;
        [SerializeField] private Light lampLight;
        [SerializeField] private FenceLightConfig config;

        private MaterialPropertyBlock propertyBlock;
        private Renderer glowRenderer;
        private Material glowMaterial;
        private Transform glowTransform;
        private float timer;
        private bool lastOn;
        private bool hasApplied;

        private static Texture2D glowTexture;

        /// <summary>这一段装了灯（灯箱存在）。</summary>
        public bool Installed => config.installed;

        /// <summary>配置里的开关状态（不随闪烁变化）。</summary>
        public bool IsLit => config.installed && config.lit && config.pattern != FenceLightPattern.Off;

        /// <summary>此刻灯是否真的亮着（闪烁时随频率变化）。</summary>
        public bool IsOn => lastOn;

        public FenceLightPattern Pattern => config.pattern;
        public Color LightColor => config.color;

        private void Awake()
        {
            ResolveReferences();
            PrepareLampMaterial();
            BuildGlow();

            // 场景加载时灯箱可能已经由父级写过一次状态，这里强制重放，保证光晕与开关一致
            hasApplied = false;
            ApplyState(IsLit);
        }

        private void Update()
        {
            if (!config.installed)
            {
                ApplyState(false);
                return;
            }

            if (config.pattern == FenceLightPattern.Off || !config.lit)
            {
                timer = 0f;
                ApplyState(false);
                return;
            }

            timer += Time.deltaTime;
            ApplyState(EvaluatePattern());
        }

        private void LateUpdate()
        {
            if (glowTransform == null || glowRenderer == null || !glowRenderer.enabled) return;

            Camera camera = Camera.main;
            if (camera != null) glowTransform.rotation = camera.transform.rotation;
        }

        private void OnDestroy()
        {
            if (glowMaterial != null) Destroy(glowMaterial);
        }

        private void OnValidate()
        {
            ResolveReferences();
            ApplyState(IsLit);
        }

        #region 对外接口

        /// <summary>点亮/熄灭这一段（Off 与 Steady 之间切换，闪烁模式保持不动时会恢复）。</summary>
        public void SetLit(bool on)
        {
            if (!config.installed) return;

            config.lit = on;
            if (!on)
            {
                config.pattern = FenceLightPattern.Off;
            }
            else if (config.pattern == FenceLightPattern.Off)
            {
                config.pattern = FenceLightPattern.Steady;
            }

            timer = 0f;
            hasApplied = false;
            ApplyState(IsLit);
        }

        public void SetPattern(FenceLightPattern pattern)
        {
            config.pattern = pattern;
            config.lit = pattern != FenceLightPattern.Off;
            timer = 0f;
            hasApplied = false;
            ApplyState(IsLit);
        }

        /// <summary>由 <see cref="ProceduralFence"/> 在重建时下发配置。</summary>
        public void Configure(in FenceLightConfig newConfig)
        {
            config = newConfig;
            ResolveReferences();
            PrepareLampMaterial();
            BuildGlow();
            ApplyGlowSettings();

            timer = 0f;
            hasApplied = false;
            ApplyState(IsLit);
        }

        #endregion

        #region 内部实现

        private bool EvaluatePattern()
        {
            switch (config.pattern)
            {
                case FenceLightPattern.Steady:
                    return true;

                case FenceLightPattern.Blink:
                    float period = 1f / Mathf.Max(0.1f, config.blinkHz);
                    return Mathf.Repeat(timer, period) < period * 0.5f;

                case FenceLightPattern.DoubleFlash:
                {
                    // 0.09s 亮 → 0.10s 灭 → 0.09s 亮 → 停顿
                    float cycle = Mathf.Max(0.6f, 1.1f / Mathf.Max(0.1f, config.blinkHz * 0.4f));
                    float t = Mathf.Repeat(timer, cycle);
                    return t < 0.09f || (t >= 0.19f && t < 0.28f);
                }

                default:
                    return false;
            }
        }

        private void ApplyState(bool on)
        {
            if (hasApplied && on == lastOn) return;

            hasApplied = true;
            lastOn = on;

            ApplyEmission(on);
            if (lampLight != null) lampLight.enabled = on;
            if (glowRenderer != null) glowRenderer.enabled = on;
        }

        private void ApplyEmission(bool on)
        {
            if (lampRenderer == null) return;

            propertyBlock ??= new MaterialPropertyBlock();
            lampRenderer.GetPropertyBlock(propertyBlock);
            propertyBlock.SetColor("_EmissionColor", on ? config.color * config.emissionIntensity : Color.black);
            lampRenderer.SetPropertyBlock(propertyBlock);
        }

        /// <summary>自发光必须有 _EMISSION 关键字；预制体材质没开时在运行时补上。</summary>
        private void PrepareLampMaterial()
        {
            if (!Application.isPlaying || lampRenderer == null) return;

            Material material = lampRenderer.sharedMaterial;
            if (material == null || !material.HasProperty("_EmissionColor")) return;
            if (material.IsKeywordEnabled("_EMISSION")) return;

            Material instance = lampRenderer.material;
            instance.EnableKeyword("_EMISSION");
            instance.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }

        private void ResolveReferences()
        {
            if (lampRenderer == null) lampRenderer = GetComponent<Renderer>();
            if (lampLight == null) lampLight = GetComponent<Light>();
        }

        /// <summary>运行时补一个面向相机的加法光晕，让灯在远处也能被看见。</summary>
        private void BuildGlow()
        {
            if (!Application.isPlaying || glowMaterial != null) return;
            if (config.glowSize <= 0.01f || config.glowIntensity <= 0.001f) return;

            var glowObject = new GameObject("Glow");
            glowObject.transform.SetParent(transform, false);
            glowObject.transform.localPosition = Vector3.zero;
            glowObject.transform.localScale = Vector3.one * config.glowSize;

            glowObject.AddComponent<MeshFilter>().sharedMesh = RuntimePrimitives.CreateGlowQuadMesh();

            glowTexture ??= RuntimePrimitives.CreateRadialTexture(64, 0.3f, "FenceLampGlow");

            glowMaterial = RuntimePrimitives.CreateAdditiveMaterial(config.color * config.glowIntensity);
            glowMaterial.mainTexture = glowTexture;

            var renderer = glowObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = glowMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;

            glowRenderer = renderer;
            glowTransform = glowObject.transform;
        }

        private void ApplyGlowSettings()
        {
            if (glowTransform != null) glowTransform.localScale = Vector3.one * Mathf.Max(0f, config.glowSize);
            if (glowMaterial != null) glowMaterial.color = config.color * Mathf.Max(0f, config.glowIntensity);
        }

        #endregion
    }
}
