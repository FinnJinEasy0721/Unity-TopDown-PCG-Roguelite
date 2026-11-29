using System;
using System.Collections.Generic;
using UnityEngine;

namespace TopDown.Environment
{
    /// <summary>一棵树从参数到网格的全部输入。同一份设置 + 同一个种子永远生成同一棵树。</summary>
    [Serializable]
    public struct TreeBuildSettings
    {
        public TreeKind kind;
        public int seed;

        [Tooltip("总高（米），从地面到树梢")]
        public float height;

        [Tooltip("树干根部半径（米）")]
        public float trunkRadius;

        [Tooltip("冠幅倍率")]
        public float canopyScale;

        [Tooltip("枝叶密度倍率")]
        public float foliageDensity;

        [Tooltip("主干倾斜程度（0 = 笔直）")]
        public float trunkLean;

        public Color barkColor;
        public Color leafColor;
    }

    /// <summary>
    /// 把树的参数变成网格：阔叶（分层球形叶簇）、针叶（塔形层叠锥）、
    /// 枯树（递归扭曲裸枝）、棕榈（弯曲树干 + 羽状叶）、灌木（低矮灌丛）。
    /// 纯几何、无贴图，颜色全部写进顶点色；原点在树干根部中心，+Y 向上。
    /// </summary>
    public static class TreeMeshBuilder
    {
        private const int TrunkSides = 8;

        public static void Build(in TreeBuildSettings settings, TreeMeshData data)
        {
            if (data == null) return;

            data.Clear();

            float height = Mathf.Clamp(settings.height, 0.2f, 40f);
            var random = new System.Random(settings.seed == 0 ? 1 : settings.seed);

            switch (settings.kind)
            {
                case TreeKind.Conifer:
                    BuildConifer(settings, data, random, height);
                    break;
                case TreeKind.DeadTree:
                    BuildDeadTree(settings, data, random, height);
                    break;
                case TreeKind.Palm:
                    BuildPalm(settings, data, random, height);
                    break;
                case TreeKind.Bush:
                    BuildBush(settings, data, random, height);
                    break;
                default:
                    BuildBroadleaf(settings, data, random, height);
                    break;
            }
        }

        #region 阔叶树

        private static void BuildBroadleaf(in TreeBuildSettings settings, TreeMeshData data, System.Random random, float height)
        {
            float trunkHeight = height * Range(random, 0.40f, 0.54f);
            float radius = Mathf.Max(0.035f, settings.trunkRadius);

            data.TrunkHeight = trunkHeight;
            data.TrunkRadius = radius;

            Color bark = settings.barkColor;
            Color leaf = settings.leafColor;

            // 主干：四段折线，整体朝一侧倾斜、中段再弯一下
            Vector3 leanDirection = RandomHorizontal(random);
            float lean = trunkHeight * 0.07f * Mathf.Clamp01(settings.trunkLean) * Range(random, 0.5f, 1.2f);
            Vector3 bendDirection = RandomHorizontal(random);
            var trunkCenters = new Vector3[4];

            for (int i = 0; i < 4; i++)
            {
                float t = i / 3f;
                Vector3 offset = leanDirection * (lean * t * t)
                                 + bendDirection * (lean * 0.55f * Mathf.Sin(t * Mathf.PI));
                trunkCenters[i] = new Vector3(offset.x, trunkHeight * t, offset.z);
            }

            AddTaperedTube(data, trunkCenters, radius, radius * 0.52f, TrunkSides,
                Vary(bark, random, 0.05f), Vary(bark, random, 0.06f), true, true, 0.035f);

            // 根部板根：几条短粗的隆起，让树不至于像插在地上的棍子
            int rootCount = Mathf.RoundToInt(Range(random, 3f, 5f));
            for (int i = 0; i < rootCount; i++)
            {
                float angle = (i + Range(random, -0.28f, 0.28f)) * Mathf.PI * 2f / rootCount;
                Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 start = direction * (radius * 0.55f) + Vector3.up * (radius * 1.15f);
                Vector3 middle = direction * (radius * 1.35f) + Vector3.up * (radius * 0.6f);
                Vector3 end = direction * (radius * 2.6f) + Vector3.up * 0.01f;

                AddTaperedTube(data, new[] { start, middle, end },
                    radius * 0.5f, radius * 0.14f, 5,
                    Vary(bark, random, 0.05f), Vary(bark, random, 0.08f), false, false);
            }

            // 主枝
            Vector3 trunkTop = trunkCenters[3];
            int branchCount = Mathf.Clamp(
                Mathf.RoundToInt(Range(random, 3f, 5.5f) * Mathf.Max(0.35f, settings.foliageDensity)), 2, 7);
            var branchTips = new List<Vector3>(branchCount);

            for (int i = 0; i < branchCount; i++)
            {
                float t = Range(random, 0.52f, 0.96f);
                Vector3 origin = SamplePolyline(trunkCenters, t);

                float yaw = i * 360f / branchCount + Range(random, -28f, 28f);
                Vector3 horizontal = new Vector3(
                    Mathf.Cos(yaw * Mathf.Deg2Rad), 0f, Mathf.Sin(yaw * Mathf.Deg2Rad));
                float pitch = Range(random, 34f, 62f) * Mathf.Deg2Rad;
                Vector3 direction = (horizontal * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch)).normalized;

                float length = (height - trunkHeight) * Range(random, 0.45f, 0.9f);
                Vector3 end = origin + direction * length;
                Vector3 middle = Vector3.Lerp(origin, end, 0.55f) + Vector3.up * (length * 0.12f);

                float branchRadius = Mathf.Lerp(radius * 0.55f, radius * 0.26f, t);
                AddTaperedTube(data, new[] { origin, middle, end },
                    branchRadius, branchRadius * 0.55f, 6,
                    Vary(bark, random, 0.06f), Vary(bark, random, 0.08f), false, true);

                branchTips.Add(end);
            }

