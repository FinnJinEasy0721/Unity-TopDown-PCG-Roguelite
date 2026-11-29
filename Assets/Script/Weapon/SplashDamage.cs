using System.Collections.Generic;
using UnityEngine;
using TopDown.Core;

namespace TopDown.Weapon
{
    /// <summary>
    /// 范围伤害结算：以爆心为圆心，半径内取所有 <see cref="IDamageable"/>，
    /// 按距离从中心伤害线性衰减到边缘伤害。与武器、表现、具体血量实现都无关。
    /// </summary>
    public static class SplashDamage
    {
        private const int MaxColliders = 64;
        private static readonly Collider[] Buffer = new Collider[MaxColliders];
        private static readonly HashSet<IDamageable> Targets = new HashSet<IDamageable>();

        /// <summary>
        /// 对半径内的可受伤对象施加伤害。
        /// </summary>
        /// <param name="center">爆心。</param>
        /// <param name="radius">半径（米）。</param>
        /// <param name="centerDamage">爆心伤害。</param>
        /// <param name="edgeDamageFraction">边缘伤害比例（0..1）。</param>
        /// <param name="source">伤害来源，用来跳过自己。</param>
        /// <param name="totalDamage">实际造成的总伤害，便于调试与测试。</param>
        /// <returns>被命中的可受伤对象数量。</returns>
        public static int Apply(
            Vector3 center,
            float radius,
            float centerDamage,
            float edgeDamageFraction,
            GameObject source,
            out float totalDamage)
        {
            totalDamage = 0f;
            if (radius <= 0.01f || centerDamage <= 0f) return 0;

            Targets.Clear();

            int count = Physics.OverlapSphereNonAlloc(
                center, radius, Buffer, ~0, QueryTriggerInteraction.Ignore);

            Transform sourceTransform = source != null ? source.transform : null;
            float edgeFraction = Mathf.Clamp01(edgeDamageFraction);

            for (int i = 0; i < count; i++)
            {
                Collider collider = Buffer[i];
                if (collider == null) continue;
                if (sourceTransform != null && collider.transform.IsChildOf(sourceTransform)) continue;

                IDamageable damageable = collider.GetComponentInParent<IDamageable>();
                if (damageable == null || damageable.IsDead) continue;
                if (!Targets.Add(damageable)) continue;

                Vector3 point = collider.ClosestPoint(center);
                float distance = Vector3.Distance(center, point);
                float t = Mathf.Clamp01(distance / radius);
                float amount = Mathf.Lerp(centerDamage, centerDamage * edgeFraction, t);

                Vector3 direction = point - center;
                direction.y = 0f;
                if (direction.sqrMagnitude < 1e-4f) direction = Vector3.forward;

                var info = new DamageInfo(amount, point, direction.normalized, center, source, DamageKind.Explosion);
                damageable.ApplyDamage(in info);
                totalDamage += amount;
            }

            int damaged = Targets.Count;
            Targets.Clear();
            return damaged;
        }
    }
}
