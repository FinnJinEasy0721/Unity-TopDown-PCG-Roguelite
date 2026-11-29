using UnityEngine;

namespace TopDown.Weapon
{
    /// <summary>
    /// 装备配置的本地存档。只保存武器资产名（空字符串表示空槽），
    /// 读取时通过 <see cref="WeaponCatalog"/> 解析回资产，避免依赖资产路径或实例 ID。
    /// </summary>
    public static class PlayerLoadoutStore
    {
        public const int SlotCount = 5;

        private const string KeyPrefix = "TopDown.Loadout.Slot";
        private const string SavedKey = "TopDown.Loadout.Saved";

        /// <summary>是否至少保存过一次装备配置。没保存过时游戏内沿用预制体自带的槽位。</summary>
        public static bool HasSavedLoadout => PlayerPrefs.GetInt(SavedKey, 0) == 1;

        public static string ReadSlot(int index)
        {
            if (index < 0 || index >= SlotCount) return string.Empty;
            return PlayerPrefs.GetString(KeyPrefix + index, string.Empty);
        }

        public static void WriteSlot(int index, string weaponAssetName)
        {
            if (index < 0 || index >= SlotCount) return;

            if (string.IsNullOrEmpty(weaponAssetName)) PlayerPrefs.DeleteKey(KeyPrefix + index);
            else PlayerPrefs.SetString(KeyPrefix + index, weaponAssetName);

            PlayerPrefs.SetInt(SavedKey, 1);
            PlayerPrefs.Save();
        }

        /// <summary>
        /// 一次性写入全部槽位。菜单每次改动都用它落盘，避免「只存了一个槽位，
        /// 其它槽位读回来是空」的问题。
        /// </summary>
        public static void WriteAll(string[] weaponAssetNames)
        {
            for (int i = 0; i < SlotCount; i++)
            {
                string assetName = weaponAssetNames != null && i < weaponAssetNames.Length
                    ? weaponAssetNames[i]
                    : string.Empty;

                if (string.IsNullOrEmpty(assetName)) PlayerPrefs.DeleteKey(KeyPrefix + i);
                else PlayerPrefs.SetString(KeyPrefix + i, assetName);
            }

            PlayerPrefs.SetInt(SavedKey, 1);
            PlayerPrefs.Save();
        }

        public static void Clear()
        {
            for (int i = 0; i < SlotCount; i++) PlayerPrefs.DeleteKey(KeyPrefix + i);
            PlayerPrefs.DeleteKey(SavedKey);
            PlayerPrefs.Save();
        }
    }
}
