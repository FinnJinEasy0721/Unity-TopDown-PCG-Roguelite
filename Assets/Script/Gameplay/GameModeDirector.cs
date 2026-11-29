using System.Collections;
using TopDown.Core;
using TopDown.Player;
using TopDown.UI;
using TopDown.View;
using TopDown.Zombie;
using UnityEngine;

namespace TopDown.Gameplay
{
    /// <summary>
    /// 局内模式导演：读取主菜单选择的模式，接管逃离/无尽两种玩法。
    /// 自由模式（含从编辑器直接启动、且没选过模式）时整个组件静默关闭，场景保持原样。
    ///
    /// 职责：
    /// 1) 开场运镜结束后才开始刷怪；
    /// 2) 清掉场景里预置的丧尸，改用对象池按波次刷；
    /// 3) 记录击杀 / 波次 / 存活时长 / 峰值同屏，交给结算界面；
    /// 4) 玩家死亡即失败（关闭自动重生），撤离区驻满 20 秒即胜利。
    /// 节奏参数全部暴露在 Inspector 上，逃离与无尽共用同一套波次曲线。
    /// </summary>
    [DefaultExecutionOrder(-300)]
    [DisallowMultipleComponent]
    public sealed class GameModeDirector : MonoBehaviour
    {
        [Header("引用（留空自动查找）")]
        [SerializeField] private ZombiePool pool;
        [SerializeField] private ZombieWaveSpawner spawner;
        [SerializeField] private EvacuationZone zone;
        [SerializeField] private MissionResultRoot resultRoot;
        [SerializeField] private CameraIntroDirector intro;
        [Tooltip("失败时的死亡演出；留空则直接弹结算页")]
        [SerializeField] private PlayerDeathSequence deathSequence;

        [Header("波次")]
        [Tooltip("第 1 波的丧尸数量")]
        [SerializeField, Min(1)] private int baseWaveSize = 6;
        [Tooltip("每一波额外增加多少只")]
        [SerializeField, Min(0)] private int waveSizeGrowth = 3;
        [Tooltip("单波数量上限（实际还受同屏存活上限约束）")]
        [SerializeField, Min(1)] private int maxWaveSize = 40;
        [Tooltip("逃离模式的刷波间隔（秒，固定）")]
        [SerializeField, Min(1f)] private float escapeWaveInterval = 15f;
        [Tooltip("无尽模式清空场上后隔多久进下一波（秒）")]
        [SerializeField, Min(0f)] private float endlessClearBufferSeconds = 3f;
        [Tooltip("无尽模式最迟多久强制进下一波（秒）")]
        [SerializeField, Min(1f)] private float endlessForceNextWaveSeconds = 20f;

        [Header("难度曲线")]
        [Tooltip("每波血量增加比例（封顶 maxDifficultyMultiplier）")]
        [SerializeField, Min(0f)] private float healthGrowthPerWave = 0.08f;
        [Tooltip("每波移动速度增加比例（封顶 maxDifficultyMultiplier）")]
        [SerializeField, Min(0f)] private float speedGrowthPerWave = 0.04f;
        [SerializeField, Min(1f)] private float maxDifficultyMultiplier = 2f;
        [Tooltip("无尽模式每波奔跑概率的绝对增量（0.02 = +2%）；逃离与自由模式不成长")]
        [SerializeField, Min(0f)] private float runChanceGrowthPerWave = 0.02f;
        [Tooltip("无尽模式奔跑概率上限（0~1，0.75 = 75%）")]
        [SerializeField, Range(0f, 1f)] private float maxRunChance = 0.75f;

        [Header("撤离")]
        [Tooltip("场景里找不到撤离区时，在这个世界坐标自动补一个，避免模式完全不可玩")]
        [SerializeField] private Vector3 fallbackZonePosition = new Vector3(41.5f, 0f, -12.8f);

        private GameMode mode;
        private bool running;
        private bool finished;

        private int waveIndex;
        private int pendingSpawns;
        private int kills;
        private int peakAlive;
        private int currentWaveSize;

