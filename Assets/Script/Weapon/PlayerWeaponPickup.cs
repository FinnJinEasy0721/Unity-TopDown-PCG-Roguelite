using System;
using TopDown.Audio;
using TopDown.UI;
using UnityEngine;

namespace TopDown.Weapon
{
    /// <summary>
    /// 玩家侧的武器拾取结算：补给箱只把「抽到了哪把枪」交过来，这里决定放哪个槽、
    /// 是否折算成弹药、是否弹出替换选择。
    ///
    /// 规则（与需求一致）：
    /// 1) 已拥有同款 → 折算成该枪的初始备弹，不占新槽；
    /// 2) 对应分类槽（长枪 1/2、手枪 3、重火力 4）有空位 → 直接放入；
    /// 3) 全满 → 弹窗让玩家选替换哪个槽或放弃，5 号槽不参与；
    /// 4) 拾取不自动切换手持武器（除非替换的正好是当前手持槽）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerWeaponPickup : MonoBehaviour
    {
        public enum PickupResult
        {
            Failed,
            WeaponAdded,
            AmmoAdded,
            AwaitingChoice,
        }

        [Header("引用（留空自动查找）")]
        [SerializeField] private PlayerWeaponLoadout loadout;
        [SerializeField] private PlayerWeaponFire fire;
        [SerializeField] private WeaponSwapModal modal;
        [SerializeField] private PlayerInteractionAudio interactionAudio;

        private void Awake() => EnsureReferences();

        private void EnsureReferences()
        {
            if (loadout == null) loadout = GetComponent<PlayerWeaponLoadout>();
            if (fire == null) fire = GetComponent<PlayerWeaponFire>();
            if (interactionAudio == null) interactionAudio = GetComponent<PlayerInteractionAudio>();
            if (modal == null) modal = GetComponentInChildren<WeaponSwapModal>(true);

            if (modal != null) return;

            // 兜底：预制体上没挂弹窗时运行时补一个（字体可能回落到 TMP 默认字体）
            var modalObject = new GameObject("WeaponSwapModal");
            modalObject.transform.SetParent(transform, false);
            modal = modalObject.AddComponent<WeaponSwapModal>();
            Debug.LogWarning(
                $"[{nameof(PlayerWeaponPickup)}] 玩家身上没有 WeaponSwapModal，已自动创建一个；建议把它放进 Player 预制体并指定 HUD 字体。",
                this);
        }

        /// <summary>
        /// 尝试拾取一把武器。回调参数为「是否真的拿到了」：
        /// 立即拾取与折算弹药会同步回调，走替换弹窗时在玩家选择后才回调。
        /// </summary>
        public PickupResult Acquire(WeaponDefinition weapon, Action<bool> onResolved)
        {
            EnsureReferences();

            if (weapon == null || loadout == null || fire == null)
            {
                onResolved?.Invoke(false);
                return PickupResult.Failed;
            }

            int ownedSlot = FindOwnedSlot(weapon);
            if (ownedSlot >= 0)
            {
                fire.AddReserveAmmo(weapon, weapon.Combat.ReserveAmmo);
                if (interactionAudio != null) interactionAudio.PlayPickup();
                onResolved?.Invoke(true);
                return PickupResult.AmmoAdded;
            }

            int freeSlot = FindFreeSlot(weapon.Category);
            if (freeSlot >= 0)
            {
                // 之前可能用过又丢掉这把枪，重新拿到时应该是满弹匣 + 满备弹
                fire.ResetAmmo(weapon);
                loadout.SetSlot(freeSlot, weapon);
                if (interactionAudio != null) interactionAudio.PlayPickup();
                onResolved?.Invoke(true);
                return PickupResult.WeaponAdded;
            }

            int[] candidates = PlayerLoadoutRules.SlotsForCategory(weapon.Category);
            if (candidates.Length == 0 || modal == null)
            {
                onResolved?.Invoke(false);
                return PickupResult.Failed;
            }

            var choices = new WeaponSwapModal.SlotChoice[candidates.Length];
            string categoryName = PlayerLoadoutRules.CategoryName(weapon.Category);

            for (int i = 0; i < candidates.Length; i++)
            {
                WeaponDefinition current = loadout.GetSlot(candidates[i]);
                choices[i] = new WeaponSwapModal.SlotChoice(
                    candidates[i],
                    categoryName,
                    current != null ? current.DisplayName : "空");
            }

            modal.Show(weapon, choices, chosenSlot =>
            {
                bool taken = false;

                if (chosenSlot >= 0 && chosenSlot < loadout.SlotCount)
                {
                    fire.ResetAmmo(weapon);
                    loadout.SetSlot(chosenSlot, weapon);
                    taken = true;
                    if (interactionAudio != null) interactionAudio.PlayPickup();
                }

                onResolved?.Invoke(taken);
            });

            return PickupResult.AwaitingChoice;
        }

        /// <summary>槽里是否已经有同一把武器（同一个资产）。</summary>
        private int FindOwnedSlot(WeaponDefinition weapon)
        {
            for (int i = 0; i < loadout.SlotCount; i++)
            {
                if (ReferenceEquals(loadout.GetSlot(i), weapon)) return i;
            }

            return -1;
        }

        /// <summary>在该类别可用的槽位里找第一个空槽。</summary>
        private int FindFreeSlot(WeaponCategory category)
        {
            int[] slots = PlayerLoadoutRules.SlotsForCategory(category);
            for (int i = 0; i < slots.Length; i++)
            {
                if (loadout.GetSlot(slots[i]) == null) return slots[i];
            }

            return -1;
        }
    }
}
