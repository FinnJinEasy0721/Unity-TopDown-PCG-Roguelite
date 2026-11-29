using UnityEngine;

namespace TopDown.UI.Pause
{
    /// <summary>
    /// 暂停菜单的音效播放器。暂停时 <see cref="AudioListener.pause"/> 为真，
    /// 所以音频源必须设置 <c>ignoreListenerPause</c>，否则菜单自己也会静音。
    /// 音量跟随选项里的「音效」滑杆，与游戏内音效共用同一个存档值。
    /// </summary>
    public sealed class PauseAudio
    {
        private readonly GameObject owner;
        private readonly AudioSource source;

        private readonly AudioClip hover;
        private readonly AudioClip click;
        private readonly AudioClip back;
        private readonly AudioClip open;
        private readonly AudioClip close;

        public PauseAudio(
            Transform parent,
            AudioClip hoverClip,
            AudioClip clickClip,
            AudioClip backClip,
            AudioClip openClip,
            AudioClip closeClip)
        {
            hover = hoverClip;
            click = clickClip;
            back = backClip;
            open = openClip;
            close = closeClip;

            owner = new GameObject("PauseAudio", typeof(AudioSource));
            owner.transform.SetParent(parent, false);

            source = owner.GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;
            source.volume = 1f;
            source.ignoreListenerPause = true;
        }

        public void PlayHover() => Play(hover, 0.35f);
        public void PlayClick() => Play(click, 0.75f);
        public void PlayBack() => Play(back, 0.65f);
        public void PlayOpen() => Play(open, 0.85f);
        public void PlayClose() => Play(close, 0.65f);

        public void Dispose()
        {
            if (owner != null) Object.Destroy(owner);
        }

        private void Play(AudioClip clip, float scale)
        {
            if (clip == null || source == null) return;

            float volume = Mathf.Clamp01(MenuOptions.SfxVolume) * scale;
            if (volume <= 0.0001f) return;

            source.PlayOneShot(clip, volume);
        }
    }
}
