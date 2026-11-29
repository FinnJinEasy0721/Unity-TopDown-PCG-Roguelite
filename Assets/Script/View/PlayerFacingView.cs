using UnityEngine;
using TopDown.Player;

namespace TopDown.View
{
    /// <summary>
    /// 表现层：把 <see cref="PlayerFacingModel"/> 的结果写入骨骼。
    /// 躯干朝向作用在视觉根节点上（连带双腿与双臂），头部只做相对躯干的局部扭转，
    /// 因此「身体与头部夹角不超过 twistLimit」由模型保证，不靠这里再夹一次。
    /// 先于四肢 IK 执行，保证步态与手臂目标用的是本帧的躯干朝向。
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [DisallowMultipleComponent]
    public sealed class PlayerFacingView : MonoBehaviour
    {
        [Tooltip("承担躯干朝向的视觉根节点，静止朝向必须是 +Z")]
        [SerializeField] private Transform visualRoot;
        [Tooltip("头部骨骼，只做相对躯干的扭转；留空则只转身体不转头")]
        [SerializeField] private Transform headBone;

        [Header("转向")]
        [Tooltip("躯干与头部的最大夹角（度）")]
        [SerializeField, Range(0f, 180f)] private float twistLimitDegrees = 75f;
        [Tooltip("躯干转向角速度（度/秒），0 表示瞬间")]
        [SerializeField, Min(0f)] private float bodyTurnSpeedDegreesPerSecond = 720f;
        [Tooltip("头部跟随角速度（度/秒），0 表示瞬间")]
        [SerializeField, Min(0f)] private float headTurnSpeedDegreesPerSecond = 1440f;

        private PlayerFacingModel model;
        private Quaternion headRestRotation = Quaternion.identity;
        private Vector3 moveDirection;
        private Vector3 aimDirection;
        private bool snapped;

        /// <summary>
        /// 躯干是否直接朝瞄准方向。持枪时为 true（躯干、枪口、头三者一致，移动变成侧移/后退）；
        /// 空手时为 false（躯干跟随移动，头部做 ±twistLimit 的扭转）。
        /// </summary>
        public bool BodyFollowsAim { get; set; }

        /// <summary>当前生效的瞄准方向（世界空间水平向量），没有有效瞄准时为 <see cref="Vector3.zero"/>。</summary>
        public Vector3 AimDirection => aimDirection;

        /// <summary>躯干当前朝向（世界 yaw）。</summary>
        public float BodyYaw => model != null ? model.BodyYaw : 0f;

        /// <summary>头部相对躯干的扭转角。</summary>
        public float HeadYawOffset => model != null ? model.HeadYawOffset : 0f;

        public float MaxTwistDegrees => twistLimitDegrees;

        /// <summary>
        /// 由组合根每帧注入：移动方向与瞄准方向均为世界空间水平向量，零向量表示该项本帧无效
        /// （例如没有移动意图、指针解算失败）。
        /// </summary>
        public void SetDirections(Vector3 moveWorldDirection, Vector3 aimWorldDirection)
        {
            moveWorldDirection.y = 0f;
            aimWorldDirection.y = 0f;

            moveDirection = moveWorldDirection.sqrMagnitude > 0.0001f ? moveWorldDirection.normalized : Vector3.zero;
            aimDirection = aimWorldDirection.sqrMagnitude > 0.0001f ? aimWorldDirection.normalized : Vector3.zero;
        }

        private void Awake()
        {
            model = new PlayerFacingModel(twistLimitDegrees, bodyTurnSpeedDegreesPerSecond, headTurnSpeedDegreesPerSecond);
            if (headBone != null) headRestRotation = headBone.localRotation;
        }

        private void LateUpdate()
        {
            if (visualRoot == null || model == null) return;

            if (!snapped)
            {
                model.SnapTo(visualRoot.localEulerAngles.y);
                snapped = true;
            }

            float? moveYaw = moveDirection.sqrMagnitude > 0.0001f ? YawOf(moveDirection) : (float?)null;
            float? aimYaw = aimDirection.sqrMagnitude > 0.0001f ? YawOf(aimDirection) : (float?)null;

            model.BodyFollowsAim = BodyFollowsAim;
            model.Tick(moveYaw, aimYaw, Time.deltaTime);

            visualRoot.localRotation = Quaternion.Euler(0f, model.BodyYaw, 0f);

            if (headBone != null)
            {
                headBone.localRotation = headRestRotation * Quaternion.Euler(0f, model.HeadYawOffset, 0f);
            }
        }

        private static float YawOf(Vector3 direction) => Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
    }
}
