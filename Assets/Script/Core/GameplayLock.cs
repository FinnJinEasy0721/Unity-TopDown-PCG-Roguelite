using System.Collections.Generic;
using UnityEngine;

namespace TopDown.Core
{
    /// <summary>
    /// 中立的操作闸门。开场运镜、过场等系统只要 <see cref="Acquire"/> 就能暂停玩家操作，
    /// 不需要引用 <see cref="TopDown.Player.PlayerController"/>；玩法侧只查 <see cref="IsLocked"/>。
    /// 谁申请谁释放，全部释放后自动恢复，多个系统同时锁定时互不干扰。
    /// </summary>
    public static class GameplayLock
    {
        private static readonly HashSet<Object> holders = new HashSet<Object>();

        /// <summary>是否有系统正在申请锁定玩家操作。</summary>
        public static bool IsLocked => holders.Count > 0;

        /// <summary>申请锁定；同一个持有者重复申请只算一次。</summary>
        public static void Acquire(Object holder)
        {
            if (holder == null) return;
            holders.Add(holder);
        }

        /// <summary>释放自己申请的锁，不影响其他持有者。</summary>
        public static void Release(Object holder)
        {
            if (holder == null) return;
            holders.Remove(holder);
        }

        /// <summary>
        /// 进入播放模式时清空（静态字段在关闭 Domain Reload 时会残留），
        /// 避免上一次运行留下的锁把玩家永久锁死。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => holders.Clear();
    }
}
