using System;
using System.Collections.Generic;
using Mirror;
using TopDown.Core;
using TopDown.Online;
using TopDown.Zombie;
using UnityEngine;

namespace TopDown.Gameplay
{
    /// <summary>
    /// 丧尸对象池：按预制体分桶复用实例，避免一波一波 Instantiate 造成的卡顿与 GC。
    /// 同屏存活（未死亡）的丧尸数量有硬上限，超出的刷怪请求由刷怪器排队等待。
    /// 死亡后的尸体仍会按 <see cref="ZombieActor"/> 的停留时间留在场上，但不再占用存活名额；
    /// 停留结束后回收，复位成可以重新站起来的状态。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ZombiePool : MonoBehaviour
    {
        [Header("配置")]
        [Tooltip("可用的丧尸预制体（随机挑选）")]
        [SerializeField] private ZombieActor[] prefabs = Array.Empty<ZombieActor>();
        [Tooltip("每种预制体在开局预先生成多少个休眠实例")]
        [SerializeField, Min(0)] private int prewarmPerPrefab = 6;
        [Tooltip("同屏同时存活的丧尸上限（不含尸体）")]
        [SerializeField, Min(1)] private int maxAlive = 30;

        private readonly List<ZombieActor> active = new List<ZombieActor>();
        private readonly List<ZombieActor> corpses = new List<ZombieActor>();
        private readonly List<ZombieActor> idle = new List<ZombieActor>();
        private readonly Dictionary<ZombieActor, ZombieActor> sourceOf = new Dictionary<ZombieActor, ZombieActor>();

        private Transform container;
        private bool ready;

        /// <summary>任意一具池内丧尸死亡（只回调一次）。</summary>
        public event Action<ZombieActor> ZombieDied;

        /// <summary>当前存活数量（不含正在倒地的尸体）。</summary>
        public int AliveCount => active.Count;

        /// <summary>同屏存活上限。</summary>
        public int MaxAlive => maxAlive;

        /// <summary>还有空位可以继续刷怪。</summary>
        public bool HasCapacity => active.Count < maxAlive;

        /// <summary>当前存活的丧尸（只读，供导演做清波判定）。</summary>
        public IReadOnlyList<ZombieActor> Active => active;

        /// <summary>可用的预制体列表。</summary>
        public ZombieActor[] Prefabs => prefabs;

        /// <summary>
        /// 联机时房主不再池化：网络对象有 netId 生命周期，复用会错乱，
        /// 改为直接 Instantiate + NetworkServer.Spawn，死亡后由 Mirror 销毁。
        /// </summary>
        private static bool NetworkMode => OnlineSession.IsMatchActive && OnlineSession.IsHost;

        /// <summary>
        /// 预制体定义里的基础奔跑概率（取第一个有效预制体）。
        /// 无尽模式的成长曲线以它为起点，逃离/自由模式直接沿用单具丧尸的定义。
        /// </summary>
        public float BaseRunChance
        {
            get
            {
                if (prefabs == null) return 0f;

                for (int i = 0; i < prefabs.Length; i++)
                {
                    ZombieActor prefab = prefabs[i];
                    if (prefab != null && prefab.Definition != null) return prefab.Definition.RunChance;
                }

                return 0f;
            }
        }

        /// <summary>用代码替换预制体列表（场景接线或测试用）。</summary>
        public void Configure(ZombieActor[] prefabList, int prewarm, int aliveLimit)
        {
            prefabs = prefabList ?? Array.Empty<ZombieActor>();
            prewarmPerPrefab = Mathf.Max(0, prewarm);
            maxAlive = Mathf.Max(1, aliveLimit);
        }

        private void Awake()
        {
            var containerObject = new GameObject("ZombieInstances");
            containerObject.transform.SetParent(transform, false);
            container = containerObject.transform;

            // 自由模式不需要刷怪：跳过预热，省掉二三十具蒙皮模型的加载开销
            // 联机模式也不预热：网络对象按需生成
            if (!NetworkMode && GameModeSelection.IsDirected(GameModeSelection.Current)) Prewarm();
            ready = true;
        }

        private void Prewarm()
        {
            if (prefabs == null) return;

            for (int i = 0; i < prefabs.Length; i++)
            {
                ZombieActor prefab = prefabs[i];
                if (prefab == null) continue;

                for (int n = 0; n < prewarmPerPrefab; n++)
                {
                    idle.Add(CreateInstance(prefab));
                }
            }
        }

        /// <summary>随机选一种预制体刷一具；没有空位或没配置预制体时返回 null。</summary>
        public ZombieActor SpawnRandom(
            Vector3 position,
            float yaw,
            float healthMultiplier,
            float speedMultiplier,
            float runChance = -1f)
        {
            if (!HasCapacity) return null;

            ZombieActor prefab = PickPrefab();
            if (prefab == null) return null;

            return Spawn(prefab, position, yaw, healthMultiplier, speedMultiplier, runChance);
        }

        /// <summary>用指定预制体刷一具；没有空位时返回 null。</summary>
        public ZombieActor Spawn(
            ZombieActor prefab,
            Vector3 position,
            float yaw,
            float healthMultiplier,
            float speedMultiplier,
            float runChance = -1f)
        {
            if (prefab == null || !HasCapacity) return null;

            if (NetworkMode)
            {
                ZombieActor spawned = Instantiate(prefab, container);
                spawned.name = prefab.name + "_Net";
                spawned.ResetForSpawn(position, yaw, healthMultiplier, speedMultiplier, runChance);
                spawned.Died += HandleDied;

                NetworkServer.Spawn(spawned.gameObject);
                active.Add(spawned);
                return spawned;
            }

            ZombieActor actor = TakeIdle(prefab);
            if (actor == null) actor = CreateInstance(prefab);

            actor.transform.SetParent(container, false);
            actor.gameObject.SetActive(true);
            actor.ResetForSpawn(position, yaw, healthMultiplier, speedMultiplier, runChance);

            active.Add(actor);
            return actor;
        }

        /// <summary>由 <see cref="ZombieActor"/> 在尸体停留时间结束后调用。</summary>
        public void Release(ZombieActor actor)
        {
            if (actor == null) return;
            if (NetworkMode) return; // 网络对象由 Mirror 的销毁流程回收

            bool tracked = corpses.Remove(actor) | active.Remove(actor);
            if (!tracked) return;

            actor.gameObject.SetActive(false);
            idle.Add(actor);
        }

        /// <summary>
        /// 立即收起所有丧尸（存活 + 尸体），用于模式切换或重开前的清场。
        /// 已激活的实例会被隐藏并进入休眠列表，之后的刷怪会复用它们。
        /// </summary>
        public void RecycleAll()
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                ZombieActor actor = active[i];
                if (actor == null) continue;

                actor.gameObject.SetActive(false);
                idle.Add(actor);
            }
            active.Clear();

