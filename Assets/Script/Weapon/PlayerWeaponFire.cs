using System;
using System.Collections.Generic;
using UnityEngine;
using TopDown.Core;
using TopDown.Environment;

namespace TopDown.Weapon
{
    /// <summary>
    /// 射击逻辑层：把「武器数据 + 上下文 + 开火/换弹输入」变成弹药消耗、换弹计时、射线命中与伤害。
    /// 不读输入设备、不碰模型与姿势、不播放任何表现，只对外抛事件；
    /// 表现层（特效、准星、HUD、换弹动作）各自订阅或读取状态。
    /// 由组合根每帧驱动 <see cref="Tick"/>，因此不存在脚本执行顺序问题。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerWeaponFire : MonoBehaviour
    {
        [Tooltip("命中检测的层遮罩，默认忽略「Ignore Raycast」层（隐形走道等代理碰撞体放这一层就不会挡子弹）")]
        [SerializeField] private LayerMask hitMask = Physics.DefaultRaycastLayers;

        [Tooltip("单帧最多处理多少个碰撞体（霰弹枪一次 8 发也够用）")]
        [SerializeField, Min(4)] private int hitBufferSize = 16;

        [Tooltip("穿透子弹一次最多收集多少个碰撞体（沿途目标 + 地形/载具的小碰撞盒）")]
        [SerializeField, Min(4)] private int pierceBufferSize = 48;

        /// <summary>准星点解算的最大距离（供朝向/炮台对齐用，比武器射程宽松）。</summary>
        private const float MaxAimDistance = 120f;

        /// <summary>准星落点离射击点小于这个距离时认为「贴着角色」，它的方位不可信。</summary>
        private const float MinAimDistance = 0.7f;

        private readonly WeaponSpread spread = new WeaponSpread();
        private readonly WeaponFireClock clock = new WeaponFireClock();
        private readonly WeaponAmmo ammo = new WeaponAmmo();
        private readonly WeaponReloadTimer reload = new WeaponReloadTimer();

        /// <summary>每把武器各自记住弹匣余量，来回切枪不会自动补满。</summary>
        private readonly Dictionary<WeaponDefinition, int> magazineByWeapon = new Dictionary<WeaponDefinition, int>();

        /// <summary>每把武器各自记住备弹，换弹从这里扣。</summary>
        private readonly Dictionary<WeaponDefinition, int> reserveByWeapon = new Dictionary<WeaponDefinition, int>();

        private int reserve;

        private RaycastHit[] hitBuffer;
        private RaycastHit[] pierceBuffer;
        private readonly List<ShotHit> pierceHits = new List<ShotHit>();
        private WeaponDefinition activeWeapon;

        /// <summary>本发子弹的命中结果（每颗弹丸一次）。</summary>
        public event Action<ShotReport> ShotFired;

        /// <summary>当前散布半角变化（度，半径）。</summary>
        public event Action<float> SpreadChanged;

        /// <summary>弹药变化（弹匣发数, 弹匣容量, 备弹数）。</summary>
        public event Action<int, int, int> AmmoChanged;

        /// <summary>当前武器变化，null 表示空手。</summary>
        public event Action<WeaponDefinition> WeaponChanged;

        /// <summary>需要生成飞行弹头（RPG 等）时触发；hitscan 武器不会触发。</summary>
        public event Action<ProjectileRequest> ProjectileRequested;

        /// <summary>当前生效的散布半角（度），供准星与调试读取。</summary>
        public float CurrentSpreadDegrees => spread.CurrentDegrees;

        /// <summary>连射累积出来的额外散布（度）。</summary>
        public float BloomDegrees => spread.Bloom;

        public WeaponDefinition ActiveWeapon => activeWeapon;

        public int AmmoInMagazine => ammo.InMagazine;
        public int MagazineSize => ammo.MagazineSize;
        public int ReserveAmmo => reserve;
        public bool IsReloading => reload.IsReloading;
        public float ReloadProgress => reload.Progress;

        /// <summary>弹匣与备弹都空了：这把枪已经打不出子弹。</summary>
        public bool IsOutOfAmmo => ammo.IsEmpty && reserve <= 0;

        /// <summary>指定武器当前还剩多少备弹（没装备过的武器按数据里的初始备弹算）。</summary>
        public int GetReserveAmmo(WeaponDefinition weapon)
        {
            if (weapon == null) return 0;
            return reserveByWeapon.TryGetValue(weapon, out int value) ? value : weapon.Combat.ReserveAmmo;
        }

        /// <summary>
        /// 把指定武器的弹药状态重置成「满弹匣 + 数据里的初始备弹」。
        /// 补给箱重新给到一把之前被替换掉的武器时调用，避免沿用上次的残弹。
        /// </summary>
        public void ResetAmmo(WeaponDefinition weapon)
        {
            if (weapon == null) return;

            WeaponCombatData data = weapon.Combat;
            magazineByWeapon[weapon] = data.MagazineSize;
            reserveByWeapon[weapon] = data.ReserveAmmo;

            if (activeWeapon != weapon) return;

            reload.Cancel();
            ammo.Configure(data.MagazineSize, data.MagazineSize);
            reserve = data.ReserveAmmo;
            clock.Reset();
            AmmoChanged?.Invoke(ammo.InMagazine, ammo.MagazineSize, reserve);
        }

        /// <summary>
        /// 给指定武器补充备弹（拾到重复武器时折算成弹药）。
        /// 正在手持这把枪时立即广播，让 HUD 立刻刷新。
        /// </summary>
        public void AddReserveAmmo(WeaponDefinition weapon, int amount)
        {
            if (weapon == null || amount <= 0) return;

            int current = GetReserveAmmo(weapon);
            reserveByWeapon[weapon] = current + amount;

            if (activeWeapon != weapon) return;
            reserve = reserveByWeapon[weapon];
            AmmoChanged?.Invoke(ammo.InMagazine, ammo.MagazineSize, reserve);
        }

        private void Awake()
        {
            // 准星视线会先穿过遮挡玩家的半透明建筑，缓冲留宽一点，免得漏掉后面的目标
            hitBuffer = new RaycastHit[Mathf.Max(32, hitBufferSize)];
            pierceBuffer = new RaycastHit[Mathf.Max(4, pierceBufferSize)];
        }

        /// <summary>
        /// 推进一帧射击与换弹。换弹期间不会开火；弹匣打空时按数据决定是否自动换弹。
        /// </summary>
        public void Tick(
            float deltaTime,
            in WeaponFireContext context,
            bool fireHeld,
            bool firePressedThisFrame,
            bool reloadPressedThisFrame)
        {
            if (!context.Armed || context.Weapon == null)
            {
                if (activeWeapon != null)
                {
                    activeWeapon = null;
                    reload.Cancel();
                    WeaponChanged?.Invoke(null);
                }

                reserve = 0;
                spread.Reset();
                clock.Reset();
                SpreadChanged?.Invoke(0f);
                return;
            }

            if (activeWeapon != context.Weapon) SwitchWeapon(context.Weapon);

            WeaponCombatData data = context.Weapon.Combat;

            if (reload.IsReloading)
            {
                if (reload.Tick(Time.time))
                {
                    // 换弹走完、子弹真正装进弹匣时才从备弹里扣；备弹不足就是装多少算多少
                    int needed = Mathf.Max(0, ammo.MagazineSize - ammo.InMagazine);
                    int loaded = Mathf.Min(needed, reserve);
                    if (loaded > 0)
                    {
                        ammo.Configure(ammo.MagazineSize, ammo.InMagazine + loaded);
                        reserve -= loaded;
                        magazineByWeapon[context.Weapon] = ammo.InMagazine;
                    }

                    reserveByWeapon[context.Weapon] = reserve;
                    clock.Reset();
                    AmmoChanged?.Invoke(ammo.InMagazine, ammo.MagazineSize, reserve);
                }

                SpreadChanged?.Invoke(spread.Tick(deltaTime, data, context.SpeedNormalized, context.Aiming));
                return;
            }

            float spreadDegrees = spread.Tick(deltaTime, data, context.SpeedNormalized, context.Aiming);
            SpreadChanged?.Invoke(spreadDegrees);

            if (reloadPressedThisFrame && !ammo.IsFull)
            {
                StartReload(data);
                return;
            }

            if (!clock.TryConsume(Time.time, data, fireHeld, firePressedThisFrame)) return;

            if (!ammo.TryConsume())
            {
                if (data.AutoReloadWhenEmpty) StartReload(data);
                return;
            }

            magazineByWeapon[context.Weapon] = ammo.InMagazine;
            AmmoChanged?.Invoke(ammo.InMagazine, ammo.MagazineSize, reserve);

            Vector3 aim = context.AimDirection;
            aim.y = 0f;
            if (aim.sqrMagnitude < 1e-6f)
            {
                aim = context.Shooter != null ? context.Shooter.forward : Vector3.forward;
                aim.y = 0f;
            }

            aim.Normalize();

            int pellets = data.Pellets;
            for (int i = 0; i < pellets; i++)
            {
                // 弹道武器（RPG）用地面瞄点当落点，这里只交给它水平朝向；即时命中武器走准星视线
                if (data.IsProjectile) FireProjectile(context, ApplySpread(aim, spreadDegrees), spreadDegrees, data);
                else FireHitscan(context, aim, spreadDegrees, data);
            }

            spread.RegisterShot(data);
        }

        private void SwitchWeapon(WeaponDefinition weapon)
        {
            reload.Cancel();
            activeWeapon = weapon;
            spread.Reset();
            clock.Reset();

            WeaponCombatData data = weapon.Combat;
            if (!magazineByWeapon.TryGetValue(weapon, out int inMagazine))
            {
                inMagazine = data.MagazineSize;
                magazineByWeapon[weapon] = inMagazine;
            }

            if (!reserveByWeapon.TryGetValue(weapon, out reserve))
            {
                reserve = data.ReserveAmmo;
                reserveByWeapon[weapon] = reserve;
            }

            ammo.Configure(data.MagazineSize, inMagazine);
            WeaponChanged?.Invoke(weapon);
            AmmoChanged?.Invoke(ammo.InMagazine, ammo.MagazineSize, reserve);
        }

        private void StartReload(WeaponCombatData data)
        {
            if (reload.IsReloading || ammo.IsFull || reserve <= 0) return;

            // 备弹在换弹完成时才扣：换弹中途取消（切枪/收枪）不会少子弹
            reload.Start(Time.time, data.ReloadSeconds);
            clock.Reset();
        }

        /// <summary>绕竖直轴随机偏转（只在准星视线上偏移偏航），散布半角不变。</summary>
        private static Vector3 ApplySpread(Vector3 direction, float spreadDegrees)
        {
            if (spreadDegrees <= 0.0001f) return direction;

            float yaw = UnityEngine.Random.Range(-spreadDegrees, spreadDegrees);
            return Quaternion.Euler(0f, yaw, 0f) * direction;
        }

        /// <summary>
        /// 求准星指着的那块表面：沿相机穿过准星像素的视线取最先碰到的表面，
        /// 视线从相机出发，所以「这个像素上有没有东西」与画面看到的完全一致；俯视相机有俯角，
        /// 只有用它当命中点，命中/弹孔/曳光终点才会真的压在准星下面，而不是偏出半个身位。
        /// 散布作用在这条视线上，落点在准星周围小范围散开。
        /// 例外：准星落在地面/空地上时子弹不扎地，改走 <see cref="TryResolveFlatImpact"/> 平飞。
        /// </summary>
        private bool TryResolveCrosshairSurface(
            in WeaponFireContext context,
            float range,
            float spreadDegrees,
            out Vector3 point,
            out Vector3 normal,
            out Collider surfaceCollider)
        {
            point = default;
            normal = default;
            surfaceCollider = null;

            Ray aimRay = context.AimRay;
            if (aimRay.direction.sqrMagnitude < 1e-6f) return false;

            Vector3 direction = aimRay.direction.normalized;
            if (spreadDegrees > 0.0001f)
            {
                float yaw = UnityEngine.Random.Range(-spreadDegrees, spreadDegrees);
                direction = Quaternion.Euler(0f, yaw, 0f) * direction;
            }

            // 正交相机的视线起点在近裁剪面，到地表的距离远大于射程，这里单独放宽
            float maxDistance = Mathf.Max(range * 1.5f, 60f);
            Ray spreadRay = new Ray(aimRay.origin, direction);

            if (!TryResolveCrosshairPoint(
                    spreadRay, context.Shooter, maxDistance, out Vector3 hitPoint, out Vector3 hitNormal, out Collider hitCollider))
            {
                return false;
            }

            // 准星落在地面/空地、或者贴得离角色太近：子弹沿面朝方向平飞，
            // 近点算出来的方位会乱跳，不准拿它当弹道。
            // 准星压在可受伤目标身上时一律按命中处理（瞄丧尸腿脚也不该平飞掠过）。
            bool groundLike = ResolveDamageable(hitCollider) == null
                              && IsGroundLike(hitPoint, hitNormal, context.Origin.y);

            if (hitCollider == null || groundLike || IsTooClose(hitPoint, context.Origin))
            {
                return TryResolveFlatImpact(context, range, spreadDegrees, out point, out normal, out surfaceCollider);
            }

            point = hitPoint;
            normal = hitNormal;
            surfaceCollider = hitCollider;
            return true;
        }

        /// <summary>
        /// 准星视线最先碰到的表面（不含散布、不做平飞兜底），命中点会从简化碰撞体修正到渲染网格；
        /// 什么都没碰到就落到地面平面上（此时 <paramref name="surfaceCollider"/> 为空）。
        /// </summary>
        private bool TryResolveCrosshairPoint(
            Ray aimRay,
            Transform shooter,
            float maxDistance,
            out Vector3 point,
            out Vector3 normal,
            out Collider surfaceCollider)
        {
            point = default;
            normal = default;
            surfaceCollider = null;

            if (aimRay.direction.sqrMagnitude < 1e-6f) return false;

            Vector3 direction = aimRay.direction.normalized;
            if (TryRaycast(aimRay.origin, direction, maxDistance, shooter, out RaycastHit hit))
            {
                surfaceCollider = hit.collider;

                // 碰撞体是包住模型的简化形状，准星看到的是模型表面，先修正过去，
                // 弹孔/溅血/曳光终点才会停在眼睛看到的位置。
                if (!SurfaceHitResolver.TryResolve(in hit, aimRay.origin, direction, maxDistance, out point, out normal))
                {
                    point = hit.point;
                    normal = hit.normal;
                }

                return true;
            }

            var groundPlane = new Plane(Vector3.up, Vector3.zero);
            if (!groundPlane.Raycast(aimRay, out float distance) || distance <= 0f) return false;

            point = aimRay.GetPoint(distance);
            normal = Vector3.up;
            return true;
        }

        /// <summary>
        /// 准星指向的世界点，供角色朝向/炮台转向对齐（与命中判定同一条视线，但不加散布、不做平飞兜底）。
        /// 朝向和子弹都从这一个点算方位，两者的方向才不会在近距离打架。
        /// </summary>
        public bool TryResolveAimPoint(Ray aimRay, Transform shooter, out Vector3 point)
        {
            return TryResolveCrosshairPoint(aimRay, shooter, MaxAimDistance, out point, out _, out _);
        }

        /// <summary>
        /// 准星落在地面/空地上时的弹道：子弹保持水平平飞，沿角色面朝的水平方位打满射程，
        /// 沿途碰到什么算什么（丧尸、载具、墙体都会挡住它）。这样瞄地面不会出现光迹扎进地里，
        /// 也不会因为准星贴着角色而把弹道带歪。
        /// </summary>
        private bool TryResolveFlatImpact(
            in WeaponFireContext context,
            float range,
            float spreadDegrees,
            out Vector3 point,
            out Vector3 normal,
            out Collider surfaceCollider)
        {
            point = default;
            normal = Vector3.zero;
            surfaceCollider = null;

            Vector3 flat = context.AimDirection;
            flat.y = 0f;
            if (flat.sqrMagnitude < 1e-4f) flat = context.Shooter != null ? context.Shooter.forward : Vector3.forward;
            flat.Normalize();

            Vector3 direction = ApplySpread(flat, spreadDegrees);
            Vector3 origin = context.Origin;

            if (TryRaycast(origin, direction, range, context.Shooter, out RaycastHit hit))
            {
                surfaceCollider = hit.collider;

                if (!SurfaceHitResolver.TryResolve(
                        in hit, origin, direction, range, out point, out normal))
                {
                    point = hit.point;
                    normal = hit.normal;
                }

                return true;
            }

            point = origin + direction * range;
            return false;
        }

        /// <summary>
        /// 沿枪管开火（固定机枪这类转向有惯性的炮台）：射线从枪口出发、方向取枪身实际朝向，
        /// 散布照旧绕竖直轴偏转，命中点同样修正到渲染网格表面。
        /// 没打中东西时返回 false，由调用方沿同一方向取射程尽头。
        /// </summary>
        private bool TryResolveMuzzleShot(
            in WeaponFireContext context,
            float range,
            float spreadDegrees,
            out Vector3 direction,
            out Vector3 point,
            out Vector3 normal,
            out Collider surfaceCollider)
        {
            direction = context.AimDirection;
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-5f)
            {
                direction = context.Shooter != null ? context.Shooter.forward : Vector3.forward;
                direction.y = 0f;
            }

            direction = ApplySpread(direction.normalized, spreadDegrees);

            Vector3 origin = context.Muzzle;
            point = origin + direction * range;
            normal = Vector3.zero;
            surfaceCollider = null;

            if (!TryRaycast(origin, direction, range, context.Shooter, out RaycastHit hit)) return false;

            surfaceCollider = hit.collider;
            if (!SurfaceHitResolver.TryResolve(in hit, origin, direction, range, out point, out normal))
            {
                point = hit.point;
                normal = hit.normal;
            }

            return true;
        }

