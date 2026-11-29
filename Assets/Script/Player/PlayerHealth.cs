using System;
using UnityEngine;
using TopDown.Core;

namespace TopDown.Player
{
    /// <summary>
    /// 玩家血量：实现 <see cref="IDamageable"/>，负责受伤、死亡与自动重生。
    /// 只暴露血量比例与三个事件，HUD 与输入层各自订阅，互不依赖。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerHealth : MonoBehaviour, IFireBurnable
    {
        [SerializeField, Min(1f)] private float maxHealth = 100f;
        [Tooltip("死亡后自动重生的等待时间（秒），0 表示不重生")]
        [SerializeField, Min(0f)] private float respawnDelay = 4f;
        [Tooltip("重生位置；留空则使用初始位置")]
        [SerializeField] private Transform respawnPoint;
        [SerializeField] private Rigidbody body;

        private float health;
        private Vector3 spawnPosition;
        private Quaternion spawnRotation;
        private bool dead;
        private float deathTime;
        private float lastDamageTime;
        private DamageInfo lastDamage;

        // 联机倒地：血量归零后先倒地，等队友来救或倒计时结束才真正死亡
        private bool downed;
        private float downTimer;
        private float downDuration;

        /// <summary>倒地状态变化（true=倒地，false=被救起或死亡清空）。</summary>
        public event Action<bool> DownedChanged;

        public bool IsDowned => downed;

        /// <summary>倒地剩余秒数。</summary>
        public float DownRemaining => downed ? Mathf.Max(0f, downTimer) : 0f;

        /// <summary>血量比例变化（0..1）。</summary>
        public event Action<float> HealthChanged;

        /// <summary>受到伤害（带上命中点与来源方向），供屏幕反馈层使用。</summary>
        public event Action<DamageInfo> Damaged;

        public event Action Died;

        public event Action Respawned;

        public bool IsDead => dead;
        public float Normalized => maxHealth <= 0f ? 0f : Mathf.Clamp01(health / maxHealth);
        public float CurrentHealth => health;
        public float MaxHealth => maxHealth;

        /// <summary>最近一次受伤的时间，供 HUD 做受击闪烁。</summary>
        public float LastDamageTime => lastDamageTime;

        /// <summary>最近一次受到的伤害（死亡演出据此决定布娃娃倒向）。</summary>
        public DamageInfo LastDamage => lastDamage;

        /// <summary>是否满血（医疗箱据此判断要不要消耗一次使用次数）。</summary>
        public bool IsFullHealth => !dead && health >= maxHealth - 0.001f;

        /// <summary>死亡后的自动重生等待时长（秒），0 表示不重生。</summary>
        public float RespawnDelay => respawnDelay;

        /// <summary>死亡状态下距离自动重生还剩多少秒；活着或不会重生时为 0。</summary>
        public float TimeUntilRespawn =>
            dead && respawnDelay > 0f ? Mathf.Max(0f, respawnDelay - (Time.time - deathTime)) : 0f;

        private void Awake()
        {
            if (body == null) body = GetComponent<Rigidbody>();

            health = maxHealth;
            spawnPosition = respawnPoint != null ? respawnPoint.position : transform.position;
            spawnRotation = respawnPoint != null ? respawnPoint.rotation : transform.rotation;
        }

        private void Start()
        {
            HealthChanged?.Invoke(Normalized);
        }

        private void Update()
        {
            if (downed)
            {
                downTimer -= Time.deltaTime;
                if (downTimer <= 0f)
                {
                    downed = false;
                    DownedChanged?.Invoke(false);
                    Die();
                }

                return;
            }

            if (!dead || respawnDelay <= 0f) return;
            if (Time.time - deathTime < respawnDelay) return;

            Respawn();
        }

        public void ApplyDamage(in DamageInfo info)
        {
            if (dead || info.Amount <= 0f) return;

            health = Mathf.Max(0f, health - info.Amount);
            lastDamageTime = Time.time;
            lastDamage = info;
            HealthChanged?.Invoke(Normalized);
            Damaged?.Invoke(info);

            if (health <= 0f)
            {
                if (downDuration > 0f) EnterDowned(downDuration);
                else Die();
            }
        }

        /// <summary>房主开战时把房间设置的倒地时长写进来（0 表示不倒地、直接死亡）。</summary>
        public void SetDownDuration(float seconds) => downDuration = Mathf.Max(0f, seconds);

        /// <summary>进入倒地：血量归零但还活着，倒计时结束才真正死亡。</summary>
        public void EnterDowned(float seconds)
        {
            if (dead || downed) return;

            downed = true;
            downDuration = Mathf.Max(1f, seconds);
            downTimer = downDuration;
            health = 0f;

            HealthChanged?.Invoke(0f);
            DownedChanged?.Invoke(true);
        }

        /// <summary>被队友救起：恢复一半血量。</summary>
        public void ReviveFromDowned()
        {
            if (!downed) return;

            downed = false;
            downTimer = 0f;
            health = Mathf.Max(1f, maxHealth * 0.5f);

            HealthChanged?.Invoke(Normalized);
            DownedChanged?.Invoke(false);
        }

        /// <summary>
        /// 恢复生命值（医疗箱持续回血时每帧调用），不会超过上限，死亡状态下无效。
        /// 只改血量并发事件，不负责表现。
        /// </summary>
        public void Heal(float amount)
        {
            if (dead || amount <= 0f) return;

            float next = Mathf.Min(maxHealth, health + amount);
            if (next <= health) return;

            health = next;
            HealthChanged?.Invoke(Normalized);
        }

        /// <summary>
        /// 联机客机：血量由房主结算后同步过来，这里只更新数值与 HUD，不再走伤害流程。
        /// </summary>
        public void SetHealthFromNetwork(float normalized)
        {
            if (dead) return;

            float next = Mathf.Clamp01(normalized) * maxHealth;
            if (Mathf.Abs(next - health) < 0.05f) return;

            float previous = health;
            health = next;
            HealthChanged?.Invoke(Normalized);

            if (next < previous) lastDamageTime = Time.time;
        }

        /// <summary>立即复活并回满血（也可由调试/关卡逻辑调用）。</summary>
        public void Respawn()
        {            dead = false;
            health = maxHealth;
            transform.position = spawnPosition;
            transform.rotation = spawnRotation;

            if (body != null)
            {
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }

            HealthChanged?.Invoke(Normalized);
            Respawned?.Invoke();
        }

        /// <summary>
        /// 关闭自动重生（模式导演用：逃离/无尽里死亡即失败，不应该 4 秒后站起来）。
        /// 只改运行时字段，不影响预制体上保存的默认值。
        /// </summary>
        public void SuppressRespawn()
        {
            respawnDelay = 0f;
        }

        /// <summary>运行时改重生等待时间（0 = 不重生）。</summary>
        public void SetRespawnDelay(float seconds)
        {
            respawnDelay = Mathf.Max(0f, seconds);
        }

        private void Die()
        {
            dead = true;
            deathTime = Time.time;

            if (body != null) body.velocity = Vector3.zero;

            Died?.Invoke();
        }
    }
}
