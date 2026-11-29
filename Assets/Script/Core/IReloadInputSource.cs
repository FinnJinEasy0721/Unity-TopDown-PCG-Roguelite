namespace TopDown.Core
{
    /// <summary>
    /// 换弹输入抽象。与开火输入分开，武器逻辑只消费「本帧是否按下了换弹」。
    /// </summary>
    public interface IReloadInputSource
    {
        /// <summary>换弹键是否在本帧按下。</summary>
        bool ReloadPressedThisFrame { get; }
    }
}
