using UnityEngine;

namespace TopDown.Zombie
{
    /// <summary>
    /// 丧尸的程序化动作：前倾躯干、双臂前伸、双腿一深一浅地蹒跚，攻击时抬手再砸下，死亡时向前倒地。
    /// 与玩家共用 <see cref="TopDown.View.TwoBoneIk"/>，不依赖任何动画片段，因此换模型只要重新绑骨骼。
    /// </summary>
    [DefaultExecutionOrder(10)]
    [DisallowMultipleComponent]
    public sealed class ZombieProceduralAnimator : MonoBehaviour
    {
        [Header("骨骼")]
        [Tooltip("承担朝向的视觉根，静止朝向 +Z")]
        [SerializeField] private Transform visualRoot;
        [SerializeField] private Transform hips;
        [Tooltip("躯干前倾用；留空则不前倾")]
        [SerializeField] private Transform spine;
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
        [Tooltip("一个完整摆动周期对应的位移（米）")]
        [SerializeField, Min(0.1f)] private float strideLength = 1.3f;
        [Tooltip("单脚前后移动的总距离（米）")]
        [SerializeField, Min(0f)] private float walkStrideMeters = 0.34f;
        [Tooltip("抬脚高度（米）")]
        [SerializeField, Min(0f)] private float liftMeters = 0.1f;
        [Tooltip("步幅撑开时髋部最多下沉多少（米）")]
        [SerializeField, Range(0f, 0.3f)] private float maxHipDrop = 0.12f;
        [Tooltip("摆幅插值速度")]
        [SerializeField, Min(0f)] private float amplitudeBlendSpeed = 8f;
        [Tooltip("左腿步幅倍率，大于 1 造成一瘸一拐的感觉")]
        [SerializeField, Range(0.2f, 1.5f)] private float leftStrideScale = 1.25f;
        [Tooltip("右腿步幅倍率")]
        [SerializeField, Range(0.2f, 1.5f)] private float rightStrideScale = 0.8f;
        [Tooltip("右腿相位偏移（度），打破左右对称")]
        [SerializeField, Range(-60f, 60f)] private float rightPhaseOffsetDegrees = 18f;

        [Header("僵尸姿态")]
        [Tooltip("躯干前倾角度（度）")]
        [SerializeField, Range(0f, 60f)] private float leanDegrees = 18f;
        [Tooltip("双手相对肩部的前伸距离（米）")]
        [SerializeField, Min(0f)] private float armForward = 0.44f;
        [Tooltip("双手相对肩部的下垂距离（米）")]
        [SerializeField] private float armHeight = -0.18f;
        [Tooltip("双手相对肩部的向外距离（米）")]
        [SerializeField, Min(0f)] private float armOutward = 0.16f;
        [Tooltip("走路时手臂前后晃动幅度（米）")]
        [SerializeField, Min(0f)] private float armSway = 0.05f;
        [Tooltip("肘部相对肩部的偏向（角色空间：X 右、Y 上、Z 前）")]
        [SerializeField] private Vector3 elbowPoleOffset = new Vector3(0.26f, -0.34f, -0.2f);

        [Header("攻击")]
        [Tooltip("抬手高度（米）")]
        [SerializeField, Min(0f)] private float attackRaiseHeight = 0.45f;
        [Tooltip("抬手前伸（米）")]
        [SerializeField, Min(0f)] private float attackRaiseForward = 0.12f;
        [Tooltip("砸下时下探深度（米）")]
        [SerializeField, Min(0f)] private float attackSlamDepth = 0.3f;
        [Tooltip("砸下时向前压出的距离（米）")]
        [SerializeField, Min(0f)] private float attackSlamForward = 0.12f;

        [Header("死亡")]
        [Tooltip("倒地用时（秒）")]
        [SerializeField, Min(0.05f)] private float fallSeconds = 0.65f;
        [Tooltip("受击反仰的持续时间（秒）")]
        [SerializeField, Min(0.01f)] private float staggerSeconds = 0.18f;
        [Tooltip("受击反仰角度（度）")]
        [SerializeField, Min(0f)] private float staggerDegrees = 16f;
        [Tooltip("手臂因惯性滞后的距离（米）")]
        [SerializeField, Min(0f)] private float armLagMeters = 0.22f;

