using UnityEngine;
using TopDown.Core;

namespace TopDown.View
{
    /// <summary>
    /// 表现层：程序化驱动四肢。模型没有动画片段，腿用双骨 IK 把脚放到步态轨迹上，
    /// 屈膝、抬脚与髋部起伏都由这一条约束自然产生；空手时手臂同样用 IK 摆到身体两侧并随步伐摆动，
    /// 持枪时由 <see cref="TopDown.Weapon.PlayerWeaponView"/> 接管手臂（<see cref="SwingArms"/> 置 false）。
    /// 所有姿势都描述在视觉根的局部空间里，因此持枪侧移、倒退时步态仍沿实际移动方向展开。
    /// </summary>
    [DefaultExecutionOrder(10)]
    [DisallowMultipleComponent]
    public sealed class ProceduralLimbAnimator : MonoBehaviour
    {
        [Header("骨骼")]
        [Tooltip("承担躯干朝向的视觉根节点，步态与手臂目标都相对它计算")]
        [SerializeField] private Transform visualRoot;
        [SerializeField] private Transform hips;
        [SerializeField] private Transform leftUpperLeg;
        [SerializeField] private Transform leftLowerLeg;
        [SerializeField] private Transform leftFoot;
        [SerializeField] private Transform rightUpperLeg;
        [SerializeField] private Transform rightLowerLeg;
        [SerializeField] private Transform rightFoot;
        [SerializeField] private Transform leftUpperArm;
        [SerializeField] private Transform leftLowerArm;
        [SerializeField] private Transform leftHand;
        [SerializeField] private Transform rightUpperArm;
        [SerializeField] private Transform rightLowerArm;
        [SerializeField] private Transform rightHand;

        [Header("步态")]
        [Tooltip("一个完整摆动周期对应的位移（米），越大步频越慢")]
        [SerializeField, Min(0.1f)] private float strideLength = 1.8f;
        [Tooltip("走路时单脚前后移动的总距离（米）")]
        [SerializeField, Min(0f)] private float walkStrideMeters = 0.36f;
        [Tooltip("奔跑时单脚前后移动的总距离（米）")]
        [SerializeField, Min(0f)] private float runStrideMeters = 0.58f;
        [Tooltip("走路时抬脚高度（米）")]
        [SerializeField, Min(0f)] private float walkLiftMeters = 0.075f;
        [Tooltip("奔跑时抬脚高度（米）")]
        [SerializeField, Min(0f)] private float runLiftMeters = 0.16f;
        [Tooltip("步幅撑开时髋部最多下沉多少（米），避免腿被拉伸")]
        [SerializeField, Range(0f, 0.3f)] private float maxHipDrop = 0.10f;
        [Tooltip("走路速度参考值，用于把速度映射到摆幅")]
        [SerializeField, Min(0.01f)] private float walkSpeedHint = 3f;
        [Tooltip("奔跑速度参考值，用于把速度映射到摆幅")]
        [SerializeField, Min(0.01f)] private float runSpeedHint = 5f;
        [Tooltip("摆幅插值速度，越大切换越干脆")]
        [SerializeField, Min(0f)] private float amplitudeBlendSpeed = 12f;

        [Header("空手手臂")]
        [Tooltip("肩膀到手的下垂距离（米），略小于臂长以保持肘部微弯")]
        [SerializeField, Min(0f)] private float armIdleDrop = 0.49f;
        [Tooltip("手相对肩膀向外的距离（米）")]
        [SerializeField, Min(0f)] private float armIdleOutward = 0.05f;
        [Tooltip("手相对肩膀向前的距离（米）")]
        [SerializeField, Min(0f)] private float armIdleForward = 0.03f;
        [Tooltip("走路时手臂前后摆动幅度（米）")]
        [SerializeField, Min(0f)] private float walkArmSwingMeters = 0.10f;
        [Tooltip("奔跑时手臂前后摆动幅度（米）")]
        [SerializeField, Min(0f)] private float runArmSwingMeters = 0.18f;
        [Tooltip("肘部相对肩膀的偏向（角色空间：X 右、Y 上、Z 前）")]
        [SerializeField] private Vector3 elbowPoleOffset = new Vector3(0.28f, -0.32f, -0.22f);

        private ILocomotionState locomotion;
        private float phase;
        private float amplitude;
        private float hipDrop;
        private bool deathActive;
        private float deathProgress;
        private Vector3 deathRootPosition;
        private Quaternion deathRootRotation;

