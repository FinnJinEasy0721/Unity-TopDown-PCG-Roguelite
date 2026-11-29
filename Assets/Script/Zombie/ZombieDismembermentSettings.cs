using UnityEngine;
using TopDown.Core;

namespace TopDown.Zombie
{
    /// <summary>
    /// 丧尸肢解参数：哪类伤害有多大概率把尸体打散、最多断几处，以及断口出血的强度。
    /// 所有丧尸共用同一份资产，改一处即可全体生效。
    /// </summary>
    [CreateAssetMenu(fileName = "ZombieDismembermentSettings", menuName = "TopDown/丧尸/肢解设置")]
    public sealed class ZombieDismembermentSettings : ScriptableObject
    {
        [Header("触发概率（死亡瞬间判定）")]
        [Tooltip("普通子弹致死时的肢解概率")]
        [SerializeField, Range(0f, 1f)] private float bulletChance = 0.5f;
        [SerializeField, Min(1)] private int bulletMaxParts = 2;

        [Tooltip("霰弹致死时必定肢解（至少断一条手臂和一条腿）")]
        [SerializeField, Range(0f, 1f)] private float shotgunChance = 1f;
        [SerializeField, Min(1)] private int shotgunMaxParts = 2;

        [Tooltip("大口径武器致死时的肢解概率")]
        [SerializeField, Range(0f, 1f)] private float heavyChance = 0.95f;
        [SerializeField, Min(1)] private int heavyMaxParts = 3;

        [Tooltip("爆炸致死时必定肢解（至少断一条手臂和一条腿）")]
        [SerializeField, Range(0f, 1f)] private float explosionChance = 1f;
        [SerializeField, Min(1)] private int explosionMaxParts = 3;

        [Tooltip("近战致死时的肢解概率")]
        [SerializeField, Range(0f, 1f)] private float meleeChance = 0f;
        [SerializeField, Min(1)] private int meleeMaxParts = 1;

        [Tooltip("已判定肢解后，每多断一处继续判定的概率")]
        [SerializeField, Range(0f, 1f)] private float extraPartChance = 0.45f;

        [Header("部位选择")]
        [Tooltip("命中点离头部中心多近算爆头（米）")]
        [SerializeField, Min(0.01f)] private float headshotRadius = 0.34f;
        [Tooltip("爆头时头部被选中的权重倍率")]
        [SerializeField, Min(1f)] private float headshotWeight = 6f;

        [Header("残块物理")]
        [SerializeField, Min(0f)] private float debrisSpeedMin = 3.2f;
        [SerializeField, Min(0f)] private float debrisSpeedMax = 6f;
        [Tooltip("残块向上抛起的初速度（米/秒）")]
        [SerializeField, Min(0f)] private float debrisUpSpeed = 2.8f;
        [Tooltip("残块翻滚角速度（度/秒）")]
        [SerializeField, Min(0f)] private float debrisSpin = 720f;

        [Header("断口出血")]
        [Tooltip("强喷阶段时长（秒）")]
        [SerializeField, Min(0.01f)] private float spraySeconds = 0.35f;
        [Tooltip("喷血衰减到最低量的时间（秒）")]
        [SerializeField, Min(0.05f)] private float bleedSeconds = 3f;
        [Tooltip("之后继续滴血的总时长（秒），与尸体销毁时间取小")]
        [SerializeField, Min(0.1f)] private float dripSeconds = 5.5f;

        [Tooltip("强喷阶段每秒血滴数")]
        [SerializeField, Min(0f)] private float sprayRateStart = 420f;
        [Tooltip("喷血阶段结束时每秒血滴数")]
        [SerializeField, Min(0f)] private float sprayRateEnd = 70f;
        [Tooltip("滴血阶段每秒血滴数")]
        [SerializeField, Min(0f)] private float dripRate = 16f;

        [SerializeField, Min(0f)] private float spraySpeedMin = 2.2f;
        [SerializeField, Min(0f)] private float spraySpeedMax = 4.6f;
        [SerializeField, Min(0.001f)] private float spraySizeMin = 0.06f;
        [SerializeField, Min(0.001f)] private float spraySizeMax = 0.17f;

        [Header("地面血泊")]
        [Tooltip("断口出现后多久开始积出血泊（秒）")]
        [SerializeField, Min(0f)] private float poolDelay = 0.35f;
        [Tooltip("血泊最终半径（米）")]
        [SerializeField, Min(0.05f)] private float poolRadius = 0.8f;
        [Tooltip("血泊扩大到最终半径所需时间（秒）")]
        [SerializeField, Min(0.05f)] private float poolGrowSeconds = 3f;
        [Tooltip("朝血流方向拖出的血条数量")]
        [SerializeField, Range(0, 6)] private int poolStreakCount = 3;

        public float ExtraPartChance => extraPartChance;
        public float HeadshotRadius => headshotRadius;
        public float HeadshotWeight => headshotWeight;

        public float DebrisSpeedMin => debrisSpeedMin;
        public float DebrisSpeedMax => Mathf.Max(debrisSpeedMin, debrisSpeedMax);
        public float DebrisUpSpeed => debrisUpSpeed;
        public float DebrisSpin => debrisSpin;

        public float SpraySeconds => spraySeconds;
        public float BleedSeconds => Mathf.Max(spraySeconds, bleedSeconds);
        public float DripSeconds => Mathf.Max(BleedSeconds, dripSeconds);
        public float SprayRateStart => sprayRateStart;
        public float SprayRateEnd => sprayRateEnd;
        public float DripRate => dripRate;
        public float SpraySpeedMin => spraySpeedMin;
        public float SpraySpeedMax => Mathf.Max(spraySpeedMin, spraySpeedMax);
        public float SpraySizeMin => spraySizeMin;
        public float SpraySizeMax => Mathf.Max(spraySizeMin, spraySizeMax);

        public float PoolDelay => poolDelay;
        public float PoolRadius => poolRadius;
        public float PoolGrowSeconds => poolGrowSeconds;
        public int PoolStreakCount => poolStreakCount;

        /// <summary>按伤害类别给出肢解概率与最多断开部位数。</summary>
        public void Resolve(DamageKind kind, out float chance, out int maxParts)
        {
            switch (kind)
            {
                case DamageKind.Shotgun:
                    chance = shotgunChance;
                    maxParts = shotgunMaxParts;
                    return;
                case DamageKind.Heavy:
                    chance = heavyChance;
                    maxParts = heavyMaxParts;
                    return;
                case DamageKind.Explosion:
                    chance = explosionChance;
                    maxParts = explosionMaxParts;
                    return;
                case DamageKind.Melee:
                    chance = meleeChance;
                    maxParts = meleeMaxParts;
                    return;
                case DamageKind.Fire:
                    chance = 0f;
                    maxParts = 0;
                    return;
                default:
                    chance = bulletChance;
                    maxParts = bulletMaxParts;
                    return;
            }
        }
    }
}
