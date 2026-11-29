using UnityEngine;
using TopDown.View;

namespace TopDown.Weapon
{
    /// <summary>
    /// 表现层：把当前武器的持枪姿势应用到双臂与武器。
    /// 右臂用双骨 IK 解算到姿势给定的手部目标（肘部朝外下方弯曲），武器朝向直接由瞄准方向决定，
    /// 因此无论手臂怎么收，枪口都精确指向准星；左臂用双骨 IK 指向右手（短枪）
    /// 或武器护木上的扶握点（长枪），够不到时自然伸直，不再拉伸骨骼。
    /// 持枪时手臂锁在姿势里，腿部仍由 <see cref="ProceduralLimbAnimator"/> 驱动。
    /// </summary>
    [DefaultExecutionOrder(50)]
    [DisallowMultipleComponent]
    public sealed class PlayerWeaponView : MonoBehaviour
    {
        [Header("引用")]
        [SerializeField] private PlayerFacingView facingView;
        [Tooltip("右上臂（肩关节）")]
        [SerializeField] private Transform upperArmRight;
        [SerializeField] private Transform lowerArmRight;
        [SerializeField] private Transform handRight;
        [Tooltip("左上臂（肩关节）")]
        [SerializeField] private Transform upperArmLeft;
        [SerializeField] private Transform lowerArmLeft;
        [SerializeField] private Transform handLeft;
        [Tooltip("左锁骨：持枪时朝目标前送，把上臂根部送到够得到护木的位置")]
        [SerializeField] private Transform shoulderLeft;
        [Tooltip("左锁骨最多前送多少度")]
        [SerializeField, Range(0f, 90f)] private float leftShoulderSwingDegrees = 45f;
        [Tooltip("武器挂点；留空则直接挂在右手")]
        [SerializeField] private Transform weaponSocket;
        [SerializeField] private ProceduralLimbAnimator limbAnimator;

        [Header("过渡")]
        [Tooltip("普通姿势与瞄准姿势之间的过渡时间（秒）")]
        [SerializeField, Min(0f)] private float transitionSeconds = 0.12f;

        [Header("肘部朝向")]
        [Tooltip("右手肘相对右上臂的偏向（角色空间：X 右、Y 上、Z 前）")]
        [SerializeField] private Vector3 rightElbowPoleOffset = new Vector3(0.30f, -0.35f, -0.18f);
        [Tooltip("左手肘相对左上臂的偏向（角色空间：X 右、Y 上、Z 前）")]
        [SerializeField] private Vector3 leftElbowPoleOffset = new Vector3(-0.30f, -0.35f, -0.05f);

        [Header("换弹动作")]
        [Tooltip("换弹时枪口下压的角度（度）")]
        [SerializeField, Min(0f)] private float reloadTiltDegrees = 24f;
        [Tooltip("换弹时枪身内收的偏航角（度）")]
        [SerializeField, Min(0f)] private float reloadYawDegrees = 12f;
        [Tooltip("换弹时右手下沉的距离（米），枪会跟着手一起落下")]
        [SerializeField, Min(0f)] private float reloadDropMeters = 0.12f;
        [Tooltip("左手去摸弹匣的位置（相对右手，角色空间：X 右、Y 上、Z 前）")]
        [SerializeField] private Vector3 reloadLeftHandOffset = new Vector3(0.08f, -0.18f, 0.10f);
        [Tooltip("拔弹匣时左手向下抽出的幅度（米）")]
        [SerializeField, Min(0f)] private float reloadMagazineJerk = 0.07f;

        private WeaponDefinition definition;
        private GameObject weaponInstance;
        private Transform weaponRoot;
        private MountedGun mountedGun;
        private float poseBlend;
        private bool isAiming;
        private bool reloading;
        private float reloadProgress;
        private Quaternion authoredRotation = Quaternion.identity;
        private Vector3 weaponScale = Vector3.one;
        private Quaternion shoulderRestRotation = Quaternion.identity;
        private bool shoulderRestCaptured;
        private Renderer[] weaponRenderers;

