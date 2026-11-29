using System.Collections.Generic;
using UnityEngine;

namespace TopDown.Environment
{
    /// <summary>路面样式：决定材质与标线的默认搭配，切换后可在 Inspector 里继续微调。</summary>
    public enum RoadSurfaceStyle
    {
        UrbanAsphalt = 0,
        RuralConcrete = 1,
        WastelandAsphalt = 2,
    }

    /// <summary>中心标线形式。</summary>
    public enum RoadCenterLineStyle
    {
        None = 0,
        DoubleSolid = 1,
        SingleDashed = 2,
    }

    /// <summary>生成哪几侧人行道。</summary>
    public enum RoadSidewalkSides
    {
        None = 0,
        Left = 1,
        Right = 2,
        Both = 3,
    }

    /// <summary>样条控制点：位置只取水平面，宽度为该点处的完整路宽。</summary>
    [System.Serializable]
    public sealed class RoadSplinePoint
    {
        [Tooltip("相对道路对象的本地坐标；Y 被忽略（路面保持水平）")]
        public Vector3 position;

        [Tooltip("该控制点处的完整路宽（米）")]
        [Min(0.5f)] public float width = 8f;

        public RoadSplinePoint() { }

        public RoadSplinePoint(Vector3 position, float width)
        {
            this.position = position;
            this.width = width;
        }
    }

