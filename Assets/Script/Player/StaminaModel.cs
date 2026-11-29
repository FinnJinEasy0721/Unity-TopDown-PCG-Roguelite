using System;
using UnityEngine;

namespace TopDown.Player
{
    /// <summary>
    /// 体力模型：纯 C# 逻辑，不依赖 MonoBehaviour，便于单测或替换实现。
    /// 规则：只有真正奔跑（按住奔跑键且正在移动）才消耗体力；其余时间恢复。
    /// 体力见底后进入力竭，必须松开奔跑键且体力回到阈值以上才能再次奔跑，
    /// 避免一直按住奔跑键时出现「恢复—冲刺—再次力竭」的反复脉冲。
    /// </summary>
    public sealed class StaminaModel
    {
        private readonly float maxStamina;
        private readonly float sprintDrainPerSecond;
        private readonly float regenPerSecond;
        private readonly float exhaustedRecoverThreshold;

        private float current;

        public StaminaModel(float maxStamina, float sprintDrainPerSecond, float regenPerSecond, float exhaustedRecoverThreshold)
        {
            this.maxStamina = Mathf.Max(1f, maxStamina);
            this.sprintDrainPerSecond = Mathf.Max(0f, sprintDrainPerSecond);
            this.regenPerSecond = Mathf.Max(0f, regenPerSecond);
            this.exhaustedRecoverThreshold = Mathf.Clamp(exhaustedRecoverThreshold, 0f, this.maxStamina);

            current = this.maxStamina;
        }

        /// <summary>当前体力值。</summary>
        public float Current => current;

        /// <summary>体力占比 0~1。</summary>
        public float Normalized => current / maxStamina;

        /// <summary>是否力竭（体力见底且尚未恢复到阈值）。</summary>
        public bool IsExhausted { get; private set; }

        /// <summary>体力值变化回调，参数为占比 0~1。</summary>
        public event Action<float> Changed;

        /// <summary>
        /// 推进一帧体力，并返回本帧是否真正处于奔跑状态。
        /// </summary>
        /// <param name="wantsSprint">奔跑键是否按住。</param>
        /// <param name="isMoving">是否有移动意图（原地按奔跑键不消耗体力）。</param>
        /// <param name="deltaTime">步长秒。</param>
        public bool Tick(bool wantsSprint, bool isMoving, float deltaTime)
        {
            if (deltaTime <= 0f) return false;

            bool canSprint = wantsSprint && isMoving && !IsExhausted && current > 0f;
            float before = current;

            if (canSprint)
            {
                current = Mathf.Max(0f, current - sprintDrainPerSecond * deltaTime);
                if (current <= 0f)
                {
                    current = 0f;
                    IsExhausted = true;
                    canSprint = false;
                }
            }
            else
            {
                if (current < maxStamina)
                {
                    current = Mathf.Min(maxStamina, current + regenPerSecond * deltaTime);
                }

                // 松开奔跑键、且体力回到阈值以上，才解除力竭
                if (IsExhausted && !wantsSprint && current >= exhaustedRecoverThreshold)
                {
                    IsExhausted = false;
                }
            }

            if (!Mathf.Approximately(before, current))
            {
                Changed?.Invoke(Normalized);
            }

            return canSprint;
        }
    }
}