        public bool IsArmed => weaponInstance != null;
        public bool IsAiming => isAiming;
        public bool IsReloading => reloading;
        public WeaponDefinition Definition => definition;
        public Transform WeaponRoot => weaponRoot;
        public MountedGun MountedGun => mountedGun;

        /// <summary>由组合根每帧注入换弹状态，表现层只负责把进度变成动作。</summary>
        public void SetReload(bool active, float progress)
        {
            reloading = active && IsArmed;
            reloadProgress = reloading ? Mathf.Clamp01(progress) : 0f;
        }

        /// <summary>换弹动作包络：抬起 → 保持 → 收回，0 表示完全回到持枪姿势。</summary>
        private static float ReloadEnvelope(float progress)
        {
            const float rise = 0.22f;
            const float fallStart = 0.62f;

            if (progress <= 0f) return 0f;
            if (progress < rise) return Mathf.SmoothStep(0f, 1f, progress / rise);
            if (progress < fallStart) return 1f;

            return 1f - Mathf.SmoothStep(0f, 1f, (progress - fallStart) / (1f - fallStart));
        }

        /// <summary>
        /// 枪口位置：取武器所有渲染器世界包围盒在瞄准方向上的最远点。
        /// 各模型枪管长度不同，逐把标定枪口成本高，包围盒投影已经够曳光和枪口闪光使用。
        /// </summary>
        public Vector3 GetMuzzlePosition(Vector3 aimDirection)
        {
            if (weaponRoot == null || !TryGetWeaponBounds(out Bounds bounds))
            {
                return transform.position + Vector3.up * 1.2f;
            }

            Vector3 direction = aimDirection;
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-6f) direction = transform.forward;
            direction.Normalize();

            float reach = Mathf.Abs(direction.x) * bounds.extents.x
                          + Mathf.Abs(direction.y) * bounds.extents.y
                          + Mathf.Abs(direction.z) * bounds.extents.z;

            return bounds.center + direction * reach;
        }