        /// <summary>准星落点算不算「地面/空地」：接近水平的上表面，并且明显低于枪口。</summary>
        private static bool IsGroundLike(Vector3 point, Vector3 normal, float originHeight)
        {
            return normal.y >= 0.6f && point.y <= originHeight - 0.15f;
        }

        /// <summary>准星落点是不是已经贴到角色身上：这种近点上算出来的方位不可信。</summary>
        private static bool IsTooClose(Vector3 point, Vector3 shotOrigin)
        {
            Vector3 offset = point - shotOrigin;
            offset.y = 0f;
            return offset.sqrMagnitude < MinAimDistance * MinAimDistance;
        }

        /// <summary>
        /// 即时命中武器：命中点取「准星看到的那块表面」（散布作用在准星视线上），
        /// 子弹的方向就是射击点指向这个落点，所以准星压在哪里就打那里的可见表面，
        /// 俯视相机的俯角不会再让弹道与准星错开。
        /// </summary>
        private void FireHitscan(in WeaponFireContext context, Vector3 flatAim, float spreadDegrees, WeaponCombatData data)
        {
            Vector3 origin = context.Origin;
            Vector3 direction;
            Vector3 point;
            Vector3 normal;
            Collider surfaceCollider;
            bool hasSurface;

            if (context.FiresAlongMuzzle)
            {
                // 炮台：子弹沿枪管出去（枪身还在追准星时也一致），曳光不会在枪口拐弯
                origin = context.Muzzle;
                hasSurface = TryResolveMuzzleShot(
                    context, data.Range, spreadDegrees, out direction, out point, out normal, out surfaceCollider);
            }
            else
            {
                hasSurface = TryResolveCrosshairSurface(
                    context, data.Range, spreadDegrees, out point, out normal, out surfaceCollider);

                // 子弹的飞行方向：射击点 → 准星落点；取不到落点时退回水平朝向
                direction = hasSurface ? point - origin : ApplySpread(flatAim, spreadDegrees);
            }

            if (direction.sqrMagnitude < 1e-5f) direction = flatAim;
            direction = direction.normalized;

            // 开镜专属的战斗修正：伤害倍率与穿透。没开镜的子弹只结算准星命中的那一个目标
            bool scoped = context.Aiming && data.Scope.Enabled;
            float damage = data.Damage * (scoped ? data.Scope.DamageMultiplier : 1f);
            int maxTargets = scoped ? Mathf.Max(1, data.Scope.MaxPiercedTargets) : 1;

            IDamageable primary = hasSurface ? ResolveDamageable(surfaceCollider) : null;
            GameObject primaryVictim = primary != null && !primary.IsDead ? ResolveVictim(primary) : null;

            if (primaryVictim != null && maxTargets > 1)
            {
                FirePiercing(context, direction, point, normal, primary, spreadDegrees, data, damage, maxTargets);
                return;
            }

            bool killed = false;
            if (primaryVictim != null)
            {
                var hitDamage = new DamageInfo(damage, point, direction, origin, gameObject, ResolveDamageKind(data));
                TopDown.Online.OnlineDamageRouter.ApplyDamage(primary, in hitDamage);
                killed = primary.IsDead;
            }

            ShotFired?.Invoke(new ShotReport(
                context.Weapon,
                context.Muzzle,
                direction,
                hasSurface ? point : origin + direction * data.Range,
                hasSurface ? normal : Vector3.zero,
                hasSurface,
                primaryVictim != null,
                spreadDegrees,
                damage,
                primaryVictim,
                null,
                killed));
        }

