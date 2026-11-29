using System;
using UnityEngine;

namespace TopDown.Weapon
{
    /// <summary>
    /// 列装武器目录。菜单里的装备配置与进入游戏后的槽位套用共用同一份清单，
    /// 想增删可选武器只改这个资产，不需要动界面代码。
    /// </summary>
    [CreateAssetMenu(fileName = "WeaponCatalog", menuName = "TopDown/Weapon Catalog")]
    public sealed class WeaponCatalog : ScriptableObject
    {
        [Tooltip("菜单里可选择的武器，顺序即列表顺序；固定机枪这类炮台不要放进来")]
        [SerializeField] private WeaponDefinition[] weapons = Array.Empty<WeaponDefinition>();

        public int Count => weapons != null ? weapons.Length : 0;

        public WeaponDefinition Get(int index)
        {
            if (weapons == null || index < 0 || index >= weapons.Length) return null;
            return weapons[index];
        }

        /// <summary>按资产名或显示名查找；找不到返回 null。</summary>
        public WeaponDefinition Find(string assetName)
        {
            if (string.IsNullOrEmpty(assetName) || weapons == null) return null;

            foreach (WeaponDefinition definition in weapons)
            {
                if (definition == null) continue;
                if (definition.name == assetName) return definition;
                if (definition.DisplayName == assetName) return definition;
            }

            return null;
        }
    }
}
