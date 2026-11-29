using UnityEngine;

namespace TopDown.Audio
{
    /// <summary>
    /// 给同一个物体上的 AudioSource 叠加「距离感」：越远越闷（低通）、混响拖尾越重。
    /// 只写 AudioLowPassFilter / AudioReverbFilter 的参数，不碰音量与空间混合，
    /// 避免和 AudioSource 自身的距离衰减叠加成两重衰减。
    /// 距离按水平面（XZ）算：俯视相机离地很高，用三维距离会让所有声源都显得很远。
    /// 混响不走 preset（预设会锁住 reverbLevel，脚本写不进去），而是显式给参数。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))]
    public sealed class SpatialAudioDepth : MonoBehaviour
    {
        [Header("距离低通")]
        [Tooltip("此距离内保持原始高频（不闷）")]
        [SerializeField, Min(0f)] private float nearDistance = 6f;
        [Tooltip("超过此距离后只剩最闷的音色")]
        [SerializeField, Min(0.1f)] private float farDistance = 45f;
        [Tooltip("近处的低通截止频率（Hz），22000 = 不衰减")]
        [SerializeField, Min(100f)] private float nearCutoff = 20000f;
        [Tooltip("最远处的低通截止频率（Hz）")]
        [SerializeField, Min(100f)] private float farCutoff = 1100f;
        [Tooltip("过渡曲线：1 = 线性，越大则越晚开始变闷")]
        [SerializeField, Range(0.2f, 4f)] private float distanceCurve = 1f;
        [Tooltip("参数跟随的平滑速度，避免镜头快速移动时爆音")]
        [SerializeField, Min(0.1f)] private float responseSpeed = 6f;

        [Header("混响拖尾")]
        [SerializeField] private bool enableReverb = true;
        [Tooltip("混响衰减时间（秒）：越大尾音越长")]
        [SerializeField, Range(0.1f, 10f)] private float reverbDecaySeconds = 1.4f;
        [Tooltip("混响延迟（秒）")]
        [SerializeField, Range(0f, 0.1f)] private float reverbDelaySeconds = 0.02f;
        [Tooltip("贴近时的混响电平（dB，-10000 = 完全关掉）")]
        [SerializeField, Range(-10000f, 2000f)] private float nearReverbLevel = -10000f;
        [Tooltip("最远处的混响电平（dB）")]
        [SerializeField, Range(-10000f, 2000f)] private float farReverbLevel = -1600f;

        private AudioLowPassFilter lowPass;
        private AudioReverbFilter reverb;
        private AudioListener listener;

        private float amount = -1f;
        private bool reverbConfigured;

        /// <summary>当前距离归一化量：0 = 贴近，1 = 到达最远。</summary>
        public float DistanceAmount => Mathf.Clamp01(amount);

        /// <summary>当前实际低通截止频率（Hz）。</summary>
        public float CurrentCutoff => lowPass != null ? lowPass.cutoffFrequency : 0f;

        /// <summary>当前实际混响电平（dB）。</summary>
        public float CurrentReverbLevel => reverb != null ? reverb.reverbLevel : 0f;

        private void Awake()
        {
            EnsureFilters();
            ConfigureReverb();
            UpdateAmount(0f, true);
        }

        private void OnValidate()
        {
            // OnValidate 里不能 AddComponent（会报 SendMessage 警告），只刷新已有组件
            if (lowPass == null) lowPass = GetComponent<AudioLowPassFilter>();
            if (reverb == null) reverb = GetComponent<AudioReverbFilter>();
            if (lowPass == null || reverb == null) return;

            reverbConfigured = false;
            ConfigureReverb();
            UpdateAmount(0f, true);
        }

        private void Update()
        {
            UpdateAmount(Time.unscaledDeltaTime, false);
        }

