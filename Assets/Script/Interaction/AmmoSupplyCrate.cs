using TopDown.Audio;
using TopDown.Weapon;
using UnityEngine;

namespace TopDown.Interaction
{
    /// <summary>
    /// 弹药补给箱：长按交互后给「当前手持武器」补备弹，
    /// 补充量 = 该武器弹匣容量 × magazineMultiplier（默认 3 倍）。
    /// 每次使用后进入冷却（默认 25 秒），可用次数（默认 3 次）耗尽后留在原地、不可再交互。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AmmoSupplyCrate : SupplyCrateBase
    {
        [Header("弹药")]
        [Tooltip("可以使用多少次；用完箱子留在原地并变为不可交互")]
        [SerializeField, Min(1)] private int charges = 3;
        [Tooltip("每次使用后的冷却时间（秒）")]
        [SerializeField, Min(0f)] private float cooldownSeconds = 25f;
        [Tooltip("每次补充的备弹 = 当前武器弹匣容量 × 该倍数")]
        [SerializeField, Min(0.1f)] private float magazineMultiplier = 3f;

        private PlayerWeaponFire weaponFire;
        private float cooldownRemaining;
        private int lastShownSeconds = -1;

        protected override bool CanInteract
        {
            get
            {
                if (charges <= 0 || cooldownRemaining > 0f) return false;

                // 空手时不能补弹：避免白耗一次次数
                PlayerWeaponFire fire = ResolveFire();
                return fire != null && fire.ActiveWeapon != null;
            }
        }

        protected override string LabelText
        {
            get
            {
                if (Consumed) return "<size=26>弹药补给</size>\n<size=34>已用完</size>";

                if (cooldownRemaining > 0f)
                {
                    return $"<size=26>弹药补给</size>\n<size=46>剩余 ×{charges}</size>\n" +
                           $"<size=32><color=#B9BDB2>冷却 {Mathf.CeilToInt(cooldownRemaining)}s</color></size>";
                }

                string head = $"<size=26>弹药补给</size>\n<size=46>剩余 ×{charges}</size>";
                if (!Focused) return head;

                PlayerWeaponFire fire = ResolveFire();
                if (fire == null || fire.ActiveWeapon == null)
                {
                    return head + "\n<size=28><color=#B9BDB2>请先手持武器</color></size>";
                }

                int amount = ResolveAmount(fire);
                return head + $"\n<size=28><color=#B9BDB2>长按 F 补充 {amount} 发</color></size>";
            }
        }

        protected override Color AccentGlowColor() => new Color(0.95f, 0.76f, 0.22f);

        protected override void Update()
        {
            base.Update();

            if (cooldownRemaining <= 0f) return;

            cooldownRemaining = Mathf.Max(0f, cooldownRemaining - Time.deltaTime);

            int seconds = Mathf.CeilToInt(cooldownRemaining);
            if (seconds == lastShownSeconds) return;

            lastShownSeconds = seconds;
            RefreshLabel();
        }

        protected override void HandleComplete(GameObject player)
        {
            if (charges <= 0 || cooldownRemaining > 0f) return;

            PlayerWeaponFire fire = player != null ? player.GetComponentInParent<PlayerWeaponFire>() : ResolveFire();
            WeaponDefinition weapon = fire != null ? fire.ActiveWeapon : null;
            if (weapon == null) return;

            fire.AddReserveAmmo(weapon, ResolveAmount(fire));

            PlayerInteractionAudio audio = player != null
                ? player.GetComponentInParent<PlayerInteractionAudio>()
                : null;
            if (audio != null) audio.PlayPickup();

            charges--;

            if (charges <= 0)
            {
                Deplete();
                return;
            }

            cooldownRemaining = Mathf.Max(0f, cooldownSeconds);
            lastShownSeconds = Mathf.CeilToInt(cooldownRemaining);
            SetHoldProgress(0f);
            RefreshLabel();
        }

        private int ResolveAmount(PlayerWeaponFire fire)
        {
            if (fire == null) return 0;
            return Mathf.Max(1, Mathf.RoundToInt(fire.MagazineSize * magazineMultiplier));
        }

        private PlayerWeaponFire ResolveFire()
        {
            if (weaponFire == null) weaponFire = FindObjectOfType<PlayerWeaponFire>();
            return weaponFire;
        }
    }
}