            // 叶簇：中心一大团 + 若干偏移团 + 枝端小团，形成不规则轮廓
            float crownRadius = (height - trunkHeight) * Range(random, 0.34f, 0.46f)
                                * Mathf.Clamp(settings.canopyScale, 0.3f, 2f);
            Vector3 crownCenter = trunkTop + Vector3.up * (crownRadius * 0.5f);

            AddBlob(data, crownCenter + Vector3.up * (crownRadius * 0.1f),
                new Vector3(crownRadius * 0.78f, crownRadius * 0.6f, crownRadius * 0.78f),
                9, 5, Vary(leaf, random, 0.06f), random, 0.16f);

            int blobCount = Mathf.Clamp(
                Mathf.RoundToInt(Range(random, 5f, 8.5f) * Mathf.Max(0.35f, settings.foliageDensity)), 4, 11);

            for (int i = 0; i < blobCount; i++)
            {
                Vector3 offset = new Vector3(
                    Range(random, -1f, 1f),
                    Range(random, -0.3f, 0.62f),
                    Range(random, -1f, 1f));
                offset = Vector3.Scale(offset, new Vector3(crownRadius * 0.95f, crownRadius * 0.62f, crownRadius * 0.95f));

                float blobRadius = crownRadius * Range(random, 0.32f, 0.52f);
                AddBlob(data, crownCenter + offset,
                    new Vector3(blobRadius, blobRadius * Range(random, 0.72f, 0.95f), blobRadius),
                    8, 4, Vary(leaf, random, 0.1f), random, 0.18f);
            }

            for (int i = 0; i < branchTips.Count; i++)
            {
                float blobRadius = crownRadius * Range(random, 0.28f, 0.44f);
                AddBlob(data, branchTips[i] + Vector3.up * (blobRadius * 0.4f),
                    new Vector3(blobRadius, blobRadius * 0.82f, blobRadius),
                    7, 4, Vary(leaf, random, 0.12f), random, 0.2f);
            }
        }

        #endregion

        #region 针叶树

