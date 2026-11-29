using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace TopDown.Environment
{
    /// <summary>一天中的时段，只影响视觉。</summary>
    public enum TimeOfDay
    {
        /// <summary>清晨：低角度暖光、薄雾。</summary>
        Dawn = 0,

        /// <summary>上午：明亮偏冷。</summary>
        Morning = 1,

        /// <summary>中午：最高光强、最短阴影。</summary>
        Noon = 2,

        /// <summary>下午：偏暖的斜射光。</summary>
        Afternoon = 3,

        /// <summary>傍晚：橙红低光、长阴影。</summary>
        Dusk = 4,

        /// <summary>午夜：冷蓝月光。</summary>
        Midnight = 5,
    }

    /// <summary>天气类型，只影响视觉，不参与任何玩法判定。</summary>
    public enum WeatherType
    {
        /// <summary>晴天。</summary>
        Sunny = 0,

        /// <summary>阴天：压暗、去饱和、加雾。</summary>
        Cloudy = 1,

        /// <summary>小雨：阴天基础上少量雨滴。</summary>
        LightRain = 2,

        /// <summary>大雨：更暗更灰、密集雨滴。</summary>
        HeavyRain = 3,

        /// <summary>雷雨：大雨 + 相机可见范围内的随机落雷。</summary>
        Thunderstorm = 4,
    }

    /// <summary>单个时段的全部视觉参数。</summary>
    [Serializable]
    public struct TimeOfDayPreset
    {
        public TimeOfDay time;

        [Tooltip("太阳仰角（度）：90 = 正上方，0 = 地平线")]
        public float sunElevation;

        [Tooltip("太阳方位角（度）：绕 Y 轴旋转，决定阴影朝向")]
        public float sunAzimuth;

        public Color sunColor;

        [Min(0f)] public float sunIntensity;

        [Range(0f, 1f)] public float shadowStrength;

        public Color ambientSky;
        public Color ambientEquator;
        public Color ambientGround;

        [Min(0f)] public float ambientIntensity;

        public Color fogColor;

        [Min(0f)] public float fogDensity;

        public Color skyTint;

        [Tooltip("天空盒的地面颜色")]
        public Color groundColor;

        [Min(0f)] public float atmosphereThickness;

        [Min(0f)] public float exposure;

        [Range(0.01f, 0.2f)] public float sunSize;

        [Tooltip("该时段是否点亮场景里的路灯")]
        public bool lampsOn;
    }

    /// <summary>天气对时段预设的修饰量（乘/加），避免为 6×4 组合各写一份配置。</summary>
    [Serializable]
    public struct WeatherPreset
    {
        public WeatherType weather;

        [Range(0f, 1f)] public float sunIntensityMultiplier;

        [Tooltip("0 = 保留原色，1 = 完全去饱和")]
        [Range(0f, 1f)] public float desaturation;

        public Color sunTint;

        [Range(0f, 1f)] public float ambientMultiplier;

        public Color skyTint;

        [Range(0f, 1f)] public float skyTintBlend;

        [Min(0f)] public float atmosphereMultiplier;

        [Min(0f)] public float exposureMultiplier;

        [Min(0f)] public float fogDensityAdd;

        public Color fogTint;

        [Range(0f, 1f)] public float fogTintBlend;

        [Tooltip("0 = 不下雨，1 = 大雨")]
        [Range(0f, 1f)] public float rainIntensity;

        [Tooltip("雷击强度：0 = 不打雷，1 = 按最短间隔、最亮")]
        [Range(0f, 1f)] public float thunderIntensity;
    }

    /// <summary>
    /// 时间与天气控制器：驱动全局渲染状态（太阳光、环境光、雾、天空盒、阴影强度、路灯、雨）。
    /// 只改视觉，不碰玩法逻辑；切换时按 transitionSeconds 平滑插值，编辑期调枚举即时预览。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TimeWeatherController : MonoBehaviour
    {
        private const int TimePresetCount = 6;
        private const int WeatherPresetCount = 5;

        [Header("当前状态")]
        [Tooltip("场景加载后立即生效的时段")]
        [SerializeField] private TimeOfDay timeOfDay = TimeOfDay.Afternoon;
        [Tooltip("场景加载后立即生效的天气")]
        [SerializeField] private WeatherType weather = WeatherType.Sunny;

        [Header("引用")]
        [Tooltip("主方向光；留空时取 RenderSettings.sun 或场景里的 Directional Light")]
        [SerializeField] private Light sun;
        [Tooltip("天空盒材质；留空时克隆当前天空盒（运行时）")]
        [SerializeField] private Material skyMaterial;
        [Tooltip("该时段 lampsOn 为真时点亮这些路灯；留空时自动收集场景里的路灯")]
        [SerializeField] private StreetLampController[] lamps;
        [SerializeField] private bool driveStreetLamps = true;

        [Header("过渡")]
        [Tooltip("切换时段/天气的插值时长（秒）")]
        [SerializeField, Min(0f)] private float transitionSeconds = 1.2f;
        [Tooltip("编辑期拖动枚举是否立刻预览（路灯只在运行时联动，避免改动预制体里的模式）")]
        [SerializeField] private bool previewInEditMode = true;

        [Header("玩家周围雾")]
        [Tooltip("开启后按距离玩家的远近叠加一层雾：近处基本没有，远处逐渐加浓（只在运行时渲染）")]
        [SerializeField] private bool enableRadiusFog = true;
        [Tooltip("雾组件；留空时运行期自动在主相机上查找/添加")]
        [SerializeField] private PlayerRadiusFog radiusFog;
        [Tooltip("开始起雾的距离（米），此范围内完全清晰；45° 俯视 6.5 正交下屏幕可见半径约 10~15m")]
        [SerializeField, Min(0f)] private float radiusFogNear = 5f;
        [Tooltip("达到满浓度的距离（米）")]
        [SerializeField, Min(0.5f)] private float radiusFogFar = 18f;
        [Tooltip("过渡曲线：越大则近处更清澈、远处更快变浓")]
        [SerializeField, Range(0.2f, 4f)] private float radiusFogFalloff = 1.4f;
        [Tooltip("最浓处的雾浓度（0~1）")]
        [SerializeField, Range(0f, 1f)] private float radiusFogOpacity = 0.85f;
        [Tooltip("开关/浓度变化时的淡入淡出时长（秒）")]
        [SerializeField, Min(0f)] private float radiusFogFadeSeconds = 0.8f;

        [Header("雷雨")]
        [Tooltip("两次落雷的间隔范围（秒）；雷雨天气才会触发")]
        [SerializeField, Min(0.2f)] private float thunderIntervalMin = 3.5f;
        [SerializeField, Min(0.2f)] private float thunderIntervalMax = 9f;
        [Tooltip("落雷闪光亮度（点光源强度）")]
        [SerializeField, Min(0f)] private float lightningBrightness = 3.2f;
        [Tooltip("闪光光源的作用范围（米）")]
        [SerializeField, Min(1f)] private float lightningRange = 28f;
        [Tooltip("闪电的高度（米）")]
        [SerializeField, Min(1f)] private float lightningHeight = 20f;
        [Tooltip("闪电线条宽度（米）")]
        [SerializeField, Min(0.01f)] private float lightningWidth = 0.22f;
        [Tooltip("落雷点与玩家的最小距离（米），避免劈在脚下")]
        [SerializeField, Min(0f)] private float lightningMinDistanceFromPlayer = 3f;

        [Header("天气音效")]
        [Tooltip("雨声循环片段；留空则只有雨丝没有声音")]
        [SerializeField] private AudioClip rainClip;
        [Tooltip("大雨时的雨声音量，实际音量随雨强度变化")]
        [SerializeField, Range(0f, 1f)] private float rainVolume = 0.5f;
        [Tooltip("雷声片段；留空则只有闪电没有声音")]
        [SerializeField] private AudioClip thunderClip;
        [Tooltip("雷声音量")]
        [SerializeField, Range(0f, 1f)] private float thunderVolume = 0.75f;

        [Header("时段预设")]
        [SerializeField] private TimeOfDayPreset[] timePresets = CreateDefaultTimePresets();

        [Header("天气预设")]
        [SerializeField] private WeatherPreset[] weatherPresets = CreateDefaultWeatherPresets();

        private TimeOfDayPreset[] timeLookup;
        private WeatherPreset[] weatherLookup;

        private VisualState current;
        private VisualState transitionFrom;
        private VisualState transitionTo;
        private float transitionElapsed;
        private bool transitioning;

        private ProceduralRain rain;
        private ThunderEffect thunder;
        private Camera targetCamera;
        private Material activeSkyMaterial;
        private bool ownsSkyMaterial;
        private bool warnedMissingSkyMaterial;

        private readonly System.Collections.Generic.Dictionary<StreetLampController, StreetLampMode> lampOriginalModes =
            new System.Collections.Generic.Dictionary<StreetLampController, StreetLampMode>();

        /// <summary>当前场景里生效的控制器（方便其它系统调用）。</summary>
        public static TimeWeatherController Active { get; private set; }

        /// <summary>当前时段。</summary>
        public TimeOfDay CurrentTimeOfDay => timeOfDay;

        /// <summary>当前天气。</summary>
        public WeatherType CurrentWeather => weather;

        /// <summary>当前是否处于过渡中。</summary>
        public bool IsTransitioning => transitioning;

        /// <summary>时段或天气变化后触发（过渡开始时）。</summary>
        public event Action<TimeOfDay, WeatherType> Changed;

        private void Awake()
        {
            Active = this;
            ResolveReferences();
            BuildPresetLookup();
            EnsureRain();
            EnsureThunder();
            ApplyInstant();
        }

        private void OnDestroy()
        {
            if (Active == this) Active = null;
            if (ownsSkyMaterial && activeSkyMaterial != null) Destroy(activeSkyMaterial);
        }

        private void OnEnable()
        {
            // 编辑期脚本重载后材质会从磁盘重新加载，这里重放一次，保证天空盒和场景里保存的时段一致
            if (Application.isPlaying || !previewInEditMode) return;

            ResolveReferences();
            BuildPresetLookup();
            ApplyVisualState(ComposeVisualState(timeOfDay, weather));
        }

        private void OnValidate()
        {
            BuildPresetLookup();
            ResolveReferences();

            // 运行期由过渡驱动，Inspector 改值不打断正在进行的插值
            if (Application.isPlaying || !previewInEditMode) return;
            if (!isActiveAndEnabled) return;

            ApplyVisualState(ComposeVisualState(timeOfDay, weather));
        }

        private void Update()
        {
            // 每帧下发一次，方便运行中直接在 Inspector 调距离/浓度；雾色跟随时段与天气
            ApplyRadiusFog(current.fogColor);
            ApplyThunder(current.thunderIntensity);
            ApplyWeatherAudio();

            if (!transitioning) return;

            transitionElapsed += Time.deltaTime;
            float progress = transitionSeconds <= 0.001f ? 1f : Mathf.Clamp01(transitionElapsed / transitionSeconds);
            float t = Mathf.SmoothStep(0f, 1f, progress);

            current = LerpState(transitionFrom, transitionTo, t);
            ApplyVisualState(current);

            if (progress >= 1f)
            {
                transitioning = false;
                current = transitionTo;
                ApplyVisualState(transitionTo);
            }
        }

        #region 对外接口

        /// <summary>切换时段（instant = true 时不做过渡）。</summary>
        public void SetTimeOfDay(TimeOfDay time, bool instant = false) => Set(time, weather, instant);

        /// <summary>切换天气（instant = true 时不做过渡）。</summary>
        public void SetWeather(WeatherType newWeather, bool instant = false) => Set(timeOfDay, newWeather, instant);

        /// <summary>同时设置时段与天气。</summary>
        public void Set(TimeOfDay time, WeatherType newWeather, bool instant = false)
        {
            timeOfDay = time;
            weather = newWeather;
            BeginTransition(instant);
            Changed?.Invoke(timeOfDay, weather);
        }

        /// <summary>按枚举顺序切到下一个时段。</summary>
        public void NextTimeOfDay() => Set((TimeOfDay)(((int)timeOfDay + 1) % TimePresetCount), weather);

        /// <summary>按枚举顺序切到下一个天气。</summary>
        public void NextWeather() => Set(timeOfDay, (WeatherType)(((int)weather + 1) % WeatherPresetCount));

        [ContextMenu("时间/清晨")]
        private void ContextDawn() => SetTimeOfDay(TimeOfDay.Dawn);

        [ContextMenu("时间/上午")]
        private void ContextMorning() => SetTimeOfDay(TimeOfDay.Morning);

        [ContextMenu("时间/中午")]
        private void ContextNoon() => SetTimeOfDay(TimeOfDay.Noon);

        [ContextMenu("时间/下午")]
        private void ContextAfternoon() => SetTimeOfDay(TimeOfDay.Afternoon);

        [ContextMenu("时间/傍晚")]
        private void ContextDusk() => SetTimeOfDay(TimeOfDay.Dusk);

        [ContextMenu("时间/午夜")]
        private void ContextMidnight() => SetTimeOfDay(TimeOfDay.Midnight);

        [ContextMenu("天气/晴天")]
        private void ContextSunny() => SetWeather(WeatherType.Sunny);

        [ContextMenu("天气/阴天")]
        private void ContextCloudy() => SetWeather(WeatherType.Cloudy);

        [ContextMenu("天气/小雨")]
        private void ContextLightRain() => SetWeather(WeatherType.LightRain);

        [ContextMenu("天气/大雨")]
        private void ContextHeavyRain() => SetWeather(WeatherType.HeavyRain);

        [ContextMenu("天气/雷雨")]
        private void ContextThunderstorm() => SetWeather(WeatherType.Thunderstorm);

        [ContextMenu("时间与天气/恢复推荐预设")]
        private void ContextResetPresets()
        {
            timePresets = CreateDefaultTimePresets();
            weatherPresets = CreateDefaultWeatherPresets();
            BuildPresetLookup();
            ApplyInstant();
        }

        #endregion

        #region 状态计算

        private void ApplyInstant()
        {
            current = ComposeVisualState(timeOfDay, weather);
            transitioning = false;
            ApplyVisualState(current);
            ApplyLamps(GetTimePreset(timeOfDay).lampsOn);
        }

        private void BeginTransition(bool instant)
        {
            transitionTo = ComposeVisualState(timeOfDay, weather);
            transitionFrom = current;
            transitionElapsed = 0f;
            transitioning = !instant && Application.isPlaying && transitionSeconds > 0.001f;

            ApplyLamps(GetTimePreset(timeOfDay).lampsOn);

            if (!transitioning)
            {
                current = transitionTo;
                ApplyVisualState(transitionTo);
            }
        }

        private VisualState ComposeVisualState(TimeOfDay time, WeatherType newWeather)
        {
            if (timeLookup == null || weatherLookup == null) BuildPresetLookup();

            TimeOfDayPreset t = timeLookup[Mathf.Clamp((int)time, 0, TimePresetCount - 1)];
            WeatherPreset w = weatherLookup[Mathf.Clamp((int)newWeather, 0, WeatherPresetCount - 1)];

            Color sunColor = t.sunColor * w.sunTint;
            float luminance = sunColor.r * 0.299f + sunColor.g * 0.587f + sunColor.b * 0.114f;
            sunColor = Color.Lerp(sunColor, new Color(luminance, luminance, luminance, sunColor.a), w.desaturation);

            var state = new VisualState
            {
                sunElevation = t.sunElevation,
                sunAzimuth = t.sunAzimuth,
                sunColor = sunColor,
                sunIntensity = t.sunIntensity * w.sunIntensityMultiplier,
                shadowStrength = t.shadowStrength,
                ambientSky = t.ambientSky,
                ambientEquator = t.ambientEquator,
                ambientGround = t.ambientGround,
                ambientIntensity = t.ambientIntensity * w.ambientMultiplier,
                fogColor = Color.Lerp(t.fogColor, w.fogTint, w.fogTintBlend),
                fogDensity = t.fogDensity + w.fogDensityAdd,
                skyTint = Color.Lerp(t.skyTint, w.skyTint, w.skyTintBlend),
                skyGround = Color.Lerp(t.groundColor, w.skyTint, w.skyTintBlend * 0.5f),
                atmosphere = t.atmosphereThickness * w.atmosphereMultiplier,
                exposure = t.exposure * w.exposureMultiplier,
                sunSize = t.sunSize,
                rainIntensity = w.rainIntensity,
                thunderIntensity = w.thunderIntensity,
            };

            return state;
        }

        private static VisualState LerpState(in VisualState a, in VisualState b, float t)
        {
            return new VisualState
            {
                sunElevation = Mathf.LerpAngle(a.sunElevation, b.sunElevation, t),
                sunAzimuth = Mathf.LerpAngle(a.sunAzimuth, b.sunAzimuth, t),
                sunColor = Color.Lerp(a.sunColor, b.sunColor, t),
                sunIntensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t),
                shadowStrength = Mathf.Lerp(a.shadowStrength, b.shadowStrength, t),
                ambientSky = Color.Lerp(a.ambientSky, b.ambientSky, t),
                ambientEquator = Color.Lerp(a.ambientEquator, b.ambientEquator, t),
                ambientGround = Color.Lerp(a.ambientGround, b.ambientGround, t),
                ambientIntensity = Mathf.Lerp(a.ambientIntensity, b.ambientIntensity, t),
                fogColor = Color.Lerp(a.fogColor, b.fogColor, t),
                fogDensity = Mathf.Lerp(a.fogDensity, b.fogDensity, t),
                skyTint = Color.Lerp(a.skyTint, b.skyTint, t),
                skyGround = Color.Lerp(a.skyGround, b.skyGround, t),
                atmosphere = Mathf.Lerp(a.atmosphere, b.atmosphere, t),
                exposure = Mathf.Lerp(a.exposure, b.exposure, t),
                sunSize = Mathf.Lerp(a.sunSize, b.sunSize, t),
                rainIntensity = Mathf.Lerp(a.rainIntensity, b.rainIntensity, t),
                thunderIntensity = Mathf.Lerp(a.thunderIntensity, b.thunderIntensity, t),
            };
        }

        #endregion

        #region 应用

        private void ApplyVisualState(in VisualState state)
        {
            if (sun != null)
            {
                sun.color = state.sunColor;
                sun.intensity = state.sunIntensity;
                sun.shadowStrength = state.shadowStrength;
                sun.transform.rotation = Quaternion.Euler(state.sunElevation, state.sunAzimuth, 0f);
            }

            // 环境光用三段色显式驱动：Skybox 模式的环境光更新时机不可控，夜里会残留白天亮度
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = state.ambientSky;
            RenderSettings.ambientEquatorColor = state.ambientEquator;
            RenderSettings.ambientGroundColor = state.ambientGround;
            RenderSettings.ambientIntensity = state.ambientIntensity;

            RenderSettings.fog = state.fogDensity > 0.0005f;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = state.fogColor;
            RenderSettings.fogDensity = state.fogDensity;

            ApplySkybox(state);

            if (rain != null) rain.SetIntensity(state.rainIntensity);

            ApplyRadiusFog(state.fogColor);
            ApplyThunder(state.thunderIntensity);
            ApplyWeatherAudio();
        }

        /// <summary>把雨声/雷声片段下发给雨与落雷对象（两者都是运行期创建的）。</summary>
        private void ApplyWeatherAudio()
        {
            if (!Application.isPlaying) return;

            if (rain == null) EnsureRain();
            if (rain != null) rain.SetRainAudio(rainClip, rainVolume);

            if (thunder == null) EnsureThunder();
            if (thunder != null) thunder.SetThunderAudio(thunderClip, thunderVolume);
        }

        /// <summary>把落雷参数下发给雷雨效果（强度由天气预设决定）。</summary>
        private void ApplyThunder(float amount)
        {
            if (thunder == null && Application.isPlaying) EnsureThunder();
            if (thunder == null) return;

            thunder.Configure(
                amount,
                thunderIntervalMin,
                thunderIntervalMax,
                lightningBrightness,
                lightningRange,
                lightningHeight,
                lightningWidth,
                lightningMinDistanceFromPlayer);
        }

        /// <summary>把距离/浓度等参数下发给相机上的径向雾（雾色跟随时段/天气）。</summary>
        private void ApplyRadiusFog(Color color)
        {
            if (radiusFog == null && Application.isPlaying) EnsureRadiusFog();
            if (radiusFog == null) return;

            radiusFog.Configure(
                enableRadiusFog,
                radiusFogNear,
                radiusFogFar,
                radiusFogFalloff,
                radiusFogOpacity,
                color,
                radiusFogFadeSeconds);
        }

        private void EnsureRadiusFog()
        {
            Camera camera = targetCamera != null ? targetCamera : Camera.main;
            if (camera == null) return;

            targetCamera = camera;
            radiusFog = camera.GetComponent<PlayerRadiusFog>();
            if (radiusFog == null) radiusFog = camera.gameObject.AddComponent<PlayerRadiusFog>();
        }

        private void ApplySkybox(in VisualState state)
        {
            if (activeSkyMaterial == null)
            {
                WarnMissingSkyMaterial();
                return;
            }

            bool changed = false;
            changed |= SetSkyColor("_SkyTint", state.skyTint);
            changed |= SetSkyColor("_GroundColor", state.skyGround);
            changed |= SetSkyFloat("_AtmosphereThickness", state.atmosphere);
            changed |= SetSkyFloat("_Exposure", state.exposure);
            changed |= SetSkyFloat("_SunSize", state.sunSize);

            if (!changed || Application.isPlaying) return;

#if UNITY_EDITOR
            // 编辑期预览写的是项目内的天空盒副本，标脏让改动跟着保存，重载后观感才和时段一致
            UnityEditor.EditorUtility.SetDirty(activeSkyMaterial);
#endif
        }

        private bool SetSkyColor(string property, Color value)
        {
            if (!activeSkyMaterial.HasProperty(property)) return false;

            Color currentValue = activeSkyMaterial.GetColor(property);
            if (Mathf.Abs(currentValue.r - value.r) < 0.001f &&
                Mathf.Abs(currentValue.g - value.g) < 0.001f &&
                Mathf.Abs(currentValue.b - value.b) < 0.001f)
            {
                return false;
            }

            activeSkyMaterial.SetColor(property, value);
            return true;
        }

        private bool SetSkyFloat(string property, float value)
        {
            if (!activeSkyMaterial.HasProperty(property)) return false;
            if (Mathf.Abs(activeSkyMaterial.GetFloat(property) - value) < 0.0005f) return false;

            activeSkyMaterial.SetFloat(property, value);
            return true;
        }

        private void ApplyLamps(bool on)
        {
            // 路灯联动只在运行时做：编辑期调用会改掉预制体/场景里保存的灯光模式
            if (!Application.isPlaying || !driveStreetLamps) return;

            if (lamps == null || lamps.Length == 0) lamps = FindObjectsOfType<StreetLampController>(true);

            foreach (StreetLampController lamp in lamps)
            {
                if (lamp == null) continue;

                if (!lampOriginalModes.TryGetValue(lamp, out StreetLampMode original))
                {
                    original = lamp.Mode;
                    lampOriginalModes[lamp] = original;
                }

                // 原本是闪烁的保持闪烁，其余按常亮处理
                lamp.SetMode(on
                    ? (original == StreetLampMode.Flicker ? StreetLampMode.Flicker : StreetLampMode.On)
                    : StreetLampMode.Off);
            }
        }

        #endregion

        #region 引用与工具

        private void ResolveReferences()
        {
            if (sun == null)
            {
                if (RenderSettings.sun != null) sun = RenderSettings.sun;
                else
                {
                    foreach (Light light in FindObjectsOfType<Light>(true))
                    {
                        if (light.type != LightType.Directional) continue;
                        sun = light;
                        break;
                    }
                }
            }

            if (sun != null) RenderSettings.sun = sun;

            if (Application.isPlaying)
            {
                // 运行期永远写副本：直接改项目里的 .mat 资产会让退出播放后还留着运行时参数
                if (activeSkyMaterial == null)
                {
                    Material source = skyMaterial != null ? skyMaterial : RenderSettings.skybox;
                    if (source != null && source.shader != null && source.shader.name == "Skybox/Procedural")
                    {
                        activeSkyMaterial = new Material(source)
                        {
                            name = source.name + " (Runtime)",
                            hideFlags = HideFlags.DontSave,
                        };
                        ownsSkyMaterial = true;
                        RenderSettings.skybox = activeSkyMaterial;
                    }
                }
            }
            else
            {
                activeSkyMaterial = skyMaterial;
                if (activeSkyMaterial != null && RenderSettings.skybox != activeSkyMaterial)
                {
                    RenderSettings.skybox = activeSkyMaterial;
                }
            }

            if (lamps == null || lamps.Length == 0) lamps = FindObjectsOfType<StreetLampController>(true);
        }

        private void EnsureRain()
        {
            if (!Application.isPlaying) return;
            if (rain == null) rain = GetComponentInChildren<ProceduralRain>(true);
            if (rain != null) return;

            var rainObject = new GameObject("Rain");
            rainObject.transform.SetParent(transform, false);
            rain = rainObject.AddComponent<ProceduralRain>();
        }

        private void EnsureThunder()
        {
            if (!Application.isPlaying) return;
            if (thunder == null) thunder = GetComponentInChildren<ThunderEffect>(true);
            if (thunder != null) return;

            var thunderObject = new GameObject("Thunder");
            thunderObject.transform.SetParent(transform, false);
            thunder = thunderObject.AddComponent<ThunderEffect>();
        }

        private void WarnMissingSkyMaterial()
        {
            if (warnedMissingSkyMaterial) return;
            warnedMissingSkyMaterial = true;
            Debug.LogWarning("TimeWeatherController：没有可写入的天空盒材质，天空只会随光照变化。请把 Assets/Art/Skyboxes/TimeWeatherSky.mat 拖到 Sky Material。", this);
        }

        private TimeOfDayPreset GetTimePreset(TimeOfDay time)
        {
            if (timeLookup == null) BuildPresetLookup();
            return timeLookup[Mathf.Clamp((int)time, 0, TimePresetCount - 1)];
        }

        private void BuildPresetLookup()
        {
            timeLookup = new TimeOfDayPreset[TimePresetCount];
            Array.Copy(DefaultTimePresets, timeLookup, TimePresetCount);

            if (timePresets != null)
            {
                foreach (TimeOfDayPreset preset in timePresets)
                {
                    int index = (int)preset.time;
                    if (index >= 0 && index < TimePresetCount) timeLookup[index] = preset;
                }
            }

            weatherLookup = new WeatherPreset[WeatherPresetCount];
            Array.Copy(DefaultWeatherPresets, weatherLookup, WeatherPresetCount);

            if (weatherPresets != null)
            {
                foreach (WeatherPreset preset in weatherPresets)
                {
                    int index = (int)preset.weather;
                    if (index >= 0 && index < WeatherPresetCount) weatherLookup[index] = preset;
                }
            }
        }

        /// <summary>一堆应用参数打包后做插值，避免逐项复制粘贴。</summary>
        private struct VisualState
        {
            public float sunElevation;
            public float sunAzimuth;
            public Color sunColor;
            public float sunIntensity;
            public float shadowStrength;
            public Color ambientSky;
            public Color ambientEquator;
            public Color ambientGround;
            public float ambientIntensity;
            public Color fogColor;
            public float fogDensity;
            public Color skyTint;
            public Color skyGround;
            public float atmosphere;
            public float exposure;
            public float sunSize;
            public float rainIntensity;
            public float thunderIntensity;
        }

        #endregion

        #region 默认预设

        private static readonly TimeOfDayPreset[] DefaultTimePresets = CreateDefaultTimePresets();
        private static readonly WeatherPreset[] DefaultWeatherPresets = CreateDefaultWeatherPresets();

        private static TimeOfDayPreset[] CreateDefaultTimePresets()
        {
            return new[]
            {
                new TimeOfDayPreset
                {
                    time = TimeOfDay.Dawn,
                    sunElevation = 14f, sunAzimuth = 78f,
                    sunColor = new Color(1f, 0.74f, 0.48f), sunIntensity = 0.60f, shadowStrength = 0.80f,
                    ambientSky = new Color(0.34f, 0.30f, 0.34f),
                    ambientEquator = new Color(0.23f, 0.20f, 0.21f),
                    ambientGround = new Color(0.09f, 0.08f, 0.07f),
                    ambientIntensity = 0.70f,
                    fogColor = new Color(0.62f, 0.55f, 0.52f), fogDensity = 0.018f,
                    skyTint = new Color(0.62f, 0.52f, 0.55f), groundColor = new Color(0.30f, 0.26f, 0.24f),
                    atmosphereThickness = 1.55f, exposure = 1.20f, sunSize = 0.07f,
                    lampsOn = true,
                },
                new TimeOfDayPreset
                {
                    time = TimeOfDay.Morning,
                    sunElevation = 40f, sunAzimuth = 60f,
                    sunColor = new Color(1f, 0.93f, 0.80f), sunIntensity = 1.05f, shadowStrength = 0.90f,
                    ambientSky = new Color(0.42f, 0.47f, 0.55f),
                    ambientEquator = new Color(0.28f, 0.31f, 0.34f),
                    ambientGround = new Color(0.11f, 0.10f, 0.08f),
                    ambientIntensity = 0.95f,
                    fogColor = new Color(0.68f, 0.72f, 0.78f), fogDensity = 0.008f,
                    skyTint = new Color(0.52f, 0.56f, 0.62f), groundColor = new Color(0.36f, 0.34f, 0.32f),
                    atmosphereThickness = 1.05f, exposure = 1.30f, sunSize = 0.04f,
                    lampsOn = false,
                },
                new TimeOfDayPreset
                {
                    time = TimeOfDay.Noon,
                    sunElevation = 78f, sunAzimuth = 20f,
                    sunColor = new Color(1f, 0.97f, 0.93f), sunIntensity = 1.35f, shadowStrength = 1f,
                    ambientSky = new Color(0.48f, 0.54f, 0.64f),
                    ambientEquator = new Color(0.30f, 0.34f, 0.38f),
                    ambientGround = new Color(0.12f, 0.11f, 0.09f),
                    ambientIntensity = 1.05f,
                    fogColor = new Color(0.70f, 0.75f, 0.82f), fogDensity = 0.005f,
                    skyTint = new Color(0.50f, 0.54f, 0.60f), groundColor = new Color(0.38f, 0.36f, 0.34f),
                    atmosphereThickness = 0.95f, exposure = 1.35f, sunSize = 0.035f,
                    lampsOn = false,
                },
                new TimeOfDayPreset
                {
                    time = TimeOfDay.Afternoon,
                    sunElevation = 45f, sunAzimuth = 330f,
                    sunColor = new Color(1f, 0.90f, 0.74f), sunIntensity = 1.15f, shadowStrength = 0.90f,
                    ambientSky = new Color(0.45f, 0.48f, 0.56f),
                    ambientEquator = new Color(0.29f, 0.30f, 0.33f),
                    ambientGround = new Color(0.11f, 0.10f, 0.08f),
                    ambientIntensity = 0.95f,
                    fogColor = new Color(0.70f, 0.69f, 0.68f), fogDensity = 0.008f,
                    skyTint = new Color(0.53f, 0.55f, 0.58f), groundColor = new Color(0.36f, 0.33f, 0.30f),
                    atmosphereThickness = 1.10f, exposure = 1.30f, sunSize = 0.045f,
                    lampsOn = false,
                },
                new TimeOfDayPreset
                {
                    time = TimeOfDay.Dusk,
                    sunElevation = 8f, sunAzimuth = 288f,
                    sunColor = new Color(1f, 0.50f, 0.26f), sunIntensity = 0.50f, shadowStrength = 0.80f,
                    ambientSky = new Color(0.34f, 0.26f, 0.28f),
                    ambientEquator = new Color(0.22f, 0.17f, 0.17f),
                    ambientGround = new Color(0.08f, 0.06f, 0.05f),
                    ambientIntensity = 0.60f,
                    fogColor = new Color(0.66f, 0.42f, 0.34f), fogDensity = 0.022f,
                    skyTint = new Color(0.72f, 0.42f, 0.32f), groundColor = new Color(0.26f, 0.20f, 0.17f),
                    atmosphereThickness = 1.75f, exposure = 1.15f, sunSize = 0.08f,
                    lampsOn = true,
                },
                new TimeOfDayPreset
                {
                    time = TimeOfDay.Midnight,
                    // 仰角保持在地平线以上：负仰角会让光从地面往上打，阴影会翻过来
                    sunElevation = 52f, sunAzimuth = 250f,
                    sunColor = new Color(0.55f, 0.65f, 0.90f), sunIntensity = 0.18f, shadowStrength = 0.55f,
                    ambientSky = new Color(0.09f, 0.12f, 0.20f),
                    ambientEquator = new Color(0.05f, 0.07f, 0.11f),
                    ambientGround = new Color(0.02f, 0.03f, 0.04f),
                    ambientIntensity = 0.34f,
                    fogColor = new Color(0.08f, 0.10f, 0.16f), fogDensity = 0.016f,
                    skyTint = new Color(0.10f, 0.13f, 0.22f), groundColor = new Color(0.05f, 0.06f, 0.08f),
                    atmosphereThickness = 0.75f, exposure = 0.75f, sunSize = 0.03f,
                    lampsOn = true,
                },
            };
        }

        private static WeatherPreset[] CreateDefaultWeatherPresets()
        {
            return new[]
            {
                new WeatherPreset
                {
                    weather = WeatherType.Sunny,
                    sunIntensityMultiplier = 1f, desaturation = 0f, sunTint = Color.white,
                    ambientMultiplier = 1f,
                    skyTint = Color.white, skyTintBlend = 0f,
                    atmosphereMultiplier = 1f, exposureMultiplier = 1f,
                    fogDensityAdd = 0f, fogTint = Color.white, fogTintBlend = 0f,
                    rainIntensity = 0f,
                },
                new WeatherPreset
                {
                    weather = WeatherType.Cloudy,
                    sunIntensityMultiplier = 0.50f, desaturation = 0.35f, sunTint = new Color(0.92f, 0.94f, 0.97f),
                    ambientMultiplier = 0.88f,
                    skyTint = new Color(0.62f, 0.64f, 0.66f), skyTintBlend = 0.55f,
                    atmosphereMultiplier = 1.45f, exposureMultiplier = 0.90f,
                    fogDensityAdd = 0.006f, fogTint = new Color(0.62f, 0.64f, 0.66f), fogTintBlend = 0.50f,
                    rainIntensity = 0f,
                },
                new WeatherPreset
                {
                    weather = WeatherType.LightRain,
                    sunIntensityMultiplier = 0.36f, desaturation = 0.50f, sunTint = new Color(0.85f, 0.88f, 0.95f),
                    ambientMultiplier = 0.75f,
                    skyTint = new Color(0.50f, 0.52f, 0.55f), skyTintBlend = 0.70f,
                    atmosphereMultiplier = 1.70f, exposureMultiplier = 0.82f,
                    fogDensityAdd = 0.014f, fogTint = new Color(0.54f, 0.56f, 0.60f), fogTintBlend = 0.65f,
                    rainIntensity = 0.35f,
                },
                new WeatherPreset
                {
                    weather = WeatherType.HeavyRain,
                    sunIntensityMultiplier = 0.22f, desaturation = 0.62f, sunTint = new Color(0.78f, 0.82f, 0.90f),
                    ambientMultiplier = 0.60f,
                    skyTint = new Color(0.40f, 0.42f, 0.46f), skyTintBlend = 0.80f,
                    atmosphereMultiplier = 1.90f, exposureMultiplier = 0.72f,
                    fogDensityAdd = 0.030f, fogTint = new Color(0.45f, 0.47f, 0.52f), fogTintBlend = 0.75f,
                    rainIntensity = 1f,
                },
                new WeatherPreset
                {
                    weather = WeatherType.Thunderstorm,
                    sunIntensityMultiplier = 0.16f, desaturation = 0.66f, sunTint = new Color(0.74f, 0.78f, 0.88f),
                    ambientMultiplier = 0.52f,
                    skyTint = new Color(0.34f, 0.36f, 0.42f), skyTintBlend = 0.85f,
                    atmosphereMultiplier = 2.05f, exposureMultiplier = 0.65f,
                    fogDensityAdd = 0.034f, fogTint = new Color(0.40f, 0.42f, 0.48f), fogTintBlend = 0.80f,
                    rainIntensity = 1f,
                    thunderIntensity = 1f,
                },
            };
        }

        #endregion
    }
}
