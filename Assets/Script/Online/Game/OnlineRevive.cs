using Mirror;
using TopDown.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TopDown.Online
{
    /// <summary>客户端请求救援某个倒地的队友。</summary>
    public struct ReviveMessage : NetworkMessage
    {
        public uint targetNetId;
    }

    /// <summary>
    /// 救援的网络部分：客户端发起请求，房主校验距离后执行复活。
    /// </summary>
    public static class OnlineReviveNetwork
    {
        public const float ReviveRange = 2.5f;

        public static void RegisterHandlers()
        {
            NetworkServer.RegisterHandler<ReviveMessage>(OnServerRevive, false);
        }

        public static void Request(uint targetNetId)
        {
            if (!NetworkClient.isConnected) return;
            NetworkClient.Send(new ReviveMessage { targetNetId = targetNetId });
        }

        private static void OnServerRevive(NetworkConnectionToClient connection, ReviveMessage message)
        {
            if (!OnlineSession.IsMatchActive || !OnlineSession.IsHost) return;
            if (message.targetNetId == 0) return;

            if (!NetworkServer.spawned.TryGetValue(message.targetNetId, out NetworkIdentity target)) return;
            if (target == null) return;

            PlayerHealth health = target.GetComponent<PlayerHealth>();
            if (health == null || !health.IsDowned) return;

            NetworkIdentity rescuer = connection != null ? connection.identity : null;
            if (rescuer == null) return;

            if ((rescuer.transform.position - target.transform.position).sqrMagnitude > ReviveRange * ReviveRange) return;

            health.ReviveFromDowned();
        }
    }

    /// <summary>
    /// 挂在本地玩家身上：靠近倒地的队友时按住 F 积攒救援进度，
    /// 进度满了就发一次救援请求（真正的复活由房主执行）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OnlineReviveInteractor : MonoBehaviour
    {
        [SerializeField, Min(0.5f)] private float range = OnlineReviveNetwork.ReviveRange;

        private float holdTimer;
        private PlayerHealth target;

        /// <summary>当前锁定的倒地队友（HUD 可以用来显示进度）。</summary>
        public PlayerHealth Target => target;

        /// <summary>救援进度 0~1。</summary>
        public float Progress
        {
            get
            {
                float duration = Mathf.Max(0.5f, OnlineSession.Settings.reviveSeconds);
                return Mathf.Clamp01(holdTimer / duration);
            }
        }

        private void Update()
        {
            if (!OnlineSession.IsMatchActive)
            {
                holdTimer = 0f;
                target = null;
                return;
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;

            target = FindDownedAlly();

            if (target == null || !keyboard.fKey.isPressed)
            {
                holdTimer = 0f;
                return;
            }

            holdTimer += Time.deltaTime;

            float duration = Mathf.Max(0.5f, OnlineSession.Settings.reviveSeconds);
            if (holdTimer < duration) return;

            holdTimer = 0f;

            NetworkIdentity identity = target.GetComponent<NetworkIdentity>();
            if (identity != null) OnlineReviveNetwork.Request(identity.netId);
        }

        private PlayerHealth FindDownedAlly()
        {
            float bestDistance = range * range;
            PlayerHealth found = null;

            OnlinePlayer[] players = FindObjectsOfType<OnlinePlayer>(true);
            for (int i = 0; i < players.Length; i++)
            {
                OnlinePlayer player = players[i];
                if (player == null) continue;
                if (player.transform == transform) continue;
                if (!player.isLocalPlayer && player.transform == transform) continue;

                PlayerHealth health = player.GetComponent<PlayerHealth>();
                if (health == null || !health.IsDowned) continue;

                float distance = (player.transform.position - transform.position).sqrMagnitude;
                if (distance >= bestDistance) continue;

                bestDistance = distance;
                found = health;
            }

            return found;
        }
    }
}
