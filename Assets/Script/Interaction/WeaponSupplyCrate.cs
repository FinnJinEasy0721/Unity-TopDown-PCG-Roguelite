using System;
using TopDown.Weapon;
using UnityEngine;

namespace TopDown.Interaction
{
    /// <summary>一个掉落候选项：武器 + 权重（权重 0 表示不参与抽取）。</summary>
    [Serializable]
    public sealed class WeaponDropEntry
    {
        public WeaponDefinition weapon;

        [Min(0f)]
        public float weight = 1f;
    }

    /// <summary>
    /// 武器补给箱：进场景时按权重抽定一把武器，长按拾取后消失。
    /// 抽到玩家已拥有的同款武器时折算成备弹；对应分类槽已满则交给
    /// <see cref="PlayerWeaponPickup"/> 弹出替换选择，不会自动占用 5 号槽。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WeaponSupplyCrate : SupplyCrateBase
    {
        [Header("掉落表")]
        [Tooltip("按权重随机；权重为 0 的条目不参与抽取。同一个预制体放在场景里可以各自改权重")]
        [SerializeField] private WeaponDropEntry[] drops = new WeaponDropEntry[0];

        private WeaponDefinition contained;

        protected override bool CanInteract => contained != null;

        protected override string LabelText
        {
            get
            {
                if (Consumed) return "<size=26>武器补给</size>\n<size=34>已取走</size>";
                if (contained == null) return "<size=26>武器补给</size>\n<size=34>空</size>";

                // 具体是哪把枪只在玩家靠近、准备交互时才透露
                return Focused
                    ? $"<size=26>武器补给</size>\n{contained.DisplayName}\n<size=30><color=#B9BDB2>长按 F 拾取</color></size>"
                    : "<size=26>武器补给</size>";
            }
        }

        protected override Color AccentGlowColor() => new Color(0.95f, 0.34f, 0.12f);

        protected override void Start()
        {
            base.Start();
            Roll();
        }

        /// <summary>按权重抽一把武器；整张表为空或权重全 0 时保持不可交互并报警告。</summary>
        private void Roll()
        {
            float total = 0f;
            for (int i = 0; i < drops.Length; i++)
            {
                WeaponDropEntry entry = drops[i];
                if (entry == null || entry.weapon == null || entry.weight <= 0f) continue;
                total += entry.weight;
            }

            if (total <= 0f)
            {
                contained = null;
                RefreshLabel();
                Debug.LogWarning(
                    $"[{nameof(WeaponSupplyCrate)}] {name} 的掉落表为空或权重全为 0，补给箱不可交互。",
                    this);
                return;
            }

            float pick = UnityEngine.Random.value * total;
            WeaponDefinition last = null;

            for (int i = 0; i < drops.Length; i++)
            {
                WeaponDropEntry entry = drops[i];
                if (entry == null || entry.weapon == null || entry.weight <= 0f) continue;

                last = entry.weapon;
                pick -= entry.weight;
                if (pick <= 0f)
                {
                    contained = entry.weapon;
                    break;
                }
            }

            // 浮点误差兜底：pick 刚好落在末尾之外时取最后一个有效条目
            if (contained == null) contained = last;

            RefreshLabel();
        }

        protected override void HandleComplete(GameObject player)
        {
            if (contained == null) return;

            PlayerWeaponPickup pickup = player != null ? player.GetComponentInParent<PlayerWeaponPickup>() : null;
            if (pickup == null)
            {
                Debug.LogWarning(
                    $"[{nameof(WeaponSupplyCrate)}] 玩家身上缺少 {nameof(PlayerWeaponPickup)}，无法拾取补给箱。",
                    this);
                return;
            }

            WeaponDefinition weapon = contained;
            pickup.Acquire(weapon, taken =>
            {
                // 玩家在弹窗里选择「放弃更换」时箱子保留，可以稍后再来拿；
                // 真正取走后箱子留在原地、变成不可交互的空箱
                if (taken) Deplete();
            });
        }
    }
}
