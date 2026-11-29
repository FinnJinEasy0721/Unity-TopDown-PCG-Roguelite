using UnityEngine;
using UnityEngine.Rendering;

namespace TopDown.View
{
    /// <summary>
    /// 运行时拼装基础显示物件（不依赖美术资源）。用于程序化特效、准星与血条等，
    /// 所有材质都用内置着色器兜底，内置渲染管线下可直接显示。
    /// </summary>
    public static class RuntimePrimitives
    {
        private static Mesh glowQuad;

        /// <summary>创建一个纯色无光照材质。优先 Sprites/Default（支持透明与双面），逐级回退。</summary>
        public static Material CreateUnlitMaterial(Color color)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Standard");

            return new Material(shader) { color = color };
        }

        /// <summary>
        /// 创建加法发光材质：自定义 TopDown/AdditiveGlow（支持顶点色与顶点 alpha），
        /// 找不到时退回 Sprites/Default。适合眼睛反光、灯罩光晕、体积光锥这类自发光物件。
        /// </summary>
        public static Material CreateAdditiveMaterial(Color color)
        {
            Shader shader = Shader.Find("TopDown/AdditiveGlow");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");

            var material = new Material(shader);
            if (material.HasProperty("_Color")) material.color = color;
            else if (material.HasProperty("_TintColor")) material.SetColor("_TintColor", color);

            return material;
        }

        /// <summary>带 UV 与白色顶点色的单位面片，配合加法材质使用（内置 Quad 没有顶点色）。</summary>
        public static Mesh CreateGlowQuadMesh()
        {
            if (glowQuad != null) return glowQuad;

            var mesh = new Mesh { name = "GlowQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f),
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            };
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();

            glowQuad = mesh;
            return mesh;
        }

        /// <summary>生成圆形柔光贴图：hardness 越大边缘越硬。</summary>
        public static Texture2D CreateRadialTexture(int size = 64, float hardness = 0.35f, string textureName = "RadialGlow")
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = textureName,
            };

            float center = (size - 1) * 0.5f;
            float radius = size * 0.5f;
            float exponent = Mathf.Lerp(2.5f, 0.35f, Mathf.Clamp01(hardness));
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x, y), new Vector2(center, center)) / radius;
                    float alpha = Mathf.Pow(Mathf.Clamp01(1f - distance), exponent);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        /// <summary>创建一个面片（去掉自带的 MeshCollider），返回 GameObject 与它的材质。</summary>
        public static GameObject CreateQuad(Transform parent, string name, Color color, out Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            go.transform.SetParent(parent, false);

            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                if (Application.isPlaying) Object.Destroy(collider);
                else Object.DestroyImmediate(collider);
            }

            var renderer = go.GetComponent<MeshRenderer>();
            material = CreateUnlitMaterial(color);
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            return go;
        }
    }
}
