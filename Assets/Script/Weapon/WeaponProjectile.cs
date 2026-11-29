using System;
using UnityEngine;
using TopDown.Core;
using TopDown.Environment;
using TopDown.View;

namespace TopDown.Weapon
{
    /// <summary>
    /// 飞行弹头：直线飞向「发射瞬间鼠标指向的地面点」，到达后在该点结算范围伤害。
    /// 沿途只被地形/墙体挡住（打在墙上就地爆炸），会穿过可受伤单位——
    /// 这样落点始终等于玩家瞄的位置，而不是路上第一个挡路的敌人。
    /// 本身不生成 UI、不播放特效，爆炸时抛出 <see cref="Exploded"/> 交给表现层。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WeaponProjectile : MonoBehaviour
    {
        [SerializeField] private Color bodyColor = new Color(1f, 0.72f, 0.32f, 1f);
        [SerializeField, Min(0.01f)] private float bodyLength = 0.5f;
        [SerializeField, Min(0.01f)] private float bodyWidth = 0.2f;

        private static readonly RaycastHit[] HitBuffer = new RaycastHit[16];

        private Vector3 direction;
        private Vector3 targetPoint;
        private float remainingDistance;
        private float speed;
        private float lifetime;
        private float damage;
        private float explosionRadius;
        private float edgeDamageFraction;
        private GameObject source;
        private LayerMask hitMask;

        private float age;
        private bool exploded;
        private Material bodyMaterial;
        private Material trailMaterial;
        private TrailRenderer trail;

        /// <summary>爆炸发生（爆心, 半径）。项目已销毁，订阅方只读参数。</summary>
        public event Action<Vector3, float> Exploded;

        /// <summary>按发射请求初始化并开始飞行。</summary>
        public void Launch(in ProjectileRequest request, LayerMask mask)
        {
            WeaponCombatData data = request.Weapon != null ? request.Weapon.Combat : null;
            if (data == null)
            {
                Destroy(gameObject);
                return;
            }

            speed = Mathf.Max(1f, data.ProjectileSpeed);
            lifetime = data.ProjectileLifetime;
            damage = data.Damage;
            explosionRadius = data.ExplosionRadius;
            edgeDamageFraction = data.ExplosionEdgeDamageFraction;
            source = request.Source;
            hitMask = mask;

            transform.position = request.Muzzle;

            // 落点与弹头保持同一高度，只做水平飞行，避免俯视角下钻地
            targetPoint = request.TargetPoint;
            targetPoint.y = transform.position.y;

            Vector3 toTarget = targetPoint - transform.position;
            toTarget.y = 0f;
            remainingDistance = toTarget.magnitude;

            direction = remainingDistance > 0.001f ? toTarget / remainingDistance : request.Direction;
            direction.y = 0f;
            direction.Normalize();

            transform.rotation = Quaternion.LookRotation(direction, Vector3.up);

            BuildVisual();
        }

        private void Update()
        {
            if (exploded) return;

            age += Time.deltaTime;
            if (age >= lifetime)
            {
                Explode(transform.position);
                return;
            }

            float step = speed * Time.deltaTime;

            // 到达瞄点：在这里爆炸（而不是沿途第一个碰撞体）
            if (step >= remainingDistance)
            {
                transform.position = targetPoint;
                Explode(targetPoint);
                return;
            }

            if (TryHitStatic(direction, step, out RaycastHit hit))
            {
                transform.position = hit.point;
                Explode(hit.point);
                return;
            }

            transform.position += direction * step;
            remainingDistance -= step;
        }

        /// <summary>
        /// 扫掠检测：只拦地形与墙体，可受伤单位直接穿过（落点由玩家瞄点决定）。
        /// </summary>
        private bool TryHitStatic(Vector3 dir, float distance, out RaycastHit best)
        {
            best = default;
            if (distance <= 0f) return false;

            int count = Physics.RaycastNonAlloc(
                transform.position, dir, HitBuffer, distance, hitMask, QueryTriggerInteraction.Ignore);

            Transform sourceTransform = source != null ? source.transform : null;
            float nearest = float.MaxValue;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = HitBuffer[i];
                if (hit.distance <= 0f || hit.distance >= nearest) continue;
                if (sourceTransform != null && hit.collider.transform.IsChildOf(sourceTransform)) continue;

                // 可受伤单位（丧尸等）不阻挡弹头
                if (hit.collider.GetComponentInParent<IDamageable>() != null) continue;

                // 已经淡出的遮挡建筑在画面上是半透明的，弹头也不该撞在它上面
                BuildingOcclusionFader fader = hit.collider.GetComponentInParent<BuildingOcclusionFader>();
                if (fader != null && fader.IsOccluded) continue;

                nearest = hit.distance;
                best = hit;
                found = true;
            }

            return found;
        }

        private void Explode(Vector3 center)
        {
            if (exploded) return;
            exploded = true;

            if (explosionRadius > 0.01f)
            {
                SplashDamage.Apply(center, explosionRadius, damage, edgeDamageFraction, source, out _);
            }
            else
            {
                // 没有爆炸半径时退化成一个很小的接触伤害
                SplashDamage.Apply(center, 0.6f, damage, 1f, source, out _);
            }

            Exploded?.Invoke(center, explosionRadius);
            Exploded = null;
            Destroy(gameObject);
        }

        private void BuildVisual()
        {
            var body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            body.name = "RocketBody";
            Collider collider = body.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            body.transform.SetParent(transform, false);
            body.transform.localScale = new Vector3(bodyWidth, bodyWidth, bodyLength);

            bodyMaterial = RuntimePrimitives.CreateUnlitMaterial(bodyColor);
            body.GetComponent<MeshRenderer>().sharedMaterial = bodyMaterial;

            trail = gameObject.AddComponent<TrailRenderer>();
            trail.time = 0.22f;
            trail.startWidth = 0.16f;
            trail.endWidth = 0f;
            trail.numCapVertices = 2;
            trailMaterial = RuntimePrimitives.CreateUnlitMaterial(new Color(1f, 0.85f, 0.55f, 0.75f));
            trail.sharedMaterial = trailMaterial;
            trail.startColor = new Color(1f, 0.9f, 0.6f, 0.9f);
            trail.endColor = new Color(1f, 0.5f, 0.2f, 0f);

            var lightObject = new GameObject("RocketLight");
            lightObject.transform.SetParent(transform, false);
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = bodyColor;
            light.range = 8f;
            light.intensity = 3f;
            light.shadows = LightShadows.None;
        }

        private void OnDestroy()
        {
            if (bodyMaterial != null) Destroy(bodyMaterial);
            if (trailMaterial != null) Destroy(trailMaterial);
        }
    }
}