        private static void BuildConifer(in TreeBuildSettings settings, TreeMeshData data, System.Random random, float height)
        {
            float trunkHeight = height * 0.98f;
            float radius = Mathf.Max(0.03f, settings.trunkRadius);

            data.TrunkHeight = trunkHeight;
            data.TrunkRadius = radius;

            Color bark = settings.barkColor;
            Color leaf = settings.leafColor;

            AddTaperedTube(data,
                new[] { Vector3.zero, new Vector3(0f, trunkHeight * 0.5f, 0f), new Vector3(0f, trunkHeight, 0f) },
                radius, radius * 0.14f, 7,
                Vary(bark, random, 0.05f), Vary(bark, random, 0.06f), true, true, 0.03f);

            int layers = Mathf.Clamp(
                Mathf.RoundToInt(Range(random, 6.5f, 9f) * Mathf.Lerp(0.75f, 1.2f, Mathf.Clamp01(settings.foliageDensity / 1.6f))),
                5, 11);
            float baseY = height * Range(random, 0.11f, 0.17f);
            float topY = height * Range(random, 0.88f, 0.96f);
            float maxRadius = height * Range(random, 0.13f, 0.16f)
                              * Mathf.Clamp(settings.canopyScale, 0.3f, 2f);
            float spacing = Mathf.Max(0.12f, (topY - baseY) / layers);

            for (int i = 0; i < layers; i++)
            {
                float t = layers > 1 ? i / (layers - 1f) : 0f;
                float rimY = baseY + (topY - baseY) * t;
                float rimRadius = maxRadius * Mathf.Pow(1f - t * 0.92f, 0.82f) * Range(random, 0.94f, 1.06f);
                float apexY = rimY + spacing * Range(random, 1.6f, 2.2f);

                int sides = rimRadius > maxRadius * 0.55f ? 10 : 9;
                AddConeLayer(data, rimRadius, rimY, apexY, sides,
                    rimRadius * Range(random, 0.1f, 0.18f), Vary(leaf, random, 0.08f), random);
            }
        }

        #endregion

        #region 枯树

        private static void BuildDeadTree(in TreeBuildSettings settings, TreeMeshData data, System.Random random, float height)
        {
            float radius = Mathf.Max(0.04f, settings.trunkRadius);

            data.TrunkHeight = height * 0.6f;
            data.TrunkRadius = radius;

            Color bark = settings.barkColor;
            Vector3 leanDirection = RandomHorizontal(random);
            Vector3 direction = (Vector3.up + leanDirection * (Mathf.Clamp01(settings.trunkLean) * Range(random, 0.15f, 0.38f))).normalized;

            const int maxDepth = 4;
            float trunkLength = height * Range(random, 0.5f, 0.62f);
            BuildBranch(data, Vector3.zero, direction, trunkLength, radius, 0, maxDepth, bark, random);

            // 低处的残枝，让树干中段不至于光秃
            int stubs = Mathf.RoundToInt(Range(random, 2f, 4f));
            for (int i = 0; i < stubs; i++)
            {
                float t = Range(random, 0.15f, 0.6f);
                Vector3 origin = Vector3.up * (trunkLength * t)
                                 + leanDirection * (Mathf.Clamp01(settings.trunkLean) * trunkLength * t * t * 0.35f);
                Vector3 stubDirection = (RandomHorizontal(random) + Vector3.up * Range(random, 0.1f, 0.7f)).normalized;

                BuildBranch(data, origin, stubDirection,
                    height * Range(random, 0.1f, 0.19f), radius * Range(random, 0.24f, 0.4f),
                    maxDepth - 2, maxDepth, bark, random);
            }
        }

        private static void BuildBranch(
            TreeMeshData data,
            Vector3 start,
            Vector3 direction,
            float length,
            float radius,
            int depth,
            int maxDepth,
            Color bark,
            System.Random random)
        {
            if (length < 0.06f || radius < 0.006f) return;

            Vector3 perpendicular = Vector3.Cross(direction, RandomUnit(random));
            if (perpendicular.sqrMagnitude < 1e-6f) perpendicular = Vector3.right;
            perpendicular.Normalize();

            Vector3 end = start + direction * length;
            Vector3 middle = Vector3.Lerp(start, end, Range(random, 0.4f, 0.6f))
                             + perpendicular * (length * Range(random, -0.12f, 0.12f));

            int sides = depth == 0 ? 7 : 5;
            float endRadius = Mathf.Max(0.008f, radius * Range(random, 0.55f, 0.68f));

            AddTaperedTube(data, new[] { start, middle, end }, radius, endRadius, sides,
                Vary(bark, random, 0.05f), Vary(bark, random, 0.07f),
                depth == 0, depth >= maxDepth, 0.04f);

            if (depth >= maxDepth) return;

            int children = depth == 0
                ? Mathf.RoundToInt(Range(random, 3f, 4.4f))
                : (random.NextDouble() < 0.28 ? 1 : 2);

            for (int i = 0; i < children; i++)
            {
                Vector3 axis = Vector3.Cross(direction, RandomUnit(random));
                if (axis.sqrMagnitude < 1e-6f) axis = Vector3.right;
                axis.Normalize();

                float angle = Range(random, 22f, 52f);
                Vector3 childDirection = Quaternion.AngleAxis(angle, axis) * direction;

                // 枯枝也要往上长，别扎进地面
                childDirection = Vector3.Lerp(childDirection, Vector3.up, Range(random, 0.05f, 0.3f));
                if (childDirection.y < 0.05f)
                {
                    childDirection = (childDirection + Vector3.up * (0.05f - childDirection.y) * 4f).normalized;
                }
                else
                {
                    childDirection.Normalize();
                }

                BuildBranch(data, end, childDirection,
                    length * Range(random, 0.58f, 0.76f),
                    radius * Range(random, 0.5f, 0.66f),
                    depth + 1, maxDepth, bark, random);
            }
        }

