using TopDown.Core;
using TopDown.Weapon;
using UnityEngine;

namespace TopDown.Online
{
    /// <summary>
    /// 给远程玩家的 <see cref="ProceduralLimbAnimator"/> 用的运动快照：
    /// 数据来自网络（而不是本地物理），这样对方的走跑动画与本人一致。
    /// </summary>
    public sealed class RemoteLocomotionState : ILocomotionState
    {
        public Vector3 PlanarVelocity { get; set; }
        public float HorizontalSpeed => PlanarVelocity.magnitude;
        public bool IsSprinting { get; set; }
        public bool IsExhausted => false;
        public float StaminaNormalized => 1f;
    }

    /// <summary>
    /// 联机传武器时只传资产名，接收端靠本地目录还原成 WeaponDefinition。
    /// 目录在主菜单被引用过，运行时用 FindObjectsOfTypeAll 兜底查找。
    /// </summary>
    public static class OnlineWeaponResolver
    {
        private static WeaponCatalog catalog;

        public static WeaponCatalog Catalog
        {
            get
            {
                if (catalog != null) return catalog;

                WeaponCatalog[] all = Resources.FindObjectsOfTypeAll<WeaponCatalog>();
                catalog = all != null && all.Length > 0 ? all[0] : null;
                return catalog;
            }
        }

        public static string NameOf(WeaponDefinition weapon) => weapon != null ? weapon.name : string.Empty;

        public static WeaponDefinition Resolve(string assetName)
        {
            if (string.IsNullOrEmpty(assetName)) return null;

            WeaponCatalog found = Catalog;
            return found != null ? found.Find(assetName) : null;
        }
    }
}
