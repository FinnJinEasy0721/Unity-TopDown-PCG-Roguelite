using System;
using UnityEngine;

namespace TopDown.Weapon
{
    /// <summary>射击模式。</summary>
    public enum WeaponFireMode
    {
        /// <summary>单发：每次按下只打一发，且必须等射速间隔。</summary>
        Single = 0,

        /// <summary>半自动：按住不连发，每次按下打一发。</summary>
        SemiAuto = 1,

        /// <summary>全自动：按住持续射击。</summary>
        FullAuto = 2,
    }

    /// <summary>开火音效类别，表现层据此挑选音源，不必知道具体是哪把枪。</summary>
    public enum WeaponAudioKind
    {
        Rifle = 0,
        Pistol = 1,
        Heavy = 2,
        Shotgun = 3,
    }

    /// <summary>
    /// 一把武器的战斗参数。只描述数据，不含任何运行时状态——
    /// 状态由 <see cref="WeaponSpread"/>、<see cref="WeaponFireClock"/> 这些纯逻辑对象持有，
    /// 因此同一份资产可以被多个持枪者共用而互不影响。
    /// </summary>
    [Serializable]
    public sealed class WeaponCombatData
    {
        [Header("基础")]
        [SerializeField] private WeaponFireMode fireMode = WeaponFireMode.FullAuto;
        [Tooltip("开火音效类别")]
        [SerializeField] private WeaponAudioKind audioKind = WeaponAudioKind.Rifle;
        [Tooltip("单发伤害（点）")]
        [SerializeField, Min(0f)] private float damage = 30f;
        [Tooltip("射速（发/分钟）。全自动武器决定连发间隔")]
        [SerializeField, Min(1f)] private float roundsPerMinute = 600f;
        [Tooltip("一次开火发射的弹丸数量，霰弹枪大于 1")]
        [SerializeField, Min(1)] private int pellets = 1;
        [Tooltip("有效射程（米）")]
        [SerializeField, Min(0.1f)] private float range = 60f;

        [Header("弹药")]
        [Tooltip("弹匣容量（发）")]
        [SerializeField, Min(1)] private int magazineSize = 30;
        [Tooltip("换弹时长（秒），换弹动作也按这个时长播放")]
        [SerializeField, Min(0.1f)] private float reloadSeconds = 2.2f;
        [Tooltip("打空后再次尝试开火时是否自动换弹")]
        [SerializeField] private bool autoReloadWhenEmpty = true;
        [Tooltip("初始备弹（不含弹匣内那部分）。换弹从这里扣，打空且备弹为 0 时不能再开火")]
        [SerializeField, Min(0)] private int reserveAmmo = 90;

        [Header("弹道与爆炸")]
        [Tooltip("弹头飞行速度（米/秒）；0 表示即时命中的射线武器")]
        [SerializeField, Min(0f)] private float projectileSpeed = 0f;
        [Tooltip("弹头最长存在时间（秒），超时自毁")]
        [SerializeField, Min(0.1f)] private float projectileLifetime = 6f;
        [Tooltip("爆炸半径（米）；0 表示不产生爆炸")]
        [SerializeField, Min(0f)] private float explosionRadius = 0f;
        [Tooltip("爆炸边缘的伤害比例（1 表示半径内全额伤害，0 表示边缘无伤害）")]
        [SerializeField, Range(0f, 1f)] private float explosionEdgeDamageFraction = 0.35f;

        [Header("散布（半角，度）")]
        [Tooltip("静止、不瞄准时的基础散布")]
        [SerializeField, Min(0f)] private float baseSpreadDegrees = 0.9f;
        [Tooltip("移动时的散布倍率，按速度线性插值")]
        [SerializeField, Min(0.1f)] private float movingSpreadMultiplier = 2.2f;
        [Tooltip("瞄准时的散布倍率，与移动倍率叠乘")]
        [SerializeField, Range(0.05f, 1f)] private float aimingSpreadMultiplier = 0.35f;
        [Tooltip("每打一发累积的散布增量（连射越久越散）")]
        [SerializeField, Min(0f)] private float spreadPerShotDegrees = 0.25f;
        [Tooltip("散布上限，累积不会超过它")]
        [SerializeField, Min(0.1f)] private float maxSpreadDegrees = 6f;
        [Tooltip("停火后散布收敛速度（度/秒）")]
        [SerializeField, Min(0f)] private float spreadRecoveryDegreesPerSecond = 6f;
        [Tooltip("停火后延迟多久才开始恢复（秒）。必须大于射击间隔，否则连射永远累积不起来")]
        [SerializeField, Min(0f)] private float spreadRecoveryDelaySeconds = 0.25f;

        [Header("开镜（纯视觉，不影响弹道）")]
        [Tooltip("开镜表现：拉近相机、收拢准星、压上镜筒暗角；enabled 为假的武器右键仍只是普通瞄准")]
        [SerializeField] private WeaponScopeData scope = new WeaponScopeData();

        [Header("后坐力（纯视觉，不影响弹道）")]
        [Tooltip("每发把准星向外顶开的视觉角度（度），会随时间回落")]
        [SerializeField, Min(0f)] private float visualKickDegrees = 2f;
        [Tooltip("每发引起的镜头抖动强度")]
        [SerializeField, Min(0f)] private float cameraShakeStrength = 0.05f;

        public WeaponFireMode FireMode => fireMode;
        public WeaponAudioKind AudioKind => audioKind;
        public float Damage => damage;
        public float RoundsPerMinute => roundsPerMinute;
        public int Pellets => Mathf.Max(1, pellets);
        public float Range => range;
        public int MagazineSize => Mathf.Max(1, magazineSize);
        public float ReloadSeconds => Mathf.Max(0.1f, reloadSeconds);
        public bool AutoReloadWhenEmpty => autoReloadWhenEmpty;

        /// <summary>初始备弹（弹匣之外的额外子弹）。</summary>
        public int ReserveAmmo => Mathf.Max(0, reserveAmmo);
        public float ProjectileSpeed => projectileSpeed;
        public float ProjectileLifetime => Mathf.Max(0.1f, projectileLifetime);
        public float ExplosionRadius => explosionRadius;
        public float ExplosionEdgeDamageFraction => explosionEdgeDamageFraction;

        /// <summary>是否为飞行弹头武器（否则走即时命中的射线）。</summary>
        public bool IsProjectile => projectileSpeed > 0.01f;

        /// <summary>是否带范围伤害。</summary>
        public bool HasExplosion => explosionRadius > 0.01f;
        public float BaseSpreadDegrees => baseSpreadDegrees;
        public float MovingSpreadMultiplier => movingSpreadMultiplier;
        public float AimingSpreadMultiplier => aimingSpreadMultiplier;
        public float SpreadPerShotDegrees => spreadPerShotDegrees;
        public float MaxSpreadDegrees => maxSpreadDegrees;
        public float SpreadRecoveryDegreesPerSecond => spreadRecoveryDegreesPerSecond;
        public float SpreadRecoveryDelaySeconds => spreadRecoveryDelaySeconds;
        public float VisualKickDegrees => visualKickDegrees;
        public float CameraShakeStrength => cameraShakeStrength;

        /// <summary>开镜表现参数。旧资产读进来时该字段可能为空，这里兜底成默认值（不启用）。</summary>
        public WeaponScopeData Scope => scope != null ? scope : (scope = new WeaponScopeData());

        /// <summary>两发之间的最小间隔（秒）。</summary>
        public float FireIntervalSeconds => roundsPerMinute > 0f ? 60f / roundsPerMinute : 0f;
    }
}
