using TopDown.Environment;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 程序化火堆用到的贴图与材质（不依赖美术资源）：火苗 / 火星 / 烟 / 地面焦痕。
    /// 贴图都是程序化生成的 .asset，材质优先使用 TopDown/AdditiveGlow（加法发光）与 Sprites/Default。
    /// 菜单：TopDown/火堆/生成火堆材质（重建全部）
    /// </summary>
    public static class FireAssetBuilder
    {
        private const string FlameTextureName = "FireFlameGlow";
        private const string EmberTextureName = "FireEmberDot";
        private const string SmokeTextureName = "FireSmokePuff";
        private const string ScorchTextureName = "FireScorchBlotch";

        [MenuItem("TopDown/火堆/生成火堆材质（重建全部）")]
        private static void BuildAllFromMenu()
        {
            BuildAll();
            Debug.Log($"[{nameof(FireAssetBuilder)}] 火堆材质已生成到 {ProceduralFire.MaterialFolder}");
        }

        [MenuItem("TopDown/火堆/重建场景中所有火堆")]
        private static void RebuildAllFiresInScene()
        {
            ProceduralFire[] fires = Object.FindObjectsOfType<ProceduralFire>(true);
            int rebuilt = 0;

            foreach (ProceduralFire fire in fires)
            {
                if (fire.gameObject.scene != UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene()) continue;

                Undo.RegisterFullObjectHierarchyUndo(fire.gameObject, "重建火堆");
                LoadMaterials(out Material flame, out Material ember, out Material smoke, out Material scorch);
                fire.SetMaterials(flame, ember, smoke, scorch);
                fire.Rebuild();
                EditorUtility.SetDirty(fire);
                rebuilt++;
            }

            if (rebuilt > 0) UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
                UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());

            Debug.Log($"[{nameof(FireAssetBuilder)}] 已重建 {rebuilt} 个火堆。");
        }

        public static void BuildAll()
        {
            EnsureFolder(ProceduralFire.MaterialFolder);

            Texture2D flameTexture = GetOrCreateTexture(
                FlameTextureName, 128, BuildFlamePixels);
            Texture2D emberTexture = GetOrCreateTexture(
                EmberTextureName, 32, BuildEmberPixels);
            Texture2D smokeTexture = GetOrCreateTexture(
                SmokeTextureName, 128, BuildSmokePixels);
            Texture2D scorchTexture = GetOrCreateTexture(
                ScorchTextureName, 128, BuildScorchPixels);

            Shader additive = Shader.Find("TopDown/AdditiveGlow");
            if (additive == null)
            {
                Debug.LogError($"[{nameof(FireAssetBuilder)}] 找不到着色器 TopDown/AdditiveGlow，" +
                               "火苗与火星会退化为普通透明材质。");
                additive = Shader.Find("Sprites/Default");
            }

            Shader transparent = Shader.Find("Sprites/Default");

            SaveMaterial(ProceduralFire.FlameMaterialName, additive, flameTexture,
                Color.white, 3100);
            SaveMaterial(ProceduralFire.EmberMaterialName, additive, emberTexture,
                Color.white, 3110);
            SaveMaterial(ProceduralFire.SmokeMaterialName, transparent, smokeTexture,
                Color.white, 3000);
            SaveMaterial(ProceduralFire.ScorchMaterialName, transparent, scorchTexture,
                new Color(0.10f, 0.088f, 0.076f, 1f), 2960);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        /// <summary>四个材质资产是否都已生成（绘制工具用来提示先建材质）。</summary>
        public static bool MaterialsExist()
        {
            return LoadMaterials(out _, out _, out _, out _);
        }

        public static bool LoadMaterials(
            out Material flame,
            out Material ember,
            out Material smoke,
            out Material scorch)
        {
            flame = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(ProceduralFire.FlameMaterialName));
            ember = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(ProceduralFire.EmberMaterialName));
            smoke = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(ProceduralFire.SmokeMaterialName));
            scorch = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(ProceduralFire.ScorchMaterialName));

            return flame != null && ember != null && smoke != null && scorch != null;
        }

        private static string MaterialPath(string materialName) =>
            $"{ProceduralFire.MaterialFolder}/{materialName}.mat";

        private static void SaveMaterial(
            string materialName, Shader shader, Texture2D texture, Color color, int renderQueue)
        {
            if (shader == null)
            {
                Debug.LogError($"[{nameof(FireAssetBuilder)}] 缺少着色器，无法生成 {materialName}。");
                return;
            }

            string path = MaterialPath(materialName);
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);

            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            material.renderQueue = renderQueue;

            EditorUtility.SetDirty(material);
        }

        private delegate Color32 PixelBuilder(int x, int y, int size);

        private static Texture2D GetOrCreateTexture(string textureName, int size, PixelBuilder builder)
        {
            string path = $"{ProceduralFire.MaterialFolder}/{textureName}.asset";
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);

            if (texture == null)
            {
                texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = textureName,
                };
                AssetDatabase.CreateAsset(texture, path);
            }

            if (texture.width != size || texture.height != size)
            {
                // 尺寸变了只能重建（贴图资产无法直接改分辨率）
                AssetDatabase.DeleteAsset(path);
                texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = textureName };
                AssetDatabase.CreateAsset(texture, path);
            }

            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            texture.anisoLevel = 0;

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                pixels[y * size + x] = builder(x, y, size);

            texture.SetPixels32(pixels);
            texture.Apply();
            EditorUtility.SetDirty(texture);
            return texture;
        }

        /// <summary>火苗：软边球形光斑，边缘带一点低频起伏，叠加后中间更亮。</summary>
        private static Color32 BuildFlamePixels(int x, int y, int size)
        {
            float nx = (x + 0.5f) / size * 2f - 1f;
            float ny = (y + 0.5f) / size * 2f - 1f;
            float distance = Mathf.Sqrt(nx * nx + ny * ny);

            float wobble = (Mathf.PerlinNoise(nx * 2.5f + 13.7f, ny * 2.5f + 7.3f) - 0.5f) * 0.22f;
            float alpha = Mathf.Clamp01(1f - (distance + wobble));
            alpha = Mathf.Pow(alpha, 1.85f);

            float brightness = Mathf.Clamp01(0.55f + alpha * 0.45f);
            return ToColor32(brightness, brightness, brightness, alpha);
        }

        /// <summary>火星：小尺寸硬边亮点。</summary>
        private static Color32 BuildEmberPixels(int x, int y, int size)
        {
            float nx = (x + 0.5f) / size * 2f - 1f;
            float ny = (y + 0.5f) / size * 2f - 1f;
            float distance = Mathf.Sqrt(nx * nx + ny * ny);

            float alpha = Mathf.Pow(Mathf.Clamp01(1f - distance), 3.2f);
            return ToColor32(1f, 1f, 1f, alpha);
        }

        /// <summary>烟：大柔和光斑 + 低频噪声，避免每团烟看起来都一样。</summary>
        private static Color32 BuildSmokePixels(int x, int y, int size)
        {
            float nx = (x + 0.5f) / size * 2f - 1f;
            float ny = (y + 0.5f) / size * 2f - 1f;
            float distance = Mathf.Sqrt(nx * nx + ny * ny);

            float alpha = Mathf.Pow(Mathf.Clamp01(1f - distance), 1.5f);
            float lumps = Mathf.PerlinNoise(nx * 2f + 5.1f, ny * 2f + 9.4f);
            alpha *= 0.72f + lumps * 0.28f;

            return ToColor32(1f, 1f, 1f, alpha);
        }

        /// <summary>焦痕：不规则边的深色斑块，中心接近不透明。</summary>
        private static Color32 BuildScorchPixels(int x, int y, int size)
        {
            float nx = (x + 0.5f) / size * 2f - 1f;
            float ny = (y + 0.5f) / size * 2f - 1f;
            float distance = Mathf.Sqrt(nx * nx + ny * ny);

            float edge = (Mathf.PerlinNoise(nx * 3.1f + 21.3f, ny * 3.1f + 4.7f) - 0.5f) * 0.34f;
            float radius = distance + edge;

            float alpha = Mathf.Clamp01((0.96f - radius) * 2.1f);
            float core = Mathf.Clamp01((0.62f - radius) * 1.6f);
            alpha = Mathf.Clamp01(alpha * (0.55f + core * 0.45f));

            return ToColor32(1f, 1f, 1f, alpha);
        }

        private static Color32 ToColor32(float r, float g, float b, float a)
        {
            return new Color32(
                (byte)(Mathf.Clamp01(r) * 255f),
                (byte)(Mathf.Clamp01(g) * 255f),
                (byte)(Mathf.Clamp01(b) * 255f),
                (byte)(Mathf.Clamp01(a) * 255f));
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;

            string parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
            string leaf = System.IO.Path.GetFileName(path);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf)) return;

            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
