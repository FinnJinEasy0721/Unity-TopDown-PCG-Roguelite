using System.Collections.Generic;
using UnityEngine;

namespace TopDown.Environment
{
    /// <summary>
    /// 程序化铁丝网：沿折线路径按「每段长度」拆分，生成立柱 + 菱形钢丝网 + 顶部刺绳，
    /// 并按破损程度随机挖破洞、歪斜立柱、让网面下垂、加深锈蚀；每段可以选择装警示灯。
    /// 每一段是独立子物体（<see cref="FenceSegment"/>），所以可以被逐段打断。
    /// 菜单：TopDown/铁丝网/鼠标绘制铁丝网
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProceduralFence : MonoBehaviour
    {
        public const string MaterialFolder = "Assets/Art/Fence";
        public const string SegmentPrefix = "Segment_";

        [Header("路径（本地空间控制点，Y 忽略）")]
        [Tooltip("按顺序连接的折线点：围栏沿相邻两点之间的直线铺设")]
        [SerializeField] private List<Vector3> points = new List<Vector3>();

        [Header("尺寸")]
        [Tooltip("网面高度（米）")]
        [SerializeField, Range(0.8f, 6f)] private float height = 2.4f;
        [Tooltip("每段（两根立柱之间）的长度（米）")]
        [SerializeField, Range(0.5f, 10f)] private float segmentLength = 2.5f;
        [Tooltip("自动微调段长，让每条直线上的段数取整（末段不会只剩一小截）")]
        [SerializeField] private bool fitSegments = true;
        [Tooltip("菱形网眼尺寸（米）：越小钢丝越密、顶点越多")]
        [SerializeField, Range(0.05f, 0.4f)] private float diamondSize = 0.14f;
        [Tooltip("钢丝直径（米）：钢丝是矩形截面细方管，加粗后俯视角下更明显")]
        [SerializeField, Range(0.004f, 0.04f)] private float wireThickness = 0.012f;
        [Tooltip("立柱半径（米）")]
        [SerializeField, Range(0.01f, 0.12f)] private float postRadius = 0.042f;
        [Tooltip("网面顶部的水平横杆")]
        [SerializeField] private bool topRail = true;
        [Tooltip("网面底部的拉紧钢丝")]
        [SerializeField] private bool bottomWire = true;

        [Header("顶部刺绳")]
        [Tooltip("刺绳股数，0 表示不挂")]
        [SerializeField, Range(0, 3)] private int barbedStrandCount = 2;
        [Tooltip("刺绳之间的竖直间距（米）")]
        [SerializeField, Range(0.06f, 0.5f)] private float barbedStrandSpacing = 0.16f;
        [Tooltip("倒刺间距（米）")]
        [SerializeField, Range(0.06f, 1f)] private float barbSpacing = 0.16f;
        [Tooltip("倒刺长度（米）")]
        [SerializeField, Range(0.02f, 0.12f)] private float barbSize = 0.06f;

        [Header("破损")]
        [Tooltip("整体破损程度（0~1）：破洞数量与大小、立柱歪斜、网面下垂、锈蚀深浅都看它")]
        [SerializeField, Range(0f, 1f)] private float damage = 0.2f;
        [Tooltip("每段在整体破损程度上再随机浮动，形成参差不齐的观感")]
        [SerializeField] private bool randomizePerSegment = true;
        [Tooltip("随机种子：换一个就得到另一套破损分布")]
        [SerializeField] private int seed = 2026;
        [Tooltip("锈蚀基准值（0~1），破损越高越锈；锈主要集中在下半段")]
        [SerializeField, Range(0f, 1f)] private float rustAmount = 0.35f;

        [Header("警灯")]
        [Tooltip("装灯段落的占比（0~1）：按段序号与种子决定，重建结果稳定")]
        [SerializeField, Range(0f, 1f)] private float lightSegmentRatio = 0.35f;
        [Tooltip("装了灯的段落里，开局点亮的占比（0~1）")]
        [SerializeField, Range(0f, 1f)] private float litRatio = 0.7f;
        [Tooltip("警灯闪烁方式")]
        [SerializeField] private FenceLightPattern lightPattern = FenceLightPattern.Blink;
        [Tooltip("警灯颜色")]
        [SerializeField] private Color warningLightColor = new Color(1f, 0.34f, 0.1f, 1f);
        [Tooltip("闪烁频率（次/秒）")]
        [SerializeField, Range(0.2f, 8f)] private float blinkHz = 1.6f;
        [Tooltip("点光源范围（米）")]
        [SerializeField, Min(0.5f)] private float lightRange = 7f;
        [Tooltip("点光源强度")]
        [SerializeField, Min(0f)] private float lightIntensity = 2.4f;
        [Tooltip("灯箱自发光强度（HDR）")]
        [SerializeField, Min(0f)] private float lightEmission = 3.2f;
        [Tooltip("灯箱光晕面片直径（米），0 关闭")]
        [SerializeField, Min(0f)] private float lightGlowSize = 0.9f;
        [Tooltip("灯箱光晕亮度")]
        [SerializeField, Min(0f)] private float lightGlowIntensity = 0.65f;

        [Header("材质")]
        [SerializeField] private Material metalMaterial;
        [SerializeField] private Material lampMaterial;

        [Header("生成")]
        [Tooltip("为每段生成网面盒 + 立柱胶囊碰撞（挡角色也挡子弹）")]
        [SerializeField] private bool generateColliders = true;
        [Tooltip("每段被打断所需的累积伤害（普通子弹约 5 发，爆炸一发就断）")]
        [SerializeField, Min(1f)] private float segmentHealth = 150f;
        [Tooltip("编辑期改参数后自动重建")]
        [SerializeField] private bool autoRebuild = true;

        [SerializeField, HideInInspector] private int lightSeed;

        private readonly List<FenceSegment> segments = new List<FenceSegment>();

        #region 对外属性

        public int PointCount => points?.Count ?? 0;
        public float Height => height;
        public float SegmentSize => segmentLength;
        public float Damage => damage;
        public float LightSegmentRatio => lightSegmentRatio;
        public float LitRatio => litRatio;

        /// <summary>段数。运行时场景刚加载时缓存是空的，这里按子物体补一次。</summary>
        public int SegmentCount
        {
            get
            {
                EnsureSegments();
                return segments.Count;
            }
        }

        /// <summary>整条围栏沿折线的总长度（米）。</summary>
        public float Length
        {
            get
            {
                float total = 0f;
                if (points == null) return total;
                for (int i = 0; i < points.Count - 1; i++)
                {
                    Vector3 a = Flatten(points[i]);
                    Vector3 b = Flatten(points[i + 1]);
                    total += Vector3.Distance(a, b);
                }

                return total;
            }
        }

        public FenceSegment GetSegment(int index)
        {
            EnsureSegments();
            return index >= 0 && index < segments.Count ? segments[index] : null;
        }

        /// <summary>段列表只是运行时缓存，不序列化；场景加载后按子物体重新收集一次。</summary>
        private void EnsureSegments()
        {
            if (segments.Count > 0) return;
            CollectSegments();
        }

        private void CollectSegments()
        {
            segments.Clear();
            for (int i = 0; i < transform.childCount; i++)
            {
                FenceSegment child = transform.GetChild(i).GetComponent<FenceSegment>();
                if (child != null) segments.Add(child);
            }

            segments.Sort((a, b) => a.Index.CompareTo(b.Index));
        }

        #endregion

        #region 参数（绘制工具用）

        public void SetHeight(float value) => height = Mathf.Clamp(value, 0.8f, 6f);

        public void SetSegmentLength(float value) => segmentLength = Mathf.Clamp(value, 0.5f, 10f);

        public void SetDamage(float value) => damage = Mathf.Clamp01(value);

        public void SetLightRatios(float segmentRatio, float lit)
        {
            lightSegmentRatio = Mathf.Clamp01(segmentRatio);
            litRatio = Mathf.Clamp01(lit);
        }

        public void SetLightPattern(FenceLightPattern pattern)
        {
            lightPattern = pattern;
            EnsureSegments();

            for (int i = 0; i < segments.Count; i++)
            {
                if (segments[i] != null && segments[i].WarningLight != null)
                {
                    segments[i].WarningLight.SetPattern(pattern);
                }
            }
        }

        /// <summary>统一开关所有警灯（关掉时会把闪烁方式置为 Off）。</summary>
        public void SetLightsOn(bool on)
        {
            EnsureSegments();

            for (int i = 0; i < segments.Count; i++)
            {
                if (segments[i] != null && segments[i].WarningLight != null)
                {
                    segments[i].WarningLight.SetLit(on);
                }
            }
        }

        /// <summary>换一套警灯分布（哪几段装灯、哪几段亮）并重建。</summary>
        [ContextMenu("铁丝网/重新随机警灯")]
        public void RandomizeLights()
        {
            lightSeed = Random.Range(1, 999999);
            Rebuild();
        }

        /// <summary>换一个种子重新随机破损分布。</summary>
        [ContextMenu("铁丝网/重新随机破损")]
        public void RandomizeDamage()
        {
            seed = Random.Range(1, 999999);
            Rebuild();
        }

        #endregion

        #region 控制点编辑

        public Vector3 GetPoint(int index)
        {
            if (points == null || index < 0 || index >= points.Count) return Vector3.zero;
            return points[index];
        }

        public void AddPoint(Vector3 localPosition)
        {
            points ??= new List<Vector3>();
            points.Add(Flatten(localPosition));
        }

        public void InsertPoint(int index, Vector3 localPosition)
        {
            points ??= new List<Vector3>();
            index = Mathf.Clamp(index, 0, points.Count);
            points.Insert(index, Flatten(localPosition));
        }

        public void MovePoint(int index, Vector3 localPosition)
        {
            if (points == null || index < 0 || index >= points.Count) return;
            points[index] = Flatten(localPosition);
        }

        public bool RemovePoint(int index)
        {
            if (points == null || points.Count <= 2) return false;
            if (index < 0 || index >= points.Count) return false;
            points.RemoveAt(index);
            return true;
        }

        public List<Vector3> CapturePoints() => points == null ? new List<Vector3>() : new List<Vector3>(points);

        public void RestorePoints(IReadOnlyList<Vector3> snapshot)
        {
            points ??= new List<Vector3>();
            points.Clear();
            if (snapshot == null) return;

            for (int i = 0; i < snapshot.Count; i++) points.Add(Flatten(snapshot[i]));
        }

        private static Vector3 Flatten(Vector3 point)
        {
            point.y = 0f;
            return point;
        }

        #endregion

        #region 重建

        [ContextMenu("铁丝网/重建")]
        public void Rebuild()
        {
            EnsureMaterials();

            CollectSegments();

            List<SegmentInfo> infos = ComputeSegments();

            for (int i = 0; i < infos.Count; i++)
            {
                FenceSegment segment = i < segments.Count ? segments[i] : CreateSegment(i);
                ApplySegment(segment, i, infos[i], infos.Count);
                if (i >= segments.Count) segments.Add(segment);
            }

            for (int i = infos.Count; i < segments.Count; i++)
            {
                if (segments[i] != null) DestroySafely(segments[i].gameObject);
            }

            if (segments.Count > infos.Count) segments.RemoveRange(infos.Count, segments.Count - infos.Count);
        }

        /// <summary>绘制过程中的重建：只更新已有段，不打印/不写脏标记。</summary>
        public void RebuildPreview()
        {
            Rebuild();
        }

        [ContextMenu("铁丝网/清除生成物")]
        private void ClearGenerated()
        {
            segments.Clear();
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                if (transform.GetChild(i).GetComponent<FenceSegment>() != null)
                {
                    DestroySafely(transform.GetChild(i).gameObject);
                }
            }
        }

