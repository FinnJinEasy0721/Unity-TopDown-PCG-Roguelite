using UnityEngine;
using UnityEngine.Rendering;
using TopDown.View;

namespace TopDown.Environment
{
    /// <summary>
    /// 程序化雨：运行时用代码拼一个跟随相机的粒子雨盒，不依赖任何美术资源。
    /// 只负责发射强度（0..1），颜色/形状/贴图都在内部处理；强度变化会平滑过渡。
    /// 编辑期不创建粒子（避免临时对象被存进场景），进 Play Mode 才会出现。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProceduralRain : MonoBehaviour
    {
        [Header("跟随")]
        [Tooltip("雨盒跟随的目标；留空时跟随主相机")]
        [SerializeField] private Transform followTarget;
        [Tooltip("雨盒中心相对目标的高度（米）")]
        [SerializeField, Min(0f)] private float boxHeight = 8f;
        [Tooltip("雨盒水平尺寸（米），要覆盖整个画面")]
        [SerializeField, Min(1f)] private float boxSize = 30f;

        [Header("雨滴")]
        [SerializeField, Min(0.1f)] private float fallSpeed = 14f;
        [Tooltip("横向风力（米/秒），让雨丝带一点斜度")]
        [SerializeField] private float windSpeed = 1.2f;
        [Tooltip("强度为 1 时的每秒粒子数")]
        [SerializeField, Min(1f)] private float maxEmissionRate = 2200f;
        [SerializeField, Min(1)] private int maxParticles = 4000;
        [SerializeField] private Color rainColor = new Color(0.72f, 0.80f, 0.92f, 0.45f);
        [Tooltip("强度变化的平滑速度")]
        [SerializeField, Min(0.01f)] private float intensityChangeSpeed = 1.6f;

        [Header("雨声")]
        [Tooltip("雨声循环片段；留空则只有雨丝没有声音")]
        [SerializeField] private AudioClip rainClip;
        [Tooltip("强度为 1 时的雨声音量；实际音量随强度平方根变化")]
        [SerializeField, Range(0f, 1f)] private float rainVolume = 0.5f;

        private ParticleSystem system;
        private ParticleSystem.EmissionModule emission;
        private ParticleSystem.MainModule main;
        private Material rainMaterial;
        private Texture2D rainTexture;
        private AudioSource rainAudio;

        private Camera targetCamera;
        private float intensity;
        private float targetIntensity;
        private float appliedIntensity = -1f;

        /// <summary>当前平滑后的发射强度（0..1）。</summary>
        public float Intensity => intensity;

        /// <summary>设置目标发射强度（0 = 停雨，1 = 大雨），实际强度会平滑逼近。</summary>
        public void SetIntensity(float value) => targetIntensity = Mathf.Clamp01(value);

        /// <summary>
        /// 指定雨盒跟随的目标；传 null 时回落到主相机。
        /// 主菜单这类固定机位场景应传一个静止的锚点，避免雨盒跟着相机移动。
        /// </summary>
        public void SetFollowTarget(Transform target) => followTarget = target;

        /// <summary>
        /// 运行时调整雨盒的覆盖范围。游戏内 30m 足够，但主菜单的正交相机视野宽得多，
        /// 需要更大的盒子才不会只下雨在画面中央。
        /// </summary>
        public void SetBoxSize(float size, float height)
        {
            boxSize = Mathf.Max(1f, size);
            boxHeight = Mathf.Max(0f, height);

            if (system == null) return;

            ParticleSystem.ShapeModule shape = system.shape;
            shape.scale = new Vector3(boxSize, 0.05f, boxSize);
        }

        /// <summary>由时间天气控制器下发雨声片段与最大音量；每帧调用也安全。</summary>
        public void SetRainAudio(AudioClip clip, float maxVolume)
        {
            rainVolume = Mathf.Clamp01(maxVolume);

            if (rainClip != clip)
            {
                rainClip = clip;
                EnsureRainAudio();

                if (rainAudio != null)
                {
                    rainAudio.clip = rainClip;
                    // 换片段时从新片段开头重来，避免残留上一段的播放位置
                    if (rainAudio.isPlaying) rainAudio.Stop();
                }
            }

            ApplyRainAudio();
        }

        private void Awake() => Build();

        private void LateUpdate()
        {
            if (system == null) return;

            Transform target = ResolveFollowTarget();
            if (target != null)
            {
                Vector3 position = target.position;
                transform.position = new Vector3(position.x, position.y + boxHeight, position.z);
            }

            if (Mathf.Approximately(intensity, targetIntensity)) return;

            intensity = Mathf.MoveTowards(intensity, targetIntensity, intensityChangeSpeed * Time.unscaledDeltaTime);
            ApplyIntensity();
        }

        private void OnDestroy()
        {
            if (!Application.isPlaying) return;
            if (rainMaterial != null) Destroy(rainMaterial);
            if (rainTexture != null) Destroy(rainTexture);
        }

        private void Build()
        {
            system = GetComponent<ParticleSystem>();
            if (system == null) system = gameObject.AddComponent<ParticleSystem>();

            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            main = system.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.0f);
            main.startSpeed = 0f;
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(0.012f, 0.022f);
            main.startSizeY = new ParticleSystem.MinMaxCurve(0.30f, 0.55f);
            main.startSizeZ = 0.02f;
            // 屏幕空间轻微倾斜，别让雨丝全部笔直
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.14f, 0.14f);
            main.startColor = rainColor;
            main.maxParticles = Mathf.Max(1, maxParticles);
            main.gravityModifier = 0f;