        /// <summary>
        /// 弹道武器（RPG 等）：不做即时命中，交给执行层生成弹头；这里只负责枪口闪光与发射音，
        /// 落点仍由地面瞄点决定。
        /// </summary>
        private void FireProjectile(in WeaponFireContext context, Vector3 direction, float spreadDegrees, WeaponCombatData data)
        {
            Vector3 muzzle = context.Muzzle;

            // 落点 = 发射瞬间鼠标指向的地面点，夹在 [1.2m, 射程] 内
            Vector3 toAim = context.AimPoint - context.Origin;
            toAim.y = 0f;

            Vector3 target;
            if (toAim.sqrMagnitude > 1e-4f)
            {
                float distance = Mathf.Clamp(toAim.magnitude, 1.2f, data.Range);
                target = context.Origin + toAim.normalized * distance;
            }
            else
            {
                target = context.Origin + direction * Mathf.Min(data.Range, 12f);
            }

            Vector3 projectileDirection = target - muzzle;
            projectileDirection.y = 0f;

            // 目标几乎贴脸（或落到身后）时退回发射方向，避免弹头倒飞
            if (projectileDirection.sqrMagnitude < 1e-4f ||
                Vector3.Dot(projectileDirection, direction) <= 0f)
            {
                projectileDirection = direction;
                target = muzzle + direction * Mathf.Min(data.Range, 12f);
            }

            projectileDirection.Normalize();

            ProjectileRequested?.Invoke(new ProjectileRequest(
                context.Weapon, context.Origin, projectileDirection, muzzle, gameObject, target));

            ShotFired?.Invoke(new ShotReport(
                context.Weapon,
                muzzle,
                projectileDirection,
                muzzle + projectileDirection * 3f,
                Vector3.zero,
                false,
                false,
                spreadDegrees,
                data.Damage));
        }

