using UnityEngine;
using TopDown.Core;

namespace TopDown.Controls
{
    /// <summary>
    /// 瞄准解算实现：相机射线与角色高度所在的水平面求交，得到世界空间朝向与瞄点。
    /// 正交俯视相机下交点就是指针在地面上的落点，射程判定与屏幕位置一致。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScreenPointerAimSolver : MonoBehaviour, IAimDirectionProvider, IAimPointProvider, IAimRayProvider
    {
        [Tooltip("解算用相机，留空则使用 Camera.main")]
        [SerializeField] private Camera aimCamera;
        [Tooltip("指针与角色距离小于该值时视为无效，避免朝向抖动")]
        [SerializeField, Min(0f)] private float deadZone = 0.05f;

        public Vector3 ResolveAimDirection(Vector2 pointerScreenPosition, Vector3 worldReference)
        {
            if (!TryResolveAimPoint(pointerScreenPosition, worldReference, out Vector3 point)) return Vector3.zero;

            Vector3 direction = point - worldReference;
            direction.y = 0f;
            return direction.magnitude < deadZone ? Vector3.zero : direction.normalized;
        }

        /// <summary>指针在角色高度平面上的世界落点，供 RPG 等弹道武器当作目标点。</summary>
        public bool TryResolveAimPoint(Vector2 pointerScreenPosition, Vector3 worldReference, out Vector3 worldPoint)
        {
            worldPoint = default;

            Camera camera = ResolveCamera();
            if (camera == null) return false;

            Ray ray = camera.ScreenPointToRay(pointerScreenPosition);
            Plane aimPlane = new Plane(Vector3.up, new Vector3(0f, worldReference.y, 0f));
            if (!aimPlane.Raycast(ray, out float distance)) return false;

            worldPoint = ray.GetPoint(distance);
            return true;
        }

        /// <summary>穿过指针像素的相机视线，射击层沿它求准星指向的世界落点。</summary>
        public bool TryResolveAimRay(Vector2 pointerScreenPosition, out Ray aimRay)
        {
            aimRay = default;

            Camera camera = ResolveCamera();
            if (camera == null) return false;

            aimRay = camera.ScreenPointToRay(pointerScreenPosition);
            return true;
        }

        private Camera ResolveCamera() => aimCamera != null ? aimCamera : Camera.main;
    }
}