            emission = system.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(boxSize, 0.05f, boxSize);

            ParticleSystem.VelocityOverLifetimeModule velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            // 三个轴必须使用同一种曲线模式，否则 Unity 会报 "Particle Velocity curves must all be in the same mode"
            velocity.x = new ParticleSystem.MinMaxCurve(windSpeed * 0.75f, windSpeed * 1.25f);
            velocity.y = new ParticleSystem.MinMaxCurve(-fallSpeed * 1.15f, -fallSpeed * 0.85f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            var particleRenderer = system.GetComponent<ParticleSystemRenderer>();
            particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            particleRenderer.alignment = ParticleSystemRenderSpace.View;
            particleRenderer.shadowCastingMode = ShadowCastingMode.Off;
            particleRenderer.receiveShadows = false;
            particleRenderer.sharedMaterial = CreateRainMaterial();

            transform.rotation = Quaternion.identity;
            transform.localScale = Vector3.one;

            system.Play();
            EnsureRainAudio();
            ApplyIntensity();
        }

        private void ApplyIntensity()
        {
            if (system == null) return;

            float value = Mathf.Clamp01(intensity);
            if (Mathf.Abs(value - appliedIntensity) < 0.001f) return;
            appliedIntensity = value;

            emission.rateOverTime = maxEmissionRate * value;

            Color color = rainColor;
            color.a = rainColor.a * Mathf.Lerp(0.6f, 1f, value);
            main.startColor = color;

            if (value <= 0.001f)
            {
                if (system.isEmitting) system.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            else if (!system.isEmitting)
            {
                system.Play();
            }

            ApplyRainAudio();
        }

        private void EnsureRainAudio()
        {
            if (rainAudio == null) rainAudio = GetComponent<AudioSource>();
            if (rainAudio == null) rainAudio = gameObject.AddComponent<AudioSource>();

            // 雨声是跟随玩家的环境声，不做空间化
            rainAudio.playOnAwake = false;
            rainAudio.loop = true;
            rainAudio.spatialBlend = 0f;
            rainAudio.dopplerLevel = 0f;
            rainAudio.volume = 0f;
            rainAudio.clip = rainClip;
        }

        /// <summary>雨声音量随强度用平方根变化：小雨也能听见，大雨不会过响。</summary>
        private void ApplyRainAudio()
        {
            if (rainAudio == null) return;

            float value = Mathf.Clamp01(intensity);
            rainAudio.volume = rainVolume * Mathf.Sqrt(value);

            if (rainClip == null || value <= 0.01f)
            {
                if (rainAudio.isPlaying) rainAudio.Stop();
                return;
            }

            if (!rainAudio.isPlaying) rainAudio.Play();
        }

        private Transform ResolveFollowTarget()
        {
            if (followTarget != null) return followTarget;
            if (targetCamera == null) targetCamera = Camera.main;
            return targetCamera != null ? targetCamera.transform : null;
        }

        private Material CreateRainMaterial()
        {
            rainTexture = CreateStreakTexture();

            // 复用项目里的无光照材质工厂（Sprites/Default，透明双面），避免依赖美术资源
            rainMaterial = RuntimePrimitives.CreateUnlitMaterial(rainColor);
            rainMaterial.name = "RainStreak (Runtime)";
            rainMaterial.mainTexture = rainTexture;
            rainMaterial.hideFlags = HideFlags.DontSave;
            return rainMaterial;
        }

        /// <summary>竖条雨丝贴图：两端渐隐、左右压边，避免看到方块。</summary>
        private static Texture2D CreateStreakTexture()
        {
            const int width = 8;
            const int height = 48;

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "RainStreak",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };

            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float v = y / (height - 1f);
                float verticalFade = Mathf.Sin(v * Mathf.PI);

                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width * 2f - 1f;
                    float horizontalFade = 1f - Mathf.Clamp01(Mathf.Abs(u));
                    float alpha = Mathf.Clamp01(verticalFade * horizontalFade * 1.2f);
                    pixels[y * width + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
