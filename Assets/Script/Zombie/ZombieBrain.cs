using UnityEngine;

namespace TopDown.Zombie
{
    /// <summary>丧尸行为状态。</summary>
    public enum ZombieState
    {
        /// <summary>原地发呆。</summary>
        Idle = 0,

        /// <summary>在出生点附近游荡。</summary>
        Patrol = 1,

        /// <summary>发现玩家并靠近。</summary>
        Chase = 2,

        /// <summary>抬手 → 挥击 → 冷却。</summary>
        Attack = 3,

        /// <summary>已死亡。</summary>
        Dead = 4,
    }

    /// <summary>
    /// 每帧喂给丧尸大脑的感知快照。大脑不读 Transform、不查场景，
    /// 因此状态机可以脱离场景单独验证。
    /// </summary>
    public readonly struct ZombieSenses
    {
        /// <summary>是否知道玩家位置。</summary>
        public readonly bool HasTarget;

        /// <summary>到玩家的水平距离（米）。</summary>
        public readonly float DistanceToTarget;

        /// <summary>指向玩家的水平方向（已归一化）。</summary>
        public readonly Vector3 DirectionToTarget;

        /// <summary>当前巡逻方向（已归一化），零向量表示没有巡逻点。</summary>
        public readonly Vector3 PatrolDirection;

        /// <summary>是否已到达巡逻点。</summary>
        public readonly bool PatrolArrived;

        public readonly float DeltaTime;

        public ZombieSenses(
            bool hasTarget,
            float distanceToTarget,
            Vector3 directionToTarget,
            Vector3 patrolDirection,
            bool patrolArrived,
            float deltaTime)
        {
            HasTarget = hasTarget;
            DistanceToTarget = distanceToTarget;
            DirectionToTarget = directionToTarget;
            PatrolDirection = patrolDirection;
            PatrolArrived = patrolArrived;
            DeltaTime = deltaTime;
        }
    }

    /// <summary>
    /// 丧尸状态机：待机 → 巡逻 → 追击 → 攻击 → 死亡。
    /// 只产出「想往哪走、走多快、这一帧是否挥出」三个意图，具体的刚体、动画与伤害由表现/执行层完成。
    /// </summary>
    public sealed class ZombieBrain
    {
        private readonly ZombieDefinition definition;

        /// <summary>本次刷怪生效的奔跑概率（0~1），由导演按波次提高后传入。</summary>
        private readonly float runChance;

        private float idleTimer;
        private float windupTimer;
        private float attackCooldown;
        private bool attackReleased;
        private bool pendingAttack;

        /// <param name="runChance">
        /// 本具丧尸的奔跑概率；小于 0 表示沿用 <see cref="ZombieDefinition.RunChance"/>。
        /// </param>
        public ZombieBrain(ZombieDefinition definition, float runChance = -1f)
        {
            this.definition = definition;
            this.runChance = runChance < 0f
                ? definition.RunChance
                : Mathf.Clamp01(runChance);
            State = ZombieState.Idle;
            idleTimer = 0.4f + Random.value * 0.8f;
        }

        public ZombieState State { get; private set; }

        /// <summary>本段追击是否在奔跑（进入追击时掷骰决定，整段保持）。</summary>
        public bool IsRunning { get; private set; }

        /// <summary>本次生效的奔跑概率。</summary>
        public float RunChance => runChance;

        /// <summary>本帧想移动的水平方向（零向量表示原地）。</summary>
        public Vector3 DesiredDirection { get; private set; }

        /// <summary>本帧想要的移动速度（米/秒）。</summary>
        public float DesiredSpeed { get; private set; }

        /// <summary>攻击抬手进度（0 抬手开始，1 即将挥出），供动作层使用。</summary>
        public float AttackProgress
        {
            get
            {
                if (State != ZombieState.Attack) return 0f;

                float windup = Mathf.Max(0.01f, definition.AttackWindupSeconds);
                return Mathf.Clamp01(1f - windupTimer / windup);
            }
        }

        public float AttackCooldown => Mathf.Max(0f, attackCooldown);

        /// <summary>推进状态机。</summary>
        public void Tick(in ZombieSenses senses)
        {
            DesiredDirection = Vector3.zero;
            DesiredSpeed = 0f;

            if (State == ZombieState.Dead) return;

            float deltaTime = Mathf.Max(0f, senses.DeltaTime);
            if (attackCooldown > 0f) attackCooldown = Mathf.Max(0f, attackCooldown - deltaTime);

            bool canSeeTarget = senses.HasTarget && senses.DistanceToTarget <= definition.AggroRange;

            switch (State)
            {
                case ZombieState.Idle:
                    if (canSeeTarget)
                    {
                        EnterChase();
                        break;
                    }

                    idleTimer -= deltaTime;
                    if (idleTimer <= 0f) State = ZombieState.Patrol;
                    break;

                case ZombieState.Patrol:
                    if (canSeeTarget)
                    {
                        EnterChase();
                        break;
                    }

                    if (senses.PatrolArrived || senses.PatrolDirection.sqrMagnitude < 1e-4f)
                    {
                        EnterIdle();
                        break;
                    }

                    DesiredDirection = senses.PatrolDirection;
                    DesiredSpeed = definition.WalkSpeed;
                    break;

                case ZombieState.Chase:
                    if (!senses.HasTarget || senses.DistanceToTarget > definition.LoseAggroRange)
                    {
                        EnterIdle();
                        break;
                    }

                    if (senses.DistanceToTarget <= definition.AttackRange && attackCooldown <= 0f)
                    {
                        State = ZombieState.Attack;
                        windupTimer = definition.AttackWindupSeconds;
                        attackReleased = false;
                        break;
                    }

                    DesiredDirection = senses.DirectionToTarget;
                    DesiredSpeed = IsRunning ? definition.RunSpeed : definition.ChaseSpeed;
                    break;

                case ZombieState.Attack:
                    if (!senses.HasTarget)
                    {
                        EnterIdle();
                        break;
                    }

                    // 抬手期间站定，只保持朝向
                    DesiredDirection = senses.DirectionToTarget;
                    DesiredSpeed = 0f;

                    windupTimer -= deltaTime;
                    if (!attackReleased && windupTimer <= 0f)
                    {
                        attackReleased = true;
                        pendingAttack = true;
                    }

                    // 挥出后再停一小会儿才回到追击，避免贴脸时每帧重新抬手
                    if (windupTimer <= -0.15f)
                    {
                        attackCooldown = definition.AttackIntervalSeconds;
                        State = ZombieState.Chase;
                    }

                    break;
            }
        }

        /// <summary>取走本帧的挥击请求（只会返回一次 true）。</summary>
        public bool ConsumeAttack()
        {
            if (!pendingAttack) return false;

            pendingAttack = false;
            return true;
        }

        /// <summary>进入死亡状态，立即停止一切意图。</summary>
        public void Kill()
        {
            State = ZombieState.Dead;
            DesiredDirection = Vector3.zero;
            DesiredSpeed = 0f;
            pendingAttack = false;
            IsRunning = false;
        }

        /// <summary>进入追击：只在刚发现玩家时掷一次骰子，整段追击保持不变。</summary>
        private void EnterChase()
        {
            State = ZombieState.Chase;
            IsRunning = runChance > 0f && Random.value < runChance;
        }

        private void EnterIdle()
        {
            State = ZombieState.Idle;
            IsRunning = false;
            idleTimer = definition.IdleSeconds * Random.Range(0.6f, 1.4f);
        }
    }
}
