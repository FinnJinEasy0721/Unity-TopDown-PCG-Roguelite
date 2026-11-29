using UnityEngine;
using UnityEngine.Rendering;
using TopDown.View;

namespace TopDown.Environment
{
    /// <summary>路灯灯光状态。</summary>
    public enum StreetLampMode
    {
        /// <summary>关灯。</summary>
        Off = 0,

        /// <summary>常亮。</summary>
        On = 1,

        /// <summary>按闪烁频率亮灭。</summary>
        Flicker = 2,
    }

    /// <summary>
    /// 路灯控制器：在 Inspector 里切换「关灯 / 常亮 / 闪烁」，同时驱动灯泡网格的自发光与灯泡处的光源。
    /// 灯光颜色、亮度、范围、阴影、聚光角度仍然由光源组件自身配置，这里只负责开关和闪烁，
    /// 不重复维护一份灯光参数。编辑期预览用 MaterialPropertyBlock，不会改动预制体里的共享材质。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StreetLampController : MonoBehaviour
    {
        [Header("灯泡")]
        [Tooltip("灯泡渲染器；留空时按名字里的 bulb 自动查找")]
        [SerializeField] private Renderer bulbRenderer;
        [Tooltip("灯泡自发光颜色")]
        [SerializeField] private Color emissionColor = new Color(1f, 0.87f, 0.64f, 1f);
        [Tooltip("自发光强度（HDR），越高越刺眼")]
        [SerializeField, Min(0f)] private float emissionIntensity = 6f;

        [Header("光源")]
        [Tooltip("灯泡处的光源；留空时自动查找子物体")]
        [SerializeField] private Light lampLight;
        [Tooltip("运行时找不到光源时，在灯泡位置补一盏朝下的聚光灯")]
        [SerializeField] private bool createLightIfMissing = true;

        [Header("控制")]
        [Tooltip("关灯 / 常亮 / 闪烁：Inspector 里直接切换即可生效")]
        [SerializeField] private StreetLampMode mode = StreetLampMode.On;
        [Tooltip("闪烁频率（次/秒）：1 = 每秒完整亮灭一次")]
        [SerializeField, Range(0.2f, 15f)] private float flickerFrequency = 2f;

        [Header("体积光与灯泡光晕")]
        [Tooltip("运行时在灯下生成一束渐隐的体积光锥")]
        [SerializeField] private bool createVolumetricShaft = true;
        [Tooltip("光锥长度（米）")]
        [SerializeField, Min(0.5f)] private float shaftLength = 7.5f;
        [Tooltip("光锥张角（度）")]
        [SerializeField, Range(5f, 120f)] private float shaftAngle = 58f;
        [Tooltip("光锥整体亮度（0 关闭）")]
        [SerializeField, Min(0f)] private float shaftIntensity = 0.32f;
        [Tooltip("灯泡处 billboard 光晕的直径（米），0 关闭")]
        [SerializeField, Min(0f)] private float bulbGlowSize = 1.1f;
        [SerializeField, Min(0f)] private float bulbGlowIntensity = 0.5f;

        private MaterialPropertyBlock propertyBlock;
        private float flickerTimer;
        private bool lastOn;
        private bool hasApplied;

        private Renderer shaftRenderer;
        private Material shaftMaterial;
        private Transform shaftTransform;
        private Renderer glowRenderer;
        private Material glowMaterial;
        private Transform glowTransform;
        private static Texture2D glowTexture;
        private static Texture2D beamTexture;

        /// <summary>当前灯光状态。</summary>
        public StreetLampMode Mode => mode;

        /// <summary>灯泡此刻是否亮着（闪烁时随频率变化）。</summary>
        public bool IsOn => lastOn;

        /// <summary>闪烁频率（次/秒）。</summary>
        public float FlickerFrequency
        {
            get => flickerFrequency;
            set => flickerFrequency = Mathf.Clamp(value, 0.2f, 15f);
        }

        private void Awake()
        {
            ResolveReferences();
            PrepareBulbMaterial();
            BuildLampVfx();

            // 天气控制器可能比本组件先 Awake，已经写过一次状态；
            // 这里强制重放一次，保证刚建好的光锥/光晕与当前开关一致
            hasApplied = false;
            ApplyState(mode == StreetLampMode.On);
        }

        private void LateUpdate()
        {
            Camera camera = Camera.main;
            if (camera == null) return;

            // 光柱与光晕都绕竖直轴/朝向相机做 billboard，保证任何视角下都是正面
            if (glowTransform != null && glowRenderer != null && glowRenderer.enabled)
            {
                glowTransform.rotation = camera.transform.rotation;
            }

            if (shaftTransform != null && shaftRenderer != null && shaftRenderer.enabled)
            {
                Transform anchor = shaftTransform.parent;
                if (anchor != null)
                {
                    Vector3 local = anchor.InverseTransformDirection(camera.transform.position - anchor.position);
                    local.z = 0f;

                    if (local.sqrMagnitude > 1e-4f)
                    {
                        float angle = Mathf.Atan2(local.y, local.x) * Mathf.Rad2Deg;
                        shaftTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
                    }
                }
            }
        }

        private void OnDestroy()
        {
            if (shaftMaterial != null) Destroy(shaftMaterial);
            if (glowMaterial != null) Destroy(glowMaterial);
        }

        private void OnValidate()
        {
            // 编辑器里拖枚举/改参数也能立刻看到效果；闪烁在编辑期按「亮」预览
            ResolveReferences();
            ApplyState(mode == StreetLampMode.On);
        }

        private void Update()
        {
            if (mode != StreetLampMode.Flicker)
            {
                flickerTimer = 0f;
                ApplyState(mode == StreetLampMode.On);
                return;
            }

            flickerTimer += Time.deltaTime;
            float period = 1f / Mathf.Max(0.01f, flickerFrequency);
            ApplyState(Mathf.Repeat(flickerTimer, period) < period * 0.5f);
        }

        #region 对外接口

        /// <summary>切换灯光状态。</summary>
        public void SetMode(StreetLampMode newMode)
        {
            mode = newMode;
            flickerTimer = 0f;
            ApplyState(newMode == StreetLampMode.On);
        }

        public void TurnOn() => SetMode(StreetLampMode.On);

        public void TurnOff() => SetMode(StreetLampMode.Off);

        /// <summary>开/关切换：亮着（含闪烁中）就关，关着就常亮。</summary>
        public void Toggle() => SetMode(mode == StreetLampMode.Off ? StreetLampMode.On : StreetLampMode.Off);

        [ContextMenu("路灯/开灯")]
        private void ContextTurnOn() => TurnOn();

        [ContextMenu("路灯/关灯")]
        private void ContextTurnOff() => TurnOff();

        [ContextMenu("路灯/闪烁")]
        private void ContextFlicker() => SetMode(StreetLampMode.Flicker);

        #endregion

        #region 内部实现

        private void ApplyState(bool on)
        {
            if (hasApplied && on == lastOn) return;

            hasApplied = true;
            lastOn = on;

            ApplyBulb(on);
            if (lampLight != null) lampLight.enabled = on;

            // 体积光锥与灯泡光晕跟着开关/闪烁一起亮灭
            if (shaftRenderer != null) shaftRenderer.enabled = on;
            if (glowRenderer != null) glowRenderer.enabled = on;
        }

        private void ApplyBulb(bool on)
        {
            if (bulbRenderer == null) return;

            propertyBlock ??= new MaterialPropertyBlock();
            bulbRenderer.GetPropertyBlock(propertyBlock);
            propertyBlock.SetColor("_EmissionColor", on ? emissionColor * emissionIntensity : Color.black);
            bulbRenderer.SetPropertyBlock(propertyBlock);
        }

        /// <summary>
        /// 自发光贴图要出效果必须开 _EMISSION 关键字。预制体里的灯泡材质已经开了，
        /// 没开时在运行时（只在运行时）取一次材质实例补上，避免影响共享资产。
        /// </summary>
        private void PrepareBulbMaterial()
        {
            if (!Application.isPlaying || bulbRenderer == null) return;

            Material material = bulbRenderer.sharedMaterial;
            if (material == null || !material.HasProperty("_EmissionColor")) return;
            if (material.IsKeywordEnabled("_EMISSION")) return;

            Material instance = bulbRenderer.material;
            instance.EnableKeyword("_EMISSION");
            instance.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }

        private void ResolveReferences()
        {
            if (bulbRenderer == null) bulbRenderer = FindBulbRenderer();
            if (lampLight == null) lampLight = GetComponentInChildren<Light>(true);

            if (lampLight == null && createLightIfMissing && Application.isPlaying)
            {
                lampLight = CreateLampLight();
            }
        }

        private Renderer FindBulbRenderer()
        {
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (renderer != null && renderer.name.ToLowerInvariant().Contains("bulb")) return renderer;
            }

            return null;
        }

