using TopDown.Weapon;
using UnityEngine;

namespace TopDown.Player
{
    /// <summary>
    /// 进入游戏时把菜单里的装备配置套用到玩家武器槽。
    /// 只有在装备配置里保存过（PlayerPrefs 有记录）时才覆盖，否则沿用预制体自带的槽位。
    /// </summary>
    [DefaultExecutionOrder(-200)]
    [DisallowMultipleComponent]
    public sealed class PlayerLoadoutBootstrap : MonoBehaviour
    {
        [SerializeField] private PlayerWeaponLoadout loadout;
        [Tooltip("与主菜单共用的武器目录，用来把存档里的资产名解析回 WeaponDefinition")]
        [SerializeField] private WeaponCatalog catalog;
        [SerializeField] private bool applyOnAwake = true;

        private void Awake()
        {
            if (!applyOnAwake) return;
            Apply();
        }

        public void Apply()
        {
            if (loadout == null) loadout = GetComponent<PlayerWeaponLoadout>();
            if (loadout == null)
            {
                Debug.LogWarning($"[{nameof(PlayerLoadoutBootstrap)}] 找不到 PlayerWeaponLoadout，装备配置不会生效。", this);
                return;
            }

            if (catalog == null)
            {
                Debug.LogWarning($"[{nameof(PlayerLoadoutBootstrap)}] 未配置 WeaponCatalog，装备配置不会生效。", this);
                return;
            }

            if (!PlayerLoadoutStore.HasSavedLoadout) return;

            var weapons = new WeaponDefinition[PlayerLoadoutStore.SlotCount];
            for (int i = 0; i < weapons.Length; i++)
            {
                string assetName = PlayerLoadoutStore.ReadSlot(i);
                weapons[i] = string.IsNullOrEmpty(assetName) ? null : catalog.Find(assetName);

                if (!string.IsNullOrEmpty(assetName) && weapons[i] == null)
                {
                    Debug.LogWarning($"[{nameof(PlayerLoadoutBootstrap)}] 存档里的武器 \"{assetName}\" 不在武器目录中，槽位 {i + 1} 按空槽处理。", this);
                }
            }

            // 旧存档可能不符合当前的槽位类别规则（例如手枪位存了机枪），这里再兜一次底
            if (PlayerLoadoutRules.Sanitize(weapons))
            {
                Debug.LogWarning($"[{nameof(PlayerLoadoutBootstrap)}] 存档里有不符合槽位类别的武器，已清空对应槽位并写回。", this);

                var names = new string[weapons.Length];
                for (int i = 0; i < weapons.Length; i++) names[i] = weapons[i] != null ? weapons[i].name : string.Empty;
                PlayerLoadoutStore.WriteAll(names);
            }

            loadout.ApplySlots(weapons);
        }
    }
}
