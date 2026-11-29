using UnityEngine;

namespace TopDown.Weapon
{
    /// <summary>
    /// 一帧的射击上下文，由组合根填好交给 <see cref="PlayerWeaponFire"/>。
    /// 射击逻辑不主动去问「现在拿的什么枪、有没有瞄准、走多快」，
    /// 这样它就不依赖武器表现层与移动层。
    /// </summary>
    public readonly struct WeaponFireContext
    {
        /// <summary>当前武器；空手时为 null。</summary>
        public readonly WeaponDefinition Weapon;

        /// <summary>是否手持武器。</summary>
        public readonly bool Armed;

        /// <summary>是否处于瞄准状态。</summary>
        public readonly bool Aiming;

        /// <summary>移动速度归一化（0 静止，1 达到奔跑速度）。</summary>
        public readonly float SpeedNormalized;

        /// <summary>瞄准方向（世界空间水平向量，已归一化）。</summary>
        public readonly Vector3 AimDirection;

        /// <summary>发射瞬间指针在地面平面上的世界落点，弹道武器用它当作爆炸落点。</summary>
        public readonly Vector3 AimPoint;

        /// <summary>
        /// 穿过准星像素的相机视线。即时命中武器沿它取「准星看到的那块表面」直接当命中点
        /// （散布在这条视线上偏转），子弹被画成从枪口连到命中点的光迹，所以视觉上就是飞向准星。
        /// 没有可用相机时方向为零向量，射击层退回 <see cref="AimDirection"/>。
        /// </summary>
        public readonly Ray AimRay;

        /// <summary>射击点（胸口高度），伤害来源位置与子弹飞行方向的起点。</summary>
        public readonly Vector3 Origin;

        /// <summary>枪口位置，只用于曳光与枪口闪光。</summary>
        public readonly Vector3 Muzzle;

        /// <summary>射击者根节点，用于排除自己的碰撞体。</summary>
        public readonly Transform Shooter;

        /// <summary>
        /// 子弹是否必须沿枪管方向飞出（固定机枪这类转向有惯性的武器）。
        /// true 时射击层从 <see cref="Muzzle"/> 沿 <see cref="AimDirection"/>（枪身实际朝向）求命中点，
        /// 而不是从胸口射向准星；否则枪身还在转、曳光却已经飞向准星，枪口处会出现明显的「拐弯」。
        /// </summary>
        public readonly bool FiresAlongMuzzle;

        public WeaponFireContext(
            WeaponDefinition weapon,
            bool armed,
            bool aiming,
            float speedNormalized,
            Vector3 aimDirection,
            Vector3 aimPoint,
            Ray aimRay,
            Vector3 origin,
            Vector3 muzzle,
            Transform shooter,
            bool firesAlongMuzzle = false)
        {
            Weapon = weapon;
            Armed = armed;
            Aiming = aiming;
            SpeedNormalized = speedNormalized;
            AimDirection = aimDirection;
            AimPoint = aimPoint;
            AimRay = aimRay;
            Origin = origin;
            Muzzle = muzzle;
            Shooter = shooter;
            FiresAlongMuzzle = firesAlongMuzzle;
        }

        public static WeaponFireContext None(Transform shooter)
        {
            return new WeaponFireContext(
                null, false, false, 0f, Vector3.forward, Vector3.zero, default, Vector3.zero, Vector3.zero, shooter);
        }
    }

    /// <summary>
    /// 穿透武器沿途打中的单个目标。一发子弹可能打中多个目标，
    /// 每段命中点、目标与结算伤害都单独记录，供表现层逐个喷血/留痕。
    /// </summary>
    public readonly struct ShotHit
    {
        /// <summary>命中点（已修正到渲染网格表面）。</summary>
        public readonly Vector3 Point;

        /// <summary>命中面法线。</summary>
        public readonly Vector3 Normal;

        /// <summary>被打中的目标对象。</summary>
        public readonly GameObject Victim;

        /// <summary>这一段实际结算的伤害。</summary>
        public readonly float Damage;

        public ShotHit(Vector3 point, Vector3 normal, GameObject victim, float damage)
        {
            Point = point;
            Normal = normal;
            Victim = victim;
            Damage = damage;
        }
    }

