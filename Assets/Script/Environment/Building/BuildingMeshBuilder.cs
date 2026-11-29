using UnityEngine;

namespace TopDown.Environment
{
    /// <summary>把布局结果拼成网格。主体按材质槽分 submesh，招牌是单独的面片。</summary>
    public static class BuildingMeshBuilder
    {
        public static Mesh BuildBody(BuildingLayout layout, string meshName)
        {
            var data = new BuildingMeshData();

            for (int i = 0; i < layout.Boxes.Count; i++)
            {
                LayoutBox box = layout.Boxes[i];
                data.AddBox(box.min, box.max, box.slot, box.color, box.tile);
            }

            for (int i = 0; i < layout.Cylinders.Count; i++)
            {
                LayoutCylinder cylinder = layout.Cylinders[i];
                data.AddCylinder(cylinder.baseCenter, cylinder.radius, cylinder.height,
                    cylinder.sides, cylinder.slot, cylinder.color, cylinder.tile);
            }

            for (int i = 0; i < layout.Slabs.Count; i++)
            {
                LayoutSlab slab = layout.Slabs[i];
                Vector3 normal = Vector3.Cross(slab.b - slab.a, slab.c - slab.a).normalized;
                if (normal.y < 0f) normal = -normal;

                float t = Mathf.Max(0.05f, slab.tile);
                data.AddQuad(
                    slab.a, slab.b, slab.c, slab.d, normal,
                    new Vector2(slab.a.x / t, slab.a.z / t),
                    new Vector2(slab.b.x / t, slab.b.z / t),
                    new Vector2(slab.c.x / t, slab.c.z / t),
                    new Vector2(slab.d.x / t, slab.d.z / t),
                    slab.color, slab.slot);
            }

            for (int i = 0; i < layout.Triangles.Count; i++)
            {
                LayoutTriangle triangle = layout.Triangles[i];
                float t = Mathf.Max(0.05f, triangle.tile);
                data.AddTriangle(
                    triangle.a, triangle.b, triangle.c, triangle.normal,
                    new Vector2(triangle.a.z / t, triangle.a.y / t),
                    new Vector2(triangle.b.z / t, triangle.b.y / t),
                    new Vector2(triangle.c.z / t, triangle.c.y / t),
                    triangle.color, triangle.slot);
            }

            for (int i = 0; i < layout.Openings.Count; i++)
            {
                LayoutOpening opening = layout.Openings[i];
                data.AddQuadOriented(
                    opening.center, opening.right, opening.up,
                    opening.width, opening.height,
                    opening.uvMin, opening.uvMax,
                    opening.color, opening.slot);
            }

            return data.ToMesh(meshName);
        }

        /// <summary>LOD1：一个主体盒 + 可选的屋顶体块，只用一个材质。</summary>
        public static Mesh BuildLod1(BuildingLayout layout, Color wallColor, string meshName)
        {
            var data = new BuildingMeshData();

            float halfW = layout.Width * 0.5f;
            float halfD = layout.Depth * 0.5f;
            float height = layout.Height;

            data.AddBox(
                new Vector3(-halfW, 0f, -halfD),
                new Vector3(halfW, height, halfD),
                BuildingMaterialSlot.Wall, wallColor, 2f);

            if (layout.PitchedRoof)
            {
                float ridge = Mathf.Max(0.6f, layout.Depth * 0.16f);
                data.AddBox(
                    new Vector3(-halfW * 0.96f, height, -halfD * 0.85f),
                    new Vector3(halfW * 0.96f, height + ridge, halfD * 0.85f),
                    BuildingMaterialSlot.Wall, wallColor, 2f);
            }

            return data.ToMesh(meshName);
        }

        /// <summary>招牌面片：局部 +Z 是招牌朝向，UV 0..1。</summary>
        public static Mesh BuildSignQuad(float width, float height, string meshName)
        {
            float halfW = width * 0.5f;
            float halfH = height * 0.5f;

            var mesh = new Mesh { name = meshName };
            mesh.vertices = new[]
            {
                new Vector3(-halfW, -halfH, 0f),
                new Vector3(halfW, -halfH, 0f),
                new Vector3(halfW, halfH, 0f),
                new Vector3(-halfW, halfH, 0f),
            };
            mesh.normals = new[]
            {
                Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward,
            };
            // 顶点色必须写：招牌材质用顶点色 alpha 控制自发光
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mesh.uv = new[]
            {
                // 从 +Z 一侧看时观察者的右方向是 -X，u 沿 -X 增长，文字才不会镜像
                new Vector2(1f, 0f),
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
