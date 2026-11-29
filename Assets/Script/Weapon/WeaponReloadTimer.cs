using UnityEngine;

namespace TopDown.Weapon
{
    /// <summary>
    /// 换弹计时：只负责「正在换弹 / 进度多少 / 这一帧是否完成」，不关心弹药与表现。
    /// 时间由调用方传入，便于暂停与测试。
    /// </summary>
    public sealed class WeaponReloadTimer
    {
        private float startTime;

        /// <summary>是否处于换弹中。</summary>
        public bool IsReloading { get; private set; }

        /// <summary>换弹进度（0..1）。</summary>
        public float Progress { get; private set; }

        /// <summary>本次换弹总时长（秒）。</summary>
        public float Duration { get; private set; }

        /// <summary>开始一次换弹。</summary>
        public void Start(float now, float duration)
        {
            Duration = Mathf.Max(0.05f, duration);
            startTime = now;
            Progress = 0f;
            IsReloading = true;
        }

        /// <summary>
        /// 推进计时。返回 true 表示「本帧刚刚完成」，调用方应当补满弹匣并广播事件。
        /// </summary>
        public bool Tick(float now)
        {
            if (!IsReloading) return false;

            Progress = Mathf.Clamp01((now - startTime) / Duration);
            if (Progress < 1f) return false;

            IsReloading = false;
            return true;
        }

        /// <summary>打断换弹（切枪、收起武器）。</summary>
        public void Cancel()
        {
            IsReloading = false;
            Progress = 0f;
        }
    }
}
