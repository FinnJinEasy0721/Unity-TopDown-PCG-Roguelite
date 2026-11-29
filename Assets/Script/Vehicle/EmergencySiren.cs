using UnityEngine;

namespace TopDown.Vehicle
{
    /// <summary>
    /// 车辆警笛：用 AudioSource 循环播放一条警笛片段。
    /// 与 <see cref="EmergencyLightController"/> 的灯光完全独立——警灯关着也能只响警笛。
    /// Inspector 里的 Siren Enabled 就是总开关，运行时勾选/取消即时生效（OnValidate 下发）。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))]
    public sealed class EmergencySiren : MonoBehaviour
    {
        [Header("声音")]
        [Tooltip("警笛循环片段")]
        [SerializeField] private AudioClip sirenClip;
        [Tooltip("警笛总开关：取消勾选立刻静音，重新勾选会接着响")]
        [SerializeField] private bool sirenEnabled = true;
        [Tooltip("进入 Play Mode 时自动开始播放；关掉后只能由脚本/Inspector 开关")]
        [SerializeField] private bool playOnAwake = true;
        [SerializeField, Range(0f, 1f)] private float volume = 0.6f;
        [Tooltip("音高，1 = 原速")]
        [SerializeField, Range(0.5f, 2f)] private float pitch = 1f;

        [Header("空间衰减")]
        [Tooltip("0 = 全屏等响，1 = 完全按距离衰减")]
        [SerializeField, Range(0f, 1f)] private float spatialBlend = 1f;
        [SerializeField, Min(0f)] private float minDistance = 4f;
        [SerializeField, Min(0.1f)] private float maxDistance = 60f;
        [SerializeField] private AudioRolloffMode rolloffMode = AudioRolloffMode.Linear;

        private AudioSource source;
        private bool warnedMissingClip;

        /// <summary>警笛此刻是否真的在响。</summary>
        public bool IsPlaying => source != null && source.isPlaying;

        /// <summary>当前总开关状态。</summary>
        public bool SirenEnabled => sirenEnabled;

        /// <summary>当前警笛片段。</summary>
        public AudioClip Clip => sirenClip;

        private void Awake()
        {
            EnsureSource();
            ApplySettings();

            if (sirenEnabled && playOnAwake) StartSiren();
            else StopSiren();
        }

        private void OnValidate()
        {
            EnsureSource();
            if (source == null) return;

            ApplySettings();

            // 运行中在 Inspector 勾选/取消 Siren Enabled 立刻生效
            if (!Application.isPlaying) return;

            if (sirenEnabled && !source.isPlaying) StartSiren();
            else if (!sirenEnabled && source.isPlaying) StopSiren();
        }

        #region 对外接口

        /// <summary>总开关：关掉立刻静音，打开会接着播。</summary>
        public void SetSirenEnabled(bool value)
        {
            sirenEnabled = value;
            if (source == null) return;

            if (value) StartSiren();
            else StopSiren();
        }

        public void TurnOn() => SetSirenEnabled(true);

        public void TurnOff() => SetSirenEnabled(false);

        public void ToggleSiren() => SetSirenEnabled(!sirenEnabled);

        /// <summary>换一条警笛片段，正在播放时会从新片段开头重播。</summary>
        public void SetClip(AudioClip clip)
        {
            sirenClip = clip;
            EnsureSource();
            if (source == null) return;

            source.clip = sirenClip;
            if (IsPlaying) StartSiren();
        }

        [ContextMenu("警笛/开启")]
        private void ContextTurnOn() => TurnOn();

        [ContextMenu("警笛/关闭")]
        private void ContextTurnOff() => TurnOff();

        #endregion

        #region 内部实现

        private void EnsureSource()
        {
            if (source == null) source = GetComponent<AudioSource>();
            if (source == null) source = gameObject.AddComponent<AudioSource>();

            // 播放时机完全由本组件控制，不要让 AudioSource 自己抢跑
            source.playOnAwake = false;
            source.loop = true;
            source.dopplerLevel = 0f;
        }

        private void ApplySettings()
        {
            if (source == null) return;

            source.clip = sirenClip;
            source.loop = true;
            source.volume = Mathf.Clamp01(volume);
            source.pitch = Mathf.Clamp(pitch, 0.5f, 2f);
            source.spatialBlend = Mathf.Clamp01(spatialBlend);
            source.minDistance = Mathf.Max(0f, minDistance);
            source.maxDistance = Mathf.Max(source.minDistance + 0.1f, maxDistance);
            source.rolloffMode = rolloffMode;
        }

        private void StartSiren()
        {
            if (source == null) return;

            if (sirenClip == null)
            {
                if (!warnedMissingClip)
                {
                    warnedMissingClip = true;
                    Debug.LogWarning("EmergencySiren：没有指定警笛片段，警笛不会发声。", this);
                }

                return;
            }

            if (source.clip != sirenClip) source.clip = sirenClip;
            if (!source.isPlaying) source.Play();
        }

        private void StopSiren()
        {
            if (source != null && source.isPlaying) source.Stop();
        }

        #endregion
    }
}
