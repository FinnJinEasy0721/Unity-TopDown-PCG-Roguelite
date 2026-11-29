using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;
using TopDown.Core;

namespace TopDown.View
{
    /// <summary>
    /// 开场运镜导演：从玩家正上方高空俯冲、视野由远收近，落到跟随相机的常规机位。
    /// 它只做两件事——接管 <see cref="TopDownCameraFollow"/> 的机位写入、通过
    /// <see cref="GameplayLock"/> 暂停玩家操作，结束后把机位交还跟随相机。
    /// 跟随相机与玩家逻辑都不引用本组件，删除它开场就退回原来的直接贴位。
    /// </summary>
    [DefaultExecutionOrder(-200)]
    [RequireComponent(typeof(TopDownCameraFollow))]
    [DisallowMultipleComponent]
    public sealed class CameraIntroDirector : MonoBehaviour
    {
        [Header("机位")]
        [Tooltip("开场时相对玩家的偏移。默认几乎在正上方，随进度压到跟随相机的 45° 机位")]
        [SerializeField] private Vector3 startOffset = new Vector3(0f, 26f, -3f);
        [Tooltip("开场视野半高（米），结束时收回到跟随相机的默认视野")]
        [SerializeField, Min(0.1f), FormerlySerializedAs("startOrthographicSize")] private float startViewHalfHeight = 18f;

        [Header("节奏")]
        [Tooltip("整段飞行时长（秒）")]
        [SerializeField, Min(0.01f)] private float duration = 2f;
        [Tooltip("归一化进度曲线，默认缓入缓出")]
        [SerializeField] private AnimationCurve ease = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        [Header("锁定与跳过")]
        [Tooltip("飞行期间暂停玩家的移动、瞄准与开火")]
        [SerializeField] private bool lockPlayerControl = true;
        [Tooltip("允许按任意键或点击鼠标跳过，直接落到结束机位")]
        [SerializeField] private bool allowSkip = true;
        [Tooltip("开场后多久才响应跳过，避免上一次操作漏进来")]
        [SerializeField, Min(0f)] private float skipGraceSeconds = 0.15f;

        private TopDownCameraFollow follow;
        private Camera cachedCamera;
        private Transform target;
        private float elapsed;
        private bool running;

        /// <summary>是否正在播放开场运镜。</summary>
        public bool IsPlaying => running;

        private void Awake()
        {
            follow = GetComponent<TopDownCameraFollow>();
            cachedCamera = GetComponent<Camera>();
            target = follow != null ? follow.Target : null;
            if (target == null) target = PlayerTarget.Current;

            if (follow == null || target == null)
            {
                // 没有可跟随的目标时安静退出，玩家操作不受影响
                enabled = false;
                return;
            }

            Play();
        }

        private void Update()
        {
            if (!running) return;

            if (target == null)
            {
                target = PlayerTarget.Current;
                if (target == null)
                {
                    Finish();
                    return;
                }
            }

            elapsed += Time.deltaTime;

            if (allowSkip && elapsed >= skipGraceSeconds && SkipPressed())
            {
                Skip();
                return;
            }

            if (elapsed >= duration) Finish();
        }

        private void LateUpdate()
        {
            if (running) ApplyPose(Progress);
        }

        private void OnDisable()
        {
            running = false;
            if (follow != null) follow.PoseOverrideActive = false;
            GameplayLock.Release(this);
        }

        /// <summary>重新播放开场（调试与编辑器里重看用）。</summary>
        public void Play()
        {
            if (follow == null) follow = GetComponent<TopDownCameraFollow>();
            if (cachedCamera == null) cachedCamera = GetComponent<Camera>();
            if (follow == null) return;

            if (target == null) target = follow.Target != null ? follow.Target : PlayerTarget.Current;
            if (target == null) return;

            enabled = true;
            running = true;
            elapsed = 0f;
            follow.PoseOverrideActive = true;

            if (lockPlayerControl) GameplayLock.Acquire(this);

            ApplyPose(0f);
        }

        /// <summary>立即结束飞行，直接落到结束机位。</summary>
        public void Skip()
        {
            if (!running) return;

            elapsed = duration;
            ApplyPose(1f);
            Finish();
        }

        private float Progress => duration > 0.01f ? Mathf.Clamp01(elapsed / duration) : 1f;

        private void ApplyPose(float progress)
        {
            if (follow == null || cachedCamera == null || target == null) return;

            AnimationCurve curve = ease;
            float t = curve != null ? Mathf.Clamp01(curve.Evaluate(progress)) : Mathf.SmoothStep(0f, 1f, progress);

            // 起止偏移都套上相机的环绕角度，Q/E 转过的朝向在开场也成立
            Quaternion yaw = Quaternion.Euler(0f, follow.YawDegrees, 0f);
            Vector3 fromOffset = yaw * startOffset;
            Vector3 toOffset = follow.CurrentOffset;

            // 偏移本身做线性插值：方向从近乎垂直转到 45°，位置自然形成一条下坠的弧线
            Vector3 offset = Vector3.Lerp(fromOffset, toOffset, t);
            transform.position = target.position + offset;

            if (offset.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(-offset.normalized, Vector3.up);
            }

            TopDownCameraFollow.ApplyPerspectiveFraming(cachedCamera,
                Mathf.Lerp(startViewHalfHeight, follow.DefaultViewHalfHeight, t), offset.magnitude);
        }

        private void Finish()
        {
            running = false;

            if (follow != null)
            {
                follow.PoseOverrideActive = false;
                follow.SnapToTarget();
            }

            GameplayLock.Release(this);
            enabled = false;
        }

        private static bool SkipPressed()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.anyKey.wasPressedThisFrame) return true;

            Mouse mouse = Mouse.current;
            if (mouse != null &&
                (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame))
            {
                return true;
            }

            Gamepad gamepad = Gamepad.current;
            return gamepad != null && gamepad.buttonSouth.wasPressedThisFrame;
        }
    }
}