        private struct SegmentInfo
        {
            public Vector3 localStart;
            public Quaternion localRotation;
            public float length;
            public float toppleAngle;
            public float leanX;
            public float leanZ;
            public float bowSag;
            public float droopSag;
            public float rustAmount;
            public List<FenceHole> holes;
            public bool hasLight;
            public bool lightLit;
        }

        private struct RawSegment
        {
            public Vector3 start;
            public Vector3 direction;
            public float length;
        }

        private List<SegmentInfo> ComputeSegments()
        {
            var infos = new List<SegmentInfo>();
            if (points == null || points.Count < 2) return infos;

            var raw = new List<RawSegment>();
            float target = Mathf.Max(0.5f, segmentLength);

            for (int i = 0; i < points.Count - 1; i++)
            {
                Vector3 a = Flatten(points[i]);
                Vector3 b = Flatten(points[i + 1]);
                float runLength = Vector3.Distance(a, b);
                if (runLength < 0.05f) continue;

                Vector3 direction = (b - a) / runLength;
                int count = fitSegments
                    ? Mathf.Max(1, Mathf.RoundToInt(runLength / target))
                    : Mathf.Max(1, Mathf.CeilToInt(runLength / target));

                float piece = runLength / count;
                for (int j = 0; j < count; j++)
                {
                    raw.Add(new RawSegment
                    {
                        start = a + direction * (piece * j),
                        direction = direction,
                        length = piece,
                    });
                }
            }

            for (int i = 0; i < raw.Count; i++)
            {
                RawSegment segment = raw[i];
                float hash = Hash01(seed, i + 1);
                float segmentDamage = randomizePerSegment
                    ? Mathf.Clamp01(damage * (0.35f + 1.4f * hash))
                    : damage;

                float toppleAngle = 0f;
                if (segmentDamage > 0.72f && Hash01(seed + 17, i + 1) < 0.45f)
                {
                    float angle = 58f + 28f * Hash01(seed + 23, i + 1);
                    toppleAngle = Hash01(seed + 29, i + 1) < 0.5f ? -angle : angle;
                }

                float leanSign = Hash01(seed + 37, i + 1) < 0.5f ? -1f : 1f;
                float leanAngle = toppleAngle > 0.01f ? 0f : segmentDamage * segmentDamage * 12f;
                float leanX = Mathf.Tan(leanAngle * Mathf.Deg2Rad) * height * leanSign;

                infos.Add(new SegmentInfo
                {
                    localStart = segment.start,
                    localRotation = Quaternion.LookRotation(segment.direction, Vector3.up),
                    length = segment.length,
                    toppleAngle = toppleAngle,
                    leanX = leanX,
                    leanZ = (Hash01(seed + 41, i + 1) - 0.5f) * segmentDamage * 0.3f,
                    bowSag = segmentDamage * (0.04f + 0.12f * Hash01(seed + 43, i + 1)),
                    droopSag = segmentDamage * (0.06f + 0.22f * Hash01(seed + 47, i + 1)),
                    rustAmount = Mathf.Clamp01(rustAmount * (0.55f + 0.85f * segmentDamage)),
                    holes = BuildHoles(segment.length, segmentDamage, i),
                    hasLight = Hash01(seed + 101 + lightSeed, i + 1) < lightSegmentRatio,
                    lightLit = Hash01(seed + 211 + lightSeed, i + 1) < litRatio,
                });
            }

            return infos;
        }

