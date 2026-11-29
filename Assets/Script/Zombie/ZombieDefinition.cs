using UnityEngine;

namespace TopDown.Zombie
{
    /// <summary>
    /// 丧尸数据资产：血量、移动、感知、攻击与外观。三种变体只是三份数值不同的资产，
    /// 逻辑代码完全共用，新增变体不需要改代码。
    /// </summary>
    [CreateAssetMenu(fileName = "ZombieDefinition", menuName = "TopDown/Zombie Definition")]
    public sealed class ZombieDefinition : ScriptableObject
    {
        [SerializeField] private string displayName = "Zombie";

        [Header("生命与伤害")]
        [SerializeField, Min(1f)] private float maxHealth = 100f;
        [Tooltip("每次攻击对玩家造成的伤害")]
        [SerializeField, Min(0f)] private float attackDamage = 12f;

        [Header("移动（米/秒）")]
        [Tooltip("巡逻速度")]
        [SerializeField, Min(0f)] private float walkSpeed = 1f;
        [Tooltip("追击速度")]
        [SerializeField, Min(0f)] private float chaseSpeed = 2f;
        [Tooltip("奔跑速度：发现玩家进入追击时按 runChance 掷中后使用（默认是追击速度的两倍）")]
        [SerializeField, Min(0f)] private float runSpeed = 4f;
        [Tooltip("转身角速度（度/秒）")]
        [SerializeField, Min(0f)] private float turnSpeedDegreesPerSecond = 300f;

        [Header("感知（米）")]
        [Tooltip("发现玩家的距离")]
        [SerializeField, Min(0f)] private float aggroRange = 20f;
        [Tooltip("超过该距离放弃追击")]
        [SerializeField, Min(0f)] private float loseAggroRange = 26f;
        [Tooltip("发现玩家进入追击时“奔跑”的概率（0~1）；无尽模式会按波次在 GameModeDirector 里额外提高")]
        [SerializeField, Range(0f, 1f)] private float runChance = 0.25f;

        [Header("攻击")]
        [Tooltip("伸手能够到玩家的距离")]
        [SerializeField, Min(0.1f)] private float attackRange = 1.35f;
        [Tooltip("抬手到挥出的时间（秒）")]
        [SerializeField, Min(0.05f)] private float attackWindupSeconds = 0.4f;
        [Tooltip("两次攻击的最小间隔（秒）")]
        [SerializeField, Min(0.1f)] private float attackIntervalSeconds = 1.1f;

        [Header("巡逻")]
        [Tooltip("在出生点周围多大范围内游荡（米）")]
        [SerializeField, Min(0f)] private float patrolRadius = 4f;
        [Tooltip("两次移动之间的发呆时间（秒）")]
        [SerializeField, Min(0f)] private float idleSeconds = 2.5f;

        [Header("外观")]
        [Tooltip("整体体型缩放")]
        [SerializeField, Min(0.2f)] private float bodyScale = 1f;
        [Tooltip("皮肤染色（叠加在模型材质上）")]
        [SerializeField] private Color tint = new Color(0.62f, 0.68f, 0.58f, 1f);
        [Tooltip("血条相对脚底的高度（米）")]
        [SerializeField, Min(0.5f)] private float healthBarHeight = 2.1f;

        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;
        public float MaxHealth => maxHealth;
        public float AttackDamage => attackDamage;
        public float WalkSpeed => walkSpeed;
        public float ChaseSpeed => chaseSpeed;
        public float RunSpeed => runSpeed;
        public float TurnSpeedDegreesPerSecond => turnSpeedDegreesPerSecond;
        public float AggroRange => aggroRange;
        public float LoseAggroRange => Mathf.Max(aggroRange, loseAggroRange);
        public float RunChance => Mathf.Clamp01(runChance);
        public float AttackRange => attackRange;
        public float AttackWindupSeconds => attackWindupSeconds;
        public float AttackIntervalSeconds => attackIntervalSeconds;
        public float PatrolRadius => patrolRadius;
        public float IdleSeconds => idleSeconds;
        public float BodyScale => bodyScale;
        public Color Tint => tint;
        public float HealthBarHeight => healthBarHeight;
    }
}
