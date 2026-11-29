using UnityEngine;

namespace TopDown.Core
{
    /// <summary>
    /// 准星视线抽象：指针所在像素对应的相机射线。
    /// 子弹要打在准星指着的东西上，就得先沿这条视线找到世界落点，
    /// 而不是让子弹从角色身上按平面朝向平行飞出去。
    /// </summary>
    public interface IAimRayProvider
    {
        /// <summary>取穿过指针像素的相机射线。没有可用相机时返回 false。</summary>
        bool TryResolveAimRay(Vector2 pointerScreenPosition, out Ray aimRay);
    }
}