        /// <summary>兜底：没配光源时在灯泡位置生成一盏朝下的聚光灯。</summary>
        private Light CreateLampLight()
        {
            var lightObject = new GameObject("LampLight");
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.position = bulbRenderer != null
                ? bulbRenderer.bounds.center
                : transform.position + transform.up * 4.5f;
            lightObject.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = emissionColor;
            light.intensity = 2f;
            light.range = 12f;
            light.spotAngle = 110f;
            light.shadows = LightShadows.None;
            light.enabled = false;
            return light;
        }

        /// <summary>
        /// 运行时生成两件纯视觉物件：沿灯光方向的渐隐光锥，以及灯泡处的 billboard 光晕。
        /// 都挂在灯的层级下，所以灯灭/闪烁时只需要开关渲染器，不用重建。
        /// </summary>
        private void BuildLampVfx()
        {
            if (!Application.isPlaying) return;

            Transform anchor = lampLight != null
                ? lampLight.transform
                : bulbRenderer != null ? bulbRenderer.transform : null;

            if (anchor == null) return;

            if (createVolumetricShaft && shaftIntensity > 0f && shaftMaterial == null)
            {
                float radius = Mathf.Tan(Mathf.Clamp(shaftAngle, 5f, 120f) * 0.5f * Mathf.Deg2Rad) * shaftLength;

                var shaftObject = new GameObject("LampShaft");
                shaftObject.transform.SetParent(anchor, false);
                shaftObject.transform.localPosition = Vector3.zero;
                shaftObject.transform.localRotation = Quaternion.identity;
                shaftObject.transform.localScale = Vector3.one;

                shaftObject.AddComponent<MeshFilter>().sharedMesh = BuildShaftQuad(radius * 2f, shaftLength);

                beamTexture ??= CreateBeamTexture();
                shaftMaterial = RuntimePrimitives.CreateAdditiveMaterial(
                    new Color(emissionColor.r, emissionColor.g, emissionColor.b, shaftIntensity));
                shaftMaterial.mainTexture = beamTexture;

                var renderer = shaftObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = shaftMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = false;

                shaftRenderer = renderer;
                shaftTransform = shaftObject.transform;
            }

            if (bulbGlowSize > 0f && bulbGlowIntensity > 0f && glowMaterial == null)
            {
                Vector3 bulbPosition = bulbRenderer != null ? bulbRenderer.bounds.center : anchor.position;

                var glowObject = new GameObject("LampGlow");
                glowObject.transform.SetParent(transform, false);
                glowObject.transform.position = bulbPosition;
                glowObject.transform.localScale = Vector3.one * bulbGlowSize;

                glowObject.AddComponent<MeshFilter>().sharedMesh = RuntimePrimitives.CreateGlowQuadMesh();

                glowTexture ??= RuntimePrimitives.CreateRadialTexture(64, 0.25f, "LampGlow");

                glowMaterial = RuntimePrimitives.CreateAdditiveMaterial(
                    new Color(emissionColor.r, emissionColor.g, emissionColor.b, bulbGlowIntensity));
                glowMaterial.mainTexture = glowTexture;

                var renderer = glowObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = glowMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = false;

                glowRenderer = renderer;
                glowTransform = glowObject.transform;
            }
        }

