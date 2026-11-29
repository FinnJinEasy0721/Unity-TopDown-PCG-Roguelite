using UnityEngine;

namespace TopDown.Core
{
    /// <summary>
    /// 只读的运动状态快照，表现层（四肢摆动、后续的 UI、音效）依赖它而不是具体的 Motor 实现。
    /// </summary>
    public interface ILocomotionState
    {
        Vector3 PlanarVelocity { get; }

        /// <summary>水平速度大小（m/s）。</summary>
        float HorizontalSpeed { get; }

        bool IsSprinting { get; }

        bool IsExhausted { get; }

        /// <summary>体力占比 0~1。</summary>
        float StaminaNormalized { get; }
    }
}