        /// <summary>
        /// 穿透射击：第一发结算准星看到的目标，之后沿子弹的水平飞行方向继续穿，
        /// 撞到地形/载具或穿透额度用尽才停下。第一个目标吃满开镜伤害，之后每穿过一个按数据递减。
        /// </summary>
        private void FirePiercing(
            in WeaponFireContext context,
            Vector3 direction,
            Vector3 firstPoint,
            Vector3 firstNormal,
            IDamageable primary,
            float spreadDegrees,
            WeaponCombatData data,
            float baseDamage,
            int maxTargets)
        {
            if (pierceBuffer == null) pierceBuffer = new RaycastHit[Mathf.Max(4, pierceBufferSize)];

            pierceHits.Clear();

            float damage = baseDamage;
            float falloff = data.Scope.DamageFalloffPerPierce;

            GameObject primaryVictim = ResolveVictim(primary);
            var primaryDamage = new DamageInfo(damage, firstPoint, direction, context.Origin, gameObject, ResolveDamageKind(data));
            TopDown.Online.OnlineDamageRouter.ApplyDamage(primary, in primaryDamage);
            bool killed = primary.IsDead;
            pierceHits.Add(new ShotHit(firstPoint, firstNormal, primaryVictim, damage));
            damage *= 1f - falloff;

            Vector3 endPoint = firstPoint;
            Vector3 hitNormal = firstNormal;
            bool hitAnything = true;

            // 后续穿透沿子弹的水平飞行方向（穿过第一个目标之后的走向）
            Vector3 flat = direction;
            flat.y = 0f;
            if (flat.sqrMagnitude > 1e-4f && pierceHits.Count < maxTargets)
            {
                flat.Normalize();
                Vector3 pierceOrigin = firstPoint + flat * 0.05f;

                int count = Physics.RaycastNonAlloc(
                    pierceOrigin, flat, pierceBuffer, data.Range, hitMask, QueryTriggerInteraction.Ignore);

                int valid = CollectSortedHits(count, context.Shooter);

                for (int i = 0; i < valid; i++)
                {
                    RaycastHit hit = pierceBuffer[i];
                    IDamageable damageable = ResolveDamageable(hit.collider);

                    // 尸体不挡子弹：直接穿过去
                    if (damageable != null && damageable.IsDead) continue;

                    Vector3 point = hit.point;
                    Vector3 surfaceNormal = hit.normal;
                    if (SurfaceHitResolver.TryResolve(
                            in hit, pierceOrigin, flat, data.Range, out Vector3 resolvedPoint, out Vector3 resolvedNormal))
                    {
                        point = resolvedPoint;
                        surfaceNormal = resolvedNormal;
                    }

                    hitAnything = true;
                    endPoint = point;
                    hitNormal = surfaceNormal;

                    // 地形、载具、墙体：子弹停在这里
                    if (damageable == null) break;

                    GameObject target = ResolveVictim(damageable);
                    if (target == primaryVictim || (target != null && AlreadyPierced(target))) continue;

                    var pierceDamage = new DamageInfo(damage, point, direction, context.Origin, gameObject, ResolveDamageKind(data));
                    TopDown.Online.OnlineDamageRouter.ApplyDamage(damageable, in pierceDamage);
                    killed |= damageable.IsDead;                    pierceHits.Add(new ShotHit(point, surfaceNormal, target, damage));

                    if (pierceHits.Count >= maxTargets) break;

                    damage *= 1f - falloff;
                }
            }

            int hitCount = pierceHits.Count;
            float lastDamage = hitCount > 0 ? pierceHits[hitCount - 1].Damage : baseDamage;
            GameObject lastVictim = hitCount > 0 ? pierceHits[hitCount - 1].Victim : null;

            ShotFired?.Invoke(new ShotReport(
                context.Weapon,
                context.Muzzle,
                direction,
                endPoint,
                hitNormal,
                hitAnything,
                hitCount > 0,
                spreadDegrees,
                lastDamage,
                lastVictim,
                hitCount > 0 ? pierceHits.ToArray() : null,
                killed));
        }

