using Mirror;
using TopDown.Controls;
using TopDown.Gameplay;
using TopDown.Interaction;
using TopDown.Player;
using TopDown.View;
using TopDown.Weapon;
using UnityEngine;

namespace TopDown.Online
{
    /// <summary>
    /// 玩家对象的网络身份。
    ///
    /// Mirror 的 [SyncVar] 只能由服务器写，客户端即使拥有 authority 直接改也不会同步出去，
    /// 所以本地玩家用 [Command] 每 0.05 秒上报一次状态，服务器写进 SyncVar 再广播给所有人。
    /// 远程玩家只消费这些值，由 RemotePlayerView 驱动模型表现。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OnlinePlayer : NetworkBehaviour
    {
        [Header("引用（留空自动查找）")]
        [SerializeField] private PlayerController controller;
        [SerializeField] private PlayerHealth health;
        [SerializeField] private PlayerMotor motor;
        [SerializeField] private PlayerWeaponView weaponView;
        [SerializeField] private PlayerWeaponFire weaponFire;
        [SerializeField] private PlayerFacingView facingView;
        [SerializeField] private ProceduralLimbAnimator limbAnimator;

        [Header("同步频率")]
        [SerializeField, Min(0.01f)] private float sendInterval = 0.05f;

        [SyncVar] private Vector3 netPosition;
        [SyncVar] private float netBodyYaw;
        [SyncVar] private float netAimYaw;
        [SyncVar] private Vector3 netVelocity;
        [SyncVar] private string netWeapon = string.Empty;
        [SyncVar] private bool netAiming;
        [SyncVar] private string netNickname = string.Empty;
        [SyncVar] private float netHealth = 1f;
        [SyncVar] private bool netDowned;

        private float sendTimer;
        private bool requestSent;
        private RemotePlayerView remoteView;

        public string Nickname => string.IsNullOrEmpty(netNickname) ? "玩家" : netNickname;
        public bool IsDowned => netDowned;
        public float HealthNormalized => netHealth;

        public Vector3 NetPosition => netPosition;
        public float NetBodyYaw => netBodyYaw;
        public float NetAimYaw => netAimYaw;
        public Vector3 NetVelocity => netVelocity;
        public string NetWeaponName => netWeapon;
        public bool NetAiming => netAiming;

        private void Awake()
        {
            if (controller == null) controller = GetComponent<PlayerController>();
            if (health == null) health = GetComponent<PlayerHealth>();
            if (motor == null) motor = GetComponent<PlayerMotor>();
            if (weaponView == null) weaponView = GetComponent<PlayerWeaponView>();
            if (weaponFire == null) weaponFire = GetComponent<PlayerWeaponFire>();
            if (facingView == null) facingView = GetComponent<PlayerFacingView>();
            if (limbAnimator == null) limbAnimator = GetComponent<ProceduralLimbAnimator>();
        }

        public override void OnStartClient()
        {
            Debug.Log($"[OnlinePlayer] OnStartClient netId={netId} local={isLocalPlayer} owned={isOwned} server={isServer} client={isClient}");

            if (isLocalPlayer) SetupLocal();
            else SetupRemote();
        }

        public override void OnStartLocalPlayer()
        {
            OnlineGameBootstrap.BindCameraToLocalPlayer();
        }

        private void SetupLocal()
        {
            // 丧尸等系统只认 PlayerTarget，本地玩家必须占住这个位置
            TopDown.Core.PlayerTarget.Register(transform);
            if (facingView != null) facingView.BodyFollowsAim = false;

            // 救援交互只在本地玩家身上跑（长按 F 拉起倒地的队友）
            if (GetComponent<OnlineReviveInteractor>() == null) gameObject.AddComponent<OnlineReviveInteractor>();

            // 联机 HUD（右侧队友列表 + 事件提示）
            if (GetComponent<TopDown.Online.UI.OnlineHud>() == null) gameObject.AddComponent<TopDown.Online.UI.OnlineHud>();
        }

        private void SetupRemote()
        {
            // 远程玩家只保留表现：输入、控制、开火、交互、HUD 全部关掉
            if (controller != null) controller.enabled = false;
            if (weaponFire != null) weaponFire.enabled = false;
            if (motor != null) motor.enabled = false;

            // 远程玩家的 PlayerController 在 Awake 里注册过 PlayerTarget，必须让回给本地玩家，
            // 否则丧尸会追着别人的分身打
            if (TopDown.Core.PlayerTarget.Current == transform)
            {
                TopDown.Core.PlayerTarget.Unregister(transform);

                OnlinePlayer[] all = FindObjectsOfType<OnlinePlayer>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] != null && all[i].isLocalPlayer)
                    {
                        TopDown.Core.PlayerTarget.Register(all[i].transform);
                        break;
                    }
                }
            }

            DisableIfPresent<PlayerInputReader>();
            DisableIfPresent<PlayerInteractor>();
            DisableIfPresent<AirstrikeController>();
            DisableIfPresent<PlayerDeathSequence>();
            DisableIfPresent<OcclusionIndicator>();
            DisableIfPresent<TopDown.UI.Radial.RadialMenuRoot>();

            // HUD 组件会持续访问自建的 Canvas 元素，远程玩家直接销毁它们（OnDestroy 里会 Dispose HudModel）
            DestroyIfPresent<TopDown.UI.Hud.HudRoot>();
            DestroyIfPresent<CrosshairHud>();
            DestroyIfPresent<ScopeVignetteHud>();

            // 客户端上的远程玩家不需要本地 PlayerHealth（会带来丧尸攻击与 HUD 噪音）；
            // 服务器端必须保留它，伤害结算与血量同步都写在它上面。
            if (health != null && !isServer)
            {
                health.enabled = false;
                Destroy(health);
                health = null;
            }

            Rigidbody body = GetComponent<Rigidbody>();
            if (body != null)
            {
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
            }

            remoteView = gameObject.AddComponent<RemotePlayerView>();
            remoteView.Bind(this, facingView, limbAnimator, weaponView, null);

            // 头顶名字与血条
            var nameplate = gameObject.GetComponent<TopDown.Online.UI.OnlineNameplate>();
            if (nameplate == null) nameplate = gameObject.AddComponent<TopDown.Online.UI.OnlineNameplate>();
            nameplate.Bind(this);
        }

        private void DisableIfPresent<T>() where T : MonoBehaviour
        {
            T component = GetComponent<T>();
            if (component != null) component.enabled = false;
        }

        private void DestroyIfPresent<T>() where T : MonoBehaviour
        {
            T component = GetComponent<T>();
            if (component != null) Destroy(component);
        }

        private void Update()
        {
            // 服务器端统一维护血量/倒地状态，SyncVar 变化时自动广播
            if (isServer && health != null)
            {
                netHealth = health.Normalized;
                netDowned = health.IsDowned;
            }

            // isLocalPlayer 才是 Mirror 对「自己控制的 player」的权威标记；
            // isOwned 在部分连接配置下不会被置位，用它会导致状态永远不上报。
            if (!isLocalPlayer) return;

            // 客机的血量由房主结算后同步回来，本地只做表现（HUD 掉血、受伤反馈）
            if (!isServer && health != null) health.SetHealthFromNetwork(netHealth);

            // 昵称/首帧状态要等连接完全就绪，第一帧发不出去就下一帧补
            if (!requestSent)
            {
                requestSent = true;
                Debug.Log($"[OnlinePlayer] sending first state local={isLocalPlayer} owned={isOwned} ready={NetworkClient.ready} connected={NetworkClient.isConnected}");
                CmdSetNickname(OnlineProfile.Nickname);
            }

            sendTimer -= Time.deltaTime;
            if (sendTimer > 0f) return;
            sendTimer = sendInterval;

            float bodyYaw;
            float aimYaw;

            if (facingView != null)
            {
                bodyYaw = facingView.BodyYaw;
                Vector3 aim = facingView.AimDirection;
                aimYaw = Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
            }
            else
            {
                bodyYaw = transform.eulerAngles.y;
                aimYaw = bodyYaw;
            }

            Vector3 velocity = motor != null && motor.enabled ? motor.PlanarVelocity : Vector3.zero;
            string weapon = weaponView != null && weaponView.Definition != null
                ? OnlineWeaponResolver.NameOf(weaponView.Definition)
                : string.Empty;
            bool aiming = weaponView != null && weaponView.IsAiming;

            CmdSyncState(transform.position, bodyYaw, aimYaw, velocity, weapon, aiming);
        }

        [Command]
        private void CmdSetNickname(string value)
        {
            netNickname = OnlineProfile.Sanitize(value);
        }

        [Command]
        private void CmdSyncState(Vector3 position, float bodyYaw, float aimYaw, Vector3 velocity, string weapon, bool aiming)
        {
            netPosition = position;
            netBodyYaw = bodyYaw;
            netAimYaw = aimYaw;
            netVelocity = velocity;
            netWeapon = weapon ?? string.Empty;
            netAiming = aiming;

            if (health != null) netHealth = health.Normalized;
            else if (connectionToClient != null) netHealth = Mathf.Clamp01(netHealth);
        }

        /// <summary>服务器改血量/倒地时同步给远程表现（阶段 6 救援会用到）。</summary>
        [Server]
        public void ServerSetVitals(float normalized, bool downed)
        {
            netHealth = Mathf.Clamp01(normalized);
            netDowned = downed;
        }

        /// <summary>服务器传送（复活、出生点修正）。</summary>
        [Server]
        public void ServerTeleport(Vector3 position)
        {
            netPosition = position;
            RpcTeleport(position);
        }

        [ClientRpc]
        private void RpcTeleport(Vector3 position)
        {
            transform.position = position;
        }
    }
}
