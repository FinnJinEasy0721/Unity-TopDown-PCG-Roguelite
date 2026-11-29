using UnityEngine;

namespace TopDown.Core
{
    /// <summary>伤害来源类别。受击方据此调整反馈强度（例如肢解概率），不必知道具体武器。</summary>
    public enum DamageKind
    {
        /// <summary>普通子弹。</summary>
        Bullet = 0,

        /// <summary>霰弹（多弹丸）。</summary>
        Shotgun = 1,

        /// <summary>大口径/高伤害枪械。</summary>
        Heavy = 2,

        /// <summary>爆炸（范围伤害）。</summary>
        Explosion = 3,

        /// <summary>近战。</summary>
        Melee = 4,

        /// <summary>火焰/持续灼烧。</summary>
        Fire = 5,
    }

    /// <summary>
    /// 一次伤害事件的快照。伤害来源、命中点与方向都随事件传递，
    /// 受击方不需要知道是谁打的、用什么武器打的。
    /// </summary>
    public readonly struct DamageInfo
    {
        /// <summary>伤害量（点）。</summary>
        public readonly float Amount;

        /// <summary>命中点（世界空间）。</summary>
        public readonly Vector3 Point;

        /// <summary>伤害传播方向（世界空间水平向量，归一化）。</summary>
        public readonly Vector3 Direction;

        /// <summary>伤害来源位置（世界空间），用于击退与受击朝向。</summary>
        public readonly Vector3 SourcePosition;

        /// <summary>发起伤害的对象，可能为空（环境伤害）。</summary>
        public readonly GameObject Source;

        /// <summary>伤害来源类别，默认按普通子弹处理。</summary>
        public readonly DamageKind Kind;

        public DamageInfo(
            float amount,
            Vector3 point,
            Vector3 direction,
            Vector3 sourcePosition,
            GameObject source = null,
            DamageKind kind = DamageKind.Bullet)
        {
            Amount = Mathf.Max(0f, amount);
            Point = point;
            Direction = direction;
            SourcePosition = sourcePosition;
            Source = source;
            Kind = kind;
        }
    }
}
