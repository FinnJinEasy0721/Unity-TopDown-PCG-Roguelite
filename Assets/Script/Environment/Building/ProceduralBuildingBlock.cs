using System.Collections.Generic;
using UnityEngine;

namespace TopDown.Environment
{
    /// <summary>
    /// 沿一条 <see cref="ProceduralRoad"/> 两侧自动排布建筑：
    /// 按弧长推进、统一退线与间距、按类型权重随机、用包围盒避免互相穿插，
    /// 道路完整重建后自动重排。编辑期生成时会把每栋烘成独立预制体实例。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProceduralBuildingBlock : MonoBehaviour
    {
        public const string ContainerName = "Buildings";

        [Header("道路")]
        [SerializeField] private ProceduralRoad road;
        [SerializeField] private RoadSidewalkSides sides = RoadSidewalkSides.Both;
        [Tooltip("道路完整重建后自动重排（拖动绘制时的预览重建不触发）")]
        [SerializeField] private bool followRoad = true;

        [Header("排布")]
        [Tooltip("从人行道外缘再往后退多少米")]
        [SerializeField, Min(0f)] private float setback = 2.5f;
        [Tooltip("相邻建筑的间距（米）")]
        [SerializeField, Min(0f)] private float spacing = 1.5f;
        [SerializeField, Min(5f)] private float minWidth = 8f;
        [SerializeField, Min(5f)] private float maxWidth = 16f;
        [SerializeField, Min(5f)] private float minDepth = 8f;
        [SerializeField, Min(5f)] private float maxDepth = 14f;
        [Tooltip("距道路起点多少米开始排第一栋")]
        [SerializeField, Min(0f)] private float startOffset;
        [SerializeField, Min(1)] private int maxCount = 40;
        [SerializeField] private int seed = 2026;

        [Header("类型权重（商店/银行/诊所/居民楼/办公楼）")]
        [SerializeField] private float shopWeight = 0.45f;
        [SerializeField] private float bankWeight = 0.12f;
        [SerializeField] private float clinicWeight = 0.18f;
        [SerializeField] private float apartmentWeight = 0.25f;
        [SerializeField] private float officeWeight = 0.1f;

        [Header("风格")]
        [Tooltip("全经典 / 全现代 / 按 modernRatio 混合")]
        [SerializeField] private BuildingStyleMode styleMode = BuildingStyleMode.Mixed;
        [Tooltip("混合模式下现代楼的比例（0~1）")]
        [SerializeField, Range(0f, 1f)] private float modernRatio = 0.7f;

        [Header("招牌")]
        [SerializeField] private BuildingSignTable signTable;

        [Header("生成")]
        [Tooltip("编辑期生成后把每栋烘成独立预制体（Assets/Prefabs/Buildings）再实例化")]
        [SerializeField] private bool bakePrefabs = true;
        [Tooltip("前四栋按 商店/银行/诊所/居民楼 各放一栋，保证四类都出现")]
        [SerializeField] private bool ensureAllTypes = true;
        [SerializeField] private bool autoRebuild = true;

        private readonly List<Footprint2D> footprints = new List<Footprint2D>();
        private bool isRebuilding;
        private ProceduralRoad subscribedRoad;

        private struct Footprint2D
        {
            public Vector2 center;
            public Vector2 axisX;
            public Vector2 axisY;
            public Vector2 half;
        }

        public int BuildingCount
        {
            get
            {
                Transform container = transform.Find(ContainerName);
                return container != null ? container.childCount : 0;
            }
        }

        public ProceduralRoad Road => road;

        #region 生命周期

        private void Reset()
        {
            road = FindObjectOfType<ProceduralRoad>();
            signTable = LoadDefaultSignTable();
        }

        private void OnEnable()
        {
            EnsureSubscription();
        }

        private void OnDisable()
        {
            if (subscribedRoad != null)
            {
                subscribedRoad.Rebuilt -= OnRoadRebuilt;
                subscribedRoad = null;
            }
        }

        /// <summary>
        /// road 字段可能在 OnEnable 之后才被赋值（菜单/工具里新建街区就是这样），
        /// 所以每次重建前也补一次订阅。
        /// </summary>
        private void EnsureSubscription()
        {
            if (subscribedRoad == road) return;

            if (subscribedRoad != null) subscribedRoad.Rebuilt -= OnRoadRebuilt;
            subscribedRoad = road;
            if (subscribedRoad != null) subscribedRoad.Rebuilt += OnRoadRebuilt;
        }

        private void OnRoadRebuilt()
        {
            if (!followRoad) return;
            Rebuild();
        }

        private void OnValidate()
        {
#if UNITY_EDITOR
            if (Application.isPlaying) return;

            UnityEditor.EditorApplication.delayCall -= DelayedRebuild;
            UnityEditor.EditorApplication.delayCall += DelayedRebuild;
#endif
        }

#if UNITY_EDITOR
        private void DelayedRebuild()
        {
            if (this == null || !autoRebuild || Application.isPlaying) return;
            UnityEditor.EditorUtility.SetDirty(this);
            Rebuild();
        }
#endif

        #endregion

        #region 重建

        [ContextMenu("街区/重建")]
        public void Rebuild()
        {
            // 烘焙预制体会触发资源刷新与 OnValidate，可能在循环里再次进来
            if (isRebuilding) return;

            isRebuilding = true;
            try
            {
                RebuildInternal();
            }
            finally
            {
                isRebuilding = false;
            }
        }

        private void RebuildInternal()
        {
            EnsureSubscription();

            Transform container = EnsureContainer();
            ClearContainer(container);
            footprints.Clear();

            if (road == null || road.Samples == null || road.Samples.Count < 2) return;

            var rng = new System.Random(seed);
            float total = road.Length;
            float baseOffset = Mathf.Max(0f, road.SidewalkWidth) + setback;

            int placed = 0;
            int officeCount = 0;
            for (int sideIndex = 0; sideIndex < 2; sideIndex++)
            {
                int side = sideIndex == 0 ? -1 : 1;
                if (!SideEnabled(side)) continue;

                float cursor = startOffset;
                int guard = 0;

                while (cursor < total - 4f && placed < maxCount && guard++ < 400)
                {
                    float width = Range(rng, minWidth, maxWidth);
                    float depth = Range(rng, minDepth, maxDepth);
                    float midDistance = cursor + width * 0.5f;

                    if (midDistance >= total - 1f) break;

                    RoadSample sample = RoadSpline.EvaluateAtDistance(road.Samples, midDistance);

                    // 楼比路面宽得多，急弯内侧退线需求更大：不够就跳过这一段
                    float need = baseOffset + depth;
                    float limit = side < 0 ? sample.LeftOffsetLimit : sample.RightOffsetLimit;
                    if (limit < need + width * 0.5f)
                    {
                        cursor += 2f;
                        continue;
                    }

                    Vector3 centerLocal = sample.Position + sample.Right * side * (baseOffset + depth * 0.5f);
                    Vector3 center = road.transform.TransformPoint(centerLocal);

                    Vector3 forwardLocal = -side * sample.Right;
                    Vector3 forward = road.transform.TransformDirection(forwardLocal);
                    forward.y = 0f;
                    if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
                    Quaternion rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);

                    Footprint2D bounds = Footprint(center, rotation, width, depth);
                    if (Overlaps(bounds))
                    {
                        cursor += 2f;
                        continue;
                    }

                    BuildingKind kind = ensureAllTypes && placed < BuildingPresets.All.Length
                        ? BuildingPresets.All[placed]
                        : PickKind(rng, officeCount == 0);
                    if (kind == BuildingKind.Office) officeCount++;
                    // 办公楼固定现代（地标），其余类型按街区风格决定
                    BuildingStyle style = kind == BuildingKind.Office
                        ? BuildingStyle.Modern
                        : PickStyle(rng);
                    int buildingSeed = rng.Next(1, 999999);
                    string objectName = $"{kind}_{buildingSeed}";

                    var go = new GameObject(objectName);
                    go.transform.SetParent(container, false);
                    go.transform.SetPositionAndRotation(center, rotation);

                    var building = go.AddComponent<ProceduralBuilding>();
                    building.Configure(kind, width, depth, buildingSeed, null, 0, style);
                    building.Rebuild();

#if UNITY_EDITOR
                    if (bakePrefabs && !Application.isPlaying)
                    {
                        BuildingPrefabBaker.BakeAndReplace(building, objectName);
                    }
#endif

                    footprints.Add(bounds);
                    placed++;
                    cursor += width + spacing;
                }
            }
        }

