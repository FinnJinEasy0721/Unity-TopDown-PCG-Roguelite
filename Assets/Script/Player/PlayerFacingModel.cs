using UnityEngine;

namespace TopDown.Player
{
    /// <summary>
    /// 朝向模型：躯干跟随移动方向，头部始终看向瞄准方向，且两者夹角不超过 twistLimit。
    /// 纯 C# 逻辑，便于单测；表现层只负责把结果写进骨骼。
    ///
    /// 规则：
    /// 1. 有移动方向时躯干以移动方向为目标，没有时保持当前朝向；
    /// 2. 躯干被人为压进「瞄准方向 ± twistLimit」，超限时躯干让位——因为头部只能相对躯干扭转，
    ///    只有躯干让位，头才可能真正对准瞄准点；
    /// 3. 头部相对躯干的扭转限制在 ± twistLimit，并以 headTurnSpeed 追赶瞄准方向。
    ///
    /// 角度约定：yaw 以 +Z 为 0 度、绕 +Y 轴，与 Quaternion.Euler(0, yaw, 0) 一致。
    /// </summary>
    public sealed class PlayerFacingModel
    {
        private readonly float twistLimitDegrees;
        private readonly float bodyTurnSpeedDegreesPerSecond;
        private readonly float headTurnSpeedDegreesPerSecond;

        public PlayerFacingModel(float twistLimitDegrees, float bodyTurnSpeedDegreesPerSecond, float headTurnSpeedDegreesPerSecond)
        {
            this.twistLimitDegrees = Mathf.Clamp(twistLimitDegrees, 0f, 180f);
            this.bodyTurnSpeedDegreesPerSecond = Mathf.Max(0f, bodyTurnSpeedDegreesPerSecond);
            this.headTurnSpeedDegreesPerSecond = Mathf.Max(0f, headTurnSpeedDegreesPerSecond);
        }

        /// <summary>躯干当前朝向（世界 yaw，度）。</summary>
        public float BodyYaw { get; private set; }

        /// <summary>头部相对躯干的扭转角（度），范围 ± twistLimit。</summary>
        public float HeadYawOffset { get; private set; }

        /// <summary>头部当前的世界朝向。</summary>
        public float HeadWorldYaw => BodyYaw + HeadYawOffset;

        public float TwistLimitDegrees => twistLimitDegrees;

        /// <summary>把躯干朝向直接对齐到给定角度，用于初始化或瞬移。</summary>
        public void SnapTo(float bodyYaw)
        {
            BodyYaw = Normalize(bodyYaw);
            HeadYawOffset = 0f;
        }

        /// <summary>
        /// 躯干是否直接朝瞄准方向（持枪时的射击站姿）。
        /// true：躯干、瞄准、头部三者一致，移动变成相对朝向的侧移/后退；
        /// false：躯干跟随移动方向，头部用 ±twistLimit 的扭转补足瞄准。
        /// </summary>
        public bool BodyFollowsAim { get; set; }

        /// <summary>
        /// 推进一帧朝向。
        /// </summary>
        /// <param name="moveYaw">移动方向的世界 yaw；为空表示没有移动方向。</param>
        /// <param name="aimYaw">瞄准方向的世界 yaw；为空表示本帧没有有效瞄准信息。</param>
        /// <param name="deltaTime">步长秒。</param>
        public void Tick(float? moveYaw, float? aimYaw, float deltaTime)
        {
            if (deltaTime <= 0f) return;

            float bodyTarget;
            float bodySpeed = bodyTurnSpeedDegreesPerSecond;

            if (BodyFollowsAim && aimYaw.HasValue)
            {
                // 站姿瞄准：躯干整身对准瞄准方向，用头部转速保证枪口跟手
                bodyTarget = aimYaw.Value;
                bodySpeed = headTurnSpeedDegreesPerSecond;
            }
            else
            {
                bodyTarget = moveYaw ?? BodyYaw;

                if (aimYaw.HasValue)
                {
                    // 躯干让位：把躯干目标压进瞄准方向的 ± twistLimit 区间
                    float offsetFromAim = Mathf.Clamp(
                        Mathf.DeltaAngle(aimYaw.Value, bodyTarget),
                        -twistLimitDegrees,
                        twistLimitDegrees);
                    bodyTarget = aimYaw.Value + offsetFromAim;
                }
            }

            BodyYaw = MoveTowardsYaw(BodyYaw, bodyTarget, bodySpeed * deltaTime);

            float desiredHeadOffset = aimYaw.HasValue
                ? Mathf.Clamp(Mathf.DeltaAngle(BodyYaw, aimYaw.Value), -twistLimitDegrees, twistLimitDegrees)
                : 0f;

            HeadYawOffset = MoveTowardsYaw(HeadYawOffset, desiredHeadOffset, headTurnSpeedDegreesPerSecond * deltaTime);
        }

        private static float MoveTowardsYaw(float current, float target, float maxDelta)
        {
            float next = maxDelta <= 0f ? target : Mathf.MoveTowardsAngle(current, target, maxDelta);
            return Normalize(next);
        }

        private static float Normalize(float yaw) => Mathf.DeltaAngle(0f, yaw);
    }
}
