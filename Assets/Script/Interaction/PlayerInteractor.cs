using TopDown.Controls;
using TopDown.Core;
using TopDown.Player;
using TopDown.Weapon;
using UnityEngine;

namespace TopDown.Interaction
{
    /// <summary>
    /// 玩家侧交互器：就近查找补给箱、可阅读文书与固定机枪，处理 F 键的归属。
    ///
    /// 三个候选按距离取最近：文书点一下 F 打开，补给箱长按完成，机枪点按上下。
    /// 长按打断条件：移动、开火、死亡、操作锁、上炮台、离开范围、松开 F；受伤不打断。
    /// <see cref="PlayerController"/> 通过 <see cref="BlocksMountedGunInteract"/> 决定这次按下要不要上枪。
    /// </summary>
    [DefaultExecutionOrder(-20)]
    [DisallowMultipleComponent]
    public sealed class PlayerInteractor : MonoBehaviour
    {
        [Header("引用（留空自动查找）")]
        [SerializeField] private PlayerInputReader inputReader;
        [SerializeField] private PlayerHealth health;
        [SerializeField] private PlayerController controller;

        [Tooltip("移动意图超过这个长度就打断长按（0.15 约等于摇杆 10% 偏移）")]
        [SerializeField, Range(0.01f, 1f)] private float moveInterruptThreshold = 0.15f;

        private IPlayerInputSource moveInput;
        private IFireInputSource fireInput;
        private IInteractInputSource interactInput;

        private SupplyCrateBase holdingCrate;
        private SupplyCrateBase focusedCrate;
        private DocumentPickup focusedDocument;
        private float heldSeconds;

        /// <summary>当前正在长按的补给箱；为空表示没在长按。</summary>
        public SupplyCrateBase HoldingCrate => holdingCrate;

        /// <summary>当前在交互范围内的补给箱（用于显示提示）。</summary>
        public SupplyCrateBase FocusedCrate => focusedCrate;

        /// <summary>长按进度 0..1。</summary>
        public float HoldProgress =>
            holdingCrate != null ? Mathf.Clamp01(heldSeconds / Mathf.Max(0.01f, holdingCrate.HoldDuration)) : 0f;

        /// <summary>是否有补给箱比固定机枪更近：为真时 F 不应该上枪。</summary>
        public bool BlocksMountedGunInteract { get; private set; }

        private void Awake()
        {
            if (inputReader == null) inputReader = GetComponent<PlayerInputReader>();
            if (health == null) health = GetComponent<PlayerHealth>();
            if (controller == null) controller = GetComponent<PlayerController>();

            if (inputReader != null)
            {
                moveInput = inputReader;
                fireInput = inputReader;
                interactInput = inputReader;
            }
        }

        private void Update()
        {
            if (moveInput == null || IsBlocked())
            {
                BlocksMountedGunInteract = false;
                SetCrateFocus(null);
                SetDocumentFocus(null);
                CancelHold();
                return;
            }

            SupplyCrateBase crate = SupplyCrateBase.FindNearest(transform.position);
            DocumentPickup document = DocumentPickup.FindNearest(transform.position);
            MountedGun gun = MountedGun.FindNearest(transform.position);

            float crateDistance = crate != null ? crate.DistanceTo(transform.position) : float.MaxValue;
            float documentDistance = document != null ? document.DistanceTo(transform.position) : float.MaxValue;
            float gunDistance = gun != null
                ? HorizontalDistance(gun.MountWorldPosition, transform.position)
                : float.MaxValue;

            // 交互物（箱子/文书）与机枪共用 F：只有交互物更近时才由它接管这次按键。
            float interactableDistance = Mathf.Min(crateDistance, documentDistance);
            BlocksMountedGunInteract = interactableDistance <= gunDistance;

            if (!BlocksMountedGunInteract)
            {
                SetCrateFocus(null);
                SetDocumentFocus(null);
                CancelHold();
                return;
            }

            // 文书更近：点一下就打开，不需要蓄力；长按进度与机枪都让开。
            if (documentDistance <= crateDistance)
            {
                SetCrateFocus(null);
                CancelHold();
                SetDocumentFocus(document);

                if (interactInput != null && interactInput.InteractPressedThisFrame)
                {
                    document.Open();
                }

                return;
            }

            SetDocumentFocus(null);
            SetCrateFocus(crate);

            MoveInput snapshot = moveInput.Read();
            bool moving = snapshot.Move.sqrMagnitude > moveInterruptThreshold * moveInterruptThreshold;
            bool firing = fireInput != null && (fireInput.FireHeld || fireInput.FirePressedThisFrame);

            if (moving || firing)
            {
                CancelHold();
                return;
            }

            bool held = interactInput != null && interactInput.InteractHeld;
            if (!held)
            {
                CancelHold();
                return;
            }

            if (holdingCrate != crate)
            {
                CancelHold();
                holdingCrate = crate;
                heldSeconds = 0f;
            }

            heldSeconds += Time.deltaTime;

            float progress = Mathf.Clamp01(heldSeconds / Mathf.Max(0.01f, crate.HoldDuration));
            crate.SetHoldProgress(progress);

            if (progress < 1f) return;

            SupplyCrateBase finished = holdingCrate;
            holdingCrate = null;
            heldSeconds = 0f;
            finished.SetHoldProgress(0f);
            finished.CompleteInteract(gameObject);
        }

        private bool IsBlocked()
        {
            if (health != null && health.IsDead) return true;
            if (GameplayLock.IsLocked) return true;
            if (controller != null && controller.IsMounted) return true;
            return false;
        }

        private void SetCrateFocus(SupplyCrateBase crate)
        {
            if (focusedCrate == crate) return;

            if (focusedCrate != null) focusedCrate.SetFocused(false);
            focusedCrate = crate;
            if (focusedCrate != null) focusedCrate.SetFocused(true);
        }

        private void SetDocumentFocus(DocumentPickup document)
        {
            if (focusedDocument == document) return;

            if (focusedDocument != null) focusedDocument.SetFocused(false);
            focusedDocument = document;
            if (focusedDocument != null) focusedDocument.SetFocused(true);
        }

        private void CancelHold()
        {
            if (holdingCrate == null) return;

            holdingCrate.SetHoldProgress(0f);
            holdingCrate = null;
            heldSeconds = 0f;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        private void OnDisable()
        {
            SetCrateFocus(null);
            SetDocumentFocus(null);
            CancelHold();
            BlocksMountedGunInteract = false;
        }
    }
}