        #endregion

        #region 棕榈

        private static void BuildPalm(in TreeBuildSettings settings, TreeMeshData data, System.Random random, float height)
        {
            float trunkHeight = height * Range(random, 0.80f, 0.88f);
            float radius = Mathf.Max(0.05f, settings.trunkRadius);

            data.TrunkHeight = trunkHeight;
            data.TrunkRadius = radius;

            Color bark = settings.barkColor;
            Color leaf = settings.leafColor;

            Vector3 lean = RandomHorizontal(random) * (trunkHeight * 0.1f * Mathf.Clamp01(settings.trunkLean));
            var centers = new Vector3[7];

            for (int i = 0; i < 7; i++)
            {
                float t = i / 6f;
                Vector3 sway = RandomHorizontal(random) * (trunkHeight * 0.006f * Mathf.Sin(t * Mathf.PI));
                Vector3 offset = lean * (t * t) + sway;
                centers[i] = new Vector3(offset.x, trunkHeight * t, offset.z);
            }

            AddTaperedTube(data, centers, radius, radius * 0.7f, 9,
                Vary(bark, random, 0.04f), Vary(bark, random, 0.05f), true, true, 0.09f);

            Vector3 crown = centers[6] + Vector3.up * (trunkHeight * 0.015f);
            AddBlob(data, crown,
                new Vector3(radius * 3.1f, radius * 2.3f, radius * 3.1f),
                8, 4, Vary(leaf, random, 0.08f), random, 0.14f);

            int fronds = Mathf.Clamp(
                Mathf.RoundToInt(Range(random, 8f, 12f) * Mathf.Lerp(0.7f, 1.2f, Mathf.Clamp01(settings.foliageDensity / 1.5f))),
                5, 14);
            float sizeScale = Mathf.Clamp(settings.canopyScale, 0.3f, 2f) * height / 8f;

            for (int i = 0; i < fronds; i++)
            {
                float yaw = i * 360f / fronds + Range(random, -14f, 14f);
                if (i % 2 == 1) yaw += 180f / fronds;

                Vector3 horizontal = new Vector3(
                    Mathf.Cos(yaw * Mathf.Deg2Rad), 0f, Mathf.Sin(yaw * Mathf.Deg2Rad));
                float pitch = Range(random, -12f, 42f);
                float length = Range(random, 1.7f, 2.5f) * sizeScale;
                float droop = Range(random, 0.35f, 0.9f);

                AddFrond(data, crown, horizontal, pitch, length, droop, leaf, random);
            }
        }

        /// <summary>一片羽状叶：叶轴沿抛物线弯曲，两侧沿叶轴长出一排三角形小叶。</summary>
        private static void AddFrond(
            TreeMeshData data,
            Vector3 crown,
            Vector3 horizontal,
            float pitchDegrees,
            float length,
            float droop,
            Color leafColor,
            System.Random random)
        {
            const int segments = 11;
            float pitch = pitchDegrees * Mathf.Deg2Rad;
            var rib = new Vector3[segments + 1];

            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                float rise = length * (Mathf.Sin(pitch) * t - droop * t * t);
                rib[i] = crown + horizontal * (length * t) + Vector3.up * rise;
            }

            Color vein = Vary(leafColor, random, 0.06f);
            AddTaperedTube(data, new[] { rib[0], rib[segments / 2], rib[segments] },
                length * 0.015f, length * 0.002f, 4, vein, vein, false, false);

