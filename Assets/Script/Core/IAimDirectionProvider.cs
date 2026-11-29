using UnityEngine;

namespace TopDown.Core
{
    /// <summary>
    /// 瞄准朝向解算抽象：屏幕指针坐标 → 世界空间水平朝向。
    /// </summary>
    public interface IAimDirectionProvider
    {
        /// <summary>
        /// 解算朝向。解算失败（指针不在平面上）时返回 <see cref="Vector3.zero"/>，调用方应保持上一次朝向。
        /// </summary>
        /// <param name="pointerScreenPosition">指针屏幕坐标。</param>
        /// <param name="worldReference">角色身位，作为朝向的起点。</param>
        Vector3 ResolveAimDirection(Vector2 pointerScreenPosition, Vector3 worldReference);
    }
}
