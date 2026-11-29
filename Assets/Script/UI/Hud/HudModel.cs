using System;
using TopDown.Core;
using TopDown.Player;
using TopDown.Weapon;
using UnityEngine;

namespace TopDown.UI.Hud
{
    /// <summary>
    /// HUD 的唯一数据源：把玩家血量、武器槽、弹药、炮台状态归一成只读属性与粗粒度事件。
    /// 面板只依赖这一层，不直接引用 PlayerWeaponFire / PlayerWeaponLoadout / PlayerController，
    /// 因此换 HUD 外观或换武器系统实现时互不影响。
    /// </summary>
    public sealed class HudModel : IDisposable
    {
        private const float PollInterval = 0.15f;

        private readonly PlayerHealth health;
        private readonly PlayerWeaponLoadout loadout;
        private readonly PlayerWeaponFire fire;
        private readonly PlayerController controller;
        private readonly Transform player;

        private MountedGun nearbyGun;
        private bool dead;
        private bool mounted;
        private float pollTimer;
        private float slotPollTimer;
        private WeaponDefinition[] slotSnapshot;

        /// <summary>血量比例/数值变化（含重生回满）。</summary>
        public event Action HealthChanged;

        /// <summary>弹匣余量或换弹状态变化。</summary>
        public event Action AmmoChanged;

        /// <summary>当前槽位或槽位内容变化。</summary>
        public event Action LoadoutChanged;

        /// <summary>死亡、重生、上/下炮台、附近可交互炮台变化。</summary>
        public event Action StatusChanged;

        /// <summary>受到伤害（带命中点/来源方向），供屏幕反馈使用。</summary>
        public event Action<DamageInfo> Damaged;

        public HudModel(
            PlayerHealth health,
            PlayerWeaponLoadout loadout,
            PlayerWeaponFire fire,
            PlayerController controller)
        {
            this.health = health;
            this.loadout = loadout;
            this.fire = fire;
            this.controller = controller;
            player = health != null ? health.transform : controller != null ? controller.transform : null;

            if (health != null)
            {
                health.HealthChanged += HandleHealthChanged;
                health.Damaged += HandleDamaged;
                health.Died += HandleDied;
                health.Respawned += HandleRespawned;
            }

            if (fire != null)
            {
                fire.AmmoChanged += HandleAmmoChanged;
                fire.WeaponChanged += HandleWeaponChanged;
            }

            if (loadout != null) loadout.SlotChanged += HandleSlotChanged;

            dead = IsDead;
            mounted = IsMounted;

            slotSnapshot = new WeaponDefinition[loadout != null ? loadout.SlotCount : 0];
            for (int i = 0; i < slotSnapshot.Length; i++) slotSnapshot[i] = loadout.GetSlot(i);
        }

        public float HealthNormalized => health != null ? health.Normalized : 1f;
        public float HealthCurrent => health != null ? health.CurrentHealth : 0f;
        public float HealthMax => health != null ? health.MaxHealth : 0f;
        public float TimeUntilRespawn => health != null ? health.TimeUntilRespawn : 0f;
        public float RespawnDelay => health != null ? health.RespawnDelay : 0f;
        public bool IsDead => health != null && health.IsDead;

        public int SlotCount => loadout != null ? loadout.SlotCount : 0;
        public int CurrentSlot => loadout != null ? loadout.CurrentSlot : -1;
        public WeaponDefinition GetSlot(int index) => loadout != null ? loadout.GetSlot(index) : null;

        public bool Armed => fire != null && fire.ActiveWeapon != null;
        public WeaponDefinition ActiveWeapon => fire != null ? fire.ActiveWeapon : null;
        public int AmmoInMagazine => fire != null ? fire.AmmoInMagazine : 0;
        public int MagazineSize => fire != null ? Mathf.Max(1, fire.MagazineSize) : 1;
        public int ReserveAmmo => fire != null ? fire.ReserveAmmo : 0;
        public bool IsOutOfAmmo => fire != null && fire.IsOutOfAmmo;
        public bool IsReloading => fire != null && fire.IsReloading;
        public float ReloadProgress => fire != null ? fire.ReloadProgress : 0f;

        public bool IsMounted => controller != null && controller.IsMounted;
        public MountedGun NearbyMountedGun => nearbyGun;
        public MountedGun ActiveMountedGun => controller != null ? controller.ActiveMountedGun : null;

        public string ActiveWeaponName
        {
            get
            {
                WeaponDefinition weapon = ActiveWeapon;
                if (weapon != null) return weapon.DisplayName;

                MountedGun gun = ActiveMountedGun;
                return gun != null && gun.Definition != null ? gun.Definition.DisplayName : string.Empty;
            }
        }

        /// <summary>每帧推进：检测死亡/上炮台/附近可交互炮台的变化并广播。</summary>
        public void Tick(float deltaTime)
        {
            PollSlots(deltaTime);

            pollTimer -= deltaTime;
            if (pollTimer > 0f) return;
            pollTimer = PollInterval;

            MountedGun nearest = null;
            if (!IsMounted && player != null) nearest = MountedGun.FindNearest(player.position);

            bool statusDirty = false;
            if (!ReferenceEquals(nearest, nearbyGun))
            {
                nearbyGun = nearest;
                statusDirty = true;
            }

            bool deadNow = IsDead;
            if (deadNow != dead)
            {
                dead = deadNow;
                statusDirty = true;
            }

            bool mountedNow = IsMounted;
            if (mountedNow != mounted)
            {
                mounted = mountedNow;
                statusDirty = true;
            }

            if (statusDirty) StatusChanged?.Invoke();
        }

        /// <summary>
        /// 槽位内容可能被非当前槽的 SetSlot 改动（例如拾取武器）而不发事件，
        /// 这里低频比对一次，保证槽位栏不会停在旧数据上。
        /// </summary>
        private void PollSlots(float deltaTime)
        {
            if (loadout == null || slotSnapshot == null || slotSnapshot.Length == 0) return;

            slotPollTimer -= deltaTime;
            if (slotPollTimer > 0f) return;
            slotPollTimer = 0.3f;

            bool changed = false;
            for (int i = 0; i < slotSnapshot.Length && i < loadout.SlotCount; i++)
            {
                WeaponDefinition current = loadout.GetSlot(i);
                if (ReferenceEquals(current, slotSnapshot[i])) continue;

                slotSnapshot[i] = current;
                changed = true;
            }

            if (changed) LoadoutChanged?.Invoke();
        }

        public void Dispose()
        {
            if (health != null)
            {
                health.HealthChanged -= HandleHealthChanged;
                health.Damaged -= HandleDamaged;
                health.Died -= HandleDied;
                health.Respawned -= HandleRespawned;
            }

            if (fire != null)
            {
                fire.AmmoChanged -= HandleAmmoChanged;
                fire.WeaponChanged -= HandleWeaponChanged;
            }

            if (loadout != null) loadout.SlotChanged -= HandleSlotChanged;
        }

        private void HandleHealthChanged(float normalized) => HealthChanged?.Invoke();
        private void HandleDamaged(DamageInfo info) => Damaged?.Invoke(info);
        private void HandleAmmoChanged(int current, int size, int reserveAmmo) => AmmoChanged?.Invoke();
        private void HandleWeaponChanged(WeaponDefinition weapon) => AmmoChanged?.Invoke();
        private void HandleSlotChanged(int slot) => LoadoutChanged?.Invoke();

        private void HandleDied()
        {
            dead = true;
            StatusChanged?.Invoke();
        }

        private void HandleRespawned()
        {
            dead = false;
            StatusChanged?.Invoke();
        }
    }
}