        private bool AlreadyPierced(GameObject target)
        {
            for (int i = 0; i < pierceHits.Count; i++)
            {
                if (pierceHits[i].Victim == target) return true;
            }

            return false;
        }

        private static IDamageable ResolveDamageable(Collider target)
        {
            return target != null ? target.GetComponentInParent<IDamageable>() : null;
        }

        /// <summary>
        /// 挡住玩家、已经淡出成半透明的建筑：画面上能看见后面的东西，准星与子弹就不该再停在它上面。
        /// 否则鼠标一碰墙，角色会被吸在建筑表面怎么转都对着房子。
        /// </summary>
        private static bool IsSightTransparent(Collider target)
        {
            if (target == null) return false;

            BuildingOcclusionFader fader = target.GetComponentInParent<BuildingOcclusionFader>();
            return fader != null && fader.IsOccluded;
        }

        private static GameObject ResolveVictim(IDamageable damageable)
        {
            return damageable is MonoBehaviour behaviour ? behaviour.gameObject : null;
        }

        /// <summary>把武器类别翻译成伤害类别，供受击方决定反馈强度（例如丧尸肢解概率）。</summary>
        private static DamageKind ResolveDamageKind(WeaponCombatData data)
        {
            if (data == null) return DamageKind.Bullet;

            switch (data.AudioKind)
            {
                case WeaponAudioKind.Shotgun:
                    return DamageKind.Shotgun;
                case WeaponAudioKind.Heavy:
                    return DamageKind.Heavy;
                default:
                    return DamageKind.Bullet;
            }
        }