            for (int i = 1; i <= segments; i++)
            {
                float t = i / (float)segments;
                Vector3 point = rib[i];
                Vector3 tangent = (rib[i] - rib[i - 1]).normalized;

                Vector3 side = Vector3.Cross(Vector3.up, tangent);
                if (side.sqrMagnitude < 1e-6f) continue;
                side.Normalize();

                // 叶尖也要留长度（t=1 时不归零），否则整片叶子末端光秃
                float taper = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t * 0.85f + 0.08f));
                float blade = length * 0.24f * Mathf.Max(0f, taper) * Range(random, 0.85f, 1.15f);
                float halfWidth = length * 0.045f;
                float stagger = i % 2 == 0 ? halfWidth * 0.6f : -halfWidth * 0.6f;

                for (int sideSign = -1; sideSign <= 1; sideSign += 2)
                {
                    Vector3 root = point + tangent * stagger;
                    Vector3 tip = point
                                  + side * (blade * sideSign)
                                  + tangent * (blade * 0.75f)
                                  + Vector3.down * (blade * 0.3f);

                    data.AddTriangleDoubleSided(TreePart.Foliage,
                        root - tangent * halfWidth, root + tangent * halfWidth, tip,
                        Vary(leafColor, random, 0.09f), Vector3.up);
                }
            }
        }

        #endregion

        #region 灌木

        private static void BuildBush(in TreeBuildSettings settings, TreeMeshData data, System.Random random, float height)
        {
            float radius = Mathf.Max(0.02f, settings.trunkRadius);

            data.TrunkHeight = height * 0.35f;
            data.TrunkRadius = radius;

            Color bark = settings.barkColor;
            Color leaf = settings.leafColor;

            int blobs = Mathf.Clamp(
                Mathf.RoundToInt(Range(random, 5f, 8f) * Mathf.Lerp(0.75f, 1.2f, Mathf.Clamp01(settings.foliageDensity / 1.5f))),
                4, 10);
            float spread = height * 0.42f * Mathf.Clamp(settings.canopyScale, 0.3f, 2f);

            for (int i = 0; i < blobs; i++)
            {
                float angle = i * Mathf.PI * 2f / blobs + Range(random, -0.5f, 0.5f);
                float distance = i == 0 ? 0f : spread * Range(random, 0.25f, 1f);
                Vector3 center = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance
                                 + Vector3.up * (height * Range(random, 0.32f, 0.58f));

                float blobRadius = height * Range(random, 0.26f, 0.4f);
                AddBlob(data, center,
                    new Vector3(blobRadius, blobRadius * Range(random, 0.7f, 0.95f), blobRadius),
                    7, 4, Vary(leaf, random, 0.1f), random, 0.2f);
            }

            int twigs = Mathf.RoundToInt(Range(random, 2f, 4f));
            for (int i = 0; i < twigs; i++)
            {
                float angle = Range(random, 0f, Mathf.PI * 2f);
                Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 start = Vector3.up * (height * 0.05f);
                Vector3 end = direction * (height * Range(random, 0.18f, 0.35f))
                              + Vector3.up * (height * Range(random, 0.25f, 0.5f));

                AddTaperedTube(data, new[] { start, Vector3.Lerp(start, end, 0.6f), end },
                    radius, radius * 0.4f, 4,
                    Vary(bark, random, 0.06f), Vary(bark, random, 0.08f), false, false);
            }
        }

        #endregion

        #region 基础几何

        /// <summary>
        /// 沿折线扫掠一根带锥度的圆管（树干/枝条/叶轴）。
        /// 每个侧面单独写 4 个顶点，所以是硬边低多边形管。
        /// </summary>
        private static void AddTaperedTube(
            TreeMeshData data,
            IReadOnlyList<Vector3> centers,
            float startRadius,
            float endRadius,
            int sides,
            Color startColor,
            Color endColor,
            bool capStart,
            bool capEnd,
            float bandVariation = 0f)
        {
            if (centers == null || centers.Count < 2) return;

            int rings = centers.Count;

            for (int ring = 0; ring < rings - 1; ring++)
            {
                Vector3 a = centers[ring];
                Vector3 b = centers[ring + 1];
                Vector3 axis = b - a;
                if (axis.sqrMagnitude < 1e-6f) continue;
                axis.Normalize();

                BuildBasis(axis, out Vector3 right, out Vector3 up);

                float t0 = ring / (float)(rings - 1);
                float t1 = (ring + 1) / (float)(rings - 1);
                float radius0 = Mathf.Lerp(startRadius, endRadius, t0);
                float radius1 = Mathf.Lerp(startRadius, endRadius, t1);
                Color color = Vary(Color.Lerp(startColor, endColor, (t0 + t1) * 0.5f), bandVariation, ring * 977 + 13);

                for (int i = 0; i < sides; i++)
                {
                    float angle0 = i * Mathf.PI * 2f / sides;
                    float angle1 = (i + 1) * Mathf.PI * 2f / sides;

                    Vector3 normal0 = right * Mathf.Cos(angle0) + up * Mathf.Sin(angle0);
                    Vector3 normal1 = right * Mathf.Cos(angle1) + up * Mathf.Sin(angle1);

                    Vector3 p00 = a + normal0 * radius0;
                    Vector3 p01 = a + normal1 * radius0;
                    Vector3 p11 = b + normal1 * radius1;
                    Vector3 p10 = b + normal0 * radius1;

                    data.AddQuad(TreePart.Bark, p00, p01, p11, p10, color, normal0 + normal1);
                }
            }

            if (capStart && startRadius > 0.001f)
            {
                AddCap(data, centers[0], (centers[0] - centers[1]).normalized, startRadius, sides,
                    Color.Lerp(startColor, endColor, 0f));
            }

            if (capEnd && endRadius > 0.001f)
            {
                AddCap(data, centers[rings - 1], (centers[rings - 1] - centers[rings - 2]).normalized, endRadius, sides,
                    Color.Lerp(startColor, endColor, 1f));
            }
        }

        private static void AddCap(TreeMeshData data, Vector3 center, Vector3 normal, float radius, int sides, Color color)
        {
            BuildBasis(normal, out Vector3 right, out Vector3 up);

            for (int i = 0; i < sides; i++)
            {
                float angle0 = i * Mathf.PI * 2f / sides;
                float angle1 = (i + 1) * Mathf.PI * 2f / sides;

                Vector3 p0 = center + (right * Mathf.Cos(angle0) + up * Mathf.Sin(angle0)) * radius;
                Vector3 p1 = center + (right * Mathf.Cos(angle1) + up * Mathf.Sin(angle1)) * radius;

                data.AddTriangle(TreePart.Bark, center, p0, p1, color, normal);
            }
        }

        /// <summary>
        /// 一个不规则的低多边形叶团：经纬球，每个顶点带半径抖动，面颜色再做色差。
        /// 面的法线由几何直接算，所以观感是硬边多面体。
        /// </summary>
        private static void AddBlob(
            TreeMeshData data,
            Vector3 center,
            Vector3 radius,
            int lonSegments,
            int latSegments,
            Color baseColor,
            System.Random random,
            float jitter)
        {
            lonSegments = Mathf.Max(4, lonSegments);
            latSegments = Mathf.Max(2, latSegments);

            int rows = latSegments + 1;
            var points = new Vector3[rows, lonSegments];

            for (int row = 0; row < rows; row++)
            {
                float v = row / (float)latSegments;
                float theta = Mathf.PI * (v - 0.5f);
                float ringRadius = Mathf.Cos(theta);
                float ringHeight = Mathf.Sin(theta);

                for (int column = 0; column < lonSegments; column++)
                {
                    float phi = Mathf.PI * 2f * column / lonSegments;
                    float jx = 1f + Range(random, -1f, 1f) * jitter;
                    float jy = 1f + Range(random, -1f, 1f) * jitter;
                    float jz = 1f + Range(random, -1f, 1f) * jitter;

                    points[row, column] = center + new Vector3(
                        Mathf.Cos(phi) * ringRadius * radius.x * jx,
                        ringHeight * radius.y * jy,
                        Mathf.Sin(phi) * ringRadius * radius.z * jz);
                }
            }

            for (int row = 0; row < latSegments; row++)
            {
                for (int column = 0; column < lonSegments; column++)
                {
                    int next = (column + 1) % lonSegments;

                    Vector3 a = points[row, column];
                    Vector3 b = points[row + 1, column];
                    Vector3 c = points[row + 1, next];
                    Vector3 d = points[row, next];

                    Vector3 outward = (a + b + c + d) * 0.25f - center;
                    Color color = Vary(baseColor, random, 0.08f);

                    if (row == 0)
                    {
                        data.AddTriangle(TreePart.Foliage, a, b, c, color, outward);
                    }
                    else if (row == latSegments - 1)
                    {
                        data.AddTriangle(TreePart.Foliage, a, b, d, color, outward);
                    }
                    else
                    {
                        data.AddQuad(TreePart.Foliage, a, b, c, d, color, outward);
                    }
                }
            }
        }

        /// <summary>塔形层叠针叶的一层：锯齿状边缘 + 略下垂的锥面。</summary>
        private static void AddConeLayer(
            TreeMeshData data,
            float rimRadius,
            float rimY,
            float apexY,
            int sides,
            float droop,
            Color color,
            System.Random random)
        {
            float startAngle = Range(random, 0f, Mathf.PI * 2f);
            Vector3 apex = new Vector3(0f, apexY, 0f);
            var rim = new Vector3[sides];

            for (int i = 0; i < sides; i++)
            {
                float angle = startAngle + i * Mathf.PI * 2f / sides;
                float radius = rimRadius * Range(random, 0.82f, 1.18f);
                float y = rimY - droop * Range(random, 0.4f, 1f);
                rim[i] = new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);
            }

            for (int i = 0; i < sides; i++)
            {
                Vector3 p0 = rim[i];
                Vector3 p1 = rim[(i + 1) % sides];
                Vector3 outward = (p0 + p1) * 0.5f;
                outward.y = 0f;
                outward += Vector3.up * 0.55f;

                data.AddTriangle(TreePart.Foliage, p0, p1, apex, Vary(color, random, 0.08f), outward);
            }
        }

        private static void BuildBasis(Vector3 axis, out Vector3 right, out Vector3 up)
        {
            Vector3 reference = Mathf.Abs(Vector3.Dot(axis, Vector3.up)) > 0.98f
                ? Vector3.forward
                : Vector3.up;

            right = Vector3.Cross(reference, axis).normalized;
            if (right.sqrMagnitude < 1e-6f) right = Vector3.right;
            up = Vector3.Cross(axis, right).normalized;
        }

        private static Vector3 SamplePolyline(IReadOnlyList<Vector3> points, float t)
        {
            float scaled = Mathf.Clamp01(t) * (points.Count - 1);
            int index = Mathf.Clamp(Mathf.FloorToInt(scaled), 0, points.Count - 2);
            return Vector3.Lerp(points[index], points[index + 1], scaled - index);
        }

        #endregion

        #region 随机与配色

        private static float Range(System.Random random, float min, float max)
        {
            return min + (float)random.NextDouble() * (max - min);
        }

        private static Vector3 RandomHorizontal(System.Random random)
        {
            float angle = Range(random, 0f, Mathf.PI * 2f);
            return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        }

        private static Vector3 RandomUnit(System.Random random)
        {
            float z = Range(random, -1f, 1f);
            float angle = Range(random, 0f, Mathf.PI * 2f);
            float radius = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
            return new Vector3(Mathf.Cos(angle) * radius, z, Mathf.Sin(angle) * radius);
        }

        private static Color Vary(Color color, System.Random random, float amount)
        {
            return Vary(color, amount, random.Next());
        }

        /// <summary>按固定数额做明暗/轻微色相浮动；用整数种子保证同一棵树每次重建完全一致。</summary>
        private static Color Vary(Color color, float amount, int seed)
        {
            if (amount <= 0f) return color;

            float hash = Hash01(seed);
            float factor = 1f + (hash * 2f - 1f) * amount;

            // 一点点色相偏移，避免整棵树颜色死板
            float warm = Hash01(seed * 31 + 7) - 0.5f;
            return new Color(
                Mathf.Clamp01(color.r * factor * (1f + warm * amount * 0.6f)),
                Mathf.Clamp01(color.g * factor),
                Mathf.Clamp01(color.b * factor * (1f - warm * amount * 0.5f)),
                color.a);
        }

        private static float Hash01(int value)
        {
            unchecked
            {
                int h = value * 1103515245 + 12345;
                h ^= h >> 13;
                h *= 1274126177;
                h ^= h >> 16;
                return (h & 0x7FFFFFFF) / (float)int.MaxValue;
            }
        }

        #endregion
    }
}
