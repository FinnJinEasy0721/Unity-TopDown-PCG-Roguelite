using System;
using UnityEngine;

namespace TopDown.Weapon
{
    /// <summary>
    /// 武器槽逻辑：按数字键选择槽位，再次按当前槽位或按到空槽则收起武器（空手）。
    /// 只管「选哪把」，不关心模型与姿势（那是 <see cref="PlayerWeaponView"/> 的事）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerWeaponLoadout : MonoBehaviour
    {
        [SerializeField] private PlayerWeaponView view;
        [Tooltip("数字键 1..N 对应的武器，空引用表示该槽位没有武器")]
        [SerializeField] private WeaponDefinition[] slots = new WeaponDefinition[5];

        /// <summary>当前槽位下标（-1 表示空手）。</summary>
        public int CurrentSlot { get; private set; } = -1;

        public bool IsArmed => CurrentSlot >= 0;

        public WeaponDefinition CurrentWeapon
        {
            get
            {
                return CurrentSlot >= 0 && CurrentSlot < slots.Length ? slots[CurrentSlot] : null;
            }
        }

        /// <summary>槽位变化回调，参数为新的槽位下标（-1 表示空手）。</summary>
        public event Action<int> SlotChanged;

        private void Awake()
        {
            if (view == null) view = GetComponent<PlayerWeaponView>();
            if (view != null) view.Holster();
        }

        /// <summary>
        /// 按数字键选择武器。再次按当前槽位、或该槽位没有武器时收起武器。
        /// </summary>
        /// <param name="slotNumber">从 1 开始的键位序号。</param>
        public void SelectSlot(int slotNumber)
        {
            int index = slotNumber - 1;
            if (index < 0 || index >= slots.Length) return;

            WeaponDefinition weapon = slots[index];

            if (weapon == null || CurrentSlot == index)
            {
                Holster();
                return;
            }

            if (view != null && view.Equip(weapon))
            {
                CurrentSlot = index;
                SlotChanged?.Invoke(CurrentSlot);
            }
        }

        /// <summary>收起武器，回到空手。</summary>
        public void Holster()
        {
            CurrentSlot = -1;
            if (view != null) view.Holster();
            SlotChanged?.Invoke(CurrentSlot);
        }

        /// <summary>槽位数量。</summary>
        public int SlotCount => slots != null ? slots.Length : 0;

        /// <summary>读取指定槽位上的武器，越界或空槽返回 null。</summary>
        public WeaponDefinition GetSlot(int index)
        {
            if (slots == null || index < 0 || index >= slots.Length) return null;
            return slots[index];
        }

        /// <summary>
        /// 替换指定槽位的武器（null 表示清空该槽）。
        /// 若改的正是当前手持的槽位，会立即重新装配；清空时自动收起武器。
        /// </summary>
        public void SetSlot(int index, WeaponDefinition weapon)
        {
            if (slots == null || index < 0 || index >= slots.Length) return;
            if (slots[index] == weapon) return;

            slots[index] = weapon;
            if (index != CurrentSlot) return;

            if (weapon == null)
            {
                Holster();
                return;
            }

            if (view != null && view.Equip(weapon)) SlotChanged?.Invoke(CurrentSlot);
        }

        /// <summary>一次性写入多个槽位（进入游戏时由装备配置存档套用）。</summary>
        public void ApplySlots(WeaponDefinition[] weapons)
        {
            if (slots == null || weapons == null) return;

            int count = Mathf.Min(slots.Length, weapons.Length);
            for (int i = 0; i < count; i++) SetSlot(i, weapons[i]);
        }
    }
}
