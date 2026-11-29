namespace TopDown.Core
{
    /// <summary>
    /// 可被火堆持续灼烧的目标标记。火堆只认这个接口，
    /// 不直接依赖玩家或丧尸的具体实现，也不会烧到铁丝网这类可受击建筑。
    /// </summary>
    public interface IFireBurnable : IDamageable
    {
    }
}