        private Quaternion restVisualRotation = Quaternion.identity;
        private bool restCaptured;
        private Quaternion restSpineOffset = Quaternion.identity;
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

        private float speed;
        private float amplitude;
        private float phase;
        private float hipDrop;
        private float attackProgress;
        private float hitTimer;
        private bool dead;
        private float deathTime;
        private Quaternion deathBaseRotation = Quaternion.identity;
        private Vector3 deathAxis = Vector3.right;
        private Vector3 deathLocalFall = Vector3.forward;

        /// <summary>当前摆动相位（弧度），便于调试。</summary>
        public float Phase => phase;

        /// <summary>攻击抬手进度（0 开始，1 挥出），供受击预警读取。</summary>
        public float AttackProgress => attackProgress;

        /// <summary>是否已进入死亡表现。</summary>
        public bool IsDead => dead;

        private void Awake() => CaptureRestPose();

        // 池化实例每次重新启用都会触发 OnEnable，此时模型可能还保持上一具尸体的倒地姿态，
        // 所以静止姿态只在第一次捕获，不能覆盖。
        private void OnEnable()
        {
            if (!restCaptured) CaptureRestPose();
        }

        /// <summary>由执行层每帧注入水平速度（米/秒）。</summary>
        public void SetSpeed(float horizontalSpeed) => speed = Mathf.Max(0f, horizontalSpeed);

        /// <summary>攻击抬手进度（0 开始，1 挥出）。</summary>
        public void SetAttackProgress(float progress) => attackProgress = Mathf.Clamp01(progress);

        /// <summary>受击抖动。</summary>
        public void PlayHit() => hitTimer = 0.22f;

        /// <summary>开始倒地；调用后不再接受移动与攻击姿势。</summary>
        public void PlayDeath() => PlayDeath(Vector3.zero);

        /// <summary>
        /// 开始倒地。<paramref name="impulse"/> 是致死伤害的传播方向：尸体朝它倒下，
        /// 并在开头做一次短暂的躯干反仰与手臂滞后，表现「被这一下打倒」。
        /// </summary>
        public void PlayDeath(Vector3 impulse)
        {
            if (dead) return;

            dead = true;
            deathTime = 0f;

            Vector3 flatImpulse = impulse;
            flatImpulse.y = 0f;

            if (flatImpulse.sqrMagnitude > 1e-4f)
            {
                flatImpulse.Normalize();

                // 绕「上 × 受力方向」转，身体的上方向就会倒向受力方向
                Vector3 axis = Vector3.Cross(Vector3.up, flatImpulse);
                deathAxis = axis.sqrMagnitude > 1e-6f ? axis.normalized : Vector3.right;
            }
            else
            {
                deathAxis = visualRoot != null ? visualRoot.right : Vector3.right;
            }

            deathBaseRotation = visualRoot != null ? visualRoot.rotation : Quaternion.identity;
            deathLocalFall = Quaternion.Inverse(deathBaseRotation) * flatImpulse;
            if (deathLocalFall.sqrMagnitude < 1e-4f) deathLocalFall = Vector3.back;
            deathLocalFall.Normalize();
        }

        private void LateUpdate()
        {
            if (visualRoot == null || hips == null) return;

            if (dead)
            {
                TickDeath();
                return;
            }

            if (hitTimer > 0f) hitTimer = Mathf.Max(0f, hitTimer - Time.deltaTime);

            ApplyLean();
            TickLegs();
            SolveArms();

            attackProgress = Mathf.MoveTowards(attackProgress, 0f, Time.deltaTime * 2f);
        }