    /// <summary>
    /// 程序化道路：沿 Catmull-Rom 样条生成路面、标线与人行道网格（含碰撞体）。
    /// 控制点的位置和宽度都可以逐个调整，网格在 Inspector 右键「道路/重建网格」时重建，
    /// 编辑期改参数也会自动重建。生成物是本对象的子物体（不可编辑），网格随场景一起保存。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProceduralRoad : MonoBehaviour
    {
        public const string MaterialFolder = "Assets/Art/Road";

        private const string SurfacePart = "Surface";
        private const string CenterLinePart = "Markings_Center";
        private const string EdgeLinePart = "Markings_Edge";
        private const string LeftSidewalkPart = "Sidewalk_L";
        private const string RightSidewalkPart = "Sidewalk_R";
        private const string LampContainerPart = "Lamps";

        private static readonly string[] PartNames =
        {
            SurfacePart, CenterLinePart, EdgeLinePart, LeftSidewalkPart, RightSidewalkPart,
        };

        [Header("样式")]
        [Tooltip("城市柏油 / 乡村水泥 / 废土破损沥青：切换后自动套用对应材质与标线默认值")]
        [SerializeField] private RoadSurfaceStyle style = RoadSurfaceStyle.UrbanAsphalt;

        [Header("路径（本地空间控制点）")]
        [Tooltip("按顺序连接的控制点，第一个和最后一个点是路的两端")]
        [SerializeField] private List<RoadSplinePoint> points = new List<RoadSplinePoint>();
        [Tooltip("采样间距（米）：越小路面越平滑，顶点也越多")]
        [SerializeField, Min(0.05f)] private float sampleStep = 0.5f;
        [Tooltip("路面相对地面的抬升，避免和地面 Z-fighting")]
        [SerializeField, Min(0f)] private float surfaceHeight = 0.02f;

        [Header("标线")]
        [SerializeField] private RoadCenterLineStyle centerLine = RoadCenterLineStyle.DoubleSolid;
        [Tooltip("两侧白色边线")]
        [SerializeField] private bool edgeLines = true;
        [Tooltip("单条标线宽度（米）")]
        [SerializeField, Min(0.02f)] private float markingWidth = 0.12f;
        [Tooltip("虚线实线长度（米）")]
        [SerializeField, Min(0.2f)] private float dashLength = 3f;
        [Tooltip("虚线间隔（米）")]
        [SerializeField, Min(0.2f)] private float dashGap = 5f;

        [Header("人行道")]
        [SerializeField] private RoadSidewalkSides sidewalkSides = RoadSidewalkSides.Both;
        [Tooltip("人行道宽度（米），沿路宽外侧铺开")]
        [SerializeField, Min(0.1f)] private float sidewalkWidth = 2f;
        [Tooltip("路缘石高度（米）：路面抬到人行道顶面的落差")]
        [SerializeField, Min(0.01f)] private float curbHeight = 0.15f;

        [Header("路灯")]
        [Tooltip("沿路摆放路灯：编辑期直接实例化预制体，随场景一起保存；关掉后重建会清掉已生成的灯")]
        [SerializeField] private bool generateStreetLamps;
        [Tooltip("路灯预制体（默认 Assets/Prefabs/Objects/StreetLamp.prefab）")]
        [SerializeField] private GameObject streetLampPrefab;
        [Tooltip("相邻两盏路灯的间距（米）")]
        [SerializeField, Min(3f)] private float lampSpacing = 30f;
        [Tooltip("距道路起点多少米开始摆第一盏")]
        [SerializeField, Min(0f)] private float lampStartOffset = 6f;
        [Tooltip("摆在道路哪几侧；None 表示不摆")]
        [SerializeField] private RoadSidewalkSides lampSides = RoadSidewalkSides.Both;
        [Tooltip("两侧都摆时左右交错，避免正对着")]
        [SerializeField] private bool lampStaggerSides = true;
        [Tooltip("立杆在「路缘 → 人行道外缘」之间的位置：0 贴路缘，1 贴外缘")]
        [SerializeField, Range(0f, 1f)] private float lampSidewalkPosition = 0.4f;
        [Tooltip("该侧没有人行道时，立杆退到道路边缘外多远")]
        [SerializeField, Min(0f)] private float lampGroundOffset = 0.8f;
        [Tooltip("灯臂在预制体本地空间中的水平方向；灯头会自动转向道路中心")]
        [SerializeField] private Vector3 lampArmLocalDirection = Vector3.left;
        [Tooltip("在自动朝向上的额外偏航（度），一般留 0")]
        [SerializeField] private float lampYawOffset;
        [Tooltip("最多生成多少盏，防止参数写错导致爆量")]
        [SerializeField, Min(1)] private int lampMaxCount = 300;

        [Header("材质")]
        [SerializeField] private Material surfaceMaterial;
        [SerializeField] private Material sidewalkMaterial;
        [Tooltip("中线材质（黄 / 白 / 褪色），由样式切换时自动指定")]
        [SerializeField] private Material centerLineMaterial;
        [Tooltip("边线材质（白 / 褪色）")]
        [SerializeField] private Material edgeLineMaterial;
        [Tooltip("路面贴图在世界里的平铺尺寸（米）")]
        [SerializeField, Min(0.5f)] private float surfaceTileSize = 6f;
        [Tooltip("人行道贴图在世界里的平铺尺寸（米）")]
        [SerializeField, Min(0.5f)] private float sidewalkTileSize = 2f;

        [Header("生成")]
        [Tooltip("为路面与人行道生成 MeshCollider（可站、可被子弹命中）")]
        [SerializeField] private bool generateColliders = true;
        [Tooltip("编辑期改参数后自动重建")]
        [SerializeField] private bool autoRebuild = true;

        [SerializeField, HideInInspector] private RoadSurfaceStyle appliedStyle = (RoadSurfaceStyle)(-1);

        private List<RoadSample> samples = new List<RoadSample>();
        private float length;

        /// <summary>当前样条采样（只读）。运行时首次访问会按控制点现算一次。</summary>
        public IReadOnlyList<RoadSample> Samples
        {
            get
            {
                EnsureSamples();
                return samples;
            }
        }

        /// <summary>道路沿中心线的总长度（米）。</summary>
        public float Length
        {
            get
            {
                EnsureSamples();
                return length;
            }
        }

        /// <summary>采样点数量。</summary>
        public int SampleCount
        {
            get
            {
                EnsureSamples();
                return samples.Count;
            }
        }

        public RoadSurfaceStyle Style => style;
        public float CurbHeight => curbHeight;

        /// <summary>人行道宽度（米），街区排布时用来算建筑退线。</summary>
        public float SidewalkWidth => sidewalkWidth;

        /// <summary>完整重建（含碰撞体）完成后触发；街区组件据此跟随道路重排。</summary>
        public event System.Action Rebuilt;

        #region 对外接口

        /// <summary>切换样式并套用该样式的默认材质/标线，然后重建。</summary>
        public void SetStyle(RoadSurfaceStyle newStyle)
        {
            style = newStyle;
            ApplyStyleDefaults();
            Rebuild();
        }

        #region 控制点编辑（编辑器绘制工具用）

        /// <summary>控制点数量。</summary>
        public int PointCount => points?.Count ?? 0;

        /// <summary>取某个控制点，下标无效时返回 null。</summary>
        public RoadSplinePoint GetPoint(int index)
        {
            if (points == null || index < 0 || index >= points.Count) return null;
            return points[index];
        }

        /// <summary>在末尾追加控制点（本地空间）。</summary>
        public void AddPoint(Vector3 localPosition, float width)
        {
            points ??= new List<RoadSplinePoint>();
            points.Add(new RoadSplinePoint(FlattenPoint(localPosition), ClampWidth(width)));
        }

        /// <summary>在指定下标处插入控制点（本地空间）。</summary>
        public void InsertPoint(int index, Vector3 localPosition, float width)
        {
            points ??= new List<RoadSplinePoint>();
            index = Mathf.Clamp(index, 0, points.Count);
            points.Insert(index, new RoadSplinePoint(FlattenPoint(localPosition), ClampWidth(width)));
        }

        /// <summary>移动控制点（本地空间，Y 被忽略）。</summary>
        public void MovePoint(int index, Vector3 localPosition)
        {
            RoadSplinePoint point = GetPoint(index);
            if (point == null) return;
            point.position = FlattenPoint(localPosition);
        }

        /// <summary>修改单个控制点处的路宽。</summary>
        public void SetPointWidth(int index, float width)
        {
            RoadSplinePoint point = GetPoint(index);
            if (point != null) point.width = ClampWidth(width);
        }

        /// <summary>删除控制点，至少保留 2 个。</summary>
        public bool RemovePoint(int index)
        {
            if (points == null || points.Count <= 2) return false;
            if (index < 0 || index >= points.Count) return false;
            points.RemoveAt(index);
            return true;
        }

        /// <summary>把所有控制点的路宽统一成同一个值。</summary>
        public void SetAllWidths(float width)
        {
            if (points == null) return;
            float clamped = ClampWidth(width);
            foreach (RoadSplinePoint point in points)
            {
                if (point != null) point.width = clamped;
            }
        }

        /// <summary>深拷贝当前控制点，用于绘制中途取消/撤销。</summary>
        public List<RoadSplinePoint> CapturePoints()
        {
            var copy = new List<RoadSplinePoint>(PointCount);
            if (points == null) return copy;
            foreach (RoadSplinePoint point in points)
            {
                copy.Add(point == null ? null : new RoadSplinePoint(point.position, point.width));
            }

            return copy;
        }

        /// <summary>用快照覆盖当前控制点。</summary>
        public void RestorePoints(IReadOnlyList<RoadSplinePoint> snapshot)
        {
            points ??= new List<RoadSplinePoint>();
            points.Clear();
            if (snapshot == null) return;
            foreach (RoadSplinePoint point in snapshot)
            {
                if (point != null) points.Add(new RoadSplinePoint(point.position, point.width));
            }
        }

        private static Vector3 FlattenPoint(Vector3 localPosition)
        {
            localPosition.y = 0f;
            return localPosition;
        }

        private static float ClampWidth(float width) => Mathf.Max(0.5f, width);

        #endregion

        /// <summary>
        /// 按当前样式套用默认材质与标线参数。
        /// 材质从 <see cref="MaterialFolder"/> 读取，由「TopDown/道路/生成路面材质」生成。
        /// </summary>
        public void ApplyStyleDefaults()
        {
            appliedStyle = style;

            switch (style)
            {
                case RoadSurfaceStyle.RuralConcrete:
                    surfaceMaterial = LoadMaterial("Road_ConcreteRural");
                    sidewalkMaterial = LoadMaterial("Road_SidewalkRural");
                    centerLineMaterial = LoadMaterial("Road_MarkingWhite");
                    edgeLineMaterial = LoadMaterial("Road_MarkingWhite");
                    centerLine = RoadCenterLineStyle.SingleDashed;
                    edgeLines = true;
                    break;

                case RoadSurfaceStyle.WastelandAsphalt:
                    surfaceMaterial = LoadMaterial("Road_AsphaltBroken");
                    sidewalkMaterial = LoadMaterial("Road_SidewalkBroken");
                    centerLineMaterial = LoadMaterial("Road_MarkingFaded");
                    edgeLineMaterial = LoadMaterial("Road_MarkingFaded");
                    centerLine = RoadCenterLineStyle.SingleDashed;
                    edgeLines = false;
                    break;

                default:
                    surfaceMaterial = LoadMaterial("Road_AsphaltUrban");
                    sidewalkMaterial = LoadMaterial("Road_SidewalkUrban");
                    centerLineMaterial = LoadMaterial("Road_MarkingYellow");
                    edgeLineMaterial = LoadMaterial("Road_MarkingWhite");
                    centerLine = RoadCenterLineStyle.DoubleSolid;
                    edgeLines = true;
                    break;
            }
        }

        [ContextMenu("道路/重建网格")]
        public void Rebuild()
        {
            RebuildCore(true);
        }

        /// <summary>
        /// 绘制过程中的轻量重建：只更新网格、不动碰撞体，
        /// 这样鼠标拖动时每帧重建也不会反复烘焙 MeshCollider。
        /// </summary>
        public void RebuildPreview()
        {
            RebuildCore(false);
        }

        private void RebuildCore(bool rebuildColliders)
        {
            EnsureSamples(true);

            ForEachPart(HidePart);

            if (samples.Count < 2)
            {
                // 绘制过程中会短暂只有 0~1 个点，这里静默隐藏生成物即可
                return;
            }

            if (surfaceMaterial == null || sidewalkMaterial == null || centerLineMaterial == null || edgeLineMaterial == null)
            {
                ApplyStyleDefaults();
            }

            ApplyPart(
                SurfacePart,
                RoadMeshBuilder.BuildSurface(samples, surfaceHeight, surfaceTileSize),
                surfaceMaterial, true, !rebuildColliders);

            float markingHeight = surfaceHeight + 0.012f;
            ApplyPart(CenterLinePart, BuildCenterLine(markingHeight), centerLineMaterial, false, !rebuildColliders);
            ApplyPart(EdgeLinePart, BuildEdgeLines(markingHeight), edgeLineMaterial, false, !rebuildColliders);

            if (sidewalkSides == RoadSidewalkSides.Left || sidewalkSides == RoadSidewalkSides.Both)
            {
                ApplyPart(
                    LeftSidewalkPart,
                    RoadMeshBuilder.BuildSidewalk(samples, -1, sidewalkWidth, curbHeight, surfaceHeight, sidewalkTileSize),
                    sidewalkMaterial, true, !rebuildColliders);
            }

            if (sidewalkSides == RoadSidewalkSides.Right || sidewalkSides == RoadSidewalkSides.Both)
            {
                ApplyPart(
                    RightSidewalkPart,
                    RoadMeshBuilder.BuildSidewalk(samples, 1, sidewalkWidth, curbHeight, surfaceHeight, sidewalkTileSize),
                    sidewalkMaterial, true, !rebuildColliders);
            }

            // 预览重建（鼠标拖动绘制中）不动路灯，避免每帧实例化/销毁预制体
            if (rebuildColliders) RebuildLamps();

            // 拖动绘制的预览重建不通知街区，避免每帧重排建筑
            if (rebuildColliders) Rebuilt?.Invoke();
        }

        [ContextMenu("道路/套用样式默认值")]
        private void ContextApplyStyle()        {
            ApplyStyleDefaults();
            Rebuild();
        }

        [ContextMenu("道路/清除生成物")]
        private void ContextClearGenerated()
        {
            ForEachPart(HidePart);

            Transform lamps = transform.Find(LampContainerPart);
            if (lamps != null) DestroySafely(lamps.gameObject);
        }

        #endregion

        #region 网格写入

        /// <summary>按控制点重新采样中心线（控制点或采样间距变化后调用）。</summary>
        private void RebuildSamples()
        {
            var positions = new List<Vector3>(PointCount);
            var widths = new List<float>(PointCount);

            if (points != null)
            {
                foreach (RoadSplinePoint point in points)
                {
                    if (point == null) continue;
                    positions.Add(point.position);
                    widths.Add(point.width);
                }
            }

            samples = RoadSpline.Sample(positions, widths, sampleStep);
            length = samples.Count > 0 ? samples[samples.Count - 1].Distance : 0f;
        }

        /// <summary>
        /// 保证采样数据可用。采样列表不是序列化字段，进播放模式后是空的，
        /// 所以运行时查询 Length/Samples 时按控制点现算一次。
        /// </summary>
        private void EnsureSamples(bool force = false)
        {
            if (!force && samples != null && samples.Count >= 2) return;
            RebuildSamples();
        }

        private RoadMeshData BuildCenterLine(float height)
        {
            var data = new RoadMeshData();
            if (samples.Count < 2) return data;

            switch (centerLine)
            {
                case RoadCenterLineStyle.DoubleSolid:
                    data.Append(RoadMeshBuilder.BuildRibbon(samples, 0f, Length, height, sampleStep, markingWidth, _ => -markingWidth));
                    data.Append(RoadMeshBuilder.BuildRibbon(samples, 0f, Length, height, sampleStep, markingWidth, _ => markingWidth));
                    break;

                case RoadCenterLineStyle.SingleDashed:
                    float period = dashLength + dashGap;
                    for (float start = 0f; start < Length; start += period)
                    {
                        float end = Mathf.Min(start + dashLength, Length);
                        if (end - start < 0.05f) break;
                        data.Append(RoadMeshBuilder.BuildRibbon(samples, start, end, height, sampleStep, markingWidth, null));
                    }

                    break;
            }

            return data;
        }

        private RoadMeshData BuildEdgeLines(float height)
        {
            var data = new RoadMeshData();
            if (samples.Count < 2 || !edgeLines) return data;

            const float inset = 0.35f;
            data.Append(RoadMeshBuilder.BuildRibbon(samples, 0f, Length, height, sampleStep, markingWidth, s => -(s.HalfWidth - inset)));
            data.Append(RoadMeshBuilder.BuildRibbon(samples, 0f, Length, height, sampleStep, markingWidth, s => s.HalfWidth - inset));
            return data;
        }

        private void ApplyPart(string partName, RoadMeshData data, Material material, bool withCollider, bool keepExistingCollider = false)
        {
            if (data == null || data.IsEmpty)
            {
                HidePart(partName);
                return;
            }

            Transform child = GetOrCreatePart(partName);

            MeshFilter filter = child.GetComponent<MeshFilter>();
            if (filter == null) filter = child.gameObject.AddComponent<MeshFilter>();

            MeshRenderer meshRenderer = child.GetComponent<MeshRenderer>();
            if (meshRenderer == null) meshRenderer = child.gameObject.AddComponent<MeshRenderer>();

            Mesh mesh = filter.sharedMesh;
            if (mesh == null)
            {
                mesh = new Mesh { name = "Road_" + partName };
                filter.sharedMesh = mesh;
            }

            mesh.Clear();
            mesh.SetVertices(data.Vertices);
            mesh.SetNormals(data.Normals);
            mesh.SetUVs(0, data.Uvs);
            mesh.SetTriangles(data.Triangles, 0, true);
            mesh.RecalculateBounds();

            meshRenderer.sharedMaterial = material;

            MeshCollider meshCollider = child.GetComponent<MeshCollider>();
            if (keepExistingCollider)
            {
                // 预览重建：碰撞体保持在原地，等绘制结束再统一烘焙
            }
            else if (withCollider && generateColliders)
            {
                if (meshCollider == null) meshCollider = child.gameObject.AddComponent<MeshCollider>();
                meshCollider.sharedMesh = null;
                meshCollider.sharedMesh = mesh;
                meshCollider.convex = false;
            }
            else if (meshCollider != null)
            {
                DestroySafely(meshCollider);
            }
        }

        private Transform GetOrCreatePart(string partName)
        {
            Transform child = transform.Find(partName);
            if (child == null)
            {
                var partObject = new GameObject(partName);
                partObject.transform.SetParent(transform, false);
                child = partObject.transform;
            }

            child.localPosition = Vector3.zero;
            child.localRotation = Quaternion.identity;
            child.localScale = Vector3.one;
            child.gameObject.hideFlags = HideFlags.NotEditable;
            child.gameObject.SetActive(true);
            return child;
        }

        private void HidePart(string partName)
        {
            Transform child = transform.Find(partName);
            if (child != null) child.gameObject.SetActive(false);
        }

        private void ForEachPart(System.Action<string> action)
        {
            for (int i = 0; i < PartNames.Length; i++) action(PartNames[i]);
        }

        private static void DestroySafely(Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }

        private static Material LoadMaterial(string assetName)
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/{assetName}.mat");
#else
            return null;
#endif
        }

