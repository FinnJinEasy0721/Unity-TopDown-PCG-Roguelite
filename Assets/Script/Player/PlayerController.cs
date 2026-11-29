using UnityEngine;
using TopDown.Config;
using TopDown.Controls;
using TopDown.Core;
using TopDown.Gameplay;
using TopDown.Interaction;
using TopDown.View;
using TopDown.Weapon;

namespace TopDown.Player
{
    /// <summary>
    /// 组合根：把输入层、逻辑层、表现层接在一起。
    /// 各层之间只通过 <see cref="MoveInput"/>、<see cref="ILocomotionState"/>、<see cref="IAimDirectionProvider"/> 通信，
    /// 后续接入射击系统时，只需在这里追加新的消费方。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerController : MonoBehaviour
    {
        [Header("分层引用")]
        [SerializeField] private PlayerInputReader inputReader;
        [SerializeField] private ScreenPointerAimSolver aimSolver;
        [SerializeField] private PlayerMotor motor;
        [SerializeField] private PlayerFacingView facingView;
        [SerializeField] private ProceduralLimbAnimator limbAnimator;

        [Header("武器")]
        [SerializeField] private PlayerWeaponView weaponView;
        [SerializeField] private PlayerWeaponLoadout weaponLoadout;
        [SerializeField] private PlayerWeaponFire weaponFire;

        [Header("射击")]
        [Tooltip("射线起点高度（米）。从胸口射出，避免从脚底斜穿障碍")]
        [SerializeField, Min(0f)] private float fireOriginHeight = 1.25f;
        [Tooltip("散布归一化用的参考速度（米/秒），留 0 则取移动配置里的奔跑速度")]
        [SerializeField, Min(0f)] private float fullSpeedForSpread = 0f;

        [Header("相机")]
        [SerializeField] private TopDownCameraFollow cameraFollow;

        [Header("界面")]
        [Tooltip("屏幕准星；空手时自动隐藏")]
        [SerializeField] private CrosshairHud crosshair;
        [Tooltip("狙击镜筒暗角；不开镜时完全隐藏")]
        [SerializeField] private ScopeVignetteHud scopeVignette;

        [Header("生命")]
        [Tooltip("玩家血量；死亡期间禁止移动与开火")]
        [SerializeField] private PlayerHealth health;

        [Header("交互")]
        [Tooltip("补给箱长按交互；有补给箱比固定机枪更近时，F 不应该上枪")]
        [SerializeField] private PlayerInteractor interactor;

        [Header("空投")]
        [Tooltip("空投选点器；选点期间禁用开火与瞄准，左键用于投放、右键取消")]
        [SerializeField] private AirstrikeController airstrike;

        [Header("固定机枪")]
        [Tooltip("下枪后自动后退的距离（米），避免和支架穿模")]
        [SerializeField, Min(0f)] private float dismountStepBack = 0.55f;

        [Header("瞄准")]
        [Tooltip("解算朝向用的身位高度（米）")]
        [SerializeField, Min(0f)] private float aimOriginHeight = 1f;

        private IPlayerInputSource input;
        private IWeaponSlotInputSource slotInput;
        private IFireInputSource fireInput;
        private IReloadInputSource reloadInput;
        private IInteractInputSource interactInput;
        private bool aimHeldPrevious;

        /// <summary>当前正在使用的固定机枪；为空表示没在使用炮台。</summary>
        private MountedGun mountedGun;
        private bool mountedAiming;
        private Vector3 lastAimWorldDirection = Vector3.forward;

        /// <summary>准星落点离角色小于这个距离时，认为它的方位不稳定，沿用上一帧朝向。</summary>
        private const float MinPointAimDistance = 0.7f;

        private Vector3 lastPointAimDirection = Vector3.forward;
        private bool hasPointAimDirection;

        /// <summary>武器数据缺失时的开镜过渡时长，与 <see cref="WeaponScopeData"/> 的默认值保持一致。</summary>
        private const float DefaultScopeFocusSeconds = 0.16f;

        public PlayerMotor Motor => motor;
        public PlayerWeaponView WeaponView => weaponView;

        /// <summary>是否正在使用固定机枪（HUD 与输入层用）。</summary>
        public bool IsMounted => mountedGun != null;

        /// <summary>正在使用的固定机枪；没使用时为 null。</summary>
        public MountedGun ActiveMountedGun => mountedGun;

        private void Awake()
        {
            input = inputReader;
            slotInput = inputReader;
            fireInput = inputReader;
            reloadInput = inputReader;
            interactInput = inputReader;
            if (interactor == null) interactor = GetComponent<PlayerInteractor>();
            if (airstrike == null) airstrike = GetComponent<AirstrikeController>();
            PlayerTarget.Register(transform);

            // 选项面板里的「相机转速」：GameplaySettings 已在 BeforeSceneLoad 从存档读回
            TopDownCameraFollow follow = cameraFollow != null ? cameraFollow : FindObjectOfType<TopDownCameraFollow>();
            if (follow != null) follow.YawSpeedDegreesPerSecond = GameplaySettings.CameraYawSpeed;

            if (motor == null)
            {
                Debug.LogError($"[{nameof(PlayerController)}] 未指定 PlayerMotor，玩家控制已禁用。", this);
                enabled = false;
                return;
            }

            if (input == null)
            {
                Debug.LogError($"[{nameof(PlayerController)}] 未指定 PlayerInputReader，玩家控制已禁用。", this);
                enabled = false;
                return;
            }

            if (aimSolver == null) Debug.LogWarning($"[{nameof(PlayerController)}] 未指定瞄准解算器，角色不会看向鼠标。", this);
            if (facingView == null) Debug.LogWarning($"[{nameof(PlayerController)}] 未指定朝向表现，角色朝向不会更新。", this);
            if (weaponView == null) Debug.LogWarning($"[{nameof(PlayerController)}] 未指定武器表现，持枪与瞄准不可用。", this);
            if (weaponLoadout == null) Debug.LogWarning($"[{nameof(PlayerController)}] 未指定武器槽，数字键切换不可用。", this);
            if (weaponFire == null) Debug.LogWarning($"[{nameof(PlayerController)}] 未指定射击逻辑，开火不可用。", this);
            if (scopeVignette == null) scopeVignette = FindObjectOfType<ScopeVignetteHud>();

            if (limbAnimator != null)
            {
                limbAnimator.Bind(motor);

                MovementConfig config = motor.Config;
                if (config != null) limbAnimator.SetSpeedRange(config.WalkSpeed, config.RunSpeed);
            }
        }

        private void Update()
        {
            MoveInput snapshot = input.Read();

            if (health != null && health.IsDead)
            {
                if (airstrike != null) airstrike.CancelTargeting();
                LeaveMountedGun(false);
                motor.SetMoveIntent(Vector2.zero, false);
                if (cameraFollow != null)
                {
                    cameraFollow.Aiming = false;
                    cameraFollow.ClearAimProfile();
                }
                if (crosshair != null)
                {
                    crosshair.SetPointer(snapshot.PointerScreenPosition);
                    crosshair.SetArmed(false);
                    crosshair.SetScopeFocus(false, DefaultScopeFocusSeconds);
                }

                if (scopeVignette != null) scopeVignette.SetFocus(false, DefaultScopeFocusSeconds);

                return;
            }

            // 开场运镜等外部系统申请了操作锁：只停操作，血量、重生与表现层照常
            if (GameplayLock.IsLocked)
            {
                aimHeldPrevious = snapshot.AimHeld;
                motor.SetMoveIntent(Vector2.zero, false);

                if (cameraFollow != null)
                {
                    cameraFollow.Aiming = false;
                    cameraFollow.ClearAimProfile();
                }
                if (crosshair != null)
                {
                    crosshair.SetPointer(snapshot.PointerScreenPosition);
                    crosshair.SetArmed(false);
                    crosshair.SetScopeFocus(false, DefaultScopeFocusSeconds);
                }
                if (scopeVignette != null) scopeVignette.SetFocus(false, DefaultScopeFocusSeconds);

                return;
            }

            // 空投选点：玩家可以继续走动，但左键改成投放、右键改成取消，
            // 所以开火与瞄准都要让位，准星也暂时隐藏（由 AirstrikeController 画箭头光标）。
            bool airstrikeTargeting = airstrike != null && airstrike.IsTargeting;

            // Q/E 水平环绕相机：默认 Q 向右转、E 向左转；「反转镜头旋转」把两者对调
            float cameraAxis = GameplaySettings.InvertCameraRotation
                ? snapshot.CameraRotation
                : -snapshot.CameraRotation;
            if (cameraFollow != null) cameraFollow.RotateYaw(cameraAxis, Time.deltaTime);

            // F：靠近固定机枪时上枪，使用中再按一次下枪
            bool mounted = mountedGun != null;
            if (interactInput != null && interactInput.InteractPressedThisFrame)
            {
                if (mounted)
                {
                    LeaveMountedGun(true);
                }
                else
                {
                    // 补给箱与机枪共用 F：箱子更近时这次按下交给长按拾取，别把玩家吸上枪
                    bool crateWins = interactor != null && interactor.BlocksMountedGunInteract;
                    MountedGun nearby = crateWins ? null : MountedGun.FindNearest(transform.position);
                    if (nearby != null) EnterMountedGun(nearby);
                }

                mounted = mountedGun != null;
            }

            // 使用炮台时不能移动，只能转向；人跟着枪身绕枢轴站位
            if (mounted)
            {
                Vector3 mountPosition = mountedGun.MountWorldPosition;
                if ((mountPosition - transform.position).sqrMagnitude > 1e-4f) motor.Teleport(mountPosition);
            }

            // 输入坐标系：屏幕上方 = +Z；相机环绕后整份移动意图跟着转，W 永远是屏幕上方
            Vector2 moveIntent = ToWorldMoveIntent(snapshot.Move);
            motor.SetMoveIntent(mounted ? Vector2.zero : moveIntent, !mounted && snapshot.SprintHeld);

            // 数字键切换武器槽（铝槽与再按当前槽位都会收起武器）；炮台上不允许切枪
            if (!mounted && weaponLoadout != null && slotInput != null)
            {
                int slot = slotInput.ReadPressedSlot();
                if (slot > 0) weaponLoadout.SelectSlot(slot);
            }

            // 右键是切换式瞄准：只在按下边沿翻转一次，且必须手持武器或正在用炮台
            bool aimPressed = snapshot.AimHeld && !aimHeldPrevious;
            aimHeldPrevious = snapshot.AimHeld;

            bool armed = mounted || (weaponView != null && weaponView.IsArmed);
            if (aimPressed && armed && !airstrikeTargeting)
            {
                if (mounted) mountedAiming = !mountedAiming;
                else if (weaponView != null) weaponView.ToggleAiming();
            }

            bool aiming = !airstrikeTargeting && (mounted ? mountedAiming : (weaponView != null && weaponView.IsAiming));

            motor.SpeedMultiplier = mounted
                ? 0f
                : (weaponView != null && aiming && weaponView.Definition != null
                    ? weaponView.Definition.AimSpeedMultiplier
                    : 1f);

            // 输入坐标系：屏幕上方 = +Z；相机环绕后整份输入跟着转，W 永远是屏幕上方
            Vector3 moveWorldDirection = new Vector3(moveIntent.x, 0f, moveIntent.y);

            Vector3 aimWorldDirection = Vector3.zero;
            Vector3 aimWorldPoint = Vector3.zero;
            Ray aimRay = default;
            Vector3 worldReference = transform.position + Vector3.up * aimOriginHeight;
            if (aimSolver != null)
            {
                IAimDirectionProvider provider = aimSolver;
                aimWorldDirection = provider.ResolveAimDirection(snapshot.PointerScreenPosition, worldReference);

                IAimPointProvider pointProvider = aimSolver;
                if (!pointProvider.TryResolveAimPoint(snapshot.PointerScreenPosition, worldReference, out aimWorldPoint))
                {
                    aimWorldPoint = worldReference + aimWorldDirection * 12f;
                }

                // 准星视线：射击层沿它求「准星指着的东西」，命中点才会与准星对齐
                IAimRayProvider rayProvider = aimSolver;
                if (!rayProvider.TryResolveAimRay(snapshot.PointerScreenPosition, out aimRay))
                {
                    aimRay = new Ray(worldReference, aimWorldDirection);
                }
            }

            // 朝向与子弹都用「准星指着的那个世界点」算方位。只按角色高度平面求交的话，
            // 准星贴近角色时两者能差几十度：身体朝前、子弹斜飞。
            if (aimSolver != null && weaponFire != null && weaponFire.TryResolveAimPoint(aimRay, transform, out Vector3 crosshairPoint))
            {
                aimWorldPoint = crosshairPoint;

                Vector3 pointDirection = crosshairPoint - worldReference;
                pointDirection.y = 0f;
                if (pointDirection.sqrMagnitude >= MinPointAimDistance * MinPointAimDistance)
                {
                    aimWorldDirection = pointDirection.normalized;
                    lastPointAimDirection = aimWorldDirection;
                    hasPointAimDirection = true;
                }
                else if (hasPointAimDirection)
                {
                    // 准星压在角色脚下时方位会乱跳，沿用上一帧的朝向
                    aimWorldDirection = lastPointAimDirection;
                }
            }

            // 炮台转向有惯性，会落后于准星：躯干跟着枪身走，才不会身体已对准准星而双手被拉离握把
            Vector3 facingAimDirection = mounted && mountedGun != null
                ? mountedGun.CurrentAimDirection
                : aimWorldDirection;

            if (facingView != null) facingView.SetDirections(moveWorldDirection, facingAimDirection);

            lastAimWorldDirection = aimWorldDirection;
            if (mounted && mountedGun != null) mountedGun.SetAim(aimWorldDirection);

            WeaponDefinition activeWeapon = mounted
                ? mountedGun.Definition
                : (weaponView != null ? weaponView.Definition : null);
            WeaponScopeData scope = armed && activeWeapon != null ? activeWeapon.Combat.Scope : null;
            bool scoped = !airstrikeTargeting && scope != null && scope.Enabled && aiming;
            float focusSeconds = scope != null ? scope.FocusSeconds : DefaultScopeFocusSeconds;

            if (cameraFollow != null)
            {
                cameraFollow.Aiming = aiming;
                cameraFollow.AimDirection = aimWorldDirection;
                if (scoped) cameraFollow.SetAimProfile(scope.ViewHalfHeight, scope.LookAheadDistance);
                else cameraFollow.ClearAimProfile();
            }

            if (crosshair != null)
            {
                crosshair.SetPointer(snapshot.PointerScreenPosition);
                crosshair.SetArmed(armed && !airstrikeTargeting);
                crosshair.SetScopeFocus(scoped, focusSeconds);
            }

            if (scopeVignette != null)
            {
                scopeVignette.SetPointer(snapshot.PointerScreenPosition);
                scopeVignette.ApplyScope(scope);
                scopeVignette.SetFocus(scoped, focusSeconds);
            }

            TickWeaponFire(armed, aimWorldDirection, aimWorldPoint, aimRay);
        }

        /// <summary>把屏幕坐标系（上方 = +Z）的移动意图转到世界坐标，跟随相机的水平环绕角度。</summary>
        private Vector2 ToWorldMoveIntent(Vector2 move)
        {
            if (cameraFollow == null) return move;

            float yaw = cameraFollow.YawDegrees;
            if (Mathf.Abs(yaw) < 0.0001f) return move;

            Vector3 rotated = Quaternion.Euler(0f, yaw, 0f) * new Vector3(move.x, 0f, move.y);
            return new Vector2(rotated.x, rotated.z);
        }

        /// <summary>
        /// 把本帧的武器状态、朝向与移动速度打包给射击逻辑。
        /// 射击层只消费这份快照，不反向依赖输入、移动与表现。
        /// </summary>
        private void TickWeaponFire(bool armed, Vector3 aimWorldDirection, Vector3 aimWorldPoint, Ray aimRay)
        {
            if (weaponFire == null || fireInput == null) return;

            bool mounted = mountedGun != null;
            bool aiming = mounted ? mountedAiming : (weaponView != null && weaponView.IsAiming);
            WeaponDefinition weapon = mounted
                ? mountedGun.Definition
                : (armed && weaponView != null ? weaponView.Definition : null);

            float referenceSpeed = fullSpeedForSpread > 0.01f
                ? fullSpeedForSpread
                : (motor.Config != null ? motor.Config.RunSpeed : 5f);
            float speedNormalized = referenceSpeed > 0.01f
                ? Mathf.Clamp01(motor.HorizontalSpeed / referenceSpeed)
                : 0f;

            Vector3 origin = transform.position + Vector3.up * fireOriginHeight;
            Vector3 muzzle;
            if (mounted)
            {
                muzzle = mountedGun.MuzzleWorldPosition;
            }
            else if (weaponView != null && armed)
            {
                muzzle = weaponView.GetMuzzlePosition(aimWorldDirection);
            }
            else
            {
                muzzle = origin + (aimWorldDirection.sqrMagnitude > 1e-6f ? aimWorldDirection.normalized * 0.4f : transform.forward * 0.4f);
            }

            // 炮台转向有惯性：子弹沿枪身实际朝向从枪口飞出，
            // 否则枪还在转、子弹已经射向准星，枪口处会看到曳光「拐弯」。
            Vector3 fireDirection = mounted && mountedGun != null
                ? mountedGun.CurrentAimDirection
                : aimWorldDirection;

            var fireContext = new WeaponFireContext(
                weapon,
                armed,
                aiming,
                speedNormalized,
                fireDirection,
                aimWorldPoint,
                aimRay,
                origin,
                muzzle,
                transform,
                mounted);

            // 空投选点期间左键要用来投放，不能顺手打出子弹
            bool blockingFire = airstrike != null && airstrike.IsTargeting;

            weaponFire.Tick(Time.deltaTime, in fireContext,
                !blockingFire && fireInput.FireHeld,
                !blockingFire && fireInput.FirePressedThisFrame,
                reloadInput != null && reloadInput.ReloadPressedThisFrame);

            // 炮台没有手持模型，不做换弹动作
            if (!mounted && weaponView != null)
            {
                weaponView.SetReload(weaponFire.IsReloading, weaponFire.ReloadProgress);
            }
        }

        /// <summary>上固定机枪：收起手持武器、把玩家放到站位上、枪身立刻朝向当前瞄准方向。</summary>
        private void EnterMountedGun(MountedGun gun)
        {
            if (gun == null || gun.Definition == null) return;

            mountedGun = gun;
            mountedAiming = false;

            if (weaponLoadout != null) weaponLoadout.Holster();
            if (weaponView != null) weaponView.SetMountedGun(gun);

            gun.Mount(transform, lastAimWorldDirection);
            motor.Teleport(gun.MountWorldPosition);
        }

        /// <summary>下固定机枪：空出炮台、恢复手持状态，可选后退半步避免和支架穿模。</summary>
        private void LeaveMountedGun(bool stepBack)
        {
            if (mountedGun == null) return;

            MountedGun gun = mountedGun;
            mountedGun = null;
            mountedAiming = false;

            gun.Dismount();
            if (weaponView != null) weaponView.SetMountedGun(null);

            if (stepBack && dismountStepBack > 0f)
            {
                Vector3 away = transform.position - gun.transform.position;
                away.y = 0f;
                if (away.sqrMagnitude < 1e-4f) away = -transform.forward;

                motor.Teleport(transform.position + away.normalized * dismountStepBack);
            }
        }

        private void OnDestroy() => PlayerTarget.Unregister(transform);
    }
}