        private Vector3 restHipsLocalPosition;
        private Vector3 restHipLocal;
        private Vector3 restFootLocalLeft;
        private Vector3 restFootLocalRight;
        private Quaternion restFootRotationLeft;
        private Quaternion restFootRotationRight;
        private Quaternion restUpperLegLeft, restLowerLegLeft;
        private Quaternion restUpperLegRight, restLowerLegRight;
        private float upperLegLength;
        private float lowerLegLength;

        /// <summary>当前摆动相位（弧度），供调试与测试读取。</summary>
        public float Phase => phase;

        /// <summary>手臂是否参与摆动。持枪时由武器表现层关闭，手臂改由持枪姿势驱动。</summary>
        public bool SwingArms { get; set; } = true;

        /// <summary>是否正在播放死亡姿态（此时步态完全让位）。</summary>
        public bool IsDeathActive => deathActive;

        /// <summary>承担躯干朝向的视觉根节点（死亡演出与调试用）。</summary>
        public Transform VisualRoot => visualRoot;

        /// <summary>
        /// 进入死亡姿态：记录当前的躯干朝向与髋部位置，之后由 <see cref="SetDeathProgress"/>
        /// 驱动「跪倒 → 侧扑倒地」。调用方负责先把朝向表现关掉，否则两边会抢视觉根。
        /// </summary>
        public void BeginDeath()
        {
            if (deathActive || visualRoot == null) return;

            deathActive = true;
            deathProgress = 0f;
            amplitude = 0f;
            hipDrop = 0f;
            deathRootPosition = visualRoot.localPosition;
            deathRootRotation = visualRoot.localRotation;
        }

        /// <summary>死亡姿态进度（0 = 站立，1 = 完全倒地）。</summary>
        public void SetDeathProgress(float value) => deathProgress = Mathf.Clamp01(value);

        /// <summary>退出死亡姿态（重生时用；失败模式不会走到这里）。</summary>
        public void EndDeath()
        {
            if (!deathActive) return;

            deathActive = false;
            deathProgress = 0f;
            if (visualRoot != null)
            {
                visualRoot.localPosition = deathRootPosition;
                visualRoot.localRotation = deathRootRotation;
            }
            RestoreLegs();
        }

        /// <summary>由组合根注入速度状态，表现层不反向依赖具体 Motor。</summary>
        public void Bind(ILocomotionState state) => locomotion = state;

        /// <summary>由组合根按移动配置校准速度区间，避免两处硬编码速度。</summary>
        public void SetSpeedRange(float walkSpeed, float runSpeed)
        {
            walkSpeedHint = Mathf.Max(0.01f, walkSpeed);
            runSpeedHint = Mathf.Max(walkSpeedHint, runSpeed);
        }

        private void Awake() => CaptureRestPose();

        private void OnEnable() => CaptureRestPose();

        private void LateUpdate()
        {
            if (visualRoot == null || hips == null) return;

            if (deathActive)
            {
                ApplyDeathPose(deathProgress);
                return;
            }

            float speed = locomotion != null ? locomotion.HorizontalSpeed : 0f;
            float speed01 = Mathf.InverseLerp(walkSpeedHint, runSpeedHint, speed);
            float targetAmplitude = speed > 0.05f ? 1f : 0f;

            amplitude = amplitudeBlendSpeed <= 0f
                ? targetAmplitude
                : Mathf.Lerp(amplitude, targetAmplitude, 1f - Mathf.Exp(-amplitudeBlendSpeed * Time.deltaTime));

            if (amplitude < 0.01f)
            {
                RestoreLegs();
                if (SwingArms) SolveArms(0f, 0f);
                return;
            }

            phase = Mathf.Repeat(phase + speed / strideLength * Mathf.PI * 2f * Time.deltaTime, Mathf.PI * 2f);

            float stride = Mathf.Lerp(walkStrideMeters, runStrideMeters, speed01) * amplitude;
            float lift = Mathf.Lerp(walkLiftMeters, runLiftMeters, speed01) * amplitude;
            Vector3 strideDirection = ResolveStrideDirection();

            Vector3 offsetLeft = BuildFootOffset(strideDirection, phase, stride, lift);
            Vector3 offsetRight = BuildFootOffset(strideDirection, phase + Mathf.PI, stride, lift);

            ApplyHipDrop(offsetLeft, offsetRight);

            SolveLeg(leftUpperLeg, leftLowerLeg, leftFoot, restFootLocalLeft + offsetLeft, restFootRotationLeft);
            SolveLeg(rightUpperLeg, rightLowerLeg, rightFoot, restFootLocalRight + offsetRight, restFootRotationRight);

            if (SwingArms) SolveArms(phase, speed01);
        }

