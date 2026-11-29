using System;
using System.IO;
using TopDown.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 程序化生成道路用到的贴图与材质（不依赖外部美术资源）：
    /// 城市柏油 / 乡村水泥 / 废土破损沥青，对应的三种人行道材质，以及标线材质。
    /// 贴图都是可无缝平铺的 512×512 PNG，UV 按米映射，尺寸与 <see cref="ProceduralRoad"/> 的平铺参数匹配。
    /// 菜单：TopDown/道路/生成路面材质（重建全部）
    /// </summary>
    public static class RoadAssetBuilder
    {
        private const int Size = 512;

        [MenuItem("TopDown/道路/生成路面材质（重建全部）")]
        private static void BuildAllFromMenu()
        {
            BuildAll();
            Debug.Log($"[{nameof(RoadAssetBuilder)}] 道路贴图与材质已生成到 {ProceduralRoad.MaterialFolder}");
        }

        [MenuItem("TopDown/道路/重建场景中所有道路")]
        private static void RebuildAllRoadsInScene()
        {
            ProceduralRoad[] roads = Object.FindObjectsOfType<ProceduralRoad>(true);
            foreach (ProceduralRoad road in roads)
            {
                Undo.RegisterFullObjectHierarchyUndo(road.gameObject, "重建道路");
                road.Rebuild();
                EditorUtility.SetDirty(road);
            }

            if (roads.Length > 0) EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[{nameof(RoadAssetBuilder)}] 已重建 {roads.Length} 条道路。");
        }

        public static void BuildAll()
        {
            EnsureFolder(ProceduralRoad.MaterialFolder);

            Texture2D asphaltUrban = SaveTexture("Road_AsphaltUrban", CreateAsphalt(1103, 0.155f, 0.055f, 0.045f));
            Texture2D concreteRural = SaveTexture("Road_ConcreteRural", CreateConcrete(2207, 0.44f, false, false));
            Texture2D asphaltBroken = SaveTexture("Road_AsphaltBroken", CreateBrokenAsphalt(3301));

            Texture2D sidewalkUrban = SaveTexture("Road_SidewalkUrban", CreateConcrete(4409, 0.50f, true, false));
            Texture2D sidewalkRural = SaveTexture("Road_SidewalkRural", CreateConcrete(5501, 0.47f, true, false));
            Texture2D sidewalkBroken = SaveTexture("Road_SidewalkBroken", CreateConcrete(6607, 0.41f, true, true));

            SaveMaterial("Road_AsphaltUrban", asphaltUrban, 0.10f);
            SaveMaterial("Road_ConcreteRural", concreteRural, 0.06f);
            SaveMaterial("Road_AsphaltBroken", asphaltBroken, 0.07f);
            SaveMaterial("Road_SidewalkUrban", sidewalkUrban, 0.07f);
            SaveMaterial("Road_SidewalkRural", sidewalkRural, 0.06f);
            SaveMaterial("Road_SidewalkBroken", sidewalkBroken, 0.05f);

            // 标线用独立材质而不是 MaterialPropertyBlock：MPB 不参与序列化，进播放模式就会丢色
            SaveMaterial("Road_MarkingYellow", null, 0.18f, new Color(0.86f, 0.70f, 0.16f, 1f));
            SaveMaterial("Road_MarkingWhite", null, 0.18f, new Color(0.87f, 0.87f, 0.83f, 1f));
            SaveMaterial("Road_MarkingFaded", null, 0.15f, new Color(0.52f, 0.52f, 0.48f, 1f));

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        #region 贴图生成

        /// <summary>沥青：低频斑驳 + 细颗粒 + 碎石点。</summary>
        private static Color[] CreateAsphalt(int seed, float baseValue, float grain, float gravelChance)
        {
            var pixels = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float v = (y + 0.5f) / Size;

                    float blotch = Fbm(u, v, 4, 4, seed) - 0.5f;
                    float fine = Hash(x, y, seed + 99) - 0.5f;
                    float value = baseValue + blotch * 0.07f + fine * grain;

                    float speck = Hash(x, y, seed + 7);
                    if (speck > 1f - gravelChance) value += 0.07f + Hash(x, y, seed + 21) * 0.09f;
                    else if (speck < gravelChance * 0.7f) value -= 0.045f;

                    value = Mathf.Clamp01(value);
                    pixels[y * Size + x] = new Color(value * 0.97f, value * 0.98f, value * 1.03f, 1f);
                }
            }

            return pixels;
        }

        /// <summary>水泥：浅灰细噪 + 可选分缝（1 米一道）+ 可选裂纹。</summary>
        private static Color[] CreateConcrete(int seed, float baseValue, bool joints, bool cracked)
        {
            var pixels = new Color[Size * Size];
            int slabPixels = Size / 2; // 2 米贴图里切成 1 米见方的板

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float v = (y + 0.5f) / Size;

                    float blotch = Fbm(u, v, 4, 4, seed) - 0.5f;
                    float fine = Hash(x, y, seed + 31) - 0.5f;
                    float value = baseValue + blotch * 0.05f + fine * 0.035f;

                    if (joints)
                    {
                        // 每块板的色差
                        float tone = Hash(x / slabPixels, y / slabPixels, seed + 5) - 0.5f;
                        value += tone * 0.03f;

                        int jointWidth = 2;
                        bool onJoint = x % slabPixels < jointWidth || y % slabPixels < jointWidth;
                        if (onJoint) value *= 0.62f;
                    }

                    value = Mathf.Clamp01(value);
                    pixels[y * Size + x] = new Color(value * 1.02f, value, value * 0.96f, 1f);
                }
            }

            if (cracked)
            {
                DrawCracks(pixels, 12, seed + 17,
                    new Color(0.14f, 0.14f, 0.13f, 0.85f),
                    new Color(0.30f, 0.30f, 0.28f, 0.55f),
                    24, 110);
                DrawStains(pixels, seed + 23, 0.36f, 0.16f);
            }

            return pixels;
        }

        /// <summary>废土破损沥青：沥青底 + 修补补丁 + 油污 + 密集裂纹。</summary>
        private static Color[] CreateBrokenAsphalt(int seed)
        {
            Color[] pixels = CreateAsphalt(seed, 0.15f, 0.06f, 0.035f);

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float v = (y + 0.5f) / Size;

                    // 补丁：低频噪声高值区域被重新铺过，颜色更浅、更平整
                    float patch = Fbm(u, v, 3, 3, seed + 41);
                    if (patch > 0.60f)
                    {
                        float amount = Mathf.InverseLerp(0.60f, 0.72f, patch);
                        Color baseColor = pixels[y * Size + x];
                        var patchColor = new Color(0.30f, 0.30f, 0.31f, 1f);
                        pixels[y * Size + x] = Color.Lerp(baseColor, patchColor, amount * 0.75f);
                    }

                    // 油污：低频噪声低值区域压暗
                    float stain = Fbm(u, v, 2, 4, seed + 77);
                    if (stain < 0.38f)
                    {
                        float amount = Mathf.InverseLerp(0.38f, 0.24f, stain);
                        pixels[y * Size + x] *= 1f - amount * 0.45f;
                    }
                }
            }

            DrawCracks(pixels, 16, seed + 5,
                new Color(0.05f, 0.05f, 0.055f, 0.9f),
                new Color(0.26f, 0.26f, 0.265f, 0.6f),
                30, 140);

            return pixels;
        }

        /// <summary>随机游走画裂纹，坐标取模保证可平铺。</summary>
        private static void DrawCracks(Color[] pixels, int count, int seed, Color crackColor, Color edgeColor, int minSteps, int maxSteps)
        {
            var random = new System.Random(seed);
            for (int i = 0; i < count; i++)
            {
                float x = (float)random.NextDouble() * Size;
                float y = (float)random.NextDouble() * Size;
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                int steps = random.Next(minSteps, maxSteps);

                for (int s = 0; s < steps; s++)
                {
                    angle += ((float)random.NextDouble() - 0.5f) * 0.85f;
                    x += Mathf.Cos(angle) * 1.7f;
                    y += Mathf.Sin(angle) * 1.7f;

                    int px = WrapPixel(Mathf.RoundToInt(x));
                    int py = WrapPixel(Mathf.RoundToInt(y));
                    Plot(pixels, px, py, crackColor);
                    Plot(pixels, px + 1, py, edgeColor);
                    Plot(pixels, px, py + 1, edgeColor);
                }
            }
        }

        private static void DrawStains(Color[] pixels, int seed, float threshold, float strength)
        {
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float v = (y + 0.5f) / Size;
                    float stain = Fbm(u, v, 2, 4, seed);
                    if (stain >= threshold) continue;

                    float amount = Mathf.InverseLerp(threshold, threshold - 0.12f, stain);
                    pixels[y * Size + x] *= 1f - amount * strength;
                }
            }
        }

        private static void Plot(Color[] pixels, int x, int y, Color color)
        {
            int index = WrapPixel(y) * Size + WrapPixel(x);
            pixels[index] = Color.Lerp(pixels[index], new Color(color.r, color.g, color.b, 1f), color.a);
        }

        private static int WrapPixel(int value)
        {
            value %= Size;
            return value < 0 ? value + Size : value;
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

        /// <summary>周期性格点噪声（取模），所以贴图左右上下都能无缝接上。</summary>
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

            string path = $"{ProceduralRoad.MaterialFolder}/{name}.png";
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

        private static void SaveMaterial(string name, Texture2D texture, float smoothness, Color? color = null)
        {
            string path = $"{ProceduralRoad.MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Standard"));
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = Shader.Find("Standard");
            material.SetTexture("_MainTex", texture);
            material.SetColor("_Color", color ?? Color.white);
            material.SetFloat("_Glossiness", smoothness);
            material.SetFloat("_Metallic", 0f);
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
