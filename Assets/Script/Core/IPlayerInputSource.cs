namespace TopDown.Core
{
    /// <summary>
    /// 输入来源抽象。实现方负责把设备数据翻译成 MoveInput，消费方无需知道 Input System 的存在。
    /// </summary>
    public interface IPlayerInputSource
    {
        MoveInput Read();
    }
}