        /// <summary>
        /// 死亡姿态：前半段屈膝下沉，后半段绕视觉根本地 Z 轴向右侧翻倒。
        /// 视线根只旋转不位移（脚留在原地），髋部单独下沉，因此身体不会陷进地面。
        /// 腿的目标收到身后让膝关节向前弯曲，手臂改为自然下垂，随躯干一起翻倒。
        /// </summary>
        private void ApplyDeathPose(float t)
        {
            float kneel = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.38f));
            float fall = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.28f) / 0.62f));

            float pitch = 14f * kneel + 8f * fall;
            float roll = -86f * fall;
            visualRoot.localRotation = deathRootRotation * Quaternion.Euler(pitch, 0f, roll);

            // 侧翻时把身体往脚的方向挪一点，让尸体大致落在胶囊附近而不是甩出去
            visualRoot.localPosition = deathRootPosition + new Vector3(-0.45f * fall, 0f, 0f);

            float drop = 0.42f * kneel + 0.10f * fall;
            hips.localPosition = restHipsLocalPosition + Vector3.down * drop;

            Vector3 footLeft = Vector3.Lerp(restFootLocalLeft, new Vector3(-0.12f, 0.10f, -0.24f), kneel);
            Vector3 footRight = Vector3.Lerp(restFootLocalRight, new Vector3(0.12f, 0.10f, -0.24f), kneel);
            SolveLeg(leftUpperLeg, leftLowerLeg, leftFoot, footLeft, restFootRotationLeft);
            SolveLeg(rightUpperLeg, rightLowerLeg, rightFoot, footRight, restFootRotationRight);

            // 手臂下垂（相对肩膀），倒下时略微向两侧摊开
            if (leftUpperArm != null && rightUpperArm != null)
            {
                Vector3 leftHandOffset = new Vector3(-0.05f - 0.10f * fall, -0.50f, 0.10f - 0.06f * fall);
                Vector3 rightHandOffset = new Vector3(0.05f + 0.10f * fall, -0.50f, 0.10f - 0.06f * fall);

                SolveArm(leftUpperArm, leftLowerArm, leftHand,
                    leftHandOffset, new Vector3(-elbowPoleOffset.x, elbowPoleOffset.y, elbowPoleOffset.z));
                SolveArm(rightUpperArm, rightLowerArm, rightHand, rightHandOffset, elbowPoleOffset);
            }
        }

        private static Vector3 BuildFootOffset(Vector3 strideDirection, float footPhase, float stride, float lift)
        {
            // 前一阶段（cos > 0）抬脚向前摆，后一阶段落地向后蹬
            float forward = Mathf.Sin(footPhase) * stride * 0.5f;
            float swingLift = Mathf.Max(0f, Mathf.Cos(footPhase)) * lift;
            return strideDirection * forward + Vector3.up * swingLift;
        }

        private Vector3 ResolveStrideDirection()
        {
            if (locomotion != null && locomotion.HorizontalSpeed > 0.05f)
            {
                Vector3 localVelocity = visualRoot.InverseTransformDirection(locomotion.PlanarVelocity);
                localVelocity.y = 0f;
                if (localVelocity.sqrMagnitude > 1e-4f) return localVelocity.normalized;
            }

            return Vector3.forward;
        }

        /// <summary>
        /// 步幅撑开时腿长不够，按脚的目标位置把髋部下沉到刚好够得到的高度，
        /// 这一步顺带产生了走路时自然的上下起伏。
        /// </summary>
        private void ApplyHipDrop(Vector3 offsetLeft, Vector3 offsetRight)
        {
            float allowedHeight = Mathf.Min(
                AllowedHipHeight(restFootLocalLeft + offsetLeft),
                AllowedHipHeight(restFootLocalRight + offsetRight));

            float drop = Mathf.Clamp(Mathf.Min(0f, allowedHeight - restHipLocal.y), -maxHipDrop, 0f);
            hipDrop = Mathf.Lerp(hipDrop, drop, 1f - Mathf.Exp(-amplitudeBlendSpeed * Time.deltaTime));

            hips.position = hips.parent.TransformPoint(restHipsLocalPosition) + Vector3.up * hipDrop;
        }

        private float AllowedHipHeight(Vector3 footLocal)
        {
            Vector3 delta = footLocal - restHipLocal;
            float horizontal = new Vector2(delta.x, delta.z).magnitude;
            float reach = (upperLegLength + lowerLegLength) * 0.995f;
            float vertical = Mathf.Sqrt(Mathf.Max(0f, reach * reach - horizontal * horizontal));
            return footLocal.y + vertical;
        }

        private void SolveLeg(Transform upper, Transform lower, Transform foot, Vector3 targetLocal, Quaternion restFootRotation)
        {
            if (upper == null || lower == null || foot == null) return;

            Vector3 target = visualRoot.TransformPoint(targetLocal);
            Vector3 pole = hips.position + visualRoot.forward * 0.8f;
            TwoBoneIk.Solve(upper, lower, foot, target, pole, visualRoot.right);

            // 脚掌保持水平（不跟随小腿翻转），抬脚时略微勾脚尖
            foot.rotation = visualRoot.rotation * restFootRotation;
        }

        private void SolveArms(float swingPhase, float speed01)
        {
            if (leftUpperArm == null || rightUpperArm == null) return;

            // 手臂与同侧腿反相：腿在前时手臂在后
            float swing = Mathf.Lerp(walkArmSwingMeters, runArmSwingMeters, speed01) * amplitude;
            float leftSwing = -Mathf.Sin(swingPhase) * swing;
            float rightSwing = -Mathf.Sin(swingPhase + Mathf.PI) * swing;

            SolveArm(
                leftUpperArm, leftLowerArm, leftHand,
                new Vector3(-armIdleOutward, -armIdleDrop, armIdleForward) + Vector3.forward * leftSwing,
                new Vector3(-elbowPoleOffset.x, elbowPoleOffset.y, elbowPoleOffset.z));

            SolveArm(
                rightUpperArm, rightLowerArm, rightHand,
                new Vector3(armIdleOutward, -armIdleDrop, armIdleForward) + Vector3.forward * rightSwing,
                elbowPoleOffset);
        }

        private void SolveArm(Transform upper, Transform lower, Transform hand, Vector3 handOffsetLocal, Vector3 poleOffsetLocal)
        {
            if (upper == null || lower == null || hand == null) return;

            Quaternion bodyRotation = visualRoot.rotation;
            Vector3 target = upper.position + bodyRotation * handOffsetLocal;
            Vector3 pole = upper.position + bodyRotation * poleOffsetLocal;

            TwoBoneIk.Solve(upper, lower, hand, target, pole, Vector3.up);
        }

        private void RestoreLegs()
        {
            hipDrop = 0f;
            if (hips != null) hips.localPosition = restHipsLocalPosition;

            if (leftUpperLeg != null) leftUpperLeg.localRotation = restUpperLegLeft;
            if (leftLowerLeg != null) leftLowerLeg.localRotation = restLowerLegLeft;
            if (rightUpperLeg != null) rightUpperLeg.localRotation = restUpperLegRight;
            if (rightLowerLeg != null) rightLowerLeg.localRotation = restLowerLegRight;
            if (leftFoot != null) leftFoot.rotation = visualRoot.rotation * restFootRotationLeft;
            if (rightFoot != null) rightFoot.rotation = visualRoot.rotation * restFootRotationRight;
        }

        private void CaptureRestPose()
        {
            if (visualRoot == null || hips == null) return;

            restHipsLocalPosition = hips.localPosition;
            restHipLocal = visualRoot.InverseTransformPoint(hips.position);

            CaptureLeg(leftUpperLeg, leftLowerLeg, leftFoot, out restUpperLegLeft, out restLowerLegLeft, out restFootLocalLeft, out restFootRotationLeft);
            CaptureLeg(rightUpperLeg, rightLowerLeg, rightFoot, out restUpperLegRight, out restLowerLegRight, out restFootLocalRight, out restFootRotationRight);

            upperLegLength = leftUpperLeg != null && leftLowerLeg != null
                ? TwoBoneIk.Length(leftUpperLeg, leftLowerLeg)
                : 0f;
            lowerLegLength = leftLowerLeg != null && leftFoot != null
                ? TwoBoneIk.Length(leftLowerLeg, leftFoot)
                : 0f;
        }

        private void CaptureLeg(
            Transform upper,
            Transform lower,
            Transform foot,
            out Quaternion upperRest,
            out Quaternion lowerRest,
            out Vector3 footLocal,
            out Quaternion footRest)
        {
            upperRest = upper != null ? upper.localRotation : Quaternion.identity;
            lowerRest = lower != null ? lower.localRotation : Quaternion.identity;
            footLocal = foot != null ? visualRoot.InverseTransformPoint(foot.position) : Vector3.zero;
            footRest = foot != null ? Quaternion.Inverse(visualRoot.rotation) * foot.rotation : Quaternion.identity;
        }
    }
}
