using System;
using TopDown.Player;
using TopDown.View;
using TopDown.Weapon;
using UnityEngine;

namespace TopDown.Online
{
    /// <summary>
    /// 远程玩家表现层：每帧从 OnlinePlayer 读取最新网络状态，
    /// 插值位置并驱动朝向、四肢与武器。只碰表现，不参与任何玩法判定。
    /// </summary>
    public sealed class RemotePlayerView : MonoBehaviour
    {
        private OnlinePlayer owner;
        private PlayerFacingView facing;
        private ProceduralLimbAnimator limbs;
        private PlayerWeaponView weaponView;
        private PlayerHealth health;

        private readonly RemoteLocomotionState locomotion = new RemoteLocomotionState();

        private bool initialized;
        private string currentWeapon = string.Empty;
        private bool currentAiming;

        public void Bind(OnlinePlayer source, PlayerFacingView facingView, ProceduralLimbAnimator limbAnimator, PlayerWeaponView view, PlayerHealth healthRef)
        {
            owner = source;
            facing = facingView;
            limbs = limbAnimator;
            weaponView = view;
            health = healthRef;

            // 远程玩家没有本地物理，动画速度必须来自网络快照
            if (limbs != null) limbs.Bind(locomotion);
        }

        private void Update()
        {
            if (owner == null) return;

            Vector3 targetPosition = owner.NetPosition;

            if (!initialized)
            {
                initialized = true;
                transform.position = targetPosition;
            }

            float blend = 1f - Mathf.Exp(-18f * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, targetPosition, blend);

            locomotion.PlanarVelocity = owner.NetVelocity;

            SetWeapon(owner.NetWeaponName);
            SetAiming(owner.NetAiming);

            if (facing == null) return;

            Vector3 velocity = locomotion.PlanarVelocity;
            Vector3 moveDirection = velocity.sqrMagnitude > 0.01f ? velocity.normalized : Vector3.zero;
            Vector3 aimDirection = Quaternion.Euler(0f, owner.NetAimYaw, 0f) * Vector3.forward;
            facing.SetDirections(moveDirection, aimDirection);
        }

        private void SetWeapon(string name)
        {
            name ??= string.Empty;
            if (string.Equals(currentWeapon, name, StringComparison.Ordinal)) return;

            currentWeapon = name;
            if (weaponView == null) return;

            if (string.IsNullOrEmpty(name))
            {
                weaponView.Holster();
                return;
            }

            WeaponDefinition definition = OnlineWeaponResolver.Resolve(name);
            if (definition != null) weaponView.Equip(definition);
        }

        private void SetAiming(bool value)
        {
            if (currentAiming == value) return;

            currentAiming = value;
            if (weaponView != null && weaponView.IsArmed) weaponView.SetAiming(value);
        }
    }
}
