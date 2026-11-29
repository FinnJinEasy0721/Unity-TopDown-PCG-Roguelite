using UnityEngine;
using UnityEngine.InputSystem;
using TopDown.Core;

namespace TopDown.Controls
{
    /// <summary>
    /// 输入适配层：把 Input System 的原始数据翻译成 <see cref="MoveInput"/> 快照与武器槽按键。
    /// 其余各层都不直接依赖 Input System。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerInputReader : MonoBehaviour, IPlayerInputSource, IWeaponSlotInputSource, IFireInputSource, IReloadInputSource, IInteractInputSource
    {
        private const int SlotCount = 5;

        [SerializeField] private InputActionAsset actionAsset;
        [SerializeField] private string actionMapName = "Player";

        private InputActionMap actionMap;
        private InputAction moveAction;
        private InputAction sprintAction;
        private InputAction aimAction;
        private InputAction pointerAction;
        private InputAction fireAction;
        private InputAction reloadAction;
        private InputAction interactAction;
        private InputAction cameraRotateAction;
        private InputAction radialMenuAction;
        private InputAction[] slotActions;
        private bool resolved;

        /// <summary>开火键是否按住。</summary>
        public bool FireHeld => fireAction != null && fireAction.IsPressed();

        /// <summary>开火键是否在本帧按下。</summary>
        public bool FirePressedThisFrame => fireAction != null && fireAction.WasPressedThisFrame();

        /// <summary>换弹键是否在本帧按下。</summary>
        public bool ReloadPressedThisFrame => reloadAction != null && reloadAction.WasPressedThisFrame();

        /// <summary>交互键（F）是否在本帧按下。</summary>
        public bool InteractPressedThisFrame => interactAction != null && interactAction.WasPressedThisFrame();

        /// <summary>交互键（F）是否按住（补给箱长按拾取用）。</summary>
        public bool InteractHeld => interactAction != null && interactAction.IsPressed();

        /// <summary>轮盘键（V）是否按住：按住期间轮盘保持显示。</summary>
        public bool RadialMenuHeld => radialMenuAction != null && radialMenuAction.IsPressed();

        /// <summary>轮盘键（V）是否在本帧按下。</summary>
        public bool RadialMenuPressedThisFrame => radialMenuAction != null && radialMenuAction.WasPressedThisFrame();

        private void Awake() => Resolve();

        private void OnEnable()
        {
            Resolve();
            actionMap?.Enable();
        }

        private void OnDisable() => actionMap?.Disable();

        public MoveInput Read()
        {
            if (!resolved) Resolve();
            if (moveAction == null) return MoveInput.None;

            return new MoveInput(
                moveAction.ReadValue<Vector2>(),
                sprintAction != null && sprintAction.IsPressed(),
                aimAction != null && aimAction.IsPressed(),
                pointerAction != null ? pointerAction.ReadValue<Vector2>() : Vector2.zero,
                cameraRotateAction != null ? cameraRotateAction.ReadValue<float>() : 0f);
        }

        public int ReadPressedSlot()
        {
            if (!resolved) Resolve();
            if (slotActions == null) return 0;

            for (int i = 0; i < slotActions.Length; i++)
            {
                if (slotActions[i] != null && slotActions[i].WasPressedThisFrame()) return i + 1;
            }

            return 0;
        }

        private void Resolve()
        {
            if (resolved) return;

            if (actionAsset == null)
            {
                Debug.LogError($"[{nameof(PlayerInputReader)}] 未指定 InputActionAsset，玩家将无法接收输入。", this);
                return;
            }

            actionMap = actionAsset.FindActionMap(actionMapName, false);
            if (actionMap == null)
            {
                Debug.LogError($"[{nameof(PlayerInputReader)}] 输入资产中找不到 Action Map \"{actionMapName}\"。", this);
                return;
            }

            moveAction = actionMap.FindAction("Move", false);
            sprintAction = actionMap.FindAction("Sprint", false);
            aimAction = actionMap.FindAction("Aim", false);
            pointerAction = actionMap.FindAction("Pointer", false);
            fireAction = actionMap.FindAction("Fire", false);
            reloadAction = actionMap.FindAction("Reload", false);
            interactAction = actionMap.FindAction("Interact", false);
            cameraRotateAction = actionMap.FindAction("CameraRotate", false);
            radialMenuAction = actionMap.FindAction("RadialMenu", false);

            if (moveAction == null || sprintAction == null || aimAction == null || pointerAction == null)
            {
                Debug.LogError($"[{nameof(PlayerInputReader)}] Action Map \"{actionMapName}\" 缺少 Move/Sprint/Aim/Pointer 之一。", this);
            }

            if (fireAction == null)
            {
                Debug.LogWarning($"[{nameof(PlayerInputReader)}] Action Map \"{actionMapName}\" 缺少 Fire，射击不可用。", this);
            }

            if (reloadAction == null)
            {
                Debug.LogWarning($"[{nameof(PlayerInputReader)}] Action Map \"{actionMapName}\" 缺少 Reload，换弹不可用。", this);
            }

            if (interactAction == null)
            {
                Debug.LogWarning($"[{nameof(PlayerInputReader)}] Action Map \"{actionMapName}\" 缺少 Interact，固定机枪等交互不可用。", this);
            }

            if (cameraRotateAction == null)
            {
                Debug.LogWarning($"[{nameof(PlayerInputReader)}] Action Map \"{actionMapName}\" 缺少 CameraRotate，Q/E 环绕相机不可用。", this);
            }

            if (radialMenuAction == null)
            {
                Debug.LogWarning($"[{nameof(PlayerInputReader)}] Action Map \"{actionMapName}\" 缺少 RadialMenu，V 键轮盘不可用。", this);
            }

            slotActions = new InputAction[SlotCount];
            bool missingSlot = false;
            for (int i = 0; i < SlotCount; i++)
            {
                slotActions[i] = actionMap.FindAction($"Slot{i + 1}", false);
                if (slotActions[i] == null) missingSlot = true;
            }

            if (missingSlot)
            {
                Debug.LogWarning($"[{nameof(PlayerInputReader)}] Action Map \"{actionMapName}\" 缺少部分 Slot1..Slot{SlotCount}，数字键切换可能不可用。", this);
            }

            resolved = true;
        }
    }
}
