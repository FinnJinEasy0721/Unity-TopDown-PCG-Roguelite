using UnityEngine;

namespace TopDown.Audio
{
    /// <summary>
    /// 交互提示音：拾取成功、医疗箱回血、替换弹窗打开与确认。
    /// 单独一条 2D 音源，并设置 ignoreListenerPause——
    /// 替换弹窗打开时会把 AudioListener 暂停，世界音效停住，但界面提示音仍要能听见。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerInteractionAudio : MonoBehaviour
    {
        [Header("片段（留空则不播）")]
        [SerializeField] private AudioClip pickupClip;
        [SerializeField] private AudioClip healClip;
        [SerializeField] private AudioClip modalOpenClip;
        [SerializeField] private AudioClip selectClip;

        [Header("音量")]
        [SerializeField, Range(0f, 1f)] private float volume = 0.7f;

        private AudioSource source;

        private void Awake()
        {
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.volume = volume;
            source.ignoreListenerPause = true;
        }

        public void PlayPickup() => Play(pickupClip);
        public void PlayHeal() => Play(healClip);
        public void PlayModalOpen() => Play(modalOpenClip);
        public void PlaySelect() => Play(selectClip);

        private void Play(AudioClip clip)
        {
            if (source == null || clip == null) return;
            source.PlayOneShot(clip, volume);
        }
    }
}