        /// <summary>运行期创建的音源（如落雷）用这个一次性配置，省得做预制体。</summary>
        public void Configure(
            float near,
            float far,
            float nearHz,
            float farHz,
            float curve,
            float decaySeconds,
            float delaySeconds,
            float nearLevel,
            float farLevel)
        {
            nearDistance = Mathf.Max(0f, near);
            farDistance = Mathf.Max(nearDistance + 0.1f, far);
            nearCutoff = Mathf.Max(100f, nearHz);
            farCutoff = Mathf.Max(100f, farHz);
            distanceCurve = Mathf.Clamp(curve, 0.2f, 4f);
            reverbDecaySeconds = Mathf.Clamp(decaySeconds, 0.1f, 10f);
            reverbDelaySeconds = Mathf.Clamp(delaySeconds, 0f, 0.1f);
            nearReverbLevel = Mathf.Clamp(nearLevel, -10000f, 2000f);
            farReverbLevel = Mathf.Clamp(farLevel, -10000f, 2000f);

            reverbConfigured = false;
            EnsureFilters();
            ConfigureReverb();
            UpdateAmount(0f, true);
        }

        private void UpdateAmount(float deltaTime, bool instant)
        {
            if (lowPass == null && reverb == null) return;

            float target = EvaluateDistance();
            if (instant || amount < 0f)
            {
                amount = target;
            }
            else
            {
                // 平滑跟随，避免镜头/声源快速移动时音色突跳
                amount = Mathf.MoveTowards(amount, target, responseSpeed * Mathf.Max(0f, deltaTime));
            }

            float shaped = Mathf.Clamp01(Mathf.Pow(Mathf.Clamp01(amount), distanceCurve));

            if (lowPass != null)
            {
                // 频率按对数插值：听感上比线性插值自然得多
                float cutoff = nearCutoff * Mathf.Pow(farCutoff / nearCutoff, shaped);
                lowPass.cutoffFrequency = Mathf.Clamp(cutoff, 10f, 22000f);
            }

            if (reverb != null)
            {
                reverb.reverbLevel = enableReverb
                    ? Mathf.Lerp(nearReverbLevel, farReverbLevel, shaped)
                    : -10000f;
            }
        }

        private float EvaluateDistance()
        {
            Transform target = ResolveListener();
            if (target == null) return 0f;

            Vector3 delta = transform.position - target.position;
            float distance = new Vector2(delta.x, delta.z).magnitude;
            if (farDistance <= nearDistance) return distance >= farDistance ? 1f : 0f;

            return Mathf.InverseLerp(nearDistance, farDistance, distance);
        }

        private Transform ResolveListener()
        {
            if (listener == null) listener = FindObjectOfType<AudioListener>();
            return listener != null ? listener.transform : null;
        }

        private void EnsureFilters()
        {
            if (lowPass == null) lowPass = GetComponent<AudioLowPassFilter>();
            if (lowPass == null) lowPass = gameObject.AddComponent<AudioLowPassFilter>();

            if (reverb == null) reverb = GetComponent<AudioReverbFilter>();
            if (reverb == null) reverb = gameObject.AddComponent<AudioReverbFilter>();
        }

        /// <summary>显式写入房间混响参数；只有 reverbLevel 由距离逐帧驱动。</summary>
        private void ConfigureReverb()
        {
            if (reverb == null) return;
            if (reverbConfigured) return;
            reverbConfigured = true;

            if (!enableReverb)
            {
                reverb.reverbPreset = AudioReverbPreset.Off;
                return;
            }

            reverb.reverbPreset = AudioReverbPreset.User;
            reverb.dryLevel = 0f;
            reverb.room = -1000f;
            reverb.roomHF = -600f;
            reverb.roomLF = -200f;
            reverb.decayTime = Mathf.Clamp(reverbDecaySeconds, 0.1f, 10f);
            reverb.decayHFRatio = 0.8f;
            reverb.reflectionsLevel = -1500f;
            reverb.reflectionsDelay = 0.01f;
            reverb.reverbDelay = Mathf.Clamp(reverbDelaySeconds, 0f, 0.1f);
            reverb.hfReference = 5000f;
            reverb.diffusion = 100f;
            reverb.density = 100f;
        }
    }
}
