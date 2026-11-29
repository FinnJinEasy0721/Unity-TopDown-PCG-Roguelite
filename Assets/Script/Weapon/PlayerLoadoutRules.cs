using UnityEngine;

namespace TopDown.Weapon
{
    /// <summary>
    /// 装备槽的类别规则：菜单里的装备配置与进入游戏时的槽位套用共用这一份，
    /// 避免只在界面里过滤、旧存档却能绕过去。
    /// </summary>
    public static class PlayerLoadoutRules
    {
        /// <summary>每个槽位允许的武器类别，null 表示任意。</summary>
        private static readonly WeaponCategory?[] SlotCategories =
        {
            WeaponCategory.LongGun,   // 1 主武器
            WeaponCategory.LongGun,   // 2 副武器
            WeaponCategory.Pistol,    // 3 手枪
            WeaponCategory.Heavy,     // 4 重火力
            null,                     // 5 备用
        };

        /// <summary>长枪可用的槽位（1、2 号）。</summary>
        private static readonly int[] LongGunSlots = { 0, 1 };

        /// <summary>手枪可用的槽位（3 号）。</summary>
        private static readonly int[] PistolSlots = { 2 };

        /// <summary>重火力可用的槽位（4 号）。</summary>
        private static readonly int[] HeavySlots = { 3 };

        private static readonly int[] NoSlots = new int[0];

        public static int SlotCount => SlotCategories.Length;

        /// <summary>
        /// 某一类武器可以放进的槽位（下标记，从 0 开始）。
        /// 5 号槽留给投掷物，不参与补给箱装填，所以这里不会返回 4。
        /// 返回的是共享数组，调用方只能读取。
        /// </summary>
        public static int[] SlotsForCategory(WeaponCategory category)
        {
            switch (category)
            {
                case WeaponCategory.LongGun: return LongGunSlots;
                case WeaponCategory.Pistol: return PistolSlots;
                case WeaponCategory.Heavy: return HeavySlots;
                default: return NoSlots;
            }
        }

        public static WeaponCategory? CategoryForSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= SlotCategories.Length) return null;
            return SlotCategories[slotIndex];
        }

        public static bool IsAllowed(int slotIndex, WeaponDefinition definition)
        {
            if (definition == null) return false;
            WeaponCategory? category = CategoryForSlot(slotIndex);
            return !category.HasValue || definition.Category == category.Value;
        }

        public static string CategoryName(WeaponCategory? category)
        {
            if (!category.HasValue) return "任意";

            switch (category.Value)
            {
                case WeaponCategory.LongGun: return "长枪";
                case WeaponCategory.Pistol: return "手枪";
                default: return "重火力";
            }
        }

        /// <summary>清掉数组里不符合槽位规则的武器，返回是否有改动。</summary>
        public static bool Sanitize(WeaponDefinition[] slots)
        {
            if (slots == null) return false;

            bool changed = false;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] == null) continue;
                if (IsAllowed(i, slots[i])) continue;
                slots[i] = null;
                changed = true;
            }

            return changed;
        }
    }
}
