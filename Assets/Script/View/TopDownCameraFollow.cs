using UnityEngine;
using UnityEngine.Serialization;

namespace TopDown.View
{
    /// <summary>
    /// 透视俯视跟随相机：固定俯角、平滑跟随目标，并支持瞄准时拉近与朝瞄准方向偏移。
    /// 还可以绕目标水平环绕（Q/E），此时俯角与距离不变，只换观察方位。
    /// 视野用「焦点平面上的可见半高（米）」描述，写入相机时按机位距离换算成竖直视野角，
    /// 因此调机位高度只会改透视强度，不会顺带改掉画面里能看到多大一片区域。
    /// 只跟随，不参与角色逻辑；瞄准状态由组合根每帧写入。
    /// 瞄准机位可以被单把武器覆盖（狙击开镜），不覆盖时沿用通用参数。
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [DisallowMultipleComponent]
    public sealed class TopDownCameraFollow : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [Tooltip("相机相对目标的偏移，决定俯角与距离")]
        [SerializeField] private Vector3 offset = new Vector3(0f, 9.8f, -9.8f);
        [Tooltip("跟随平滑时间，0 表示硬跟随")]
        [SerializeField, Min(0f)] private float smoothTime = 0.12f;
        [Tooltip("焦点平面上的可见半高（米）。透视下按机位距离换算成竖直视野角，6.5 约等于 50° FOV")]
        [SerializeField, Min(0.5f), FormerlySerializedAs("orthographicSize")] private float viewHalfHeight = 6.5f;
        [Tooltip("开始时直接贴到目标位置，避免从初始机位飞过去")]
        [SerializeField] private bool snapOnStart = true;

        [Header("瞄准")]
        [Tooltip("瞄准时的视野半高（米），越小越近")]
        [SerializeField, Min(0.1f), FormerlySerializedAs("aimOrthographicSize")] private float aimViewHalfHeight = 4.6f;
        [Tooltip("瞄准时相机焦点朝瞄准方向偏移的距离（米），0 表示不偏移")]
        [SerializeField, Min(0f)] private float aimLookAheadDistance = 1.5f;
        [Tooltip("视野缩放速度（视野半高，米/秒），0 表示瞬间")]
        [SerializeField, Min(0f)] private float zoomSpeed = 12f;
        [Tooltip("瞄准前视偏移的推进速度（米/秒），0 表示瞬间")]
        [SerializeField, Min(0f)] private float lookAheadSpeed = 8f;
        [Tooltip("瞄准前视方向跟随准星方位的平滑时间（秒），0 表示不平滑。\n" +
                 "准星射线在近物与远处地面之间跳变时方位会逐帧抖动，直接用于偏移会让画面抽动")]
        [SerializeField, Min(0f)] private float aimDirectionSmoothTime = 0.12f;

        [Header("环绕旋转")]
        [Tooltip("按住 Q/E 时相机绕玩家的水平转动角速度（度/秒）")]
        [SerializeField, Min(0f)] private float yawSpeedDegreesPerSecond = 60f;

        private Vector3 followVelocity;
        private Vector3 focusPosition;
        private float currentViewHalfHeight;
        private float currentLookAhead;
        private float yawDegrees;
        private Vector3 lastFlatAim = Vector3.forward;
        private float aimYawDegrees;
        private float aimYawVelocity;
        private bool hasAimYaw;
        private bool hasAimProfile;
        private float aimProfileHalfHeight;
        private float aimProfileLookAhead;
        private Camera cachedCamera;

        /// <summary>前视距离小于这个值（米）时，前视方向直接对齐准星，不做平滑。</summary>
        private const float AimDirectionSnapLookAhead = 0.2f;

        /// <summary>是否处于瞄准状态（拉近 + 朝瞄准方向偏移）。</summary>
        public bool Aiming { get; set; }

        /// <summary>当前瞄准方向（世界空间水平向量），用于决定偏移方向。</summary>
        public Vector3 AimDirection { get; set; }

        /// <summary>Q/E 环绕转速（度/秒）。选项面板里的「相机转速」会在组合根初始化时写进来。</summary>
        public float YawSpeedDegreesPerSecond
        {
            get { return yawSpeedDegreesPerSecond; }
            set { yawSpeedDegreesPerSecond = Mathf.Max(0f, value); }
        }

        /// <summary>
        /// 纯视觉的额外偏移（后坐力抖动等）。加在跟随位置上，不参与平滑，
        /// 因此不会污染跟随状态，也不会影响任何弹道计算。
        /// </summary>
        public Vector3 ShakeOffset { get; set; }