        private void TickLegs()
        {
            float targetAmplitude = speed > 0.05f ? 1f : 0f;
            amplitude = amplitudeBlendSpeed <= 0f
                ? targetAmplitude
                : Mathf.Lerp(amplitude, targetAmplitude, 1f - Mathf.Exp(-amplitudeBlendSpeed * Time.deltaTime));

            if (amplitude < 0.01f)
            {
                RestoreLegs();
                return;
            }

            phase = Mathf.Repeat(phase + speed / strideLength * Mathf.PI * 2f * Time.deltaTime, Mathf.PI * 2f);

            float stride = walkStrideMeters * amplitude;
            float lift = liftMeters * amplitude;
            float rightPhase = phase + Mathf.PI + rightPhaseOffsetDegrees * Mathf.Deg2Rad;

            Vector3 offsetLeft = BuildFootOffset(phase, stride * leftStrideScale, lift);
            Vector3 offsetRight = BuildFootOffset(rightPhase, stride * rightStrideScale, lift * 0.8f);

            ApplyHipDrop(offsetLeft, offsetRight);

            SolveLeg(leftUpperLeg, leftLowerLeg, leftFoot, restFootLocalLeft + offsetLeft, restFootRotationLeft);
            SolveLeg(rightUpperLeg, rightLowerLeg, rightFoot, restFootLocalRight + offsetRight, restFootRotationRight);
        }

        private static Vector3 BuildFootOffset(float footPhase, float stride, float lift)
        {
            float forward = Mathf.Sin(footPhase) * stride * 0.5f;
            float swingLift = Mathf.Max(0f, Mathf.Cos(footPhase)) * lift;
            return Vector3.forward * forward + Vector3.up * swingLift;
        }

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
            TopDown.View.TwoBoneIk.Solve(upper, lower, foot, target, pole, visualRoot.right);

            foot.rotation = visualRoot.rotation * restFootRotation;
        }

        private void SolveArms()
        {
            if (leftUpperArm == null || rightUpperArm == null) return;

            Vector3 attackOffset = BuildAttackOffset();
            float sway = Mathf.Sin(phase) * armSway * amplitude;

            Vector3 leftOffset = new Vector3(-armOutward, armHeight, armForward + sway) + attackOffset;
            Vector3 rightOffset = new Vector3(armOutward, armHeight, armForward - sway) + attackOffset;

            SolveArm(leftUpperArm, leftLowerArm, leftHand, leftOffset,
                new Vector3(-elbowPoleOffset.x, elbowPoleOffset.y, elbowPoleOffset.z));
            SolveArm(rightUpperArm, rightLowerArm, rightHand, rightOffset, elbowPoleOffset);
        }

        private Vector3 BuildAttackOffset()
        {
            if (attackProgress <= 0f) return Vector3.zero;

            float raise = attackProgress < 0.55f
                ? Mathf.SmoothStep(0f, 1f, attackProgress / 0.55f)
                : 1f;

            Vector3 offset = new Vector3(0f, raise * attackRaiseHeight, raise * attackRaiseForward);

            if (attackProgress > 0.6f)
            {
                float slam = (attackProgress - 0.6f) / 0.4f;
                offset += new Vector3(0f, -attackSlamDepth * slam, attackSlamForward * slam);
            }

            return offset;
        }

        private void SolveArm(Transform upper, Transform lower, Transform hand, Vector3 handOffsetLocal, Vector3 poleOffsetLocal)
        {
            if (upper == null || lower == null || hand == null) return;

            Quaternion bodyRotation = visualRoot.rotation;
            Vector3 target = upper.position + bodyRotation * handOffsetLocal;
            Vector3 pole = upper.position + bodyRotation * poleOffsetLocal;

            TopDown.View.TwoBoneIk.Solve(upper, lower, hand, target, pole, Vector3.up);
        }

        private void ApplyLean()
        {
            if (spine == null) return;

            float extra = hitTimer > 0f ? -Mathf.Sin(hitTimer / 0.22f * Mathf.PI) * 7f : 0f;
            Quaternion baseWorld = visualRoot.rotation * restSpineOffset;
            spine.rotation = Quaternion.AngleAxis(leanDegrees + extra, visualRoot.right) * baseWorld;
        }

