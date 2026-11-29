using TopDown.Zombie;
using UnityEngine;

namespace TopDown.Gameplay
{
    /// <summary>
    /// 刷怪位置解算：以玩家为中心、在一条看不见的环带上找一块「能站人的空地」。
    /// 环带比正交相机可见范围更大，所以丧尸不会在画面里凭空出现，而是从视野外走进来。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ZombieWaveSpawner : MonoBehaviour
    {
        [Header("引用")]
        [Tooltip("对象池；留空则在 Awake 时从本物体查找")]
        [SerializeField] private ZombiePool pool;

        [Header("环带")]
        [Tooltip("距离玩家最近多少米")]
        [SerializeField, Min(1f)] private float minDistance = 18f;
        [Tooltip("距离玩家最远多少米")]
        [SerializeField, Min(1f)] private float maxDistance = 26f;
        [Tooltip("每次找点最多尝试几次")]
        [SerializeField, Min(1)] private int attempts = 16;
        [Tooltip("落点与出生位置的高度差上限（超过说明落到了屋顶/载具上）")]
        [SerializeField, Min(0.5f)] private float maxHeightOffset = 1.6f;
        [Tooltip("出生点净空检测的胶囊半径")]
        [SerializeField, Min(0.1f)] private float clearanceRadius = 0.42f;
        [Tooltip("出生点净空检测的胶囊高度")]
        [SerializeField, Min(0.5f)] private float clearanceHeight = 1.7f;

        private static readonly RaycastHit[] GroundHits = new RaycastHit[8];

        public ZombiePool Pool => pool;
        public int AliveCount => pool != null ? pool.AliveCount : 0;
        public int MaxAlive => pool != null ? pool.MaxAlive : 0;
        public bool HasCapacity => pool != null && pool.HasCapacity;

        private void Awake()
        {
            if (pool == null) pool = GetComponent<ZombiePool>();
        }

        /// <summary>在玩家周围的环带上刷一具丧尸；没有空位或找不到落点时返回 false。</summary>
        /// <param name="runChance">本具丧尸的奔跑概率；小于 0 表示沿用 Definition 的值。</param>
        public bool TrySpawn(
            Vector3 around,
            float healthMultiplier,
            float speedMultiplier,
            float runChance = -1f)
        {
            if (pool == null || !pool.HasCapacity) return false;
            if (!TryFindSpawnPoint(around, out Vector3 point)) return false;

            float yaw = Random.Range(0f, 360f);
            return pool.SpawnRandom(point, yaw, healthMultiplier, speedMultiplier, runChance) != null;
        }

        /// <summary>把场上所有池内丧尸立刻收起（模式切换/清场）。</summary>
        public void RecycleAll()
        {
            if (pool != null) pool.RecycleAll();
        }

        /// <summary>环带取样：先落地面、再验净空，两个条件都满足才算可用。</summary>
        public bool TryFindSpawnPoint(Vector3 center, out Vector3 point)
        {
            for (int i = 0; i < attempts; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float distance = Random.Range(minDistance, maxDistance);
                Vector3 candidate = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;

                if (!TryResolveGround(candidate, center, out Vector3 ground)) continue;
                if (!HasClearance(ground)) continue;

                point = ground;
                return true;
            }

            point = default;
            return false;
        }

        private bool TryResolveGround(Vector3 candidate, Vector3 center, out Vector3 ground)
        {
            ground = default;

            int count = Physics.RaycastNonAlloc(
                candidate + Vector3.up * 6f,
                Vector3.down,
                GroundHits,
                24f,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            float bestY = float.MinValue;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = GroundHits[i];
                if (hit.collider == null) continue;
                if (hit.normal.y < 0.7f) continue;
                if (Mathf.Abs(hit.point.y - center.y) > maxHeightOffset) continue;
                if (hit.point.y <= bestY) continue;

                bestY = hit.point.y;
                ground = hit.point;
                found = true;
            }

            return found;
        }

        private bool HasClearance(Vector3 ground)
        {
            Vector3 bottom = ground + Vector3.up * (clearanceRadius + 0.05f);
            Vector3 top = ground + Vector3.up * clearanceHeight;

            return !Physics.CheckCapsule(
                bottom,
                top,
                clearanceRadius,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
        }
    }
}