        #endregion

        #region 路灯

        /// <summary>
        /// 沿路把路灯摆到人行道上（没有人行道就退到路边草地上），
        /// 灯臂自动转向道路中心，避免灯头朝向路外。
        /// </summary>
        private void RebuildLamps()
        {
            Transform container = transform.Find(LampContainerPart);

            bool wanted = generateStreetLamps && streetLampPrefab != null &&
                          lampSides != RoadSidewalkSides.None && samples.Count >= 2;

            if (!wanted)
            {
                if (container != null) DestroySafely(container.gameObject);
                return;
            }

            if (container == null)
            {
                var containerObject = new GameObject(LampContainerPart);
                containerObject.transform.SetParent(transform, false);
                container = containerObject.transform;
            }

            container.localPosition = Vector3.zero;
            container.localRotation = Quaternion.identity;
            container.localScale = Vector3.one;
            container.gameObject.hideFlags = HideFlags.NotEditable;
            container.gameObject.SetActive(true);

            // 每次重建都按当前采样重摆，先清掉旧的灯
            for (int i = container.childCount - 1; i >= 0; i--) DestroySafely(container.GetChild(i).gameObject);

            float spacing = Mathf.Max(1f, lampSpacing);
            float total = Length;
            int index = 0;

            for (float distance = lampStartOffset; distance <= total + 0.001f && index < lampMaxCount; distance += spacing)
            {
                RoadSample sample = RoadSpline.EvaluateAtDistance(samples, Mathf.Clamp(distance, 0f, total));

                bool placeLeft = lampSides == RoadSidewalkSides.Left || lampSides == RoadSidewalkSides.Both;
                bool placeRight = lampSides == RoadSidewalkSides.Right || lampSides == RoadSidewalkSides.Both;

                if (placeLeft && placeRight && lampStaggerSides)
                {
                    if (index % 2 == 0) placeRight = false;
                    else placeLeft = false;
                }

                if (placeLeft) SpawnLamp(container, sample, -1, index++);
                if (placeRight) SpawnLamp(container, sample, 1, index++);
            }
        }

