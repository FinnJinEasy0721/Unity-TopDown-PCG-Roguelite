using UnityEngine;

namespace TopDown.Interaction
{
    /// <summary>
    /// 长按型交互物（补给箱等）。交互器只依赖这份接口：
    /// 它不知道箱子里装的是什么，也不直接改玩家状态，只负责计时长按与驱动进度。
    /// </summary>
    public interface IPlayerInteractable
    {
        /// <summary>判断距离用的世界坐标。</summary>
        Vector3 InteractPosition { get; }

        /// <summary>玩家可以开始交互的水平距离（米）。</summary>
        float InteractRadius { get; }

        /// <summary>长按多久完成（秒）。</summary>
        float HoldDuration { get; }

        /// <summary>当前是否还能交互（空表、次数用完、满血等都会返回 false）。</summary>
        bool IsInteractable { get; }

        /// <summary>玩家进入/离开交互范围，用于显示「长按 F」提示。</summary>
        void SetFocused(bool focused);

        /// <summary>长按进度 0..1，用于世界空间环形进度。</summary>
        void SetHoldProgress(float progress);

        /// <summary>长按完成时由交互器调用。</summary>
        void CompleteInteract(GameObject player);
    }
}