        private float waveStartedAt;
        private float waveClearSince = -1f;
        private float survivalSeconds;
        private float healthMultiplier = 1f;
        private float speedMultiplier = 1f;
        private float runChance = -1f;

        private Transform player;
        private PlayerHealth playerHealth;

        /// <summary>当前模式。</summary>
        public GameMode Mode => mode;

        /// <summary>模式已经开始（运镜结束、第一波已刷）。</summary>
        public bool IsRunning => running;

        /// <summary>本局已结束。</summary>
        public bool IsFinished => finished;

        /// <summary>当前（或最后）波次序号。</summary>
        public int WaveIndex => waveIndex;

        /// <summary>累计击杀。</summary>
        public int Kills => kills;

        /// <summary>本波总数。</summary>
        public int WaveTotal => currentWaveSize;

        /// <summary>本波尚未出场的数量（含尚未刷出的）。</summary>
        public int WaveRemaining => Mathf.Max(0, AliveCount + pendingSpawns);

        /// <summary>场上存活数量。</summary>
        public int AliveCount => spawner != null ? spawner.AliveCount : 0;

        /// <summary>存活时长（秒）。</summary>
        public float SurvivalSeconds => survivalSeconds;

        /// <summary>撤离区（仅逃离模式，可能为空）。</summary>
        public EvacuationZone Zone => zone;

        /// <summary>玩家是否在撤离区内。</summary>
        public bool PlayerInZone => zone != null && zone.PlayerInside;

        /// <summary>撤离已驻留秒数。</summary>
        public float EscapeSeconds => zone != null ? zone.HeldSeconds : 0f;

        /// <summary>撤离所需秒数。</summary>
        public float EscapeGoal => zone != null ? zone.HoldSeconds : 20f;

        /// <summary>到撤离区边缘的水平距离（在圈内为 0）。</summary>
        public float DistanceToZone
        {
            get
            {
                if (zone == null || player == null) return 0f;
                return Mathf.Max(0f, zone.DistanceTo(player.position) - zone.Radius);
            }
        }

        /// <summary>到撤离区圆心的水平距离（HUD 上的「救援信号距离」用这个口径）。</summary>
        public float DistanceToZoneCenter
        {
            get
            {
                if (zone == null || player == null) return 0f;
                return zone.DistanceTo(player.position);
            }
        }

        /// <summary>无尽模式距离下一波的秒数（估算，用于 HUD）。</summary>
        public float SecondsUntilNextWave
        {
            get
            {
                if (mode != GameMode.Endless || !running) return 0f;

                if (waveClearSince >= 0f)
                {
                    return Mathf.Max(0f, waveClearSince + endlessClearBufferSeconds - Time.time);
                }

                return Mathf.Max(0f, waveStartedAt + endlessForceNextWaveSeconds - Time.time);
            }
        }

        private void Awake()
        {
            mode = GameModeSelection.Current;

            // 联机时只有房主跑导演：客机的丧尸完全由服务器同步，不能再本地刷怪
            if (TopDown.Online.OnlineSession.IsMatchActive && !TopDown.Online.OnlineSession.IsHost)
            {
                HideZone();
                enabled = false;
                return;
            }

            // 战役/自由模式：不接管任何东西，保持场景原样（撤离点这类模式道具也不该出现在场上）
            if (!GameModeSelection.IsDirected(mode))
            {
                HideZone();
                enabled = false;
            }
        }