        /// <summary>
        /// 外部导演（开场运镜等）接管机位。为 true 时跟随逻辑完全停止写入 transform 与视野，
        /// 由接管方自己驱动相机；接管方结束后先置回 false，再调用 <see cref="SnapToTarget"/> 交还。
        /// 这样开场演出不需要改跟随参数，跟随相机也不知道演出的存在。
        /// </summary>
        public bool PoseOverrideActive { get; set; }

        /// <summary>当前机位偏移（已应用环绕角度），供外部导演从结束机位反推起点。</summary>
        public Vector3 CurrentOffset => RotatedOffset;

        /// <summary>非瞄准状态的视野半高（米）。</summary>
        public float DefaultViewHalfHeight => viewHalfHeight;

        /// <summary>当前生效的视野半高（米，焦点平面上的可见半高），供准星等做世界尺寸换算。</summary>
        public float CurrentViewHalfHeight => currentViewHalfHeight;

        /// <summary>相机到焦点的距离（米），由机位偏移决定，前视偏移不改变它。</summary>
        public float FocusDistance => Mathf.Max(0.1f, RotatedOffset.magnitude);

        /// <summary>跟随目标，空表示没有可跟随的对象。</summary>
        public Transform Target => target;

        /// <summary>当前生效的前视偏移距离（米），用于验证。</summary>
        public float CurrentLookAhead => currentLookAhead;

        /// <summary>相机相对默认机位的水平环绕角度（度，绕世界 Y 轴，正值为向右转）。</summary>
        public float YawDegrees => yawDegrees;

        public void SetTarget(Transform value) => target = value;

        /// <summary>
        /// 把「焦点平面上的可见半高」换算成透视竖直视野角（度）。
        /// 正交时画面高度与距离无关，透视下可见高度 = 2 × 距离 × tan(FOV / 2)。
        /// </summary>
        public static float HalfHeightToFieldOfView(float halfHeight, float distance)
        {
            return 2f * Mathf.Atan2(Mathf.Max(0.01f, halfHeight), Mathf.Max(0.1f, distance)) * Mathf.Rad2Deg;
        }

        /// <summary>按视野半高写入透视相机；开场运镜等接管方也用它，保证交接时视野不跳。</summary>
        public static void ApplyPerspectiveFraming(Camera camera, float halfHeight, float distance)
        {
            if (camera == null) return;

            camera.orthographic = false;
            camera.fieldOfView = HalfHeightToFieldOfView(halfHeight, distance);
        }

        /// <summary>
        /// 水平环绕旋转：axis 为 -1..1 的输入（Q 负、E 正），按 <see cref="yawSpeedDegreesPerSecond"/> 积分。
        /// 角度不设限，可以连续绕圈；不调用时保持当前角度。只转相机，不改目标与角色朝向。
        /// </summary>
        public void RotateYaw(float axis, float deltaTime)
        {
            if (Mathf.Abs(axis) < 0.0001f || yawSpeedDegreesPerSecond <= 0f || deltaTime <= 0f) return;

            yawDegrees = Mathf.Repeat(yawDegrees + axis * yawSpeedDegreesPerSecond * deltaTime, 360f);
            ApplyProjection();
        }

        /// <summary>
        /// 由组合根按当前武器写入瞄准机位（开镜用）。不调用或调用 <see cref="ClearAimProfile"/>
        /// 时沿用序列化里的通用瞄准参数，其他武器的表现完全不变。
        /// </summary>
        public void SetAimProfile(float halfHeight, float lookAheadDistance)
        {
            hasAimProfile = true;
            aimProfileHalfHeight = Mathf.Max(0.1f, halfHeight);
            aimProfileLookAhead = Mathf.Max(0f, lookAheadDistance);
        }

        /// <summary>清掉指定武器的瞄准机位，回到通用瞄准参数。</summary>
        public void ClearAimProfile() => hasAimProfile = false;

        private void Awake()
        {
            currentViewHalfHeight = viewHalfHeight;
            focusPosition = target != null ? target.position : transform.position - offset;

            // 开场运镜等接管方已经先摆好机位时不要抢镜头
            if (PoseOverrideActive) return;

            ApplyProjection();
            if (snapOnStart && target != null) SnapToTarget();
        }