        private void TickDeath()
        {
            deathTime += Time.deltaTime;

            float t = Mathf.Clamp01(deathTime / Mathf.Max(0.05f, fallSeconds));
            float angle = Mathf.SmoothStep(0f, 88f, t);
            visualRoot.rotation = Quaternion.AngleAxis(angle, deathAxis) * deathBaseRotation;

            ApplyDeathStagger();

            // 手臂松垂到身体两侧，并在被击中的瞬间落后于身体（惯性）
            float lag = Mathf.Clamp01(1f - deathTime / Mathf.Max(0.01f, staggerSeconds * 2f));
            Vector3 armBias = -deathLocalFall * (armLagMeters * lag);

            SolveArm(leftUpperArm, leftLowerArm, leftHand,
                new Vector3(-0.26f, -0.5f, 0.12f) + armBias,
                new Vector3(-0.3f, -0.3f, -0.2f));
            SolveArm(rightUpperArm, rightLowerArm, rightHand,
                new Vector3(0.26f, -0.5f, 0.12f) + armBias,
                elbowPoleOffset);
        }

        /// <summary>受击瞬间躯干朝受力反方向一仰，随后归位，制造「被打了一下」的局部受力感。</summary>
        private void ApplyDeathStagger()
        {
            if (spine == null) return;

            float t = Mathf.Clamp01(deathTime / Mathf.Max(0.01f, staggerSeconds));
            float strength = Mathf.Sin(t * Mathf.PI);
            Quaternion baseWorld = visualRoot.rotation * restSpineOffset;

            spine.rotation = Quaternion.AngleAxis(-strength * staggerDegrees, deathAxis) * baseWorld;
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

        /// <summary>
        /// 对象池复用：把倒地姿态、步态相位与受击抖动全部复位，让这具模型重新站直。
        /// 必须在 <see cref="ZombieActor.ResetForSpawn"/> 里、位置摆好之后调用。
        /// </summary>
        public void ResetForReuse()
        {
            dead = false;
            deathTime = 0f;
            hitTimer = 0f;
            attackProgress = 0f;
            speed = 0f;
            amplitude = 0f;
            hipDrop = 0f;
            phase = UnityEngine.Random.value * Mathf.PI * 2f;

            if (visualRoot != null) visualRoot.rotation = restVisualRotation;
            if (spine != null) spine.rotation = restVisualRotation * restSpineOffset;
            if (hips != null) hips.localPosition = restHipsLocalPosition;

            RestoreLegs();

            if (leftUpperArm != null && leftLowerArm != null && leftHand != null)
            {
                SolveArm(leftUpperArm, leftLowerArm, leftHand,
                    new Vector3(-armOutward, armHeight, armForward),
                    new Vector3(-elbowPoleOffset.x, elbowPoleOffset.y, elbowPoleOffset.z));
            }

            if (rightUpperArm != null && rightLowerArm != null && rightHand != null)
            {
                SolveArm(rightUpperArm, rightLowerArm, rightHand,
                    new Vector3(armOutward, armHeight, armForward),
                    elbowPoleOffset);
            }
        }

        private void CaptureRestPose()
        {
            if (visualRoot == null || hips == null) return;

            restCaptured = true;
            restVisualRotation = visualRoot.rotation;
            if (spine != null)
            {
                restSpineOffset = Quaternion.Inverse(restVisualRotation) * spine.rotation;
            }

            restHipsLocalPosition = hips.localPosition;
            restHipLocal = visualRoot.InverseTransformPoint(hips.position);

            CaptureLeg(leftUpperLeg, leftLowerLeg, leftFoot,
                out restUpperLegLeft, out restLowerLegLeft, out restFootLocalLeft, out restFootRotationLeft);
            CaptureLeg(rightUpperLeg, rightLowerLeg, rightFoot,
                out restUpperLegRight, out restLowerLegRight, out restFootLocalRight, out restFootRotationRight);

            upperLegLength = leftUpperLeg != null && leftLowerLeg != null
                ? TopDown.View.TwoBoneIk.Length(leftUpperLeg, leftLowerLeg)
                : 0f;
            lowerLegLength = leftLowerLeg != null && leftFoot != null
                ? TopDown.View.TwoBoneIk.Length(leftLowerLeg, leftFoot)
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
