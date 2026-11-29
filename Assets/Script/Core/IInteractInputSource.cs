namespace TopDown.Core
{
    /// <summary>
    /// 交互输入抽象（上/下炮台、长按拾取等）。只暴露按键的按下边沿与按住状态，
    /// 具体交互对象由消费方自己决定。
    /// </summary>
    public interface IInteractInputSource
    {
        /// <summary>交互键是否在本帧按下。</summary>
        bool InteractPressedThisFrame { get; }

        /// <summary>交互键是否处于按住状态（长按型交互用）。</summary>
        bool InteractHeld { get; }
    }
}
