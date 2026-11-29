using UnityEngine;

namespace TopDown.View
{
    /// <summary>
    /// 解析法双骨 IK：给定上臂/大腿（upper）、前臂/小腿（lower）与末端骨骼（hand/foot），
    /// 把末端关节摆到目标点，中间关节（肘/膝）朝 pole 方向弯曲。
    /// 目标超出骨链长度时自然退化为伸直，不做任何骨骼缩放；滚转由 sideHint 固定，
    /// 避免骨骼绕自身长度轴扭成随机角度。
    /// </summary>
    public static class TwoBoneIk
    {
        /// <summary>骨骼局部 +Y（长度轴）对齐 direction 的旋转，sideHint 决定滚转。</summary>
        public static Quaternion Aim(Vector3 direction, Vector3 sideHint)
        {
            Vector3 boneY = direction.sqrMagnitude > 1e-8f ? direction.normalized : Vector3.up;

            Vector3 boneX = Vector3.Cross(sideHint, boneY);
            if (boneX.sqrMagnitude < 1e-6f) boneX = Vector3.Cross(Vector3.forward, boneY);
            if (boneX.sqrMagnitude < 1e-6f) boneX = Vector3.right;
            boneX.Normalize();

            return Quaternion.LookRotation(Vector3.Cross(boneX, boneY), boneY);
        }

        /// <summary>两根骨骼当前的世界距离，用来当作骨长。</summary>
        public static float Length(Transform from, Transform to) => Vector3.Distance(from.position, to.position);

        /// <summary>
        /// 解算并写入 upper / lower 的世界旋转。<paramref name="end"/> 只用于取骨长，不会被旋转。
        /// <paramref name="pole"/> 是中间关节想偏向的世界坐标点。
        /// </summary>
        public static void Solve(
            Transform upper,
            Transform lower,
            Transform end,
            Vector3 target,
            Vector3 pole,
            Vector3 sideHint)
        {
            if (upper == null || lower == null || end == null) return;

            float upperLength = Length(upper, lower);
            float lowerLength = Length(lower, end);
            if (upperLength < 1e-4f || lowerLength < 1e-4f) return;

            Vector3 origin = upper.position;
            Vector3 toTarget = target - origin;
            float distance = toTarget.magnitude;
            if (distance < 1e-4f) return;

            // 够不到时按上限收敛，骨链保持伸直指向目标
            float minReach = Mathf.Abs(upperLength - lowerLength) + 1e-3f;
            float maxReach = upperLength + lowerLength - 1e-3f;
            float reach = Mathf.Clamp(distance, minReach, maxReach);
            Vector3 direction = toTarget / distance;

            // 余弦定理：求上段骨与骨链连线的夹角，得出中间关节位置
            float cosAngle = Mathf.Clamp(
                (upperLength * upperLength + reach * reach - lowerLength * lowerLength) / (2f * upperLength * reach),
                -1f, 1f);
            float sinAngle = Mathf.Sqrt(Mathf.Max(0f, 1f - cosAngle * cosAngle));

            Vector3 poleDirection = pole - origin;
            Vector3 bend = poleDirection - direction * Vector3.Dot(poleDirection, direction);
            if (bend.sqrMagnitude < 1e-6f) bend = Vector3.Cross(direction, sideHint);
            if (bend.sqrMagnitude < 1e-6f) bend = Vector3.forward;
            bend.Normalize();

            upper.rotation = Aim(direction * cosAngle + bend * sinAngle, sideHint);
            lower.rotation = Aim(target - lower.position, sideHint);
        }
    }
}
