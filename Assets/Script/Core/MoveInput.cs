using UnityEngine;

namespace TopDown.Core
{
    /// <summary>
    /// 单帧的玩家输入快照。控制层只消费这份数据，不关心具体设备或输入库。
    /// </summary>
    public readonly struct MoveInput
    {
        /// <summary>二维移动意图，x 为右、y 为前，未归一化（键盘为 -1/0/1，摇杆为模拟量）。</summary>
        public readonly Vector2 Move;

        /// <summary>奔跑键是否按住（满体力时才会真正进入奔跑）。</summary>
        public readonly bool SprintHeld;

        /// <summary>瞄准键是否按住（右键）。是否为切换式由消费方决定。</summary>
        public readonly bool AimHeld;

        /// <summary>鼠标指针的屏幕坐标，供瞄准解算使用。</summary>
        public readonly Vector2 PointerScreenPosition;

        /// <summary>相机水平环绕输入：-1 为左（Q）、+1 为右（E），键盘为 -1/0/1。只在按住期间非零。</summary>
        public readonly float CameraRotation;

        public MoveInput(Vector2 move, bool sprintHeld, bool aimHeld, Vector2 pointerScreenPosition,
            float cameraRotation = 0f)
        {
            Move = move;
            SprintHeld = sprintHeld;
            AimHeld = aimHeld;
            PointerScreenPosition = pointerScreenPosition;
            CameraRotation = cameraRotation;
        }

        public static MoveInput None => new MoveInput(Vector2.zero, false, false, Vector2.zero);

        public bool HasMove => Move.sqrMagnitude > 0.0001f;
    }
}