        /// <summary>
        /// 过滤掉自身与无效命中，再按距离升序排好。命中数量很少，用手写插入排序，
        /// 避免每发都分配比较器；顺带也省掉了 RaycastAll 的数组分配。
        /// </summary>
        private int CollectSortedHits(int count, Transform shooter)
        {
            int valid = 0;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = pierceBuffer[i];
                if (hit.collider == null || hit.distance <= 0f) continue;
                if (shooter != null && hit.collider.transform.IsChildOf(shooter)) continue;
                if (IsSightTransparent(hit.collider)) continue;

                pierceBuffer[valid++] = hit;
            }

            for (int i = 1; i < valid; i++)
            {
                RaycastHit current = pierceBuffer[i];
                int j = i - 1;
                while (j >= 0 && pierceBuffer[j].distance > current.distance)
                {
                    pierceBuffer[j + 1] = pierceBuffer[j];
                    j--;
                }

                pierceBuffer[j + 1] = current;
            }

            return valid;
        }

        /// <summary>
        /// 取最近的命中，跳过自己身上的碰撞体（射线起点在角色胶囊内部时尤其重要）。
        /// 用 NonAlloc 避免高射速下每发都分配数组。
        /// </summary>
        private bool TryRaycast(Vector3 origin, Vector3 direction, float distance, Transform shooter, out RaycastHit best)
        {
            best = default;
            if (hitBuffer == null) hitBuffer = new RaycastHit[Mathf.Max(4, hitBufferSize)];

            int count = Physics.RaycastNonAlloc(
                origin, direction, hitBuffer, distance, hitMask, QueryTriggerInteraction.Ignore);

            float nearest = float.MaxValue;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hitBuffer[i];
                if (hit.distance <= 0f || hit.distance >= nearest) continue;
                if (shooter != null && hit.collider.transform.IsChildOf(shooter)) continue;
                if (IsSightTransparent(hit.collider)) continue;

                nearest = hit.distance;
                best = hit;
                found = true;
            }

            return found;
        }
    }
}
