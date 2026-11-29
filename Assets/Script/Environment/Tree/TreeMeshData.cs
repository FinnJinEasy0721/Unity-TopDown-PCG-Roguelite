using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TopDown.Environment
{
    /// <summary>树的材质分区：0 = 树皮/木质，1 = 叶片（两个子网格各用一份材质）。</summary>
    public enum TreePart
    {
        Bark = 0,
        Foliage = 1,
    }

    /// <summary>
    /// 树木网格缓冲：顶点/法线/UV/顶点色共用一份，三角形按材质分区。
    /// 低多边形造型靠平面法线体现，所以每个面都独立写 3 个顶点（不做平滑）。
    /// </summary>
    public sealed class TreeMeshData
    {
        public readonly List<Vector3> Vertices = new List<Vector3>();
        public readonly List<Vector3> Normals = new List<Vector3>();
        public readonly List<Vector2> Uvs = new List<Vector2>();
        public readonly List<Color> Colors = new List<Color>();
        public readonly List<int> BarkTriangles = new List<int>();
        public readonly List<int> FoliageTriangles = new List<int>();

        /// <summary>生成时记录的树干实际高度，供 <see cref="ProceduralTree"/> 摆碰撞体。</summary>
        public float TrunkHeight;

        /// <summary>生成时记录的树干根部半径（已含自身抖动）。</summary>
        public float TrunkRadius;

        public bool IsEmpty => BarkTriangles.Count == 0 && FoliageTriangles.Count == 0;

        public int TriangleCount => (BarkTriangles.Count + FoliageTriangles.Count) / 3;

        public void Clear()
        {
            Vertices.Clear();
            Normals.Clear();
            Uvs.Clear();
            Colors.Clear();
            BarkTriangles.Clear();
            FoliageTriangles.Clear();
            TrunkHeight = 0f;
            TrunkRadius = 0f;
        }

        /// <summary>
        /// 加一个平面着色三角形。绕序按 <paramref name="outward"/> 自动翻正，
        /// 所以调用方只需要给出「外侧大概朝哪」，不用操心顶点顺序。
        /// </summary>
        public void AddTriangle(TreePart part, Vector3 a, Vector3 b, Vector3 c, Color color, Vector3 outward)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (normal.sqrMagnitude < 1e-12f) return;

            normal.Normalize();
            if (outward.sqrMagnitude > 1e-8f && Vector3.Dot(normal, outward) < 0f)
            {
                Vector3 temp = b;
                b = c;
                c = temp;
                normal = -normal;
            }

            int index = Vertices.Count;
            Vertices.Add(a);
            Vertices.Add(b);
            Vertices.Add(c);

            Normals.Add(normal);
            Normals.Add(normal);
            Normals.Add(normal);

            Vector2 uv = new Vector2(0f, 0f);
            Uvs.Add(uv);
            Uvs.Add(uv);
            Uvs.Add(uv);

            Colors.Add(color);
            Colors.Add(color);
            Colors.Add(color);

            List<int> target = part == TreePart.Bark ? BarkTriangles : FoliageTriangles;
            target.Add(index);
            target.Add(index + 1);
            target.Add(index + 2);
        }

        public void AddQuad(TreePart part, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color, Vector3 outward)
        {
            AddTriangle(part, a, b, c, color, outward);
            AddTriangle(part, a, c, d, color, outward);
        }

        /// <summary>正反两面各一份：叶簇/棕榈叶片这类薄片从上下都要能看清。</summary>
        public void AddTriangleDoubleSided(TreePart part, Vector3 a, Vector3 b, Vector3 c, Color color, Vector3 outward)
        {
            AddTriangle(part, a, b, c, color, outward);
            AddTriangle(part, a, c, b, color, -outward);
        }

        public void AddQuadDoubleSided(TreePart part, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color, Vector3 outward)
        {
            AddQuad(part, a, b, c, d, color, outward);
            AddQuad(part, a, d, c, b, color, -outward);
        }

        /// <summary>把缓冲写进已有 Mesh（反复重建时不用重新分配）。</summary>
        public void ApplyTo(Mesh mesh)
        {
            if (mesh == null) return;

            mesh.Clear();
            mesh.indexFormat = Vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(Vertices);
            mesh.SetNormals(Normals);
            mesh.SetUVs(0, Uvs);
            mesh.SetColors(Colors);

            mesh.subMeshCount = 2;
            mesh.SetTriangles(BarkTriangles, 0, false);
            mesh.SetTriangles(FoliageTriangles, 1, false);
            mesh.RecalculateBounds();
        }
    }
}