        /// <summary>按破损程度随机挖 0~3 个椭圆破洞，钢丝在破洞处被裁断。</summary>
        private List<FenceHole> BuildHoles(float length, float segmentDamage, int index)
        {
            var holes = new List<FenceHole>();
            if (segmentDamage <= 0.05f) return holes;

            int count = Mathf.Clamp(
                Mathf.RoundToInt(segmentDamage * 3.2f * (0.4f + Hash01(seed + 61, index + 1))), 0, 3);

            for (int i = 0; i < count; i++)
            {
                float hash = Hash01(seed + 71 + i * 13, index + 1);
                float hash2 = Hash01(seed + 91 + i * 17, index + 1);

                float radiusX = Mathf.Lerp(0.12f, 0.2f + 0.45f * segmentDamage, hash);
                float radiusY = radiusX * Mathf.Lerp(0.7f, 1.5f, hash2);

                float centerX = Mathf.Lerp(radiusX + 0.15f, Mathf.Max(radiusX + 0.15f, length - radiusX - 0.15f), hash2);
                float centerY = Mathf.Lerp(radiusY + 0.1f, Mathf.Max(radiusY + 0.1f, height * 0.82f), hash);

                holes.Add(new FenceHole
                {
                    center = new Vector2(centerX, centerY),
                    radius = new Vector2(radiusX, radiusY),
                    rotation = (hash - 0.5f) * 0.9f,
                });
            }

            return holes;
        }

