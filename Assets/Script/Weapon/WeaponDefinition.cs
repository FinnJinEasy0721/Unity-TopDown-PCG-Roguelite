using UnityEngine;

namespace TopDown.Weapon
{
    /// <summary>武器在装备槽里的归类（与外观无关，决定能装进哪一类槽位）。</summary>
    public enum WeaponCategory
    {
        /// <summary>长枪：步枪、冲锋枪、霰弹枪。</summary>
        LongGun = 0,

        /// <summary>手枪。</summary>
        Pistol = 1,

        /// <summary>重火力：机枪、狙击枪、发射器。</summary>
        Heavy = 2,
    }

    /// <summary>
    /// 武器数据：模型 + 普通/瞄准两套姿势。武器槽只引用这个资产，
    /// 之后接射击时再往这里加伤害、射速、弹药等数据。
    /// </summary>
    [CreateAssetMenu(fileName = "WeaponDefinition", menuName = "TopDown/Weapon Definition")]
    public sealed class WeaponDefinition : ScriptableObject
    {
        [SerializeField] private string displayName = "Weapon";
        [Tooltip("装备槽归类：长枪 / 手枪 / 重火力，决定这把枪能装进哪一类槽位")]
        [SerializeField] private WeaponCategory category = WeaponCategory.LongGun;
        [Tooltip("武器模型预制体，需与姿势资产的朝向补偿匹配（默认 FBX 原始朝向）")]
        [SerializeField] private GameObject prefab;

        [Header("姿势")]
        [Tooltip("不瞄准时的持枪姿势")]
        [SerializeField] private WeaponGripPose holdPose;
        [Tooltip("瞄准时的持枪姿势，留空则沿用普通姿势")]
        [SerializeField] private WeaponGripPose aimPose;

        [Header("移动")]
        [Tooltip("瞄准时的移速比例（1 表示不减速）")]
        [SerializeField, Range(0.1f, 1f)] private float aimSpeedMultiplier = 0.7f;

        [Header("模型")]
        [Tooltip("模型整体缩放（长度方向）。角色手掌较武器模型偏大，统一放大后才不显得玩具化")]
        [SerializeField, Min(0.1f)] private float modelScale = 1.5f;
        [Tooltip("宽度与高度方向的额外拉伸（长度方向不变），用于把过细的枪身加粗。模型原始轴为 X 宽、Y 高、Z 长")]
        [SerializeField, Min(0.1f)] private float modelGirthScale = 1.4f;
        [Tooltip("右手握住的点在模型本地空间的位置（米）。不同 FBX 的支点位置不同（有的在枪身中部、有的在滑套上），用它把握把对齐到手心")]
        [SerializeField] private Vector3 gripPointInModelSpace = Vector3.zero;
        [Tooltip("模型在 FBX 里的原始朝向修正（欧拉角）。资源包模型长度沿 Z、枪口 -Z、上 +Y，用 (0,180,0) 把枪口转到 +Z 与瞄准方向一致")]
        [SerializeField] private Vector3 modelOrientationEuler = Vector3.zero;
        [Tooltip("左手扶握点（护木）在模型原始空间的位置（米）。长枪用它把左手引到护木上，留零向量表示沿用姿势里的坐标")]
        [SerializeField] private Vector3 leftHandGripInModelSpace = Vector3.zero;

        [Header("战斗")]
        [Tooltip("伤害、射速、散布等射击参数；与模型/姿势数据分开，便于单独调整")]
        [SerializeField] private WeaponCombatData combat = new WeaponCombatData();

        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;
        public WeaponCategory Category => category;
        public GameObject Prefab => prefab;
        public WeaponGripPose HoldPose => holdPose != null ? holdPose : aimPose;
        public WeaponGripPose AimPose => aimPose != null ? aimPose : holdPose;
        public float AimSpeedMultiplier => aimSpeedMultiplier;
        public float ModelScale => modelScale;
        public float ModelGirthScale => modelGirthScale;
        public Vector3 GripPointInModelSpace => gripPointInModelSpace;
        public Quaternion ModelOrientation => Quaternion.Euler(modelOrientationEuler);

        /// <summary>是否单独标定了左手扶握点（护木）。</summary>
        public bool HasLeftHandGrip => leftHandGripInModelSpace != Vector3.zero;

        public Vector3 LeftHandGripInModelSpace => leftHandGripInModelSpace;

        /// <summary>射击参数。旧资产读进来时该字段可能为空，这里兜底成默认值。</summary>
        public WeaponCombatData Combat => combat != null ? combat : (combat = new WeaponCombatData());
    }
}
