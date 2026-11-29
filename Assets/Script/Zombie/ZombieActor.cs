using System;
using System.Collections;
using System.Collections.Generic;
using TopDown.Gameplay;
using UnityEngine;
using TopDown.Core;
using TopDown.Player;
using TopDown.View;

namespace TopDown.Zombie
{
    /// <summary>
    /// 丧尸执行层：拥有血量、刚体与外观，把 <see cref="ZombieBrain"/> 的意图变成位移、朝向与伤害，
    /// 并通过 <see cref="IDamageable"/> 接受任何来源的伤害。数据全部来自 <see cref="ZombieDefinition"/>，
    /// 因此三种变体共用同一套代码。
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class ZombieActor : MonoBehaviour, IFireBurnable
    {
        [Header("数据")]
        [SerializeField] private ZombieDefinition definition;

        [Header("引用")]
        [SerializeField] private Rigidbody body;
        [SerializeField] private Collider bodyCollider;
        [SerializeField] private Transform visualRoot;
        [SerializeField] private ZombieProceduralAnimator animator;
        [SerializeField] private ZombieHealthBar healthBar;
        [Tooltip("死亡时的肢解表现；留空则在 Awake 时自动查找")]
        [SerializeField] private ZombieDismemberment dismemberment;
        [Tooltip("用于受击染色的渲染器；留空则在 Awake 时自动收集")]
        [SerializeField] private Renderer[] renderers;
        [Tooltip("模型自身的高度归一化系数：由 ZombiePrefabBuilder 按包围盒写入，让不同模型的丧尸看起来一样高")]
        [SerializeField, Min(0.1f)] private float visualScale = 1f;

        [Header("受击反馈")]
        [SerializeField, Min(0.01f)] private float hitFlashSeconds = 0.12f;
        [SerializeField] private Color hitFlashColor = new Color(1f, 0.85f, 0.85f, 1f);
        [Tooltip("死亡后多久销毁（秒）")]
        [SerializeField, Min(0.5f)] private float corpseSeconds = 8f;

        [Header("巡逻")]
        [Tooltip("到达巡逻点的判定距离（米）")]
        [SerializeField, Min(0.1f)] private float patrolArriveDistance = 0.6f;

        private ZombieBrain brain;
        private MaterialPropertyBlock propertyBlock;
        private float health;
        private float maxHealth = 1f;
        private float hitFlashTimer;
        private Vector3 homePosition;
        private Vector3 patrolTarget;
        private bool hasPatrolTarget;
        private float yaw;
        private bool dead;
        private DamageInfo lastDamage;
        private bool hasLastDamage;

        // 联机：客机不跑 AI 与物理，完全由服务器快照驱动
        private bool remoteSimulate;
        private Vector3 remoteTarget;
        private float remoteYaw;
        private float remoteSpeed;
        private float remoteAttack;
        private int appliedSeveredMask;

        // 对象池相关：池化后不再 Destroy，由池负责回收复用
        private ZombiePool pool;
        private float healthScale = 1f;
        private float speedScale = 1f;

        /// <summary>死亡事件，参数为自身，供刷怪器/统计使用。</summary>
        public event Action<ZombieActor> Died;

        public ZombieDefinition Definition => definition;
        public ZombieState State => brain != null ? brain.State : ZombieState.Dead;
        public bool IsDead => dead;

        /// <summary>本段追击是否在奔跑（供调试与表现层使用）。</summary>
        public bool IsRunning => brain != null && brain.IsRunning;
        public float HealthNormalized => maxHealth <= 0f ? 0f : Mathf.Clamp01(health / maxHealth);
        public float CurrentHealth => health;

        /// <summary>是否由对象池管理（死亡后回收而不是销毁）。</summary>
        public bool IsPooled => pool != null;

        /// <summary>本次挥击的动画进度 0~1（联机同步用）。</summary>
        public float AttackProgress { get; private set; }

        /// <summary>当前期望移动速度（联机同步用）。</summary>
        public float CurrentSpeed { get; private set; }

        /// <summary>模型朝向的偏航角（联机同步用）。</summary>
        public float VisualYaw => visualRoot != null ? visualRoot.eulerAngles.y : transform.eulerAngles.y;

        /// <summary>是否由服务器快照驱动（客机上的丧尸）。</summary>
        public bool IsRemoteSimulated => remoteSimulate;

        private void Awake()
        {
            if (body == null) body = GetComponent<Rigidbody>();
            if (bodyCollider == null) bodyCollider = GetComponent<Collider>();
            if (visualRoot == null && transform.childCount > 0) visualRoot = transform.GetChild(0);
            if (animator == null) animator = GetComponentInChildren<ZombieProceduralAnimator>();
            if (healthBar == null) healthBar = GetComponentInChildren<ZombieHealthBar>();
            if (dismemberment == null) dismemberment = GetComponent<ZombieDismemberment>();

            if (definition == null)
            {
                Debug.LogError($"[{nameof(ZombieActor)}] 未指定 ZombieDefinition，丧尸已禁用。", this);
                enabled = false;
                return;
            }

            if (renderers == null || renderers.Length == 0)
            {
                renderers = GetComponentsInChildren<Renderer>(true);
            }

            maxHealth = Mathf.Max(1f, definition.MaxHealth);
            health = maxHealth;
            homePosition = transform.position;
            yaw = visualRoot != null ? visualRoot.eulerAngles.y : transform.eulerAngles.y;

            if (visualRoot != null) visualRoot.localScale = Vector3.one * (definition.BodyScale * visualScale);
            body.freezeRotation = true;

            brain = new ZombieBrain(definition);

            ApplyTint(definition.Tint);

            if (healthBar != null)
            {
                healthBar.SetHeight(definition.HealthBarHeight * definition.BodyScale);
                healthBar.SetHealth(1f);
                healthBar.SetVisible(false);
            }
        }

        private void Update()
        {
            if (remoteSimulate)
            {
                TickRemoteMotion();
                TickHitFlash();
                return;
            }

            if (dead || brain == null) return;

            TickHitFlash();

            Transform player = ResolveTarget(transform.position);
            bool hasTarget = player != null;

            Vector3 toTarget = Vector3.zero;
            float distance = float.MaxValue;
            if (hasTarget)
            {
                toTarget = player.position - transform.position;
                toTarget.y = 0f;
                distance = toTarget.magnitude;
            }

            Vector3 patrolDirection = TickPatrol(out bool patrolArrived);

            var senses = new ZombieSenses(
                hasTarget,
                distance,
                distance > 0.001f ? toTarget / distance : Vector3.zero,
                patrolDirection,
                patrolArrived,
                Time.deltaTime);

            brain.Tick(in senses);

            if (brain.ConsumeAttack()) PerformAttack(player);

            Vector3 facing = brain.DesiredDirection;
            if (facing.sqrMagnitude < 1e-4f && hasTarget && brain.State != ZombieState.Idle)
            {
                facing = distance > 0.001f ? toTarget / distance : Vector3.zero;
            }

            TickFacing(facing);

            if (animator != null)
            {
                CurrentSpeed = brain.DesiredSpeed * speedScale;
                AttackProgress = brain.AttackProgress;
                animator.SetSpeed(CurrentSpeed);
                animator.SetAttackProgress(AttackProgress);
            }
        }

        private void FixedUpdate()
        {
            if (remoteSimulate) return;
            if (dead || brain == null || body == null) return;

            Vector3 direction = brain.DesiredDirection;
            float speed = brain.DesiredSpeed * speedScale;

            Vector3 velocity = direction.sqrMagnitude > 1e-4f
                ? direction.normalized * speed
                : Vector3.zero;

            body.velocity = new Vector3(velocity.x, body.velocity.y, velocity.z);
        }

        /// <summary>由任何伤害来源调用。</summary>
        public void ApplyDamage(in DamageInfo info)
        {
            if (dead || info.Amount <= 0f) return;

            health = Mathf.Max(0f, health - info.Amount);
            lastDamage = info;
            hasLastDamage = true;

            if (healthBar != null)
            {
                healthBar.SetVisible(true);
                healthBar.SetHealth(HealthNormalized);
            }

            hitFlashTimer = hitFlashSeconds;
            ApplyTint(hitFlashColor);
            if (animator != null) animator.PlayHit();

            if (health <= 0f) Die();
        }

        private void PerformAttack(Transform player)
        {
            if (player == null) return;

            Vector3 toPlayer = player.position - transform.position;
            toPlayer.y = 0f;
            if (toPlayer.magnitude > definition.AttackRange + 0.3f) return;

            IDamageable damageable = player.GetComponentInParent<IDamageable>();
            if (damageable == null || damageable.IsDead) return;

            var damage = new DamageInfo(
                definition.AttackDamage,
                player.position,
                toPlayer.sqrMagnitude > 1e-4f ? toPlayer.normalized : transform.forward,
                transform.position,
                gameObject,
                DamageKind.Melee);

            damageable.ApplyDamage(in damage);
        }

        private Vector3 TickPatrol(out bool arrived)
        {
            arrived = false;
            if (definition.PatrolRadius <= 0.01f) return Vector3.zero;

            if (!hasPatrolTarget)
            {
                Vector2 offset = UnityEngine.Random.insideUnitCircle * definition.PatrolRadius;
                patrolTarget = homePosition + new Vector3(offset.x, 0f, offset.y);
                hasPatrolTarget = true;
            }

            Vector3 delta = patrolTarget - transform.position;
            delta.y = 0f;

            if (delta.magnitude <= patrolArriveDistance)
            {
                arrived = true;
                hasPatrolTarget = false;
                return Vector3.zero;
            }

            return delta.normalized;
        }

        private void TickFacing(Vector3 direction)
        {
            if (visualRoot == null || direction.sqrMagnitude < 1e-4f) return;

            float targetYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            yaw = Mathf.MoveTowardsAngle(yaw, targetYaw, definition.TurnSpeedDegreesPerSecond * Time.deltaTime);
            visualRoot.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        private void TickHitFlash()
        {
            if (hitFlashTimer <= 0f) return;

            hitFlashTimer = Mathf.Max(0f, hitFlashTimer - Time.deltaTime);
            if (hitFlashTimer <= 0f) ApplyTint(definition.Tint);
        }

        private void Die()
        {
            dead = true;
            brain?.Kill();

            if (animator != null)
            {
                animator.SetSpeed(0f);
                animator.PlayDeath(hasLastDamage ? lastDamage.Direction : Vector3.zero);
            }

            // 肢解要趁骨骼还站着时结算，残块才会落在正确的位置
            if (dismemberment != null)
            {
                DamageInfo info = hasLastDamage
                    ? lastDamage
                    : new DamageInfo(0f, transform.position, transform.forward, transform.position, null, DamageKind.Bullet);

                dismemberment.OnDeath(in info);
            }

            if (healthBar != null) healthBar.SetVisible(false);
            if (bodyCollider != null) bodyCollider.enabled = false;
            if (body != null)
            {
                body.velocity = Vector3.zero;
                body.isKinematic = true;
            }

            Died?.Invoke(this);

            if (pool != null) StartCoroutine(DespawnToPool(corpseSeconds));
            else Destroy(gameObject, corpseSeconds);
        }

        private IEnumerator DespawnToPool(float seconds)
        {
            // 用 WaitForSeconds：暂停（timeScale=0）时尸体不会提前被回收
            yield return new WaitForSeconds(seconds);
            if (pool != null) pool.Release(this);
        }

        /// <summary>交给对象池管理；池会在尸体停留结束后调用 <see cref="ZombiePool.Release"/>。</summary>
        public void AttachPool(ZombiePool owner)
        {
            pool = owner;
        }

        /// <summary>
        /// 对象池复用入口：把这具模型恢复成刚出生的状态——满血、站立、无断肢、
        /// 无血迹残块、刚体/碰撞体重新启用，并按当前波次套用血量与速度倍率。
        /// </summary>
        /// <param name="runChance">本具丧尸的奔跑概率；小于 0 表示沿用 Definition 的值。</param>
        public void ResetForSpawn(
            Vector3 position,
            float yawDegrees,
            float healthMultiplier,
            float speedMultiplier,
            float runChance = -1f)
        {
            if (definition == null) return;

            healthScale = Mathf.Max(0.05f, healthMultiplier);
            speedScale = Mathf.Max(0.05f, speedMultiplier);

            dead = false;
            hitFlashTimer = 0f;
            hasLastDamage = false;
            lastDamage = default;
            hasPatrolTarget = false;
            yaw = yawDegrees;

            maxHealth = Mathf.Max(1f, definition.MaxHealth * healthScale);
            health = maxHealth;
            homePosition = position;

            transform.SetPositionAndRotation(position, Quaternion.identity);
            if (visualRoot != null)
            {
                visualRoot.localScale = Vector3.one * (definition.BodyScale * visualScale);
                visualRoot.rotation = Quaternion.Euler(0f, yawDegrees, 0f);
            }

            if (body != null)
            {
                body.isKinematic = false;
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.freezeRotation = true;
            }

            if (bodyCollider != null) bodyCollider.enabled = true;

            brain = new ZombieBrain(definition, runChance);
            ApplyTint(definition.Tint);

            if (dismemberment != null) dismemberment.RestoreForReuse();

            // 池化实例不会走 OnDestroy，上一具尸体的地面血迹要手动清掉
            BloodStainOwner stains = GetComponent<BloodStainOwner>();
            if (stains != null) stains.Clear();

            if (animator != null)
            {
                animator.SetSpeed(0f);
                animator.SetAttackProgress(0f);
                animator.ResetForReuse();
            }

            if (healthBar != null)
            {
                healthBar.SetHeight(definition.HealthBarHeight * definition.BodyScale);
                healthBar.SetHealth(1f);
                healthBar.SetVisible(false);
            }
        }

        // ───────────────────────── 联机：目标选择 ─────────────────────────

        private static readonly List<Transform> onlinePlayerCache = new List<Transform>();
        private static float nextPlayerRefresh;

        /// <summary>
        /// 联机时丧尸追「最近的存活玩家」，否则所有丧尸都会挤向固定的 PlayerTarget（房主）。
        /// 单人模式保持原来的单一目标。
        /// </summary>
        private static Transform ResolveTarget(Vector3 from)
        {
            if (!(TopDown.Online.OnlineSession.IsMatchActive && TopDown.Online.OnlineSession.IsHost))
            {
                return PlayerTarget.Current;
            }

            if (Time.time >= nextPlayerRefresh)
            {
                nextPlayerRefresh = Time.time + 0.5f;
                onlinePlayerCache.Clear();

                TopDown.Online.OnlinePlayer[] players = UnityEngine.Object.FindObjectsOfType<TopDown.Online.OnlinePlayer>(true);
                for (int i = 0; i < players.Length; i++)
                {
                    if (players[i] != null) onlinePlayerCache.Add(players[i].transform);
                }
            }

            Transform best = null;
            float bestDistance = float.MaxValue;

            for (int i = 0; i < onlinePlayerCache.Count; i++)
            {
                Transform candidate = onlinePlayerCache[i];
                if (candidate == null) continue;

                PlayerHealth health = candidate.GetComponent<PlayerHealth>();
                if (health != null && (health.IsDead || health.IsDowned)) continue;

                float distance = (candidate.position - from).sqrMagnitude;
                if (distance >= bestDistance) continue;

                bestDistance = distance;
                best = candidate;
            }

            return best != null ? best : PlayerTarget.Current;
        }

        // ───────────────────────── 联机：远程驱动 ─────────────────────────

        /// <summary>客机：停止 AI 与物理，改为消费服务器快照。</summary>
        public void EnableRemoteSimulation()
        {
            remoteSimulate = true;
            brain = null;

            if (body != null)
            {
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
            }
        }

        /// <summary>应用一帧服务器快照。</summary>
        public void ApplyRemoteSnapshot(
            Vector3 position,
            float yawDegrees,
            float speed,
            float attackProgress,
            float health01,
            bool isDead,
            int severedMask)
        {
            remoteTarget = position;
            remoteYaw = yawDegrees;
            remoteSpeed = speed;
            remoteAttack = attackProgress;

            if (healthBar != null)
            {
                healthBar.SetVisible(!isDead && health01 < 0.999f);
                healthBar.SetHealth(health01);
            }

            ApplySeveredMask(severedMask);

            if (isDead && !dead) ApplyRemoteDeath();
        }

        private void TickRemoteMotion()
        {
            float blend = 1f - Mathf.Exp(-16f * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, remoteTarget, blend);

            if (visualRoot != null) visualRoot.rotation = Quaternion.Euler(0f, remoteYaw, 0f);

            if (animator != null)
            {
                animator.SetSpeed(remoteSpeed);
                animator.SetAttackProgress(remoteAttack);
            }
        }

        private void ApplyRemoteDeath()
        {
            dead = true;

            if (animator != null)
            {
                animator.SetSpeed(0f);
                animator.PlayDeath(Vector3.zero);
            }

            if (healthBar != null) healthBar.SetVisible(false);
            if (bodyCollider != null) bodyCollider.enabled = false;

            if (body != null)
            {
                body.velocity = Vector3.zero;
                body.isKinematic = true;
            }

            Died?.Invoke(this);
            // 真正的销毁由 Mirror 的 unspawn 消息负责
        }

        private void ApplySeveredMask(int mask)
        {
            if (mask == appliedSeveredMask) return;
            appliedSeveredMask = mask;
            if (dismemberment == null) return;

            for (int i = 0; i < 9; i++)
            {
                if ((mask & (1 << i)) == 0) continue;

                var kind = (ZombieSeveredPart)i;
                if (dismemberment.IsSevered(kind)) continue;

                var info = new DamageInfo(0f, transform.position, transform.forward, transform.position, null, DamageKind.Bullet);
                dismemberment.SeverPart(kind, in info);
            }
        }

        private void ApplyTint(Color color)
        {
            if (renderers == null || renderers.Length == 0) return;

            propertyBlock ??= new MaterialPropertyBlock();

            foreach (Renderer renderer in renderers)
            {
                if (renderer == null) continue;

                renderer.GetPropertyBlock(propertyBlock);
                propertyBlock.SetColor("_Color", color);
                propertyBlock.SetColor("_BaseColor", color);
                renderer.SetPropertyBlock(propertyBlock);
            }
        }
    }
}
