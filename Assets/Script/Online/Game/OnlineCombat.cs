using Mirror;
using TopDown.Core;
using TopDown.Player;
using UnityEngine;

namespace TopDown.Online
{
    /// <summary>客户端上报一次命中，由房主结算。</summary>
    public struct CombatMessage : NetworkMessage
    {
        public uint targetNetId;
        public float damage;
        public Vector3 point;
        public Vector3 direction;
        public int kind;
    }

    /// <summary>
    /// 联机伤害结算：房主权威。
    /// 客户端只上报「打了谁、多少伤害、命中点」，真正扣血在房主机器上执行，
    /// 队伤开关与倍率也在房主这里统一裁剪。
    /// </summary>
    public static class OnlineCombat
    {
        /// <summary>单发伤害上限，防止异常值把目标秒掉。</summary>
        private const float MaxSingleHit = 500f;

        public static void RegisterHandlers()
        {
            NetworkServer.RegisterHandler<CombatMessage>(OnServerCombat, false);
        }

        /// <summary>客户端调用：把这次命中转给房主。</summary>
        public static void ReportHit(uint targetNetId, in DamageInfo info)
        {
            if (!NetworkClient.isConnected) return;

            NetworkClient.Send(new CombatMessage
            {
                targetNetId = targetNetId,
                damage = info.Amount,
                point = info.Point,
                direction = info.Direction,
                kind = (int)info.Kind,
            });
        }

        private static void OnServerCombat(NetworkConnectionToClient connection, CombatMessage message)
        {
            if (!OnlineSession.IsMatchActive || !OnlineSession.IsHost) return;
            if (message.targetNetId == 0) return;

            if (!NetworkServer.spawned.TryGetValue(message.targetNetId, out NetworkIdentity identity)) return;
            if (identity == null) return;

            IDamageable damageable = identity.GetComponent<IDamageable>();
            if (damageable == null) damageable = identity.GetComponentInChildren<IDamageable>();
            if (damageable == null || damageable.IsDead) return;

            float amount = message.damage;
            if (amount <= 0f || amount > MaxSingleHit) return;

            // 队伤：打到自己人时按房主设置的开关与倍率裁剪
            PlayerHealth victim = identity.GetComponent<PlayerHealth>();
            if (victim != null)
            {
                LobbySettings settings = OnlineSession.Settings;
                if (!settings.friendlyFire) return;

                amount *= Mathf.Clamp(settings.friendlyFireMultiplier, 0f, 4f);
                if (amount <= 0f) return;
            }

            var info = new DamageInfo(
                amount,
                message.point,
                message.direction,
                message.point,
                null,
                (DamageKind)message.kind);

            damageable.ApplyDamage(in info);
        }
    }

    /// <summary>
    /// 伤害入口的分流点：联机客机把伤害上报给房主，其余情况直接本地结算。
    /// </summary>
    public static class OnlineDamageRouter
    {
        public static void ApplyDamage(IDamageable target, in DamageInfo info)
        {
            if (target == null) return;

            if (!OnlineSession.IsMatchActive || OnlineSession.IsHost)
            {
                target.ApplyDamage(in info);
                return;
            }

            var behaviour = target as MonoBehaviour;
            NetworkIdentity identity = behaviour != null ? behaviour.GetComponentInParent<NetworkIdentity>() : null;

            if (identity == null || identity.netId == 0)
            {
                target.ApplyDamage(in info);
                return;
            }

            OnlineCombat.ReportHit(identity.netId, in info);
        }
    }
}
