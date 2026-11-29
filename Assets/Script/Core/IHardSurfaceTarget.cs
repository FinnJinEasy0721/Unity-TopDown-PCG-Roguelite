namespace TopDown.Core
{
    /// <summary>
    /// 命中反馈不是血肉的可受伤物体（铁丝网、钢板等）。
    /// 射击表现层据此使用硬质火花与金属音，不喷血、不留下血泊。
    /// 只做标记，不参与伤害结算。
    /// </summary>
    public interface IHardSurfaceTarget
    {
    }
}
