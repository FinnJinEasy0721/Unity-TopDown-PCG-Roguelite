using System.Collections.Generic;
using UnityEngine;

namespace TopDown.Weapon
{
    /// <summary>
    /// 固定重机枪：架在三脚架上的炮台，不是可携带武器。
    /// 只负责「谁在用、枪身朝哪、枪口和两个握把在哪、站位在哪」，
    /// 射击仍走 <see cref="PlayerWeaponFire"/>，数据来自 <see cref="WeaponDefinition"/>。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MountedGun : MonoBehaviour
    {
        [Tooltip("战斗数据与模型来源；虽然类型是 WeaponDefinition，但这台枪不会进入武器槽")]
        [SerializeField] private WeaponDefinition definition;

        [Tooltip("水平旋转的枢轴：枪身（不含三脚架）挂在它下面")]
        [SerializeField] private Transform yawPivot;

        [Tooltip("枪口位置，曳光与枪口闪光从这里出发")]
        [SerializeField] private Transform muzzle;

        [Tooltip("右手握把（驾驶位右侧把手）")]
        [SerializeField] private Transform handRight;

        [Tooltip("左手握把（供弹/左侧把手）")]
        [SerializeField] private Transform handLeft;

        [Tooltip("玩家使用时的站位（脚底位置）")]
        [SerializeField] private Transform mountPoint;

        [Tooltip("玩家可以按 E 使用这台机枪的距离（米）")]
        [SerializeField] private float interactRadius = 2.4f;

        [Header("转向（重量感）")]
        [Tooltip("枪身最大转向角速度（度/秒）：越小越沉重")]
        [SerializeField, Min(0f)] private float maxTurnSpeedDegreesPerSecond = 180f;

        [Tooltip("起步加速度（度/秒²）：越小越难把枪推动起来")]
        [SerializeField, Min(0f)] private float turnAccelerationDegreesPerSecondSquared = 900f;

        [Tooltip("接近目标时的刹车减速度（度/秒²）：保证停在准星上而不是冲过头")]
        [SerializeField, Min(0f)] private float turnBrakeDegreesPerSecondSquared = 1200f;

        [Tooltip("准星偏差小于该角度时枪身不动（度），避免准星微抖时枪身跟着抖")]
        [SerializeField, Min(0f)] private float aimDeadZoneDegrees = 0.75f;

        /// <summary>场景里所有可用的固定机枪，供玩家就近查找。</summary>
        public static readonly List<MountedGun> All = new List<MountedGun>();

        private float targetYaw;
        private float angularVelocity;
        private bool hasTargetYaw;

        public WeaponDefinition Definition => definition;
        public bool IsOccupied => Occupant != null;
        public Transform Occupant { get; private set; }
        public float InteractRadius => interactRadius;

        public Vector3 MuzzleWorldPosition => muzzle != null ? muzzle.position : transform.position;
        public Vector3 HandRightWorldPosition => handRight != null ? handRight.position : transform.position;
        public Vector3 HandLeftWorldPosition => handLeft != null ? handLeft.position : transform.position;
        public Vector3 MountWorldPosition => mountPoint != null ? mountPoint.position : transform.position;

        /// <summary>枪身当前水平朝向（世界 yaw，度）。</summary>
        public float CurrentYaw => yawPivot != null ? yawPivot.eulerAngles.y : targetYaw;

        /// <summary>
        /// 枪身「已经转到」的水平朝向。转向有惯性，它会落后于准星方向，
        /// 角色的躯干应当跟着它走，否则身体先对准准星、双手会被拉离握把。
        /// </summary>
        public Vector3 CurrentAimDirection
        {
            get
            {
                float yaw = CurrentYaw * Mathf.Deg2Rad;
                return new Vector3(-Mathf.Sin(yaw), 0f, -Mathf.Cos(yaw));
            }
        }

        private void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
        }

        private void OnDisable()
        {
            All.Remove(this);
            Occupant = null;
            angularVelocity = 0f;
        }

        /// <summary>按站位距离判断玩家能不能上这台枪。</summary>
        public bool IsAvailableFor(Vector3 playerPosition)
        {
            if (IsOccupied || definition == null) return false;

            Vector3 offset = playerPosition - MountWorldPosition;
            offset.y = 0f;
            return offset.sqrMagnitude <= interactRadius * interactRadius;
        }

