using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace TopDown.Weapon
{
    /// <summary>
    /// 开镜（狙击镜）参数：表现与开镜专属的战斗修正。挂在一把武器的战斗数据上，
    /// 只有 <see cref="Enabled"/> 为真时右键瞄准才会拉远相机、收拢准星并压上镜筒暗角。
    /// 基础伤害、散布、射程仍由 <see cref="WeaponCombatData"/> 决定，这里只描述开镜时额外发生什么。
    /// </summary>
    [Serializable]
    public sealed class WeaponScopeData
    {
        [Tooltip("是否启用开镜表现与开镜专属的战斗修正")]
        [SerializeField] private bool enabled;

        [Header("相机")]
        [Tooltip("开镜时的视野半高（米）。大于普通视野即镜头拉远、看到更多场景；小于则是拉近")]
        [SerializeField, Min(0.1f), FormerlySerializedAs("orthographicSize")] private float viewHalfHeight = 9f;
        [Tooltip("开镜时相机焦点朝瞄准方向偏移的距离（米），用来把可瞄纵深补回来")]
        [SerializeField, Min(0f)] private float lookAheadDistance = 3.6f;
        [Tooltip("准星收拢与暗角淡入的时长（秒）")]
        [SerializeField, Min(0.01f)] private float focusSeconds = 0.22f;

        [Header("镜筒暗角")]
        [Tooltip("通透区半径，按屏幕高度的比例计算")]
        [SerializeField, Range(0.05f, 1f)] private float vignetteRadius = 0.25f;
        [Tooltip("孔边软过渡宽度（屏幕高度比例）")]
        [SerializeField, Range(0.001f, 0.5f)] private float vignetteSoftness = 0.06f;
        [Tooltip("镜筒外侧的最大不透明度")]
        [SerializeField, Range(0f, 1f)] private float vignetteOpacity = 0.92f;
        [SerializeField] private Color vignetteColor = Color.black;
        [Tooltip("孔边细环宽度（屏幕高度比例），0 表示不画")]
        [SerializeField, Min(0f)] private float ringWidth = 0.008f;
        [SerializeField] private Color ringColor = new Color(0.86f, 0.92f, 1f, 0.8f);

        [Header("开镜穿透（只对即时命中的射线武器生效）")]
        [Tooltip("开镜时单发子弹最多能打中多少个目标（含第一个），0 或 1 表示不穿透")]
        [SerializeField, Min(0)] private int maxPiercedTargets = 1;
        [Tooltip("开镜时的伤害倍率（1 表示与不开镜相同）")]
        [SerializeField, Min(0.1f)] private float damageMultiplier = 1f;
        [Tooltip("每穿过一个目标后，后续目标承受的伤害递减比例（0.1 = 每次少 10%）")]
        [SerializeField, Range(0f, 0.9f)] private float damageFalloffPerPierce = 0.1f;

        public bool Enabled => enabled;
        public float ViewHalfHeight => Mathf.Max(0.1f, viewHalfHeight);
        public float LookAheadDistance => Mathf.Max(0f, lookAheadDistance);
        public float FocusSeconds => Mathf.Max(0.01f, focusSeconds);
        public float VignetteRadius => Mathf.Clamp(vignetteRadius, 0.05f, 1f);
        public float VignetteSoftness => Mathf.Max(0.001f, vignetteSoftness);
        public float VignetteOpacity => Mathf.Clamp01(vignetteOpacity);
        public Color VignetteColor => vignetteColor;
        public float RingWidth => Mathf.Max(0f, ringWidth);
        public Color RingColor => ringColor;
        public int MaxPiercedTargets => Mathf.Max(1, maxPiercedTargets);
        public float DamageMultiplier => Mathf.Max(0.1f, damageMultiplier);
        public float DamageFalloffPerPierce => Mathf.Clamp(damageFalloffPerPierce, 0f, 0.9f);
    }
}
