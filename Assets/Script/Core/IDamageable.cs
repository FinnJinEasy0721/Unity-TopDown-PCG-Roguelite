namespace TopDown.Core
{
    /// <summary>
    /// 可受伤对象抽象。射击、丧尸攻击等都不依赖具体血量实现，
    /// 只通过这个接口交付 <see cref="DamageInfo"/>。
    /// </summary>
    public interface IDamageable
    {
        /// <summary>是否已经死亡（死亡后不再接受伤害）。</summary>
        bool IsDead { get; }

        /// <summary>施加伤害。</summary>
        void ApplyDamage(in DamageInfo info);
    }
}
