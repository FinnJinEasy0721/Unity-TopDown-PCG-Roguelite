using System;
using System.Collections.Generic;
using UnityEngine;

namespace TopDown.Environment
{
    /// <summary>网格缓冲：生成道路各部分时先把顶点/法线/UV/三角形攒起来，最后一次性交给 Mesh。</summary>
    public sealed class RoadMeshData
    {
        public readonly List<Vector3> Vertices = new List<Vector3>();
        public readonly List<Vector3> Normals = new List<Vector3>();
        public readonly List<Vector2> Uvs = new List<Vector2>();
        public readonly List<int> Triangles = new List<int>();

        public bool IsEmpty => Vertices.Count == 0;

        /// <summary>按 a→b→c→d 环绕顺序追加一个四边形，三角形朝向自动对齐到 normal（省得逐面推绕序）。</summary>
        public void AddQuad(
            Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector3 normal,
            Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD)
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

        public void Append(RoadMeshData other)
        {
            if (other == null) return;

            int offset = Vertices.Count;
            Vertices.AddRange(other.Vertices);
            Normals.AddRange(other.Normals);
            Uvs.AddRange(other.Uvs);
            for (int i = 0; i < other.Triangles.Count; i++) Triangles.Add(other.Triangles[i] + offset);
        }
    }

    /// <summary>
    /// 把样条采样变成路面、标线、人行道网格。所有方法都是纯函数，不碰场景对象。
    /// </summary>
    public static class RoadMeshBuilder
    {
        /// <summary>路面：每条采样之间铺一段四边形，UV 按米映射，宽度变化不会拉伸贴图。</summary>
        public static RoadMeshData BuildSurface(
            IReadOnlyList<RoadSample> samples,
            float height,
            float tileSize)
        {
            var data = new RoadMeshData();
            if (samples == null || samples.Count < 2) return data;

            float tile = Mathf.Max(0.1f, tileSize);
            for (int i = 0; i < samples.Count - 1; i++)
            {
                RoadSample a = samples[i];
                RoadSample b = samples[i + 1];

                // 急弯内侧按曲率收窄，避免偏移越过弯心后翻折
                float aLeftDistance = Mathf.Min(a.HalfWidth, a.LeftOffsetLimit);
                float aRightDistance = Mathf.Min(a.HalfWidth, a.RightOffsetLimit);
                float bLeftDistance = Mathf.Min(b.HalfWidth, b.LeftOffsetLimit);
                float bRightDistance = Mathf.Min(b.HalfWidth, b.RightOffsetLimit);

                Vector3 aLeft = WithHeight(a.Position - a.Right * aLeftDistance, height);
                Vector3 aRight = WithHeight(a.Position + a.Right * aRightDistance, height);
                Vector3 bLeft = WithHeight(b.Position - b.Right * bLeftDistance, height);
                Vector3 bRight = WithHeight(b.Position + b.Right * bRightDistance, height);

                data.AddQuad(
                    aLeft, aRight, bRight, bLeft, Vector3.up,
                    new Vector2(-aLeftDistance / tile, a.Distance / tile),
                    new Vector2(aRightDistance / tile, a.Distance / tile),
                    new Vector2(bRightDistance / tile, b.Distance / tile),
                    new Vector2(-bLeftDistance / tile, b.Distance / tile));
            }

            return data;
        }

        /// <summary>
        /// 一条沿路铺开的带（标线）：中心横移由 centerOffset 决定，
        /// 所以既能画在中心线，也能贴着路缘随半宽漂移。
        /// </summary>
        public static RoadMeshData BuildRibbon(
            IReadOnlyList<RoadSample> samples,
            float startDistance,
            float endDistance,
            float height,
            float step,
            float width,
            Func<RoadSample, float> centerOffset)
        {
            var data = new RoadMeshData();
            if (samples == null || samples.Count < 2 || width <= 0.001f) return data;

            float length = endDistance - startDistance;
            if (length <= 0.001f) return data;

            int segments = Mathf.Max(1, Mathf.CeilToInt(length / Mathf.Max(0.05f, step)));
            float half = width * 0.5f;

            bool hasPrevious = false;
            bool previousValid = false;
            Vector3 previousLeft = Vector3.zero;
            Vector3 previousRight = Vector3.zero;
            Vector2 previousUv = Vector2.zero;

            for (int i = 0; i <= segments; i++)
            {
                float ratio = (float)i / segments;
                float distance = startDistance + length * ratio;
                RoadSample sample = RoadSpline.EvaluateAtDistance(samples, distance);
                float center = centerOffset != null ? centerOffset(sample) : 0f;

                // 内侧受曲率限制：截到弯心之前，宁可这条带在急弯处断开也不翻折
                float leftOffset = Mathf.Max(center - half, -sample.LeftOffsetLimit);
                float rightOffset = Mathf.Min(center + half, sample.RightOffsetLimit);
                bool valid = rightOffset - leftOffset > 0.001f;

                Vector3 left = WithHeight(sample.Position + sample.Right * leftOffset, height);
                Vector3 right = WithHeight(sample.Position + sample.Right * rightOffset, height);
                var uv = new Vector2(sample.Distance * 0.5f, 0f);

                if (hasPrevious && valid && previousValid)
                {
                    data.AddQuad(
                        previousLeft, previousRight, right, left, Vector3.up,
                        new Vector2(0f, previousUv.x),
                        new Vector2(1f, previousUv.x),
                        new Vector2(1f, uv.x),
                        new Vector2(0f, uv.x));
                }

                previousLeft = left;
                previousRight = right;
                previousUv = uv;
                previousValid = valid;
                hasPrevious = true;
            }

            return data;
        }