        private void Start()
        {
            if (!enabled) return;

            if (spawner == null) spawner = GetComponent<ZombieWaveSpawner>();
            if (pool == null && spawner != null) pool = spawner.Pool;
            if (pool == null) pool = GetComponent<ZombiePool>();
            if (resultRoot == null) resultRoot = FindObjectOfType<MissionResultRoot>(true);
            if (intro == null) intro = FindObjectOfType<CameraIntroDirector>();

            if (zone == null) zone = FindObjectOfType<EvacuationZone>(true);

            playerHealth = FindObjectOfType<PlayerHealth>();
            if (playerHealth != null) player = playerHealth.transform;
            else player = PlayerTarget.Current;

            if (deathSequence == null) deathSequence = FindObjectOfType<PlayerDeathSequence>(true);

            if (pool == null || spawner == null || player == null || playerHealth == null)
            {
                Debug.LogError(
                    $"[{nameof(GameModeDirector)}] 缺少必要引用（Pool/Spawner/Player），模式未启动。" +
                    $" pool={(pool != null)} spawner={(spawner != null)} player={(player != null)} health={(playerHealth != null)}",
                    this);
                enabled = false;
                return;
            }

            if (mode == GameMode.Escape) EnsureZone();
            else HideZone();

            StartCoroutine(BeginAfterIntro());
        }

        /// <summary>撤离点只在逃离模式里有意义，其他模式下直接藏起来。</summary>
        private void HideZone()
        {
            if (zone == null) zone = FindObjectOfType<EvacuationZone>(true);
            if (zone != null) zone.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (pool != null) pool.ZombieDied -= HandleZombieDied;
            if (playerHealth != null) playerHealth.Died -= HandlePlayerDied;
        }

        // ───────────────────────── 启动 ─────────────────────────

        private IEnumerator BeginAfterIntro()
        {
            // 开场运镜大约 2 秒，期间不刷怪也不计时
            if (intro != null)
            {
                while (intro.IsPlaying) yield return null;
            }

            Begin();
        }

        private void Begin()
        {
            if (running || finished) return;

            running = true;
            survivalSeconds = 0f;
            waveIndex = 0;
            pendingSpawns = 0;
            kills = 0;
            peakAlive = 0;

            playerHealth.SuppressRespawn();
            playerHealth.Died += HandlePlayerDied;

            pool.ZombieDied += HandleZombieDied;
            ClearSceneZombies();
            spawner.RecycleAll();

            if (mode == GameMode.Escape && zone != null)
            {
                zone.ResetProgress();
                zone.SetOperating(true);
            }

            StartWave();
        }

        /// <summary>清掉场景里预置的丧尸（池化实例不在此列，避免误删）。</summary>
        private void ClearSceneZombies()
        {
            ZombieActor[] all = FindObjectsOfType<ZombieActor>(true);
            for (int i = 0; i < all.Length; i++)
            {
                ZombieActor actor = all[i];
                if (actor == null || actor.IsPooled) continue;
                Destroy(actor.gameObject);
            }
        }

        private void EnsureZone()
        {
            if (zone != null) return;

            var zoneObject = new GameObject("EvacuationZone");
            zoneObject.transform.position = fallbackZonePosition;
            zone = zoneObject.AddComponent<EvacuationZone>();

            Debug.LogWarning(
                $"[{nameof(GameModeDirector)}] 场景里没有 EvacuationZone，已在 {fallbackZonePosition} 自动创建一个。" +
                "把 Assets/Prefabs/Objects/EvacuationZone.prefab 拖进场景即可自定义位置。",
                this);
        }

        // ───────────────────────── 每帧 ─────────────────────────

        private void Update()
        {
            if (!running || finished) return;

            RefreshPlayerReference();

            float deltaTime = Time.deltaTime;
            survivalSeconds += deltaTime;
            peakAlive = Mathf.Max(peakAlive, AliveCount);

            PumpSpawns();

            if (mode == GameMode.Escape) TickEscape(deltaTime);
            else TickEndless();
        }

        private void PumpSpawns()
        {
            if (pendingSpawns <= 0 || player == null) return;

            // 每帧最多刷 2 只：避免同帧实例化多具蒙皮模型造成掉帧
            int placed = 0;
            while (pendingSpawns > 0 && spawner.HasCapacity && placed < 2)
            {
                if (!spawner.TrySpawn(player.position, healthMultiplier, speedMultiplier, runChance)) break;

                pendingSpawns--;
                placed++;
            }
        }

