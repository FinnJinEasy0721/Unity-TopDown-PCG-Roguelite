namespace TopDown.Weapon
{
    /// <summary>
    /// 射速节流：只决定「这一帧该不该打出一发」，不关心朝向、伤害与表现。
    /// 全自动看按住，半自动/单发看按下边沿。
    /// </summary>
    public sealed class WeaponFireClock
    {
        private float nextAllowedTime;

        /// <summary>
        /// 判断本帧是否开火并推进冷却。
        /// </summary>
        /// <param name="now">当前时间（秒），由调用方提供，便于测试与暂停。</param>
        /// <param name="data">武器战斗参数。</param>
        /// <param name="held">开火键是否按住。</param>
        /// <param name="pressedThisFrame">开火键是否在本帧按下。</param>
        public bool TryConsume(float now, WeaponCombatData data, bool held, bool pressedThisFrame)
        {
            if (data == null) return false;

            bool wantsFire = data.FireMode == WeaponFireMode.FullAuto ? held : pressedThisFrame;
            if (!wantsFire || now < nextAllowedTime) return false;

            nextAllowedTime = now + data.FireIntervalSeconds;
            return true;
        }

        public void Reset(float now) => nextAllowedTime = now;

        public void Reset() => nextAllowedTime = 0f;
    }
}