        /// <summary>光柱平面：沿灯光本地 +Z 展开、宽度在 X 上的竖直面片，配合光柱贴图使用。</summary>
        private static Mesh BuildShaftQuad(float width, float length)
        {
            float halfWidth = width * 0.5f;

            var mesh = new Mesh { name = "LampShaft" };
            mesh.vertices = new[]
            {
                new Vector3(-halfWidth, 0f, 0f),
                new Vector3(halfWidth, 0f, 0f),
                new Vector3(halfWidth, 0f, length),
                new Vector3(-halfWidth, 0f, length),
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            };
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>光柱贴图：顶部（v=0）收成灯头、底部（v=1）张开并渐隐的柔和光锥。</summary>
        private static Texture2D CreateBeamTexture(int size = 128)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "LampBeam",
            };

            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                float t = y / (float)(size - 1);                       // 0 = 灯头，1 = 地面
                float halfWidth = Mathf.Lerp(0.055f, 0.5f, t);
                float verticalFade = Mathf.Pow(1f - t, 1.15f);

                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs((x + 0.5f) / size - 0.5f);
                    float edge = Mathf.Clamp01(1f - dx / halfWidth);
                    float alpha = Mathf.Pow(edge, 1.35f) * verticalFade;

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha) * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        #endregion
    }
}
