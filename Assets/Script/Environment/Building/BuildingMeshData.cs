using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TopDown.Environment
{
    /// <summary>
    /// 建筑网格缓冲：顶点/法线/UV/顶点色，三角形按材质槽分组（一个槽 = 一个 submesh）。
    /// 顶点色 rgb 用来给同一张贴图染色，alpha 用来标记「亮着的窗」。
    /// </summary>
    public sealed class BuildingMeshData
    {
        private static readonly int SlotCount = System.Enum.GetValues(typeof(BuildingMaterialSlot)).Length;

        public readonly List<Vector3> Vertices = new List<Vector3>();
        public readonly List<Vector3> Normals = new List<Vector3>();
        public readonly List<Vector2> Uvs = new List<Vector2>();
        public readonly List<Color> Colors = new List<Color>();

        private readonly List<int>[] triangles;

        public BuildingMeshData()
        {
            triangles = new List<int>[SlotCount];
            for (int i = 0; i < SlotCount; i++) triangles[i] = new List<int>();
        }

        public int VertexCount => Vertices.Count;

        public bool IsEmpty
        {
            get
            {
                for (int i = 0; i < triangles.Length; i++)
                {
                    if (triangles[i].Count > 0) return false;
                }

                return true;
            }
        }

        /// <summary>按 a→b→c→d 环绕顺序追加一个四边形，三角形朝向自动对齐到 normal。</summary>
        public void AddQuad(
            Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector3 normal,
            Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD,
            Color color,
            BuildingMaterialSlot slot)
        {
            int index = Vertices.Count;
            Vertices.Add(a);
            Vertices.Add(b);
            Vertices.Add(c);
            Vertices.Add(d);

            for (int i = 0; i < 4; i++)
            {
                Normals.Add(normal);
                Colors.Add(color);
            }

            Uvs.Add(uvA);
            Uvs.Add(uvB);
            Uvs.Add(uvC);
            Uvs.Add(uvD);

            List<int> target = triangles[(int)slot];
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) >= 0f)
            {
                target.Add(index);
                target.Add(index + 1);
                target.Add(index + 2);
                target.Add(index);
                target.Add(index + 2);
                target.Add(index + 3);
            }
            else
            {
                target.Add(index);
                target.Add(index + 2);
                target.Add(index + 1);
                target.Add(index);
                target.Add(index + 3);
                target.Add(index + 2);
            }
        }

        public void AddTriangle(
            Vector3 a, Vector3 b, Vector3 c,
            Vector3 normal,
            Vector2 uvA, Vector2 uvB, Vector2 uvC,
            Color color,
            BuildingMaterialSlot slot)
        {
            int index = Vertices.Count;
            Vertices.Add(a);
            Vertices.Add(b);
            Vertices.Add(c);

            for (int i = 0; i < 3; i++)
            {
                Normals.Add(normal);
                Colors.Add(color);
            }

            Uvs.Add(uvA);
            Uvs.Add(uvB);
            Uvs.Add(uvC);

            List<int> target = triangles[(int)slot];
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) >= 0f)
            {
                target.Add(index);
                target.Add(index + 1);
                target.Add(index + 2);
            }
            else
            {
                target.Add(index);
                target.Add(index + 2);
                target.Add(index + 1);
            }
        }

        /// <summary>轴对齐盒子：六个面，UV 按米投影，tile 是贴图覆盖的世界尺寸（米）。</summary>
        public void AddBox(Vector3 min, Vector3 max, BuildingMaterialSlot slot, Color color, float tile)
        {
            float t = Mathf.Max(0.05f, tile);

            // +X
            AddQuad(
                new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z),
                new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z),
                Vector3.right,
                new Vector2(min.z / t, min.y / t), new Vector2(max.z / t, min.y / t),
                new Vector2(max.z / t, max.y / t), new Vector2(min.z / t, max.y / t),
                color, slot);

            // -X
            AddQuad(
                new Vector3(min.x, min.y, max.z), new Vector3(min.x, min.y, min.z),
                new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z),
                Vector3.left,
                new Vector2(max.z / t, min.y / t), new Vector2(min.z / t, min.y / t),
                new Vector2(min.z / t, max.y / t), new Vector2(max.z / t, max.y / t),
                color, slot);

            // +Y
            AddQuad(
                new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z),
                new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z),
                Vector3.up,
                new Vector2(min.x / t, min.z / t), new Vector2(max.x / t, min.z / t),
                new Vector2(max.x / t, max.z / t), new Vector2(min.x / t, max.z / t),
                color, slot);

            // -Y
            AddQuad(
                new Vector3(min.x, min.y, max.z), new Vector3(max.x, min.y, max.z),
                new Vector3(max.x, min.y, min.z), new Vector3(min.x, min.y, min.z),
                Vector3.down,
                new Vector2(min.x / t, max.z / t), new Vector2(max.x / t, max.z / t),
                new Vector2(max.x / t, min.z / t), new Vector2(min.x / t, min.z / t),
                color, slot);

            // +Z
            AddQuad(
                new Vector3(min.x, min.y, max.z), new Vector3(max.x, min.y, max.z),
                new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z),
                Vector3.forward,
                new Vector2(min.x / t, min.y / t), new Vector2(max.x / t, min.y / t),
                new Vector2(max.x / t, max.y / t), new Vector2(min.x / t, max.y / t),
                color, slot);

            // -Z
            AddQuad(
                new Vector3(max.x, min.y, min.z), new Vector3(min.x, min.y, min.z),
                new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z),
                Vector3.back,
                new Vector2(max.x / t, min.y / t), new Vector2(min.x / t, min.y / t),
                new Vector2(min.x / t, max.y / t), new Vector2(max.x / t, max.y / t),
                color, slot);
        }

        /// <summary>低模圆柱（如屋顶水箱）：sides 条侧面 + 顶盖，不需要底盖。</summary>
        public void AddCylinder(
            Vector3 baseCenter, float radius, float height, int sides,
            BuildingMaterialSlot slot, Color color, float tile)
        {
            sides = Mathf.Clamp(sides, 4, 24);
            float t = Mathf.Max(0.05f, tile);
            Vector3 top = baseCenter + Vector3.up * height;

            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;

                Vector3 bottom0 = baseCenter + new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius);
                Vector3 bottom1 = baseCenter + new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius);
                Vector3 top0 = bottom0 + Vector3.up * height;
                Vector3 top1 = bottom1 + Vector3.up * height;

                Vector3 normal = new Vector3(
                    Mathf.Cos((a0 + a1) * 0.5f), 0f, Mathf.Sin((a0 + a1) * 0.5f)).normalized;

                float u0 = i / (float)sides * Mathf.PI * 2f * radius / t;
                float u1 = (i + 1) / (float)sides * Mathf.PI * 2f * radius / t;
                AddQuad(
                    bottom0, bottom1, top1, top0, normal,
                    new Vector2(u0, 0f), new Vector2(u1, 0f),
                    new Vector2(u1, height / t), new Vector2(u0, height / t),
                    color, slot);
            }

            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 p0 = top + new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius);
                Vector3 p1 = top + new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius);

                AddTriangle(
                    top, p1, p0, Vector3.up,
                    new Vector2(0.5f, 0.5f),
                    new Vector2(Mathf.Cos(a1) * 0.5f + 0.5f, Mathf.Sin(a1) * 0.5f + 0.5f),
                    new Vector2(Mathf.Cos(a0) * 0.5f + 0.5f, Mathf.Sin(a0) * 0.5f + 0.5f),
                    color, slot);
            }
        }

        /// <summary>任意朝向的四边形面片（窗、门、招牌、涂鸦），UV 由调用方给出。</summary>
        public void AddQuadOriented(
            Vector3 center, Vector3 right, Vector3 up, float width, float height,
            Vector2 uvMin, Vector2 uvMax, Color color, BuildingMaterialSlot slot)
        {
            right = right.normalized;
            up = up.normalized;
            Vector3 normal = Vector3.Cross(right, up).normalized;

            Vector3 halfRight = right * (width * 0.5f);
            Vector3 halfUp = up * (height * 0.5f);

            // 从法线一侧看，观察者的右方向是 -right，所以 u 必须沿 -right 增长，
            // 否则贴图（尤其是招牌文字）会左右镜像。
            AddQuad(
                center - halfRight - halfUp,
                center + halfRight - halfUp,
                center + halfRight + halfUp,
                center - halfRight + halfUp,
                normal,
                new Vector2(uvMax.x, uvMin.y), new Vector2(uvMin.x, uvMin.y),
                new Vector2(uvMin.x, uvMax.y), new Vector2(uvMax.x, uvMax.y),
                color, slot);
        }

        public Mesh ToMesh(string name, bool recalculateNormals = false)
        {
            var mesh = new Mesh { name = name };
            if (Vertices.Count > 65534) mesh.indexFormat = IndexFormat.UInt32;

            mesh.SetVertices(Vertices);
            mesh.SetNormals(Normals);
            mesh.SetUVs(0, Uvs);
            mesh.SetColors(Colors);

            mesh.subMeshCount = triangles.Length;
            for (int i = 0; i < triangles.Length; i++) mesh.SetTriangles(triangles[i], i);

            if (recalculateNormals) mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
