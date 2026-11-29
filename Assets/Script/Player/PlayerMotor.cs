using UnityEngine;
using TopDown.Config;
using TopDown.Core;

namespace TopDown.Player
{
    /// <summary>
    /// 逻辑层：把移动意图解算成刚体速度，并推进体力。
    /// 只依赖配置与输入数据，不关心输入来源，也不处理朝向与动画（那些是表现层的事）。
    /// 速度在 FixedUpdate 中写入刚体，输入意图由 <see cref="SetMoveIntent"/> 在 Update 中缓存。
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [DisallowMultipleComponent]
    public sealed class PlayerMotor : MonoBehaviour, ILocomotionState
    {
        [SerializeField] private MovementConfig config;
        [SerializeField] private Rigidbody body;

        [Header("斜面")]
        [Tooltip("坡度大于该角度时按坡面方向施加速度，避免水平速度被坡面换算成额外的爬升")]
        [SerializeField, Range(0f, 45f)] private float slopeProjectionMinAngle = 5f;
        [Tooltip("坡度上限：比这更陡的面按墙处理，不做贴坡投影")]
        [SerializeField, Range(10f, 89f)] private float slopeProjectionMaxAngle = 60f;
        [Tooltip("探测脚下法线的射线余量（米），从胶囊中心向下打")]
        [SerializeField, Min(0.05f)] private float groundProbeMargin = 0.35f;
        [Tooltip("贴坡时朝坡面下压的速度（米/秒），避免胶囊悬在斜面上方来回弹")]
        [SerializeField, Min(0f)] private float groundSnapSpeed = 1.5f;

        private Collider bodyCollider;

        private Vector2 moveIntent;
        private bool sprintIntent;
        private Vector3 planarVelocity;
        private StaminaModel stamina;

        /// <summary>
        /// 外部状态（射击、持械、减速区等）的速度修正钩子，1 表示无修正。
        /// </summary>
        public float SpeedMultiplier { get; set; } = 1f;

        public MovementConfig Config => config;
        public Vector3 PlanarVelocity => planarVelocity;
        public float HorizontalSpeed => planarVelocity.magnitude;
        public bool IsSprinting { get; private set; }
        public bool IsExhausted => stamina != null && stamina.IsExhausted;
        public float StaminaNormalized => stamina != null ? stamina.Normalized : 0f;

        private void Awake()
        {
            if (body == null) body = GetComponent<Rigidbody>();
            if (bodyCollider == null) bodyCollider = GetComponent<Collider>();

            if (config == null)
            {
                Debug.LogError($"[{nameof(PlayerMotor)}] 未指定 MovementConfig，移动逻辑已禁用。", this);
                enabled = false;
                return;
            }

            // 朝向由表现层控制，刚体只负责位移，避免物理扭矩把角色推倒。
            body.freezeRotation = true;

            stamina = new StaminaModel(
                config.MaxStamina,
                config.SprintDrainPerSecond,
                config.StaminaRegenPerSecond,
                config.ExhaustedRecoverThreshold);
        }

        /// <summary>缓存本帧的移动意图，实际位移在下一个 FixedUpdate 生效。</summary>
        public void SetMoveIntent(Vector2 move, bool sprintHeld)
        {
            moveIntent = Vector2.ClampMagnitude(move, 1f);
            sprintIntent = sprintHeld;
        }

        /// <summary>把角色瞬移到指定位置（上下固定机枪等），同时清掉残余速度，避免滑动。</summary>
        public void Teleport(Vector3 position)
        {
            moveIntent = Vector2.zero;
            sprintIntent = false;
            planarVelocity = Vector3.zero;

            if (body == null) body = GetComponent<Rigidbody>();

            if (body != null)
            {
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.position = position;

                // 刚体的位置要等下一个物理步才同步到 Transform，这里同时写一次，
                // 上下机枪/随枪环绕时当帧就能对上（否则手会短暂够不到握把）。
                transform.position = position;
            }
            else
            {
                transform.position = position;
            }
        }

        private void FixedUpdate()
        {
            if (stamina == null) return;

            float deltaTime = Time.fixedDeltaTime;
            bool hasMove = moveIntent.sqrMagnitude > 0.0001f;

            IsSprinting = stamina.Tick(sprintIntent, hasMove, deltaTime);

            float targetSpeed = (IsSprinting ? config.RunSpeed : config.WalkSpeed) * Mathf.Max(0f, SpeedMultiplier);
            Vector3 desiredVelocity = hasMove
                ? new Vector3(moveIntent.x, 0f, moveIntent.y).normalized * targetSpeed
                : Vector3.zero;

            float rate = desiredVelocity.sqrMagnitude > planarVelocity.sqrMagnitude
                ? config.Acceleration
                : config.Deceleration;

            planarVelocity = Vector3.MoveTowards(planarVelocity, desiredVelocity, rate * deltaTime);
            ApplyVelocity();
        }

        /// <summary>
        /// 把平滑后的水平速度写进刚体。陡坡上不能只写水平分量：胶囊被斜面顶起来的那部分速度
        /// 会和水平速度叠加，让沿坡速度超过配置速度（实测 50° 楼梯上快 26%）。
        /// 所以贴坡时改成「沿坡方向施加速度、速率保持不变」——坡度越陡，水平分量越小、垂直分量越大。
        /// 速度要额外带一点朝坡面的下压量，否则纯切向速度会让胶囊悬在斜面上方（实测浮 0.13~0.2m）；
        /// 静止时再抵消掉重力沿坡面的分量，不然零摩擦胶囊会一直慢慢往下滑。
        /// </summary>
        private void ApplyVelocity()
        {
            Vector3 horizontal = new Vector3(planarVelocity.x, 0f, planarVelocity.z);
            bool grounded = TryGetGroundNormal(out Vector3 normal);
            float slopeAngle = grounded ? Vector3.Angle(normal, Vector3.up) : 0f;

            if (grounded && slopeAngle >= slopeProjectionMinAngle && slopeAngle <= slopeProjectionMaxAngle)
            {
                Vector3 alongSlope = Vector3.ProjectOnPlane(horizontal, normal);
                Vector3 velocity = alongSlope.sqrMagnitude > 1e-6f
                    ? alongSlope.normalized * horizontal.magnitude
                    : -Vector3.ProjectOnPlane(Physics.gravity, normal) * Time.fixedDeltaTime;

                body.velocity = velocity - normal * groundSnapSpeed;
                return;
            }

            float vertical = body.velocity.y;
            // 贴地时不保留向上的残留速度，否则从坡顶迈上平台会被「甩」一下
            if (grounded && vertical > 0f) vertical = 0f;

            body.velocity = new Vector3(planarVelocity.x, vertical, planarVelocity.z);
        }

        /// <summary>脚下的地面法线；打不到（悬空/台阶缝隙）时返回 false。</summary>
        private bool TryGetGroundNormal(out Vector3 normal)
        {
            normal = Vector3.up;

            Vector3 origin = bodyCollider != null
                ? bodyCollider.bounds.center
                : transform.position + Vector3.up * 0.9f;
            float distance = (bodyCollider != null ? bodyCollider.bounds.extents.y : 0.9f) + groundProbeMargin;

            if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, distance, ~0, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            normal = hit.normal;
            return true;
        }
    }
}
