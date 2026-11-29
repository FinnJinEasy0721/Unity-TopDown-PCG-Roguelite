using System;
using System.Collections.Generic;
using UnityEngine;

namespace TopDown.Environment
{
    /// <summary>
    /// 网面上的破洞：椭圆区域。坐标是段内局部空间的 (x = 沿段方向的距离, y = 高度)。
    /// 钢丝在线段层面按椭圆裁剪，破洞边缘就是断掉的钢丝切口。
    /// </summary>
    [Serializable]
    public struct FenceHole
    {
        [Tooltip("椭圆中心：x = 沿段方向的距离，y = 高度（米）")]
        public Vector2 center;

        [Tooltip("椭圆半径：x = 沿段方向，y = 竖直（米）")]
        public Vector2 radius;

        [Tooltip("椭圆在段平面内的旋转（弧度）")]
        public float rotation;
    }

    /// <summary>
    /// 一段铁丝网的完整生成参数。整份保存在 <see cref="FenceSegment"/> 上，
    /// 所以运行时打断某一段不需要父级参与，也不需要重新采样整条路径。
    /// </summary>
    [Serializable]
    public struct FenceBuildSettings
    {
        [Tooltip("本段长度（米）")]
        public float length;

        [Tooltip("网面高度（米）")]
        public float height;

        [Tooltip("菱形网格的横向尺寸（米）：越小钢丝越密、顶点越多")]
        public float diamondSize;

        [Tooltip("钢丝直径（米）")]
        public float wireThickness;

        [Tooltip("立柱半径（米）")]
        public float postRadius;

        [Tooltip("立柱高出网面顶部的长度（米），刺绳挂在这一段上")]
        public float postExtent;

        [Tooltip("是否在网面顶部加一根水平横杆")]
        public bool topRail;

        [Tooltip("是否在网面底部加一根拉紧钢丝")]
        public bool bottomWire;

        [Tooltip("顶部刺绳股数（0~3）")]
        public int barbedStrandCount;

        [Tooltip("刺绳之间的竖直间距（米）")]
        public float barbedStrandSpacing;

        [Tooltip("刺绳上倒刺的间距（米）")]
        public float barbSpacing;

        [Tooltip("倒刺长度（米）")]
        public float barbSize;

        [Tooltip("是否在本段末端补一根立柱（最后一段用）")]
        public bool closingPost;

        [Tooltip("柱顶沿段法线方向的偏移（米）：立柱歪斜")]
        public float leanX;

        [Tooltip("柱顶沿段方向方向的偏移（米）")]
        public float leanZ;

        [Tooltip("网面向内（法线方向）的弧度（米）")]
        public float bowSag;

        [Tooltip("顶边下垂量（米）")]
        public float droopSag;

        [Tooltip("锈蚀基准值（0~1），配合顶点位置生成明暗与颜色变化")]
        public float rustAmount;

        [Tooltip("破洞列表")]
        public List<FenceHole> holes;
    }

    /// <summary>铁丝网网格缓冲：顶点/法线/UV/顶点色/三角形攒够后一次性交给 Mesh。</summary>
    public sealed class FenceMeshData
    {
        public readonly List<Vector3> Vertices = new List<Vector3>();
        public readonly List<Vector3> Normals = new List<Vector3>();
        public readonly List<Vector2> Uvs = new List<Vector2>();
        public readonly List<Color> Colors = new List<Color>();
        public readonly List<int> Triangles = new List<int>();

        public bool IsEmpty => Vertices.Count == 0;

        public void Clear()
        {
            Vertices.Clear();
            Normals.Clear();
            Uvs.Clear();
            Colors.Clear();
            Triangles.Clear();
        }