            for (int i = corpses.Count - 1; i >= 0; i--)
            {
                ZombieActor actor = corpses[i];
                if (actor == null) continue;

                actor.gameObject.SetActive(false);
                idle.Add(actor);
            }
            corpses.Clear();
        }

        private ZombieActor PickPrefab()
        {
            if (prefabs == null || prefabs.Length == 0) return null;

            int start = UnityEngine.Random.Range(0, prefabs.Length);
            for (int i = 0; i < prefabs.Length; i++)
            {
                ZombieActor candidate = prefabs[(start + i) % prefabs.Length];
                if (candidate != null) return candidate;
            }

            return null;
        }

        private ZombieActor TakeIdle(ZombieActor prefab)
        {
            for (int i = idle.Count - 1; i >= 0; i--)
            {
                ZombieActor candidate = idle[i];
                if (candidate == null)
                {
                    idle.RemoveAt(i);
                    continue;
                }

                if (sourceOf.TryGetValue(candidate, out ZombieActor source) && source == prefab)
                {
                    idle.RemoveAt(i);
                    return candidate;
                }
            }

            return null;
        }

        private ZombieActor CreateInstance(ZombieActor prefab)
        {
            ZombieActor instance = Instantiate(prefab, container);
            instance.name = prefab.name + "_Pooled";
            instance.AttachPool(this);
            instance.Died += HandleDied;

            sourceOf[instance] = prefab;
            instance.gameObject.SetActive(false);
            return instance;
        }

        private void HandleDied(ZombieActor actor)
        {
            if (actor == null) return;

            // 尸体不再占用存活名额，但还要留在场上播倒地动画
            if (active.Remove(actor)) corpses.Add(actor);
            ZombieDied?.Invoke(actor);
        }

        /// <summary>池被销毁（切场景）时不需要额外处理：实例会随父节点一起销毁。</summary>
        public bool IsReady => ready;
    }
}