        #endregion

        #region 排布辅助

        private Transform EnsureContainer()
        {
            Transform container = transform.Find(ContainerName);
            if (container == null)
            {
                var go = new GameObject(ContainerName);
                go.transform.SetParent(transform, false);
                container = go.transform;
            }

            return container;
        }

        private void ClearContainer(Transform container)
        {
            for (int i = container.childCount - 1; i >= 0; i--)
            {
                GameObject child = container.GetChild(i).gameObject;
                if (Application.isPlaying) Destroy(child);
                else DestroyImmediate(child);
            }
        }

        private bool SideEnabled(int side)
        {
            switch (sides)
            {
                case RoadSidewalkSides.None: return false;
                case RoadSidewalkSides.Left: return side < 0;
                case RoadSidewalkSides.Right: return side > 0;
                default: return true;
            }
        }

        private BuildingKind PickKind(System.Random rng, bool allowOffice)
        {
            float total = Mathf.Max(0.0001f,
                shopWeight + bankWeight + clinicWeight + apartmentWeight + (allowOffice ? officeWeight : 0f));

            float roll = (float)rng.NextDouble() * total;
            if ((roll -= shopWeight) < 0f) return BuildingKind.Shop;
            if ((roll -= bankWeight) < 0f) return BuildingKind.Bank;
            if ((roll -= clinicWeight) < 0f) return BuildingKind.Clinic;
            if ((roll -= apartmentWeight) < 0f) return BuildingKind.Apartment;
            return allowOffice ? BuildingKind.Office : BuildingKind.Shop;
        }