        /// <summary>找离玩家最近的可用机枪，没有则返回 null。</summary>
        public static MountedGun FindNearest(Vector3 playerPosition)
        {
            MountedGun nearest = null;
            float best = float.MaxValue;

            for (int i = 0; i < All.Count; i++)
            {
                MountedGun gun = All[i];
                if (gun == null || !gun.IsAvailableFor(playerPosition)) continue;

                float distance = (gun.MountWorldPosition - playerPosition).sqrMagnitude;
                if (distance >= best) continue;

                best = distance;
                nearest = gun;
            }

            return nearest;
        }

        /// <summary>上枪：记录使用者，并把枪身立刻对准当前瞄准方向（之后才按惯性跟随）。</summary>
        public void Mount(Transform occupant, Vector3 aimDirection)
        {
            Occupant = occupant;
            SetAim(aimDirection);
            angularVelocity = 0f;
            if (hasTargetYaw) ApplyYaw(targetYaw);
        }

        public void Dismount()
        {
            Occupant = null;
            angularVelocity = 0f;
        }

        /// <summary>每帧由组合根写入瞄准方向（世界空间水平向量或指向命中点的三维向量）。</summary>
        public void SetAim(Vector3 aimDirection)
        {
            aimDirection.y = 0f;
            if (aimDirection.sqrMagnitude < 1e-6f) return;

            // 模型枪口指向本地 -Z，绕 Y 转 θ 后 -Z 指向 (-sinθ, 0, -cosθ)
            targetYaw = Mathf.Atan2(-aimDirection.x, -aimDirection.z) * Mathf.Rad2Deg;
            hasTargetYaw = true;
        }

        /// <summary>
        /// 按「有质量的重机枪」驱动枪身：先加速、到上限巡航、接近准星时刹车。
        /// 角速度保留在 <see cref="angularVelocity"/> 里，所以来回甩准星时枪身不会瞬间反向。
        /// </summary>
        private void LateUpdate()
        {
            if (!IsOccupied || !hasTargetYaw || yawPivot == null)
            {
                angularVelocity = 0f;
                return;
            }

            float current = yawPivot.eulerAngles.y;
            float error = Mathf.DeltaAngle(current, targetYaw);
            float absError = Mathf.Abs(error);

            if (absError <= aimDeadZoneDegrees)
            {
                angularVelocity = 0f;
                return;
            }

            // 刹车距离内的速度上限：v ≤ √(2·a·s)，保证刚好停在目标上
            float brakeDistance = Mathf.Max(0f, absError - aimDeadZoneDegrees);
            float brakeSpeedLimit = Mathf.Sqrt(2f * Mathf.Max(1f, turnBrakeDegreesPerSecondSquared) * brakeDistance);
            float desiredSpeed = Mathf.Min(Mathf.Max(0f, maxTurnSpeedDegreesPerSecond), brakeSpeedLimit) * Mathf.Sign(error);

            // 同向提速用加速度，降速或反向用减速度（反向时先刹住再往回推）
            bool slowing = Mathf.Abs(desiredSpeed) < Mathf.Abs(angularVelocity)
                           || desiredSpeed * angularVelocity < 0f;
            float rate = Mathf.Max(1f, slowing ? turnBrakeDegreesPerSecondSquared : turnAccelerationDegreesPerSecondSquared);

            angularVelocity = Mathf.MoveTowards(angularVelocity, desiredSpeed, rate * Time.deltaTime);

            float next = current + angularVelocity * Time.deltaTime;
            if (Mathf.Sign(Mathf.DeltaAngle(next, targetYaw)) != Mathf.Sign(error))
            {
                // 这一帧已经跨过准星方向：贴住它并清速度，避免在目标附近来回抖
                next = targetYaw;
                angularVelocity = 0f;
            }

            ApplyYaw(next);
        }

        private void ApplyYaw(float yaw)
        {
            if (yawPivot == null) return;

            // 只转水平，支架与地面保持不动
            yawPivot.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 mount = MountWorldPosition;
            Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.8f);
            Gizmos.DrawWireSphere(mount, 0.12f);
            Gizmos.DrawWireSphere(mount, interactRadius);
        }
    }
}
