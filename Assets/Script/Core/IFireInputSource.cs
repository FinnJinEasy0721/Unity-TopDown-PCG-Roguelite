namespace TopDown.Core
{
    /// <summary>
    /// 开火输入抽象。与移动输入分开，武器逻辑只消费这两位的状态，
    /// 不关心设备、按键或输入库。
    /// </summary>
    public interface IFireInputSource
    {
        /// <summary>开火键是否按住（全自动武器用）。</summary>
        bool FireHeld { get; }

        /// <summary>开火键是否在本帧按下（半自动/单发武器用）。</summary>
        bool FirePressedThisFrame { get; }
    }
}