        /// <param name="side">-1 = 道路左侧，+1 = 道路右侧。</param>
        private void SpawnLamp(Transform parent, RoadSample sample, int side, int index)
        {
            float limit = side > 0 ? sample.RightOffsetLimit : sample.LeftOffsetLimit;
            float inner = Mathf.Min(sample.HalfWidth, limit);
            float outer = Mathf.Max(inner, Mathf.Min(sample.HalfWidth + sidewalkWidth, limit));

            bool hasSidewalk = sidewalkSides == RoadSidewalkSides.Both ||
                               (side < 0 && sidewalkSides == RoadSidewalkSides.Left) ||
                               (side > 0 && sidewalkSides == RoadSidewalkSides.Right);

            float lateral;
            float height;

            if (hasSidewalk)
            {
                lateral = Mathf.Lerp(inner, Mathf.Max(inner, outer - 0.2f), Mathf.Clamp01(lampSidewalkPosition));
                height = curbHeight;
            }
            else
            {
                lateral = inner + lampGroundOffset;
                height = 0f;
            }

            Vector3 localPosition = sample.Position + sample.Right * (side * lateral);
            localPosition.y = height;

            GameObject lamp;
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                lamp = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(streetLampPrefab, parent);
            }
            else
#endif
            {
                lamp = Instantiate(streetLampPrefab, parent);
            }