        /// <summary>追加一个四边形，三角形绕序按期望法线自动选择。</summary>
        public void AddQuad(
            Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector3 normal,
            Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD,
            Color color)
        {
            int index = Vertices.Count;

            Vertices.Add(a);
            Vertices.Add(b);
            Vertices.Add(c);
            Vertices.Add(d);

            Normals.Add(normal);
            Normals.Add(normal);
            Normals.Add(normal);
            Normals.Add(normal);

            Uvs.Add(uvA);
            Uvs.Add(uvB);
            Uvs.Add(uvC);
            Uvs.Add(uvD);

            Colors.Add(color);
            Colors.Add(color);
            Colors.Add(color);
            Colors.Add(color);

            if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) >= 0f)
            {
                Triangles.Add(index);
                Triangles.Add(index + 1);
                Triangles.Add(index + 2);
                Triangles.Add(index);
                Triangles.Add(index + 2);
                Triangles.Add(index + 3);
            }
            else
            {
                Triangles.Add(index);
                Triangles.Add(index + 2);
                Triangles.Add(index + 1);
                Triangles.Add(index);
                Triangles.Add(index + 3);
                Triangles.Add(index + 2);
            }
        }

        /// <summary>正反两面各加一份，单面薄片从两侧都能看到且有正确法线。</summary>
        public void AddQuadDoubleSided(
            Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector3 normal,
            Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD,
            Color color)
        {
            AddQuad(a, b, c, d, normal, uvA, uvB, uvC, uvD, color);

            // 背面：顶点顺序反过来、法线取反
            Color faceColor = color;
            AddQuad(a, d, c, b, -normal, uvA, uvD, uvC, uvB, faceColor);
        }

        public void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Vector3 normal, Vector2 uvA, Vector2 uvB, Vector2 uvC, Color color)
        {
            int index = Vertices.Count;

            Vertices.Add(a);
            Vertices.Add(b);
            Vertices.Add(c);
            Normals.Add(normal);
            Normals.Add(normal);
            Normals.Add(normal);
            Uvs.Add(uvA);
            Uvs.Add(uvB);
            Uvs.Add(uvC);
            Colors.Add(color);
            Colors.Add(color);
            Colors.Add(color);

            if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) >= 0f)
            {
                Triangles.Add(index);
                Triangles.Add(index + 1);
                Triangles.Add(index + 2);
            }
            else
            {
                Triangles.Add(index);
                Triangles.Add(index + 2);
                Triangles.Add(index + 1);
            }
        }
    }

    /// <summary>
    /// 把一段铁丝网的参数变成网格：立柱、菱形钢丝网、上下横杆、顶部刺绳。
    /// 纯几何，不碰场景对象；段内局部空间约定 +Z 为沿段方向、+X 为段法线、+Y 向上。
    /// </summary>
    public static class FenceMeshBuilder
    {
        private const int PostSides = 8;
        private const int RailSides = 6;
        private const int WireSides = 5;

        /// <summary>网格沿长度方向的切段长度：越大顶点越少、下垂曲线越折。</summary>
        private const float ChunkLength = 0.7f;

        private static readonly List<Vector2> intervalBuffer = new List<Vector2>();

        public static void Build(in FenceBuildSettings settings, FenceMeshData data)
        {
            if (data == null) return;

            data.Clear();

            float length = Mathf.Max(0.2f, settings.length);

            // 1. 立柱先建，后面所有"面板"顶点都从 panelStart 开始做弯曲/倾斜变形
            AddPost(data, settings, 0f);
            if (settings.closingPost) AddPost(data, settings, length);

            int panelStart = data.Vertices.Count;

            // 2. 菱形钢丝网
            AddChainLink(data, settings);

            // 3. 上下横杆
            if (settings.topRail)
            {
                AddRail(data, settings, settings.height, Mathf.Max(0.008f, settings.postRadius * 0.55f));
            }

            if (settings.bottomWire)
            {
                AddRail(data, settings, 0.06f, Mathf.Max(0.005f, settings.wireThickness * 0.9f));
            }

            // 4. 顶部刺绳
            AddBarbedWire(data, settings);

            // 5. 面板整体变形（弧垂/下垂/柱顶倾斜）
            DeformPanel(data, panelStart, settings);
        }

        #region 变形与颜色

        private static void DeformPanel(FenceMeshData data, int start, in FenceBuildSettings settings)
        {
            float length = Mathf.Max(0.2f, settings.length);
            float height = Mathf.Max(0.2f, settings.height);

            for (int i = start; i < data.Vertices.Count; i++)
            {
                Vector3 vertex = data.Vertices[i];
                float t = Mathf.Clamp01(vertex.z / length);
                float upRatio = Mathf.Clamp01(vertex.y / height);
                float curve = Mathf.Sin(Mathf.PI * t);

                // 向内弧垂：中间最鼓、越高越明显
                vertex.x += settings.bowSag * curve * (0.25f + 0.75f * upRatio);

                // 顶边下垂：只有上部跟着掉
                vertex.y -= settings.droopSag * curve * upRatio * upRatio;

                // 柱顶倾斜：面板随高度线性剪切
                vertex.x += settings.leanX * upRatio;
                vertex.z += settings.leanZ * upRatio;

                data.Vertices[i] = vertex;
            }
        }

        /// <summary>
        /// 顶点锈蚀值：贴着地面的部分最锈，往上逐渐干净，再叠一层低频噪声做出成片的锈斑。
        /// 最终由着色器把锈斑贴图按这个值混合上去。
        /// </summary>
        private static Color RustColor(in FenceBuildSettings settings, float z, float y, float bias)
        {
            float heightRatio = Mathf.Clamp01(y / Mathf.Max(0.2f, settings.height));
            float patch = Mathf.PerlinNoise(z * 2.3f + 11.3f, y * 2.3f + 5.9f);

            // 底部（接地、积水）锈得最厉害，往上按高度快速衰减
            float ground = Mathf.Pow(1f - heightRatio, 3f);

            float rust = settings.rustAmount
                         * (0.15f + 0.8f * ground)
                         * (0.55f + 0.85f * patch)
                         * bias;

            rust = Mathf.Clamp01(rust);
            return new Color(rust, rust, rust, 1f);
        }

        #endregion

        #region 立柱与横杆

        private static void AddPost(FenceMeshData data, in FenceBuildSettings settings, float z)
        {
            float bodyHeight = Mathf.Max(0.2f, settings.height);
            float totalHeight = bodyHeight + Mathf.Max(0.05f, settings.postExtent);
            float radius = Mathf.Max(0.008f, settings.postRadius);

            Vector3 bottom = new Vector3(0f, 0f, z);
            Vector3 top = new Vector3(settings.leanX, totalHeight, z + settings.leanZ);
            Vector3 middle = Vector3.Lerp(bottom, top, 0.5f);

            Color color = RustColor(settings, z, bodyHeight * 0.4f, 0.85f);
            AddTube(data, new[] { bottom, middle, top }, radius, PostSides, color, true);
        }

        private static void AddRail(FenceMeshData data, in FenceBuildSettings settings, float y, float radius)
        {
            float length = Mathf.Max(0.2f, settings.length);
            Color color = RustColor(settings, 0f, y, 1f);

            // 三段让横杆也能跟随弧垂/下垂变形
            Vector3 a = new Vector3(0f, y, 0f);
            Vector3 b = new Vector3(0f, y, length * 0.5f);
            Vector3 c = new Vector3(0f, y, length);

            AddTube(data, new[] { a, b, c }, radius, RailSides, color, true);
        }

        /// <summary>沿折线扫掠一根圆管（立柱/横杆/刺绳都用它）。</summary>
        private static void AddTube(
            FenceMeshData data,
            IReadOnlyList<Vector3> centers,
            float radius,
            int sides,
            Color color,
            bool capped)
        {
            if (centers == null || centers.Count < 2 || radius <= 0f) return;

            Vector3 firstAxis = centers[1] - centers[0];
            if (firstAxis.sqrMagnitude < 1e-8f) return;

            BuildBasis(firstAxis.normalized, out Vector3 right, out Vector3 up);

            int rings = centers.Count;
            for (int ring = 0; ring < rings - 1; ring++)
            {
                Vector3 p0 = centers[ring];
                Vector3 p1 = centers[ring + 1];
                float v0 = ring / (float)(rings - 1);
                float v1 = (ring + 1) / (float)(rings - 1);

                for (int i = 0; i < sides; i++)
                {
                    float a0 = i * Mathf.PI * 2f / sides;
                    float a1 = (i + 1) * Mathf.PI * 2f / sides;

                    Vector3 n0 = right * Mathf.Cos(a0) + up * Mathf.Sin(a0);
                    Vector3 n1 = right * Mathf.Cos(a1) + up * Mathf.Sin(a1);
                    Vector3 normal = (n0 + n1).sqrMagnitude > 1e-6f ? (n0 + n1).normalized : n0;

                    data.AddQuad(
                        p0 + n0 * radius, p0 + n1 * radius,
                        p1 + n1 * radius, p1 + n0 * radius,
                        normal,
                        new Vector2(i / (float)sides, v0),
                        new Vector2((i + 1) / (float)sides, v0),
                        new Vector2((i + 1) / (float)sides, v1),
                        new Vector2(i / (float)sides, v1),
                        color);
                }
            }

            if (!capped) return;

            AddTubeCap(data, centers[0], (centers[0] - centers[1]).normalized, radius, sides, right, up, color);
            AddTubeCap(data, centers[rings - 1], (centers[rings - 1] - centers[rings - 2]).normalized, radius, sides, right, up, color);
        }

        private static void AddTubeCap(
            FenceMeshData data,
            Vector3 center,
            Vector3 normal,
            float radius,
            int sides,
            Vector3 right,
            Vector3 up,
            Color color)
        {
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;

                Vector3 p0 = center + (right * Mathf.Cos(a0) + up * Mathf.Sin(a0)) * radius;
                Vector3 p1 = center + (right * Mathf.Cos(a1) + up * Mathf.Sin(a1)) * radius;

                data.AddTriangle(center, p0, p1, normal,
                    new Vector2(0.5f, 0.5f),
                    new Vector2(0.5f + Mathf.Cos(a0) * 0.5f, 0.5f + Mathf.Sin(a0) * 0.5f),
                    new Vector2(0.5f + Mathf.Cos(a1) * 0.5f, 0.5f + Mathf.Sin(a1) * 0.5f),
                    color);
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

        #endregion

        #region 菱形钢丝网

        private static void AddChainLink(FenceMeshData data, in FenceBuildSettings settings)
        {
            float length = Mathf.Max(0.2f, settings.length);
            float height = Mathf.Max(0.2f, settings.height);
            float spacing = Mathf.Max(0.04f, settings.diamondSize);
            float half = Mathf.Max(0.0015f, settings.wireThickness * 0.5f);

            const float bottom = 0.03f;
            float top = height;

            // 两族斜线：+45°（y - x = c）与 -45°（y + x = c），交叉即菱形网眼
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float cMin = sign > 0 ? bottom - length : bottom;
                float cMax = sign > 0 ? top : top + length;

                for (float c = cMin; c <= cMax + 0.0001f; c += spacing)
                {
                    float x0;
                    float x1;
                    float y0;
                    float y1;

                    if (sign > 0)
                    {
                        // y = x + c
                        x0 = Mathf.Max(0f, bottom - c);
                        x1 = Mathf.Min(length, top - c);
                        y0 = x0 + c;
                        y1 = x1 + c;
                    }
                    else
                    {
                        // y = -x + c
                        x0 = Mathf.Max(0f, c - top);
                        x1 = Mathf.Min(length, c - bottom);
                        y0 = c - x0;
                        y1 = c - x1;
                    }

                    if (x1 - x0 < 0.02f) continue;

                    AddWireLine(data, settings, new Vector2(x0, y0), new Vector2(x1, y1), half, bottom);
                }
            }
        }

        /// <summary>一根斜钢丝：先按破洞裁剪成若干段，再按弧垂切段，最后加正反两面。</summary>
        private static void AddWireLine(
            FenceMeshData data,
            in FenceBuildSettings settings,
            Vector2 from,
            Vector2 to,
            float halfWidth,
            float bottom)
        {
            Vector2 delta = to - from;
            float length = delta.magnitude;
            if (length < 0.02f) return;

            Vector2 direction = delta / length;

            intervalBuffer.Clear();
            if (settings.holes != null)
            {
                for (int i = 0; i < settings.holes.Count; i++)
                {
                    if (TryGetHoleInterval(settings.holes[i], from, direction, length, out float start, out float end))
                    {
                        intervalBuffer.Add(new Vector2(start, end));
                    }
                }
            }

            intervalBuffer.Sort((a, b) => a.x.CompareTo(b.x));

            float cursor = 0f;
            for (int i = 0; i < intervalBuffer.Count; i++)
            {
                Vector2 interval = intervalBuffer[i];
                if (interval.x > cursor + 0.004f) AddWirePiece(data, settings, from, direction, cursor, interval.x, halfWidth, bottom);
                cursor = Mathf.Max(cursor, interval.y);
            }

            if (cursor < length - 0.004f) AddWirePiece(data, settings, from, direction, cursor, length, halfWidth, bottom);
        }

        private static void AddWirePiece(
            FenceMeshData data,
            in FenceBuildSettings settings,
            Vector2 origin,
            Vector2 direction,
            float start,
            float end,
            float halfWidth,
            float bottom)
        {
            float pieceLength = end - start;
            if (pieceLength < 0.005f) return;

            int chunks = Mathf.Max(1, Mathf.CeilToInt(pieceLength / ChunkLength));
            var centers = new Vector3[chunks + 1];

            for (int chunk = 0; chunk <= chunks; chunk++)
            {
                float t = start + pieceLength * chunk / chunks;
                centers[chunk] = ToLocal(origin + direction * t);
            }

            float midZ = origin.x + direction.x * (start + pieceLength * 0.5f);
            float midY = origin.y + direction.y * (start + pieceLength * 0.5f);
            Color color = RustColor(settings, midZ, Mathf.Max(bottom, midY), 1f);

            // 有真实厚度的方管：斜着看不会退化成一条线，俯视角下更清楚
            AddWireTube(data, centers, halfWidth, halfWidth * 0.8f, color);
        }

        /// <summary>
        /// 矩形截面的细方管（钢丝）：沿折线扫掠，四个侧面 + 两端封盖。
        /// 比「正反两片共面薄片」多一倍顶点，但任意角度都有实体感。
        /// </summary>
        private static void AddWireTube(
            FenceMeshData data,
            IReadOnlyList<Vector3> centers,
            float halfWidth,
            float halfDepth,
            Color color)
        {
            if (centers == null || centers.Count < 2) return;

            Vector3 firstAxis = centers[1] - centers[0];
            if (firstAxis.sqrMagnitude < 1e-8f) return;
            firstAxis.Normalize();

            // side = 面板法线方向（+X），depth 落在面板平面内
            Vector3 side = Vector3.right;
            Vector3 depth = Vector3.Cross(firstAxis, side);
            if (depth.sqrMagnitude < 1e-6f)
            {
                depth = Vector3.up;
            }

            depth.Normalize();

            Vector3[] corners =
            {
                side * halfWidth + depth * halfDepth,
                -side * halfWidth + depth * halfDepth,
                -side * halfWidth - depth * halfDepth,
                side * halfWidth - depth * halfDepth,
            };

            Vector3[] faceNormals =
            {
                (side + depth).normalized,
                (-side + depth).normalized,
                (-side - depth).normalized,
                (side - depth).normalized,
            };

            float u = 0f;
            for (int span = 0; span < centers.Count - 1; span++)
            {
                Vector3 a = centers[span];
                Vector3 b = centers[span + 1];
                float length = Vector3.Distance(a, b);
                if (length < 1e-5f) continue;

                float u0 = u / 0.35f;
                float u1 = (u + length) / 0.35f;

                for (int face = 0; face < 4; face++)
                {
                    Vector3 c0 = corners[face];
                    Vector3 c1 = corners[(face + 1) % 4];
                    float v0 = face / 4f;
                    float v1 = (face + 1) / 4f;

                    data.AddQuad(
                        a + c0, a + c1, b + c1, b + c0,
                        faceNormals[face],
                        new Vector2(u0, v0), new Vector2(u0, v1),
                        new Vector2(u1, v1), new Vector2(u1, v0),
                        color);
                }

                u += length;
            }

            Vector3 startCenter = centers[0];
            Vector3 endCenter = centers[centers.Count - 1];
            Vector3 startAxis = (centers[0] - centers[1]).normalized;
            Vector3 endAxis = (endCenter - centers[centers.Count - 2]).normalized;

            AddWireCap(data, startCenter, startAxis, corners, color);
            AddWireCap(data, endCenter, endAxis, corners, color);
        }

        private static void AddWireCap(
            FenceMeshData data,
            Vector3 center,
            Vector3 normal,
            Vector3[] corners,
            Color color)
        {
            Vector3 c0 = center + corners[0];
            Vector3 c1 = center + corners[1];
            Vector3 c2 = center + corners[2];
            Vector3 c3 = center + corners[3];

            data.AddQuad(c0, c1, c2, c3, normal,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f), color);
        }

        /// <summary>求线段与椭圆破洞的交集参数区间（沿线段长度方向）。</summary>
        private static bool TryGetHoleInterval(
            in FenceHole hole,
            Vector2 origin,
            Vector2 direction,
            float length,
            out float start,
            out float end)
        {
            start = 0f;
            end = 0f;

            float radiusX = Mathf.Max(0.01f, Mathf.Abs(hole.radius.x));
            float radiusY = Mathf.Max(0.01f, Mathf.Abs(hole.radius.y));

            float cos = Mathf.Cos(-hole.rotation);
            float sin = Mathf.Sin(-hole.rotation);

            Vector2 offset = origin - hole.center;
            Vector2 localOrigin = new Vector2(offset.x * cos - offset.y * sin, offset.x * sin + offset.y * cos);
            Vector2 localDirection = new Vector2(direction.x * cos - direction.y * sin, direction.x * sin + direction.y * cos);

            Vector2 point = new Vector2(localOrigin.x / radiusX, localOrigin.y / radiusY);
            Vector2 dir = new Vector2(localDirection.x / radiusX, localDirection.y / radiusY);

            float a = Vector2.Dot(dir, dir);
            if (a < 1e-8f) return false;

            float b = 2f * Vector2.Dot(point, dir);
            float c = Vector2.Dot(point, point) - 1f;
            float discriminant = b * b - 4f * a * c;
            if (discriminant <= 0f) return false;

            float root = Mathf.Sqrt(discriminant);
            float t0 = (-b - root) / (2f * a);
            float t1 = (-b + root) / (2f * a);

            start = Mathf.Max(0f, Mathf.Min(t0, t1));
            end = Mathf.Min(length, Mathf.Max(t0, t1));
            return end > start;
        }

        private static Vector3 ToLocal(Vector2 zy) => new Vector3(0f, zy.y, zy.x);

        #endregion

        #region 顶部刺绳

        private static void AddBarbedWire(FenceMeshData data, in FenceBuildSettings settings)
        {
            int strands = Mathf.Clamp(settings.barbedStrandCount, 0, 3);
            if (strands <= 0) return;

            float length = Mathf.Max(0.2f, settings.length);
            float spacing = Mathf.Max(0.06f, settings.barbedStrandSpacing);
            float sag = Mathf.Min(0.06f, length * 0.018f);
            float radius = Mathf.Max(0.0035f, settings.wireThickness * 0.75f);

            const int rings = 5;

            for (int strand = 0; strand < strands; strand++)
            {
                float baseHeight = settings.height + 0.1f + strand * spacing;
                Color color = RustColor(settings, 0f, baseHeight, 1.1f);

                var points = new Vector3[rings];
                for (int i = 0; i < rings; i++)
                {
                    float t = i / (rings - 1f);
                    float y = baseHeight - sag * Mathf.Sin(Mathf.PI * t);
                    points[i] = new Vector3(0f, y, length * t);
                }

                AddTube(data, points, radius, WireSides, color, true);

                float step = Mathf.Max(0.06f, settings.barbSpacing);
                for (float z = step * 0.5f; z < length; z += step)
                {
                    float t = z / length;
                    float y = baseHeight - sag * Mathf.Sin(Mathf.PI * t);
                    AddBarb(data, new Vector3(0f, y, z), settings, color);
                }
            }
        }

        /// <summary>倒刺：两根互相垂直的细片，从俯视/斜视都能看出来。</summary>
        private static void AddBarb(FenceMeshData data, Vector3 center, in FenceBuildSettings settings, Color color)
        {
            float half = Mathf.Max(0.02f, settings.barbSize) * 0.5f;
            float thickness = Mathf.Max(0.003f, settings.wireThickness * 0.7f);

            AddSpike(data, center, Vector3.up, half, thickness, color);
            AddSpike(data, center, Vector3.right, half, thickness, color);
        }

        private static void AddSpike(
            FenceMeshData data,
            Vector3 center,
            Vector3 direction,
            float half,
            float thickness,
            Color color)
        {
            Vector3 side = Vector3.Cross(direction, Vector3.forward);
            if (side.sqrMagnitude < 1e-6f) side = Vector3.right;
            side = side.normalized * (thickness * 0.5f);

            Vector3 a = center - direction * half;
            Vector3 b = center + direction * half;
            Vector3 normal = Vector3.Cross(direction, side).normalized;

            data.AddQuadDoubleSided(
                a - side, a + side, b + side, b - side, normal,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f),
                color);
        }

        #endregion

        #region 警灯灯箱

        /// <summary>警灯灯箱：一个长方体灯罩 + 一段伸向立柱的支架，原点在灯罩中心、+X 指向立柱。</summary>
        public static void BuildLamp(FenceMeshData data, float width, float height, float depth, float bracketLength)
        {
            if (data == null) return;

            data.Clear();
            Color color = Color.white;

            AddBox(data, Vector3.zero, new Vector3(width, height, depth), color);
            AddBox(data, new Vector3(bracketLength * 0.5f, 0f, 0f), new Vector3(bracketLength, 0.03f, 0.03f), color);
        }

        private static void AddBox(FenceMeshData data, Vector3 center, Vector3 size, Color color)
        {
            Vector3 half = size * 0.5f;
            Vector3 min = center - half;
            Vector3 max = center + half;

            data.AddQuad(
                new Vector3(min.x, min.y, max.z), new Vector3(max.x, min.y, max.z),
                new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z),
                Vector3.forward, Vector2.zero, Vector2.right, Vector2.one, Vector2.up, color);

            data.AddQuad(
                new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z),
                new Vector3(max.x, max.y, min.z), new Vector3(max.x, min.y, min.z),
                Vector3.back, Vector2.zero, Vector2.right, Vector2.one, Vector2.up, color);

            data.AddQuad(
                new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z),
                new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z),
                Vector3.right, Vector2.zero, Vector2.right, Vector2.one, Vector2.up, color);

            data.AddQuad(
                new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z),
                new Vector3(min.x, max.y, max.z), new Vector3(min.x, min.y, max.z),
                Vector3.left, Vector2.zero, Vector2.right, Vector2.one, Vector2.up, color);

            data.AddQuad(
                new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z),
                new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z),
                Vector3.up, Vector2.zero, Vector2.right, Vector2.one, Vector2.up, color);

            data.AddQuad(
                new Vector3(min.x, min.y, min.z), new Vector3(min.x, min.y, max.z),
                new Vector3(max.x, min.y, max.z), new Vector3(max.x, min.y, min.z),
                Vector3.down, Vector2.zero, Vector2.right, Vector2.one, Vector2.up, color);
        }

        #endregion
    }
}