        private void ApplySegment(FenceSegment segment, int index, in SegmentInfo info, int total)
        {
            segment.name = $"{SegmentPrefix}{index:000}";

            Transform segmentTransform = segment.transform;
            segmentTransform.localPosition = info.localStart;
            segmentTransform.localRotation = info.localRotation * Quaternion.AngleAxis(info.toppleAngle, Vector3.forward);
            segmentTransform.localScale = Vector3.one;

            var settings = new FenceBuildSettings
            {
                length = info.length,
                height = height,
                diamondSize = diamondSize,
                wireThickness = wireThickness,
                postRadius = postRadius,
                postExtent = ComputePostExtent(),
                topRail = topRail,
                bottomWire = bottomWire,
                barbedStrandCount = barbedStrandCount,
                barbedStrandSpacing = barbedStrandSpacing,
                barbSpacing = barbSpacing,
                barbSize = barbSize,
                closingPost = index == total - 1,
                leanX = info.leanX,
                leanZ = info.leanZ,
                bowSag = info.bowSag,
                droopSag = info.droopSag,
                rustAmount = info.rustAmount,
                holes = info.holes,
            };

            var light = new FenceLightConfig
            {
                installed = info.hasLight,
                lit = info.lightLit,
                pattern = info.hasLight ? lightPattern : FenceLightPattern.Off,
                color = warningLightColor,
                blinkHz = blinkHz,
                range = lightRange,
                intensity = lightIntensity,
                emissionIntensity = lightEmission,
                glowSize = lightGlowSize,
                glowIntensity = lightGlowIntensity,
            };

            segment.Configure(index, settings, segmentHealth, metalMaterial, lampMaterial, light, generateColliders, info.toppleAngle);
        }