            if (lamp == null) return;

            lamp.name = $"Lamp_{index:00}";
            lamp.transform.localPosition = localPosition;

            // 把预制体默认朝向下的灯臂方向，转到「指向道路中心」的方向
            Vector3 desired = transform.TransformDirection(sample.Right * -side);
            desired.y = 0f;

            Quaternion baseRotation = streetLampPrefab.transform.localRotation;
            Vector3 armWorld = baseRotation * lampArmLocalDirection;
            armWorld.y = 0f;

            if (desired.sqrMagnitude < 1e-6f || armWorld.sqrMagnitude < 1e-6f) return;

            Quaternion worldRotation = Quaternion.FromToRotation(armWorld.normalized, desired.normalized) * baseRotation;
            if (Mathf.Abs(lampYawOffset) > 0.01f)
            {
                worldRotation = Quaternion.AngleAxis(lampYawOffset, Vector3.up) * worldRotation;
            }

            lamp.transform.rotation = worldRotation;
        }

        #endregion

        #region 生命周期

        private void Reset()
        {
            if (points == null) points = new List<RoadSplinePoint>();
            if (points.Count == 0)
            {
                points.Add(new RoadSplinePoint(new Vector3(-20f, 0f, 0f), 8f));
                points.Add(new RoadSplinePoint(new Vector3(0f, 0f, 5f), 8f));
                points.Add(new RoadSplinePoint(new Vector3(20f, 0f, -5f), 8f));
                points.Add(new RoadSplinePoint(new Vector3(40f, 0f, 0f), 8f));
            }

            ApplyStyleDefaults();
        }

        private void OnValidate()
        {
#if UNITY_EDITOR
            if (Application.isPlaying) return;
            if (!autoRebuild && appliedStyle == style) return;

            UnityEditor.EditorApplication.delayCall += DelayedRebuild;
#endif
        }

#if UNITY_EDITOR
        private bool rebuildQueued;

        private void DelayedRebuild()
        {
            if (this == null || rebuildQueued) return;

            // OnValidate 会在一帧里被连打很多次（拖数值），这里再合并成一次重建。
            rebuildQueued = true;
            UnityEditor.EditorApplication.delayCall += () =>
            {
                rebuildQueued = false;
                if (this == null) return;

                if (appliedStyle != style) ApplyStyleDefaults();
                if (autoRebuild) Rebuild();
            };
        }
#endif

        #endregion
    }
}
