using UnityEngine;

namespace TopDown.View
{
    /// <summary>
    /// 击杀顿帧：短暂压低 <see cref="Time.timeScale"/>，用不受缩放影响的时间计时，结束后恢复。
    /// 只影响节奏感，不参与任何判定；重复触发取「更长、更低」的那次，不会叠加。
    /// 运行期按需创建，不依赖预制体。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HitStopView : MonoBehaviour
    {
        private static HitStopView instance;

        private float remaining;
        private float appliedScale = 1f;

        /// <summary>当前是否处于顿帧中（调试/验证用）。</summary>
        public static bool IsActive => instance != null && instance.remaining > 0f;

        /// <summary>触发一次顿帧。<paramref name="seconds"/> 使用真实秒数。</summary>
        public static void Play(float seconds, float timeScale)
        {
            if (seconds <= 0f) return;

            if (instance == null)
            {
                var go = new GameObject("HitStop")
                {
                    hideFlags = HideFlags.DontSave,
                };

                instance = go.AddComponent<HitStopView>();
            }

            instance.PlayInternal(seconds, Mathf.Clamp(timeScale, 0.01f, 1f));
        }

        private void PlayInternal(float seconds, float scale)
        {
            appliedScale = remaining > 0f ? Mathf.Min(appliedScale, scale) : scale;
            remaining = Mathf.Max(remaining, seconds);
            Time.timeScale = appliedScale;
        }

        private void Update()
        {
            if (remaining <= 0f) return;

            remaining -= Time.unscaledDeltaTime;
            if (remaining > 0f) return;

            remaining = 0f;
            appliedScale = 1f;
            Time.timeScale = 1f;
        }

        private void OnDisable()
        {
            if (remaining <= 0f) return;

            remaining = 0f;
            appliedScale = 1f;
            Time.timeScale = 1f;
        }
    }
}