    /// <summary>
    /// 一发子弹的命中结果，交给表现层播放曳光、火花与音效。
    /// 表现层只读这份数据，不参与命中判定。
    /// </summary>
    public readonly struct ShotReport
    {
        public readonly WeaponDefinition Weapon;

        /// <summary>枪口位置（曳光起点）。</summary>
        public readonly Vector3 Muzzle;

        /// <summary>实际飞行方向（含散布偏移）。</summary>
        public readonly Vector3 Direction;

        /// <summary>终点：命中点，或射程尽头的空中点。</summary>
        public readonly Vector3 EndPoint;

        /// <summary>命中面法线；未命中时为零向量。</summary>
        public readonly Vector3 HitNormal;

        /// <summary>是否命中了碰撞体。</summary>
        public readonly bool Hit;

        /// <summary>命中的是否为可受伤目标。</summary>
        public readonly bool HitDamageable;

        /// <summary>本发使用的散布半角（度）。</summary>
        public readonly float SpreadDegrees;

        /// <summary>本发造成的伤害。</summary>
        public readonly float Damage;

        /// <summary>被打中的目标对象（可受伤对象的根），未命中可受伤目标时为空。</summary>
        public readonly GameObject Victim;

        /// <summary>穿透武器沿途打中的目标（按距离排序）；未发生穿透时为 null，此时读 <see cref="Victim"/>。</summary>
        public readonly ShotHit[] Hits;

        /// <summary>这一发是否把某个目标打死了（用于击杀标记与击杀顿帧）。</summary>
        public readonly bool Killed;

        public ShotReport(
            WeaponDefinition weapon,
            Vector3 muzzle,
            Vector3 direction,
            Vector3 endPoint,
            Vector3 hitNormal,
            bool hit,
            bool hitDamageable,
            float spreadDegrees,
            float damage,
            GameObject victim = null,
            ShotHit[] hits = null,
            bool killed = false)
        {
            Weapon = weapon;
            Muzzle = muzzle;
            Direction = direction;
            EndPoint = endPoint;
            HitNormal = hitNormal;
            Hit = hit;
            HitDamageable = hitDamageable;
            SpreadDegrees = spreadDegrees;
            Damage = damage;
            Victim = victim;
            Hits = hits;
            Killed = killed;
        }
    }

    /// <summary>
    /// 发射飞行弹头的请求。射击逻辑不负责生成物体与播放特效，
    /// 由表现/执行层订阅 <see cref="PlayerWeaponFire.ProjectileRequested"/> 自行生成。
    /// </summary>
    public readonly struct ProjectileRequest
    {
        public readonly WeaponDefinition Weapon;

        /// <summary>发射点（胸口高度），弹头从这里沿方向飞出。</summary>
        public readonly Vector3 Origin;

        /// <summary>飞行方向（世界空间水平向量，含散布）。</summary>
        public readonly Vector3 Direction;

        /// <summary>枪口位置，仅用于尾迹与闪光。</summary>
        public readonly Vector3 Muzzle;

        /// <summary>发射者，弹头需要忽略它的碰撞体。</summary>
        public readonly GameObject Source;

        /// <summary>发射瞬间鼠标指向的地面点，弹头飞到此处爆炸。</summary>
        public readonly Vector3 TargetPoint;

        public ProjectileRequest(
            WeaponDefinition weapon,
            Vector3 origin,
            Vector3 direction,
            Vector3 muzzle,
            GameObject source,
            Vector3 targetPoint)
        {
            Weapon = weapon;
            Origin = origin;
            Direction = direction;
            Muzzle = muzzle;
            Source = source;
            TargetPoint = targetPoint;
        }
    }
}