        /// <summary>立柱要高出网面顶部一截，用来挂刺绳。</summary>
        private float ComputePostExtent()
        {
            float strands = Mathf.Clamp(barbedStrandCount, 0, 3);
            return Mathf.Max(0.12f, 0.14f + strands * Mathf.Max(0.06f, barbedStrandSpacing));
        }

        private FenceSegment CreateSegment(int index)
        {
            var segmentObject = new GameObject($"{SegmentPrefix}{index:000}");
            segmentObject.transform.SetParent(transform, false);
            return segmentObject.AddComponent<FenceSegment>();
        }

        #endregion

        #region 材质

        private void EnsureMaterials()
        {
            if (metalMaterial == null) metalMaterial = LoadMaterial("Fence_Steel");
            if (lampMaterial == null) lampMaterial = LoadMaterial("Fence_Lamp");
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

        #region 生命周期

        private void Reset()
        {
            points = new List<Vector3>
            {
                new Vector3(-6f, 0f, 0f),
                new Vector3(6f, 0f, 0f),
            };

#if UNITY_EDITOR
            // 新建对象时直接生成一段，省得先手动重建
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this == null) return;
                Rebuild();
            };
#endif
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

        private static float Hash01(int a, int b)
        {
            unchecked
            {
                int h = a * 1103515245 + b * 12345;
                h ^= h >> 13;
                h *= 1274126177;
                h ^= h >> 16;
                return (h & 0x7FFFFFFF) / (float)int.MaxValue;
            }
        }

        private static void DestroySafely(Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }
    }
}