        private void TickEscape(float deltaTime)
        {
            if (zone == null) return;

            zone.Tick(deltaTime, player.position);

            if (zone.HeldSeconds >= zone.HoldSeconds - 0.0001f)
            {
                Finish(true, null);
                return;
            }

            if (Time.time >= waveStartedAt + escapeWaveInterval) StartWave();
        }

        private void TickEndless()
        {
            bool cleared = AliveCount == 0 && pendingSpawns == 0;

            if (cleared)
            {
                if (waveClearSince < 0f) waveClearSince = Time.time;
                if (Time.time >= waveClearSince + endlessClearBufferSeconds) StartWave();
                return;
            }

            waveClearSince = -1f;
            if (Time.time >= waveStartedAt + endlessForceNextWaveSeconds) StartWave();
        }

        private void StartWave()
        {
            waveIndex++;
            currentWaveSize = Mathf.Min(baseWaveSize + waveSizeGrowth * (waveIndex - 1), maxWaveSize);
            pendingSpawns = currentWaveSize;

            waveStartedAt = Time.time;
            waveClearSince = -1f;

            healthMultiplier = Mathf.Min(maxDifficultyMultiplier, 1f + healthGrowthPerWave * (waveIndex - 1));
            speedMultiplier = Mathf.Min(maxDifficultyMultiplier, 1f + speedGrowthPerWave * (waveIndex - 1));

            // 只有无尽模式会提高奔跑概率；逃离与自由模式传 -1，由每具丧尸的 Definition 决定
            if (mode == GameMode.Endless)
            {
                float baseRunChance = pool != null ? pool.BaseRunChance : 0f;
                runChance = Mathf.Min(
                    maxRunChance,
                    baseRunChance + runChanceGrowthPerWave * (waveIndex - 1));
            }
            else
            {
                runChance = -1f;
            }
        }

        private void HandleZombieDied(ZombieActor actor)
        {
            if (!running || finished) return;
            kills++;
        }

        private void HandlePlayerDied()
        {
            if (!running || finished) return;
            Finish(false, "单兵阵亡");
        }

        /// <summary>
        /// 联机时场景里的 Player 会被清场、网络玩家稍后才生成，
        /// 所以玩家引用必须每帧重新对齐，不能只在 Start 里缓存一次。
        /// </summary>
        private void RefreshPlayerReference()
        {
            Transform current = PlayerTarget.Current;
            if (current == null || current == player) return;

            if (playerHealth != null) playerHealth.Died -= HandlePlayerDied;

            player = current;
            playerHealth = current.GetComponent<PlayerHealth>();

            if (playerHealth != null) playerHealth.Died += HandlePlayerDied;
        }

        // ───────────────────────── 结算 ─────────────────────────

        private void Finish(bool victory, string reason)
        {
            if (finished) return;

            finished = true;
            running = false;
            pendingSpawns = 0;

            if (playerHealth != null) playerHealth.Died -= HandlePlayerDied;
            if (pool != null) pool.ZombieDied -= HandleZombieDied;
            if (zone != null) zone.SetOperating(false);

            var report = new MissionReport
            {
                Mode = mode,
                Victory = victory,
                Waves = Mathf.Max(1, waveIndex),
                Kills = kills,
                SurvivalSeconds = survivalSeconds,
                EscapeSeconds = zone != null ? zone.HeldSeconds : 0f,
                EscapeGoal = zone != null ? zone.HoldSeconds : 20f,
                PeakAlive = peakAlive,
                FailureReason = victory ? null : reason,
            };

            if (resultRoot != null)
            {
                // 失败时先播完死亡演出（倒地、掉枪、镜头拉远）再弹结算；
                // 胜利或场景里没有演出组件时直接弹
                bool sequenceStarted = !victory
                                       && deathSequence != null
                                       && deathSequence.Play(() => resultRoot.Show(report));

                if (!sequenceStarted) resultRoot.Show(report);
            }
            else Debug.LogError($"[{nameof(GameModeDirector)}] 场景里没有 MissionResultRoot，结算画面无法显示。", this);
        }
    }
}
