using System.IO;
using TopDown.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 程序化生成铁丝网用到的贴图与材质（不依赖外部美术资源）：
    /// 镀锌钢丝、锈蚀斑块两张可无缝平铺的 512×512 PNG，以及钢丝/灯箱两个材质。
    /// 网格的锈蚀程度由顶点色决定，所以这里只需要一张金属底图 + 一张锈斑图。
    /// 菜单：TopDown/铁丝网/生成材质（重建全部）
    /// </summary>
    public static class FenceAssetBuilder
    {
        private const int Size = 512;

        [MenuItem("TopDown/铁丝网/生成材质（重建全部）")]
        private static void BuildAllFromMenu()
        {
            BuildAll();
            Debug.Log($"[{nameof(FenceAssetBuilder)}] 铁丝网贴图与材质已生成到 {ProceduralFence.MaterialFolder}");
        }

        [MenuItem("TopDown/铁丝网/重建场景中所有铁丝网")]
        private static void RebuildAllFencesInScene()
        {
            ProceduralFence[] fences = Object.FindObjectsOfType<ProceduralFence>(true);
            foreach (ProceduralFence fence in fences)
            {
                Undo.RegisterFullObjectHierarchyUndo(fence.gameObject, "重建铁丝网");
                fence.Rebuild();
                EditorUtility.SetDirty(fence);
            }

            if (fences.Length > 0) EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[{nameof(FenceAssetBuilder)}] 已重建 {fences.Length} 道铁丝网。");
        }

        public static void BuildAll()
        {
            EnsureFolder(ProceduralFence.MaterialFolder);

            Texture2D steel = SaveTexture("Fence_Steel", CreateSteel(7717));
            Texture2D rust = SaveTexture("Fence_Rust", CreateRust(3313));

            SaveSteelMaterial(steel, rust);
            SaveLampMaterial();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        #region 贴图生成

        /// <summary>镀锌钢丝：冷灰底 + 竖向拉丝 + 细小斑点。</summary>
        private static Color[] CreateSteel(int seed)
        {
            var pixels = new Color[Size * Size];

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float v = (y + 0.5f) / Size;

                    // 竖向拉丝：同一列基本同色，横向做窄幅明暗
                    float streak = Hash(x / 3, 0, seed + 5) - 0.5f;
                    float blotch = Fbm(u, v, 4, 3, seed) - 0.5f;
                    float fine = Hash(x, y, seed + 19) - 0.5f;

                    float value = 0.58f + streak * 0.09f + blotch * 0.06f + fine * 0.035f;

                    // 零星的黑点（锌花/污点）
                    float speck = Hash(x, y, seed + 71);
                    if (speck > 0.995f) value *= 0.55f;

                    value = Mathf.Clamp01(value);
                    pixels[y * Size + x] = new Color(value * 0.97f, value * 0.99f, value * 1.04f, 1f);
                }
            }

            return pixels;
        }

        /// <summary>锈蚀：暖棕底 + 斑驳的深浅块 + 细密锈点。</summary>
        private static Color[] CreateRust(int seed)
        {
            var pixels = new Color[Size * Size];

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float v = (y + 0.5f) / Size;

                    float blotch = Fbm(u, v, 3, 4, seed);
                    float pits = Fbm(u, v, 8, 3, seed + 37);
                    float fine = Hash(x, y, seed + 53) - 0.5f;

                    float value = Mathf.Clamp01(0.42f + (blotch - 0.5f) * 0.5f + (pits - 0.5f) * 0.35f + fine * 0.08f);

                    // 深浅两档锈色之间插值，再来一点发黑的深坑
                    Color deep = new Color(0.26f, 0.13f, 0.07f, 1f);
                    Color bright = new Color(0.72f, 0.34f, 0.13f, 1f);
                    Color color = Color.Lerp(deep, bright, Mathf.SmoothStep(0f, 1f, value));

                    float pit = Hash(x, y, seed + 89);
                    if (pit > 0.985f) color *= 0.45f;

                    color.a = 1f;
                    pixels[y * Size + x] = color;
                }
            }

            return pixels;
        }

        #endregion

        #region 噪声

        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 1442695041;
                h = (h ^ (h >> 13)) * 1274126177;
                h ^= h >> 16;
                return (h & 0x7FFFFFFF) / (float)int.MaxValue;
            }
        }

        /// <summary>周期性格点噪声（取模），保证贴图可无缝平铺。</summary>
        private static float ValueNoise(float u, float v, int period, int seed)
        {
            float x = u * period;
            float y = v * period;
            int x0 = Mathf.FloorToInt(x);
            int y0 = Mathf.FloorToInt(y);
            float fx = x - x0;
            float fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);

            float a = Hash(Wrap(x0, period), Wrap(y0, period), seed);
            float b = Hash(Wrap(x0 + 1, period), Wrap(y0, period), seed);
            float c = Hash(Wrap(x0, period), Wrap(y0 + 1, period), seed);
            float d = Hash(Wrap(x0 + 1, period), Wrap(y0 + 1, period), seed);

            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        private static float Fbm(float u, float v, int period, int octaves, int seed)
        {
            float sum = 0f;
            float amplitude = 0.5f;
            float total = 0f;

            for (int i = 0; i < octaves; i++)
            {
                sum += ValueNoise(u, v, period << i, seed + i * 17) * amplitude;
                total += amplitude;
                amplitude *= 0.5f;
            }

            return sum / total;
        }

        private static int Wrap(int value, int period)
        {
            value %= period;
            return value < 0 ? value + period : value;
        }

        #endregion

        #region 资产写入

        private static Texture2D SaveTexture(string name, Color[] pixels)
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            texture.SetPixels(pixels);
            texture.Apply(false, false);

            string path = $"{ProceduralFence.MaterialFolder}/{name}.png";
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = true;
            importer.sRGBTexture = true;
            importer.anisoLevel = 4;
            importer.maxTextureSize = Size;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static void SaveSteelMaterial(Texture2D steel, Texture2D rust)
        {
            string path = $"{ProceduralFence.MaterialFolder}/Fence_Steel.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("TopDown/FenceMetal"));
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = Shader.Find("TopDown/FenceMetal");
            material.SetTexture("_MainTex", steel);
            material.SetTexture("_RustTex", rust);
            material.SetColor("_Color", Color.white);
            material.SetFloat("_RustTiling", 0.7f);
            material.SetFloat("_Metallic", 0.35f);
            material.SetFloat("_Glossiness", 0.45f);
            material.SetFloat("_RustMetallic", 0.06f);
            material.SetFloat("_RustGlossiness", 0.14f);

            EditorUtility.SetDirty(material);
        }

        /// <summary>灯箱材质：深灰外壳，自发光留黑，运行时由 <see cref="FenceWarningLight"/> 用 MPB 写入。</summary>
        private static void SaveLampMaterial()
        {
            string path = $"{ProceduralFence.MaterialFolder}/Fence_Lamp.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Standard"));
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = Shader.Find("Standard");
            material.SetColor("_Color", new Color(0.14f, 0.15f, 0.16f, 1f));
            material.SetFloat("_Metallic", 0.45f);
            material.SetFloat("_Glossiness", 0.55f);
            material.SetColor("_EmissionColor", Color.black);
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;

            EditorUtility.SetDirty(material);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        #endregion
    }
}
