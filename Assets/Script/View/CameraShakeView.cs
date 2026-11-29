using UnityEngine;

namespace TopDown.View
{
    /// <summary>
    /// 纯视觉镜头抖动：把衰减中的随机偏移写进 <see cref="TopDownCameraFollow.ShakeOffset"/>。
    /// 只改相机位置，不参与任何弹道或命中计算，因此「后坐力不影响子弹落点」由结构保证。
    /// </summary>
    [DefaultExecutionOrder(-10)]
    [DisallowMultipleComponent]
    public sealed class CameraShakeView : MonoBehaviour
    {
        [Tooltip("跟随相机；留空则在本物体上查找")]
        [SerializeField] private TopDownCameraFollow follow;
        [Tooltip("抖动最多把相机推开多少米")]
        [SerializeField, Min(0f)] private float maxOffset = 0.3f;
        [Tooltip("抖动衰减速度，越大停得越快")]
        [SerializeField, Min(0.01f)] private float damping = 16f;
        [Tooltip("武器数据里的抖动量换算成实际位移的倍率（视觉调校用）")]
        [SerializeField, Min(0.1f)] private float strengthScale = 2.5f;

        private float amplitude;

        private void Awake()
        {
            if (follow == null) follow = GetComponent<TopDownCameraFollow>();
        }

        /// <summary>叠加一次抖动（米）。多次调用取较强的那次。</summary>
        public void Shake(float strength)
        {
            if (strength <= 0f) return;

            amplitude = Mathf.Min(maxOffset, Mathf.Max(amplitude, strength * strengthScale));
        }

        private void Update()
        {
            if (amplitude <= 0.0005f)
            {
                amplitude = 0f;
                if (follow != null) follow.ShakeOffset = Vector3.zero;
                return;
            }

            amplitude *= Mathf.Exp(-damping * Time.deltaTime);

            var jitter = new Vector3(
                Random.Range(-1f, 1f),
                Random.Range(-1f, 1f) * 0.6f,
                Random.Range(-1f, 1f));

            if (follow != null) follow.ShakeOffset = jitter * amplitude;
        }

        private void OnDisable()
        {
            amplitude = 0f;
            if (follow != null) follow.ShakeOffset = Vector3.zero;
        }
    }
}
