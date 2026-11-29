namespace TopDown.Core
{
    /// <summary>
    /// 武器槽输入抽象：返回本帧按下的槽位数字键，与移动输入解耦。
    /// </summary>
    public interface IWeaponSlotInputSource
    {
        /// <summary>本帧按下的武器槽序号（从 1 开始），没有按下返回 0。</summary>
        int ReadPressedSlot();
    }
}