        private BuildingStyle PickStyle(System.Random rng)
        {
            switch (styleMode)
            {
                case BuildingStyleMode.Classic:
                    return BuildingStyle.Classic;
                case BuildingStyleMode.Modern:
                    return BuildingStyle.Modern;
                default:
                    return rng.NextDouble() < modernRatio ? BuildingStyle.Modern : BuildingStyle.Classic;
            }
        }

        private static Footprint2D Footprint(Vector3 center, Quaternion rotation, float width, float depth)
        {
            Vector3 right = rotation * Vector3.right;
            Vector3 forward = rotation * Vector3.forward;

            return new Footprint2D
            {
                center = new Vector2(center.x, center.z),
                axisX = new Vector2(right.x, right.z).normalized,
                axisY = new Vector2(forward.x, forward.z).normalized,
                half = new Vector2(width * 0.5f, depth * 0.5f),
            };
        }

        private bool Overlaps(Footprint2D candidate)
        {
            for (int i = 0; i < footprints.Count; i++)
            {
                if (ObbOverlaps(candidate, footprints[i])) return true;
            }

            return false;
        }

        /// <summary>XZ 平面上的 OBB 分离轴检测（允许 5cm 接触）。</summary>
        private static bool ObbOverlaps(Footprint2D a, Footprint2D b)
        {
            Vector2 delta = b.center - a.center;

            if (!OverlapsOnAxis(a.axisX, a, b, delta)) return false;
            if (!OverlapsOnAxis(a.axisY, a, b, delta)) return false;
            if (!OverlapsOnAxis(b.axisX, a, b, delta)) return false;
            if (!OverlapsOnAxis(b.axisY, a, b, delta)) return false;

            return true;
        }

        private static bool OverlapsOnAxis(Vector2 axis, Footprint2D a, Footprint2D b, Vector2 delta)
        {
            float ra = Mathf.Abs(Vector2.Dot(axis, a.axisX)) * a.half.x
                       + Mathf.Abs(Vector2.Dot(axis, a.axisY)) * a.half.y;
            float rb = Mathf.Abs(Vector2.Dot(axis, b.axisX)) * b.half.x
                       + Mathf.Abs(Vector2.Dot(axis, b.axisY)) * b.half.y;

            return Mathf.Abs(Vector2.Dot(delta, axis)) <= ra + rb - 0.05f;
        }

        private static float Range(System.Random rng, float min, float max)
        {
            return min + (float)rng.NextDouble() * Mathf.Max(0f, max - min);
        }

        private static BuildingSignTable LoadDefaultSignTable()
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<BuildingSignTable>(
                $"{BuildingAssetPaths.DataFolder}/BuildingSignTable.asset");
#else
            return null;
#endif
        }

        #endregion
    }
}
