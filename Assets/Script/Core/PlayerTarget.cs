using UnityEngine;

namespace TopDown.Core
{
    /// <summary>
    /// 玩家角色的注册点。丧尸等敌人只需要知道「玩家在哪」，
    /// 不必引用 <see cref="TopDown.Player.PlayerController"/>，避免反向依赖组合根。
    /// </summary>
    public static class PlayerTarget
    {
        /// <summary>当前场景中的玩家根节点，没有玩家时为空。</summary>
        public static Transform Current { get; private set; }

        public static void Register(Transform player)
        {
            Current = player;
        }

        public static void Unregister(Transform player)
        {
            if (Current == player) Current = null;
        }
    }
}
