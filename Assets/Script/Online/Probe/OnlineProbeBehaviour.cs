using Mirror;
using UnityEngine;

namespace TopDown.Online.Probe
{
    /// <summary>
    /// 阶段 0 的最小联机探针：只用来验证 Weaver 生成的 SyncVar 序列化真的在两端生效。
    /// 验收通过后可以删除整个 Probe 目录。
    /// </summary>
    public sealed class OnlineProbeBehaviour : NetworkBehaviour
    {
        [SyncVar] public int ServerValue;
        [SyncVar] public string ServerLabel = string.Empty;

        private float lastClientLog;

        public override void OnStartServer()
        {
            ServerLabel = "weaver-ok";
            Debug.Log("[PROBE] OnStartServer");
        }

        public override void OnStartClient()
        {
            Debug.Log($"[PROBE] OnStartClient value={ServerValue} label={ServerLabel}");
        }

        private void Update()
        {
            if (NetworkServer.active)
            {
                ServerValue = Mathf.FloorToInt(Time.time * 7f);
                return;
            }

            if (!NetworkClient.active) return;
            if (Time.time - lastClientLog < 1f) return;

            lastClientLog = Time.time;
            Debug.Log($"[PROBE] client tick value={ServerValue} label={ServerLabel}");
        }
    }
}