        private void LateUpdate()
        {
            if (PoseOverrideActive) return;
            if (target == null) return;

            // 前视方向按角度平滑：准星射线每帧都可能在近物与远处地面之间跳，
            // 方位不连续，直接乘以前视距离会让画面横向抽动。
            Vector3 flatAim = AimDirection;
            flatAim.y = 0f;
            if (flatAim.sqrMagnitude > 0.0001f)
            {
                flatAim.Normalize();
                float targetYaw = Mathf.Atan2(flatAim.x, flatAim.z) * Mathf.Rad2Deg;

                // 前视距离还很小（未瞄准或刚开镜）时直接对齐：偏移量小到看不出方向变化，
                // 而开镜瞬间方向已经是准星方向，前视不会先沿旧方向推出去再转回来。
                if (!hasAimYaw || aimDirectionSmoothTime <= 0f || currentLookAhead <= AimDirectionSnapLookAhead)
                {
                    aimYawDegrees = targetYaw;
                    aimYawVelocity = 0f;
                    hasAimYaw = true;
                }
                else
                {
                    aimYawDegrees = Mathf.SmoothDampAngle(aimYawDegrees, targetYaw, ref aimYawVelocity,
                        aimDirectionSmoothTime, Mathf.Infinity, Time.deltaTime);
                }

                float yawRadians = aimYawDegrees * Mathf.Deg2Rad;
                lastFlatAim = new Vector3(Mathf.Sin(yawRadians), 0f, Mathf.Cos(yawRadians));
            }

            float targetLookAhead = Aiming
                ? (hasAimProfile ? aimProfileLookAhead : aimLookAheadDistance)
                : 0f;
            currentLookAhead = lookAheadSpeed <= 0f
                ? targetLookAhead
                : Mathf.MoveTowards(currentLookAhead, targetLookAhead, lookAheadSpeed * Time.deltaTime);

            // 只平滑焦点（玩家位置），机位 = 焦点 + 偏移：环绕时偏移瞬时生效，
            // 目标始终停在画面中心，不会因为平滑而甩出去。
            Vector3 desiredFocus = target.position;
            focusPosition = smoothTime <= 0f
                ? desiredFocus
                : Vector3.SmoothDamp(focusPosition, desiredFocus, ref followVelocity, smoothTime);

            Vector3 cameraOffset = RotatedOffset;
            if (currentLookAhead > 0.0001f) cameraOffset += lastFlatAim * currentLookAhead;

            transform.position = focusPosition + cameraOffset + ShakeOffset;
            transform.rotation = YawRotation;

            float targetHalfHeight = Aiming
                ? (hasAimProfile ? aimProfileHalfHeight : aimViewHalfHeight)
                : viewHalfHeight;
            currentViewHalfHeight = zoomSpeed <= 0f
                ? targetHalfHeight
                : Mathf.MoveTowards(currentViewHalfHeight, targetHalfHeight, zoomSpeed * Time.deltaTime);

            ApplyPerspectiveFraming(Camera, currentViewHalfHeight, FocusDistance);
        }

        private void OnValidate()
        {
            if (!Application.isPlaying)
            {
                currentViewHalfHeight = viewHalfHeight;
                ApplyProjection();
            }
        }

        private Camera Camera => cachedCamera != null ? cachedCamera : (cachedCamera = GetComponent<Camera>());

        /// <summary>
        /// 立刻把机位贴到目标（跳过平滑），不改变俯角与环绕角度。
        /// 外部导演结束接管时用它把机位无缝交还给跟随逻辑。
        /// </summary>
        public void SnapToTarget()
        {
            if (target == null) return;

            focusPosition = target.position;
            followVelocity = Vector3.zero;
            aimYawVelocity = 0f;
            currentViewHalfHeight = viewHalfHeight;
            currentLookAhead = 0f;
            transform.position = focusPosition + RotatedOffset + ShakeOffset;
            transform.rotation = YawRotation;

            ApplyPerspectiveFraming(Camera, currentViewHalfHeight, FocusDistance);
        }

        private void ApplyProjection()
        {
            if (PoseOverrideActive) return;

            transform.rotation = YawRotation;
            ApplyPerspectiveFraming(Camera, currentViewHalfHeight, FocusDistance);
        }

        /// <summary>按当前环绕角度旋转后的跟随偏移，俯角保持不变。</summary>
        private Vector3 RotatedOffset => Mathf.Abs(yawDegrees) < 0.0001f
            ? offset
            : Quaternion.Euler(0f, yawDegrees, 0f) * offset;

        private Quaternion YawRotation => RotatedOffset.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(-RotatedOffset.normalized, Vector3.up)
            : transform.rotation;
    }
}
