using Mirror;
using TopDown.Zombie;
using UnityEngine;

namespace TopDown.Online
{
    /// <summary>
    /// 丧尸对象的网络身份：房主跑 AI 并每 0.1 秒广播状态，
    /// 客机把手机上的丧尸改为"远程模拟"，完全由快照驱动位置、动画、血量与断肢。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OnlineZombie : NetworkBehaviour
    {
        [SerializeField] private ZombieActor actor;
        [SerializeField] private ZombieDismemberment dismemberment;

        [Header("同步频率")]
        [SerializeField, Min(0.02f)] private float sendInterval = 0.1f;

        [SyncVar] private Vector3 netPos;
        [SyncVar] private float netYaw;
        [SyncVar] private float netSpeed;
        [SyncVar] private float netAttack;
        [SyncVar] private float netHealth = 1f;
        [SyncVar] private bool netDead;
        [SyncVar] private int netSevered;

        private float sendTimer;
        private bool remote;

        private void Awake()
        {
            if (actor == null) actor = GetComponent<ZombieActor>();
            if (dismemberment == null) dismemberment = GetComponent<ZombieDismemberment>();
        }

        public override void OnStartClient()
        {
            if (isServer) return;

            remote = true;
            Debug.Log($"[OnlineZombie] remote start netId={netId}");

            // 客机不自己掷骰断肢，只重放房主的结果
            if (dismemberment != null) dismemberment.enabled = false;
            if (actor != null) actor.EnableRemoteSimulation();
        }

        private void Update()
        {
            if (!isServer)
            {
                if (remote && actor != null)
                {
                    actor.ApplyRemoteSnapshot(netPos, netYaw, netSpeed, netAttack, netHealth, netDead, netSevered);
                }

                return;
            }

            sendTimer -= Time.deltaTime;
            if (sendTimer > 0f) return;
            sendTimer = sendInterval;

            if (actor == null) return;

            netPos = actor.transform.position;
            netYaw = actor.VisualYaw;
            netSpeed = actor.CurrentSpeed;
            netAttack = actor.AttackProgress;
            netHealth = actor.HealthNormalized;
            netDead = actor.IsDead;
            netSevered = dismemberment != null ? dismemberment.SeveredMask : 0;
        }
    }
}