        private bool TryGetWeaponBounds(out Bounds bounds)
        {
            bounds = default;
            if (weaponRenderers == null || weaponRenderers.Length == 0) return false;

            bool hasBounds = false;
            foreach (Renderer renderer in weaponRenderers)
            {
                if (renderer == null || !renderer.enabled) continue;

                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            return hasBounds;
        }

        private void Awake() => CaptureShoulderRest();

        /// <summary>装备武器：实例化模型、切到普通姿势、锁住手臂摆动、躯干改为跟随瞄准。</summary>
        public bool Equip(WeaponDefinition weapon)
        {
            if (weapon == null || weapon.Prefab == null || handRight == null)
            {
                return false;
            }

            if (weaponInstance != null) ReleaseInstance();

            definition = weapon;
            weaponInstance = Instantiate(weapon.Prefab);
            weaponInstance.name = weapon.Prefab.name;
            weaponInstance.transform.SetParent(weaponSocket != null ? weaponSocket : handRight, false);

            // 记录模型自带的朝向（不同 FBX 根节点/子节点层级不同，不能硬编码），随后统一由表现层驱动
            // 资源包模型的坐标轴约定可能与系统不同（如长度沿 Z），用定义里的朝向修正转成「Y 长度、Z 高度」
            authoredRotation = weaponInstance.transform.localRotation * weapon.ModelOrientation;

            weaponInstance.transform.localPosition = Vector3.zero;
            weaponInstance.transform.localRotation = Quaternion.identity;
            weaponScale = BuildModelScale(weapon);
            weaponInstance.transform.localScale = weaponScale;

            weaponRoot = weaponInstance.transform;
            weaponRenderers = weaponInstance.GetComponentsInChildren<Renderer>();
            poseBlend = 0f;
            isAiming = false;
            reloading = false;
            reloadProgress = 0f;

            if (limbAnimator != null) limbAnimator.SwingArms = false;
            if (facingView != null) facingView.BodyFollowsAim = true;
            return true;
        }

        /// <summary>
        /// 资源包模型的原始轴是 X 宽度、Y 高度、Z 长度（枪口 -Z），所以长宽高分别对应 Z/X/Y。
        /// 加粗只放大宽高，长度保持 modelScale，枪身不会被拉长。
        /// </summary>
        private static Vector3 BuildModelScale(WeaponDefinition weapon)
        {
            float length = weapon.ModelScale;
            float girth = length * Mathf.Max(0.1f, weapon.ModelGirthScale);
            return new Vector3(girth, girth, length);
        }

        /// <summary>收起武器：手臂恢复摆动，躯干恢复「跟移动 + 头扭转」。</summary>
        public void Holster()
        {
            ReleaseInstance();

            definition = null;
            weaponRoot = null;
            weaponRenderers = null;
            poseBlend = 0f;
            isAiming = false;
            reloading = false;
            reloadProgress = 0f;

            if (limbAnimator != null) limbAnimator.SwingArms = true;
            if (facingView != null) facingView.BodyFollowsAim = false;
            if (shoulderRestCaptured && shoulderLeft != null) shoulderLeft.localRotation = shoulderRestRotation;
        }

        /// <summary>
        /// 把当前武器实例从手上摘下来交给外部（死亡掉枪用），不销毁模型。
        /// 摘除后表现层回到空手状态，调用方负责后续的物理与清理。
        /// </summary>
        public GameObject DetachWeapon()
        {
            GameObject detached = weaponInstance;
            if (detached == null) return null;

            detached.transform.SetParent(null, true);

            weaponInstance = null;
            weaponRoot = null;
            weaponRenderers = null;
            definition = null;
            poseBlend = 0f;
            isAiming = false;
            reloading = false;
            reloadProgress = 0f;

            if (limbAnimator != null) limbAnimator.SwingArms = true;
            if (facingView != null) facingView.BodyFollowsAim = false;
            if (shoulderRestCaptured && shoulderLeft != null) shoulderLeft.localRotation = shoulderRestRotation;

            return detached;
        }

        /// <summary>
        /// 上/下固定机枪：上枪时双手改扶机枪握把（手臂由 IK 驱动、躯干跟随瞄准），
        /// 下枪时恢复成空手状态。
        /// </summary>
        public void SetMountedGun(MountedGun gun)
        {
            mountedGun = gun;

            if (limbAnimator != null) limbAnimator.SwingArms = gun == null && !IsArmed;
            if (facingView != null) facingView.BodyFollowsAim = gun != null || IsArmed;
            if (gun == null && shoulderRestCaptured && shoulderLeft != null) shoulderLeft.localRotation = shoulderRestRotation;
        }

        /// <summary>
        /// 锁骨静止旋转只在真正拿到姿势前记录一次。<see cref="TopDown.Weapon.PlayerWeaponLoadout"/>
        /// 会在自己的 Awake 里先调用 <see cref="Holster"/>，此时若还没记录就不能写回，否则会破坏 T-pose。
        /// </summary>
        private void CaptureShoulderRest()
        {
            if (shoulderRestCaptured || shoulderLeft == null) return;

            shoulderRestRotation = shoulderLeft.localRotation;
            shoulderRestCaptured = true;
        }

        /// <summary>切换瞄准姿势；空手时无效。</summary>
        public void ToggleAiming()
        {
            if (IsArmed) isAiming = !isAiming;
        }

        public void SetAiming(bool value)
        {
            if (IsArmed) isAiming = value;
        }

        private void ReleaseInstance()
        {
            if (weaponInstance == null) return;

            if (Application.isPlaying) Destroy(weaponInstance);
            else DestroyImmediate(weaponInstance);

            weaponInstance = null;
        }

        private void LateUpdate()
        {
            if (mountedGun != null)
            {
                TickMountedArms();
                return;
            }

            if (!IsArmed || weaponRoot == null || upperArmRight == null || lowerArmRight == null || handRight == null) return;

            WeaponGripPose hold = definition.HoldPose;
            WeaponGripPose aim = definition.AimPose;
            if (hold == null || aim == null) return;

            float step = transitionSeconds <= 0f ? 1f : Time.deltaTime / transitionSeconds;
            poseBlend = Mathf.MoveTowards(poseBlend, isAiming ? 1f : 0f, step);

            Vector3 handTarget = Vector3.Lerp(hold.RightHandTargetInBodySpace, aim.RightHandTargetInBodySpace, poseBlend);
            Vector3 weaponOffset = Vector3.Lerp(hold.WeaponLocalPosition, aim.WeaponLocalPosition, poseBlend);
            float weaponYaw = Mathf.LerpAngle(hold.WeaponYawOffsetDegrees, aim.WeaponYawOffsetDegrees, poseBlend);
            Vector3 leftGrip = Vector3.Lerp(hold.LeftHandGripInWeaponSpace, aim.LeftHandGripInWeaponSpace, poseBlend);
            Vector3 leftOffset = Vector3.Lerp(hold.LeftHandTargetOffset, aim.LeftHandTargetOffset, poseBlend);
            LeftHandTargetMode leftMode = poseBlend < 0.5f ? hold.LeftHandMode : aim.LeftHandMode;
            Quaternion appearance = authoredRotation * Quaternion.Slerp(hold.WeaponExtraRotation, aim.WeaponExtraRotation, poseBlend);

            float aimYawOffset = facingView != null ? facingView.HeadYawOffset : 0f;
            float bodyYaw = facingView != null ? facingView.BodyYaw : transform.eulerAngles.y;
            Quaternion aimRotation = Quaternion.Euler(0f, bodyYaw + aimYawOffset, 0f);

            // 换弹：右手把枪一起压低，枪口下压内收；动作包络在抬起/保持/收回三段之间过渡
            float reloadBlend = reloading ? ReloadEnvelope(reloadProgress) : 0f;
            if (reloadBlend > 0.0001f)
            {
                handTarget += new Vector3(0f, -reloadDropMeters * reloadBlend, 0.02f * reloadBlend);
            }

            // 右臂：双骨 IK 到姿势给定的手部目标，肘部朝外下方
            Vector3 rightTarget = upperArmRight.position + aimRotation * handTarget;
            Vector3 rightPole = upperArmRight.position + aimRotation * rightElbowPoleOffset;
            TwoBoneIk.Solve(upperArmRight, lowerArmRight, handRight, rightTarget, rightPole, Vector3.up);

            // 武器：位置跟着右手走，朝向直接对齐瞄准方向（换弹时在此基础上再压枪、内收）
            Quaternion reloadTilt = reloadBlend > 0.0001f
                ? Quaternion.Euler(-reloadTiltDegrees * reloadBlend, reloadYawDegrees * reloadBlend, 0f)
                : Quaternion.identity;

            Quaternion weaponRotation = aimRotation * Quaternion.Euler(0f, weaponYaw, 0f) * reloadTilt * appearance;
            weaponRoot.rotation = weaponRotation;

            // 各模型的支点位置不同，按定义里的握把点平移，使握把落在手心
            Vector3 grip = definition.GripPointInModelSpace;
            Vector3 scaledGrip = new Vector3(grip.x * weaponScale.x, grip.y * weaponScale.y, grip.z * weaponScale.z);
            Vector3 palm = handRight.position + handRight.rotation * weaponOffset;
            weaponRoot.position = palm - weaponRotation * scaledGrip;

            // 左臂：双骨 IK 指向武器护木（长枪）或右手（短枪）
            if (upperArmLeft != null && lowerArmLeft != null && handLeft != null)
            {
                Vector3 leftTarget;
                if (leftMode == LeftHandTargetMode.WeaponGripPoint)
                {
                    // 定义里标了护木点就按模型原始空间取点，否则退回姿势里的坐标（旧资产兼容）
                    Vector3 localGrip = definition.HasLeftHandGrip
                        ? definition.LeftHandGripInModelSpace
                        : Quaternion.Inverse(appearance) * leftGrip;
                    leftTarget = weaponRoot.TransformPoint(localGrip);
                }
                else
                {
                    leftTarget = handRight.position;
                }

                leftTarget += leftOffset;

                // 换弹：左手离开护木，落到枪身下方的弹匣处，并在中段做一次抽弹匣的下沉
                if (reloadBlend > 0.0001f)
                {
                    Vector3 magazinePoint = handRight.position + aimRotation * reloadLeftHandOffset;

                    float jerk = Mathf.Sin(Mathf.Clamp01((reloadProgress - 0.26f) / 0.26f) * Mathf.PI)
                                 * reloadMagazineJerk;
                    magazinePoint += Vector3.down * jerk;

                    leftTarget = Vector3.Lerp(leftTarget, magazinePoint, reloadBlend);
                }

                // 锁骨先朝目标前送，把上臂根部送近护木，再解算手臂
                AimShoulder(shoulderLeft, leftTarget);

                Vector3 leftPole = upperArmLeft.position + aimRotation * leftElbowPoleOffset;
                TwoBoneIk.Solve(upperArmLeft, lowerArmLeft, handLeft, leftTarget, leftPole, Vector3.up);
            }
        }

        /// <summary>
        /// 固定在机枪上时的双臂：左右手分别 IK 到机枪的两个握把，肘部沿用持枪时的偏向；
        /// 锁骨回到静止位置（握把就在身前，不需要前送）。
        /// </summary>
        private void TickMountedArms()
        {
            // 机枪中途被销毁/移出场景时退回空手状态
            if (mountedGun == null)
            {
                SetMountedGun(null);
                return;
            }

            if (upperArmRight == null || lowerArmRight == null || handRight == null) return;

            float aimYawOffset = facingView != null ? facingView.HeadYawOffset : 0f;
            float bodyYaw = facingView != null ? facingView.BodyYaw : transform.eulerAngles.y;
            Quaternion aimRotation = Quaternion.Euler(0f, bodyYaw + aimYawOffset, 0f);

            if (shoulderRestCaptured && shoulderLeft != null) shoulderLeft.localRotation = shoulderRestRotation;

            Vector3 rightTarget = mountedGun.HandRightWorldPosition;
            Vector3 rightPole = upperArmRight.position + aimRotation * rightElbowPoleOffset;
            TwoBoneIk.Solve(upperArmRight, lowerArmRight, handRight, rightTarget, rightPole, Vector3.up);

            if (upperArmLeft == null || lowerArmLeft == null || handLeft == null) return;

            Vector3 leftTarget = mountedGun.HandLeftWorldPosition;
            Vector3 leftPole = upperArmLeft.position + aimRotation * leftElbowPoleOffset;
            TwoBoneIk.Solve(upperArmLeft, lowerArmLeft, handLeft, leftTarget, leftPole, Vector3.up);
        }

        /// <summary>
        /// 锁骨（肩带）朝目标前旋，最多 <see cref="leftShoulderSwingDegrees"/> 度。
        /// 手臂长度不够时靠肩部前送来补，而不是拉长骨骼。
        /// </summary>
        private void AimShoulder(Transform shoulder, Vector3 target)
        {
            if (shoulder == null || shoulder.parent == null || leftShoulderSwingDegrees <= 0f) return;

            CaptureShoulderRest();
            if (!shoulderRestCaptured) return;

            Vector3 restDirection = shoulder.parent.rotation * (shoulderRestRotation * Vector3.up);
            Vector3 toTarget = target - shoulder.position;
            if (toTarget.sqrMagnitude < 1e-6f) return;

            Vector3 direction = Vector3.RotateTowards(
                restDirection, toTarget.normalized, leftShoulderSwingDegrees * Mathf.Deg2Rad, 0f);
            shoulder.rotation = TwoBoneIk.Aim(direction, Vector3.up);
        }
    }
}
