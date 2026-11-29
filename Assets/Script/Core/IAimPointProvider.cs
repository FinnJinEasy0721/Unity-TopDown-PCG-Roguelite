using UnityEngine;

namespace TopDown.Core
{
    /// <summary>
    /// 瞄点抽象：除了方向，还给出指针在地面平面上的世界坐标。
    /// 弹道武器（RPG）需要「发射时鼠标指向的地点」作为落点，而不是沿途第一个碰撞体。
    /// </summary>
    public interface IAimPointProvider
    {
        /// <summary>
        /// 求指针与 <paramref name="worldReference"/> 所在水平面的交点。
        /// </summary>
        bool TryResolveAimPoint(Vector2 pointerScreenPosition, Vector3 worldReference, out Vector3 worldPoint);
    }
}