        /// <summary>
        /// 单侧人行道：贴着路边的竖直路缘 → 顶面 → 外侧裙边，一次扫掠出来。
        /// side 为 +1 时建在右（+Right）一侧，-1 建在左侧。
        /// </summary>
        public static RoadMeshData BuildSidewalk(
            IReadOnlyList<RoadSample> samples,
            int side,
            float sidewalkWidth,
            float curbHeight,
            float surfaceHeight,
            float tileSize)
        {
            var data = new RoadMeshData();
            if (samples == null || samples.Count < 2 || sidewalkWidth <= 0.01f) return data;

            float sign = side >= 0 ? 1f : -1f;
            float tile = Mathf.Max(0.1f, tileSize);
            float top = Mathf.Max(curbHeight, surfaceHeight);

            for (int i = 0; i < samples.Count - 1; i++)
            {
                RoadSample a = samples[i];
                RoadSample b = samples[i + 1];

                float[] offsetsA = ProfileOffsets(a, sign, sidewalkWidth);
                float[] offsetsB = ProfileOffsets(b, sign, sidewalkWidth);
                float[] arcA = ProfileArcs(offsetsA, surfaceHeight, top);
                float[] arcB = ProfileArcs(offsetsB, surfaceHeight, top);

                for (int k = 0; k < 3; k++)
                {
                    float offsetA0 = offsetsA[k];
                    float offsetA1 = offsetsA[k + 1];
                    float offsetB0 = offsetsB[k];
                    float offsetB1 = offsetsB[k + 1];
                    float heightA0 = ProfileHeight(k, surfaceHeight, top);
                    float heightA1 = ProfileHeight(k + 1, surfaceHeight, top);
                    float heightB0 = ProfileHeight(k, surfaceHeight, top);
                    float heightB1 = ProfileHeight(k + 1, surfaceHeight, top);

                    if (Mathf.Abs(offsetA1 - offsetA0) + Mathf.Abs(heightA1 - heightA0) < 1e-4f) continue;

                    Vector3 a0 = a.Position + a.Right * offsetA0;
                    a0.y = heightA0;
                    Vector3 a1 = a.Position + a.Right * offsetA1;
                    a1.y = heightA1;
                    Vector3 b1 = b.Position + b.Right * offsetB1;
                    b1.y = heightB1;
                    Vector3 b0 = b.Position + b.Right * offsetB0;
                    b0.y = heightB0;

                    Vector3 across = a.Right * (offsetA1 - offsetA0) + Vector3.up * (heightA1 - heightA0);
                    if (across.sqrMagnitude < 1e-6f) across = b.Right * (offsetB1 - offsetB0) + Vector3.up * (heightB1 - heightB0);
                    Vector3 normal = Vector3.Cross(a.Forward, across) * sign;
                    if (normal.sqrMagnitude < 1e-6f) continue;
                    normal.Normalize();

                    data.AddQuad(
                        a0, a1, b1, b0, normal,
                        new Vector2(arcA[k] / tile, a.Distance / tile),
                        new Vector2(arcA[k + 1] / tile, a.Distance / tile),
                        new Vector2(arcB[k + 1] / tile, b.Distance / tile),
                        new Vector2(arcB[k] / tile, b.Distance / tile));
                }
            }

            return data;
        }

        private static float[] ProfileOffsets(RoadSample sample, float sign, float sidewalkWidth)
        {
            // 与路面一致：急弯内侧按曲率收窄，人行道宽度吃不下时就在弯心前截断
            float limit = sign >= 0f ? sample.RightOffsetLimit : sample.LeftOffsetLimit;
            float inner = Mathf.Min(sample.HalfWidth, limit);
            float outer = Mathf.Min(sample.HalfWidth + sidewalkWidth, limit);

            return new[]
            {
                sign * inner,
                sign * inner,
                sign * outer,
                sign * outer,
            };
        }

        /// <summary>剖面高度：路边下沿 → 路缘顶 → 顶面 → 外侧裙边（略低于地面，避免露出缝）。</summary>
        private static float ProfileHeight(int index, float surfaceHeight, float top)
        {
            switch (index)
            {
                case 0: return surfaceHeight;
                case 3: return -0.01f;
                default: return top;
            }
        }

        /// <summary>剖面各点的累计弧长，用来给 UV 的横向量取米数（贴图不会被压扁）。</summary>
        private static float[] ProfileArcs(float[] offsets, float surfaceHeight, float top)
        {
            var arcs = new float[offsets.Length];
            for (int i = 1; i < offsets.Length; i++)
            {
                float dOffset = offsets[i] - offsets[i - 1];
                float dHeight = ProfileHeight(i, surfaceHeight, top) - ProfileHeight(i - 1, surfaceHeight, top);
                arcs[i] = arcs[i - 1] + Mathf.Sqrt(dOffset * dOffset + dHeight * dHeight);
            }

            return arcs;
        }

        private static Vector3 WithHeight(Vector3 point, float height)
        {
            point.y = height;
            return point;
        }
    }
}
