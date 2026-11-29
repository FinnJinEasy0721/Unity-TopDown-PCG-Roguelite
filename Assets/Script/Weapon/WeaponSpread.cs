using UnityEngine;

namespace TopDown.Weapon
{
    /// <summary>
    /// 散布状态：基础散布由武器给定，连射逐发累积，停火按恢复速率回落；
    /// 移动与瞄准只是两个倍率，与累积量相乘，因此三者可以任意组合。
    /// 纯逻辑对象，不依赖场景与时间源，方便单独验证。
    /// </summary>
    public sealed class WeaponSpread
    {
        private float bloom;
        private float secondsSinceShot;

        /// <summary>当前生效的散布半角（度），也是下一发随机偏移的最大角度。</summary>
        public float CurrentDegrees { get; private set; }

        /// <summary>连射累积出来的额外散布（度）。</summary>
        public float Bloom => bloom;

        /// <summary>推进一帧：先恢复累积量，再按移动速度与瞄准状态合成当前散布。</summary>
        public float Tick(float deltaTime, WeaponCombatData data, float speedNormalized, bool aiming)
        {
            if (data == null)
            {
                CurrentDegrees = 0f;
                return 0f;
            }

            if (deltaTime > 0f) secondsSinceShot += deltaTime;

            // 停火要过一小段时间才开始恢复，否则射速快于恢复速度时连射永远累积不起来
            if (data.SpreadRecoveryDegreesPerSecond > 0f &&
                secondsSinceShot >= data.SpreadRecoveryDelaySeconds)
            {
                bloom = Mathf.Max(0f, bloom - data.SpreadRecoveryDegreesPerSecond * deltaTime);
            }

            float moveFactor = Mathf.Lerp(1f, data.MovingSpreadMultiplier, Mathf.Clamp01(speedNormalized));
            float aimFactor = aiming ? data.AimingSpreadMultiplier : 1f;

            CurrentDegrees = Mathf.Min(data.MaxSpreadDegrees, (data.BaseSpreadDegrees + bloom) * moveFactor * aimFactor);
            return CurrentDegrees;
        }

        /// <summary>记一发开火，累积散布并重置恢复计时。</summary>
        public void RegisterShot(WeaponCombatData data)
        {
            secondsSinceShot = 0f;
            if (data == null || data.SpreadPerShotDegrees <= 0f) return;

            bloom = Mathf.Min(data.MaxSpreadDegrees, bloom + data.SpreadPerShotDegrees);
        }

        public void Reset()
        {
            bloom = 0f;
            secondsSinceShot = 0f;
            CurrentDegrees = 0f;
        }
    }
}
