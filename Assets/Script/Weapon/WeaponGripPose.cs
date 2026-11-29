using UnityEngine;

namespace TopDown.Weapon
{
    /// <summary>左手的目标类型。</summary>
    public enum LeftHandTargetMode
    {
        /// <summary>指向右手（手枪双手握持时用，够不到就停在手臂长度处）。</summary>
        FollowRightHand = 0,

        /// <summary>指向武器上的握持点（步枪护木等）。</summary>
        WeaponGripPoint = 1,
    }

    /// <summary>
    /// 持枪姿势资产：一套双臂姿势 + 武器挂点参数。同一武器类型的所有模型共用一份资产
    /// （手枪一份、步枪一份，各自区分「普通」与「瞄准」两种姿势）。
    /// 右手位置以「相对右上臂根部、角色空间（X 右、Y 上、Z 前）」描述，
    /// 由双骨 IK 解算到该点，肘部自然弯曲；左臂同理指向护木或右手，全程不缩放骨骼。
    /// </summary>
    [CreateAssetMenu(fileName = "WeaponGripPose", menuName = "TopDown/Weapon Grip Pose")]
    public sealed class WeaponGripPose : ScriptableObject
    {
        [Header("右手（持枪手）")]
        [Tooltip("右手目标相对右上臂根部的偏移（角色空间：X 右、Y 上、Z 前，单位米）")]
        [SerializeField] private Vector3 rightHandTargetInBodySpace = new Vector3(-0.20f, -0.20f, 0.28f);

        [Header("左手（辅助手）")]
        [SerializeField] private LeftHandTargetMode leftHandMode = LeftHandTargetMode.FollowRightHand;
        [Tooltip("左手在武器局部空间的握持点（步枪护木等）；仅 WeaponGripPoint 模式使用")]
        [SerializeField] private Vector3 leftHandGripInWeaponSpace = new Vector3(0f, 0f, 0.22f);
        [Tooltip("在目标点上再叠加的偏移，用于微调扶握位置")]
        [SerializeField] private Vector3 leftHandTargetOffset = Vector3.zero;

        [Header("武器")]
        [Tooltip("武器相对手心的位置（手部局部空间，+Y 沿手臂向前）")]
        [SerializeField] private Vector3 weaponLocalPosition = new Vector3(0f, 0.045f, 0f);
        [Tooltip("在瞄准方向上再叠加的偏航角（度），用于斜持")]
        [SerializeField, Range(-180f, 180f)] private float weaponYawOffsetDegrees = 0f;
        [Tooltip("在模型原始朝向之上再叠加的修正（欧拉角），一般留 0；模型朝向由实例自动读取")]
        [SerializeField] private Vector3 weaponExtraEuler = Vector3.zero;

        public Vector3 RightHandTargetInBodySpace => rightHandTargetInBodySpace;
        public LeftHandTargetMode LeftHandMode => leftHandMode;
        public Vector3 LeftHandGripInWeaponSpace => leftHandGripInWeaponSpace;
        public Vector3 LeftHandTargetOffset => leftHandTargetOffset;
        public Vector3 WeaponLocalPosition => weaponLocalPosition;
        public float WeaponYawOffsetDegrees => weaponYawOffsetDegrees;
        public Quaternion WeaponExtraRotation => Quaternion.Euler(weaponExtraEuler);
    }
}
