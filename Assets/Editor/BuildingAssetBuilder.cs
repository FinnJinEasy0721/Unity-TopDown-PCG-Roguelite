using System.IO;
using TopDown.Environment;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TopDown.EditorTools
{
    /// <summary>
    /// 程序化生成建筑用到的贴图与材质（不依赖外部美术资源）：
    /// 四种墙面、一张门窗图集、屋顶沥青、金属、涂鸦与招牌底板。
    /// 每个材质同时生成 Opaque 与 _Fade 两版，后者用于高层挡住玩家视线时的淡出。
    /// 菜单：TopDown/建筑/生成材质（重建全部）
    /// </summary>
    public static class BuildingAssetBuilder
    {
        private const int Size = 512;
        private const int AtlasSize = 1024;
        private const int SignPanelWidth = 256;
        private const int SignPanelHeight = 64;

        private const float WallTileMeters = 2f;
        private const float RoofTileMeters = 4f;
        private const float MetalTileMeters = 1f;

        [MenuItem("TopDown/建筑/生成材质（重建全部）")]
        private static void BuildAllFromMenu()
        {
            int count = BuildAll();
            Debug.Log($"[{nameof(BuildingAssetBuilder)}] 建筑贴图与材质已生成到 {BuildingAssetPaths.MaterialFolder}（贴图+材质共 {count} 项）。");
        }

        /// <summary>重新生成全部贴图与材质，返回写入的文件数。</summary>
        public static int BuildAll()
        {
            EnsureFolder(BuildingAssetPaths.MaterialFolder);
            EnsureFolder(BuildingAssetPaths.SignFolder);

            Texture2D concrete = SaveTexture("Building_Wall_Concrete", CreateConcrete(1101), Size, Size);
            Texture2D brick = SaveTexture("Building_Wall_Brick", CreateBrick(2203), Size, Size);
            Texture2D plaster = SaveTexture("Building_Wall_Plaster", CreatePlaster(3307), Size, Size);
            Texture2D tile = SaveTexture("Building_Wall_Tile", CreateTile(4409), Size, Size);
            Texture2D openings = SaveTexture("Building_Openings", CreateOpenings(5519), AtlasSize, AtlasSize);
            Texture2D roof = SaveTexture("Building_Roof", CreateRoof(6619), Size, Size);
            Texture2D metal = SaveTexture("Building_Metal", CreateMetal(7723), Size, Size);
            Texture2D graffitiA = SaveTexture("Building_Graffiti_01", CreateGraffiti(8819, 0), Size, Size, transparent: true);
            Texture2D graffitiB = SaveTexture("Building_Graffiti_02", CreateGraffiti(9931, 1), Size, Size, transparent: true);
            Texture2D panelDark = SaveTexture("Building_SignPanel_Dark", CreateSignPanel(1117, new Color(0.12f, 0.13f, 0.15f), new Color(0.55f, 0.57f, 0.6f)),
                SignPanelWidth, SignPanelHeight, wrap: TextureWrapMode.Clamp);
            Texture2D panelRed = SaveTexture("Building_SignPanel_Red", CreateSignPanel(2221, new Color(0.52f, 0.08f, 0.05f), new Color(0.86f, 0.82f, 0.76f)),
                SignPanelWidth, SignPanelHeight, wrap: TextureWrapMode.Clamp);
            Texture2D panelWhite = SaveTexture("Building_SignPanel_White", CreateSignPanel(3331, new Color(0.86f, 0.85f, 0.81f), new Color(0.2f, 0.2f, 0.2f)),
                SignPanelWidth, SignPanelHeight, wrap: TextureWrapMode.Clamp);

            // —— 现代风格：白墙、玻璃幕墙、浅灰金属、植被、黑底白字招牌 ——
            Texture2D wallWhite = SaveTexture("Building_Wall_White", CreateWhitePlaster(1201), Size, Size);
            Texture2D facadeGlass = SaveTexture("Building_Facade_Glass", CreateFacadeGlass(1301), Size, Size);
            Texture2D metalLight = SaveTexture("Building_Metal_Light", CreateLightMetal(1409), Size, Size);
            Texture2D greenery = SaveTexture("Building_Greenery", CreateGreenery(1511), Size, Size);
            Texture2D panelModern = SaveTexture("Building_SignPanel_Modern", CreateModernSignPanel(1613),
                SignPanelWidth, SignPanelHeight, wrap: TextureWrapMode.Clamp);

            SaveBoth(Material(BuildingAssetPaths.WallConcrete, concrete, 0.02f, 0.08f, vertexTint: 1f));
            SaveBoth(Material(BuildingAssetPaths.WallBrick, brick, 0.02f, 0.06f, vertexTint: 1f));
            SaveBoth(Material(BuildingAssetPaths.WallPlaster, plaster, 0.01f, 0.05f, vertexTint: 1f));
            SaveBoth(Material(BuildingAssetPaths.WallTile, tile, 0.04f, 0.22f, vertexTint: 1f));
            SaveBoth(Material(BuildingAssetPaths.Roof, roof, 0.05f, 0.12f, vertexTint: 0f));
            SaveBoth(Material(BuildingAssetPaths.Metal, metal, 0.42f, 0.4f, vertexTint: 1f));
            SaveBoth(Material(BuildingAssetPaths.Openings, openings, 0.05f, 0.52f,
                vertexTint: 1f, emissionMap: openings, emissionColor: new Color(1f, 0.79f, 0.47f), emissionStrength: 1.15f));

            // 涂鸦本身就是半透明材质，fade 版只是更淡一点
            SaveBoth(Material(BuildingAssetPaths.Graffiti, graffitiA, 0f, 0.04f,
                vertexTint: 0f, transparentBase: true, fadeAlpha: 0.85f));

            SaveBoth(Material(BuildingAssetPaths.SignPanelDark, panelDark, 0.12f, 0.32f,
                vertexTint: 0f, emissionMap: panelDark, emissionColor: new Color(1f, 0.93f, 0.82f), emissionStrength: 0.28f));
            SaveBoth(Material(BuildingAssetPaths.SignPanelRed, panelRed, 0.1f, 0.3f,
                vertexTint: 0f, emissionMap: panelRed, emissionColor: new Color(1f, 0.9f, 0.8f), emissionStrength: 0.3f));
            SaveBoth(Material(BuildingAssetPaths.SignPanelWhite, panelWhite, 0.08f, 0.28f,
                vertexTint: 0f, emissionMap: panelWhite, emissionColor: new Color(1f, 0.96f, 0.88f), emissionStrength: 0.2f));

            SaveBoth(Material(BuildingAssetPaths.WallWhite, wallWhite, 0.02f, 0.15f, vertexTint: 1f));
            SaveBoth(Material(BuildingAssetPaths.FacadeGlass, facadeGlass, 0.15f, 0.72f,
                vertexTint: 1f, emissionMap: facadeGlass, emissionColor: new Color(1f, 0.93f, 0.82f), emissionStrength: 0.85f));
            SaveBoth(Material(BuildingAssetPaths.MetalLight, metalLight, 0.5f, 0.45f, vertexTint: 1f));
            SaveBoth(Material(BuildingAssetPaths.Greenery, greenery, 0f, 0.08f, vertexTint: 1f));
            SaveBoth(Material(BuildingAssetPaths.SignPanelModern, panelModern, 0.1f, 0.35f,
                vertexTint: 0f, emissionMap: panelModern, emissionColor: new Color(1f, 0.96f, 0.9f), emissionStrength: 0.85f));

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 两张涂鸦共用同一材质槽：第二张只保留贴图资产，供招牌烘焙/手工替换用
            KeepTexture(graffitiB);

            return 18;
        }

        private static void KeepTexture(Texture2D texture)
        {
            if (texture != null) EditorUtility.SetDirty(texture);
        }

        #region 贴图生成：墙面

        /// <summary>混凝土：中性灰底 + 斑驳 + 模板缝 + 竖向雨痕。</summary>
        private static Color[] CreateConcrete(int seed)
        {
            var pixels = new Color[Size * Size];

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float v = (y + 0.5f) / Size;

                    float blotch = Fbm(u, v, 4, 4, seed) - 0.5f;
                    float fine = Fbm(u, v, 16, 2, seed + 3) - 0.5f;

                    float value = 0.63f + blotch * 0.1f + fine * 0.05f;

                    // 模板缝：每 0.5m 一条（512px 覆盖 2m）
                    if (y % 128 < 5) value *= 0.84f;
                    if (x % 256 < 4) value *= 0.88f;

                    // 竖向雨痕：x 方向一维噪声（周期取模，横向无缝），长度由 2D 噪声控制
                    float vertical = ValueNoise(u, 0.5f, 48, seed + 7) - 0.5f;
                    float lengthMask = Mathf.SmoothStep(0.35f, 0.8f, ValueNoise(u, v, 3, seed + 11));
                    value -= vertical * 0.1f * lengthMask;

                    float speck = Hash(x, y, seed + 71);
                    if (speck > 0.992f) value *= 0.72f;

                    value = Mathf.Clamp01(value);
                    pixels[y * Size + x] = new Color(value * 1.0f, value * 1.0f, value * 1.02f, 1f);
                }
            }

            return pixels;
        }

        /// <summary>砖墙：错缝砖 + 砂浆缝 + 每块砖独立明度 + 少量缺角。</summary>
        private static Color[] CreateBrick(int seed)
        {
            var pixels = new Color[Size * Size];

            const int rowHeight = 64;
            const int brickWidth = 128;
            const int mortar = 6;

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    int row = y / rowHeight;
                    int offset = (row & 1) * (brickWidth / 2);
                    int localX = (x + offset) % brickWidth;
                    int localY = y % rowHeight;

                    bool isMortar = localY < mortar || localX < mortar;
                    if (isMortar)
                    {
                        float mortarValue = 0.42f + (Hash(x, y, seed + 5) - 0.5f) * 0.06f;
                        pixels[y * Size + x] = new Color(mortarValue, mortarValue * 0.99f, mortarValue * 0.96f, 1f);
                        continue;
                    }

                    int brickX = (x + offset) / brickWidth;
                    int brickY = row;
                    float tone = Hash(brickX, brickY, seed);
                    float grain = Hash(x / 2, y / 2, seed + 13) - 0.5f;

                    // 砖红基色，明度按砖块随机（整体提亮，正午阳光下不至于发黑）
                    float light = 0.9f + tone * 0.2f + grain * 0.05f;
                    Color brickColor = new Color(0.68f, 0.49f, 0.41f, 1f) * light;

                    // 缺角/破损：少数砖出现深色缺口
                    float chip = Hash(brickX, brickY, seed + 29);
                    if (chip > 0.93f && localX < brickWidth * 0.35f)
                    {
                        brickColor *= 0.55f;
                    }

                    pixels[y * Size + x] = new Color(brickColor.r, brickColor.g, brickColor.b, 1f);
                }
            }

            return pixels;
        }

        /// <summary>抹灰：暖白底 + 大斑块 + 细裂纹 + 污渍。</summary>
        private static Color[] CreatePlaster(int seed)
        {
            var pixels = new Color[Size * Size];

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float v = (y + 0.5f) / Size;

                    float blotch = Fbm(u, v, 3, 4, seed) - 0.5f;
                    float grime = Fbm(u, v, 6, 3, seed + 17);
                    float fine = Hash(x, y, seed + 23) - 0.5f;

                    float value = 0.75f + blotch * 0.07f + fine * 0.025f;
                    if (grime > 0.62f) value -= (grime - 0.62f) * 0.35f;

                    Color color = new Color(value * 1.01f, value * 0.99f, value * 0.94f, 1f);
                    pixels[y * Size + x] = color;
                }
            }

            // 三条裂纹：起点终点都在贴图内部，避免破坏无缝平铺
            DrawCracks(pixels, seed, 3);
            return pixels;
        }

        private static void DrawCracks(Color[] pixels, int seed, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float x = 0.15f + Hash(i, 0, seed + 41) * 0.7f;
                float y = 0.15f + Hash(i, 1, seed + 43) * 0.7f;
                float angle = Hash(i, 2, seed + 47) * Mathf.PI * 2f;
                int steps = 18 + (int)(Hash(i, 3, seed + 53) * 20f);

                for (int s = 0; s < steps; s++)
                {
                    angle += (Hash(i, s + 10, seed + 59) - 0.5f) * 0.8f;
                    float step = 0.012f + Hash(i, s + 20, seed + 61) * 0.012f;
                    x += Mathf.Cos(angle) * step;
                    y += Mathf.Sin(angle) * step;
                    if (x <= 0.02f || x >= 0.98f || y <= 0.02f || y >= 0.98f) break;

                    int px = Mathf.Clamp(Mathf.RoundToInt(x * Size), 0, Size - 1);
                    int py = Mathf.Clamp(Mathf.RoundToInt(y * Size), 0, Size - 1);
                    float fade = 1f - (float)s / steps;
                    Color crack = new Color(0.36f, 0.34f, 0.31f, 1f);
                    pixels[py * Size + px] = Color.Lerp(pixels[py * Size + px], crack, 0.75f * fade);
                }
            }
        }

        /// <summary>诊所瓷砖：方格缝 + 每格轻微色差 + 少量污点。</summary>
        private static Color[] CreateTile(int seed)
        {
            var pixels = new Color[Size * Size];

            const int cell = 128;
            const int joint = 5;

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    int cx = x / cell;
                    int cy = y / cell;
                    int lx = x % cell;
                    int ly = y % cell;

                    if (lx < joint || ly < joint)
                    {
                        float jointValue = 0.62f + (Hash(x, y, seed + 3) - 0.5f) * 0.05f;
                        pixels[y * Size + x] = new Color(jointValue, jointValue, jointValue * 0.98f, 1f);
                        continue;
                    }

                    float tone = Hash(cx, cy, seed) - 0.5f;
                    float grain = Hash(x / 2, y / 2, seed + 9) - 0.5f;
                    float value = 0.85f + tone * 0.05f + grain * 0.02f;

                    // 轻微青绿倾向 + 边缘高光
                    Color color = new Color(value * 0.97f, value * 1.0f, value * 0.98f, 1f);
                    if (lx < joint + 4 || ly < joint + 4) color *= 1.06f;

                    float stain = Fbm(x / (float)Size, y / (float)Size, 8, 2, seed + 21);
                    if (stain > 0.68f) color *= 1f - (stain - 0.68f) * 0.6f;

                    pixels[y * Size + x] = color;
                }
            }

            return pixels;
        }

        #endregion

        #region 贴图生成：门窗图集

        /// <summary>
        /// 2×2 门窗图集：左下普通窗、右下破窗、左上玻璃门、右上卷帘门。
        /// 每个象限自己留边距，避免 mipmap 采样串色。
        /// </summary>
        private static Color[] CreateOpenings(int seed)
        {
            var pixels = new Color[AtlasSize * AtlasSize];

            DrawQuadrant(pixels, 0, 0, (u, v) => WindowPixel(u, v, seed, broken: false));
            DrawQuadrant(pixels, 1, 0, (u, v) => WindowPixel(u, v, seed + 37, broken: true));
            DrawQuadrant(pixels, 0, 1, (u, v) => GlassDoorPixel(u, v, seed + 71));
            DrawQuadrant(pixels, 1, 1, (u, v) => RollerPixel(u, v, seed + 101));

            return pixels;
        }

        private static void DrawQuadrant(Color[] pixels, int qx, int qy, System.Func<float, float, Color> draw)
        {
            int quad = AtlasSize / 2;
            int originX = qx * quad;
            int originY = qy * quad;

            for (int y = 0; y < quad; y++)
            {
                for (int x = 0; x < quad; x++)
                {
                    float u = (x + 0.5f) / quad;
                    float v = (y + 0.5f) / quad;
                    pixels[(originY + y) * AtlasSize + (originX + x)] = draw(u, v);
                }
            }
        }

        private static Color WindowPixel(float u, float v, int seed, bool broken)
        {
            const float outer = 0.07f;
            const float frame = 0.11f;

            if (u < outer || u > 1f - outer || v < outer || v > 1f - outer)
            {
                return new Color(0.16f, 0.17f, 0.18f, 1f);
            }

            if (u < frame || u > 1f - frame || v < frame || v > 1f - frame)
            {
                float edge = 0.3f + (Hash((int)(u * 512f), (int)(v * 512f), seed) - 0.5f) * 0.04f;
                return new Color(edge, edge, edge * 1.02f, 1f);
            }

            // 内侧一条阴影，制造窗洞厚度
            if (u < frame + 0.018f || u > 1f - frame - 0.018f || v < frame + 0.018f || v > 1f - frame - 0.018f)
            {
                return new Color(0.1f, 0.11f, 0.12f, 1f);
            }

            bool mullion = (Mathf.Abs(u - 0.5f) < 0.012f) || (Mathf.Abs(v - 0.5f) < 0.012f);
            if (mullion) return new Color(0.2f, 0.21f, 0.22f, 1f);

            if (broken)
            {
                float hole = Fbm(u, v, 8, 3, seed);
                float brokenEdge = Fbm(u, v, 4, 2, seed + 13);
                if (hole + brokenEdge * 0.25f > 0.42f)
                {
                    float darkness = 0.035f + Hash((int)(u * 512f), (int)(v * 512f), seed + 7) * 0.03f;
                    return new Color(darkness, darkness, darkness * 1.1f, 1f);
                }

                // 残留玻璃更亮、更碎
                float shard = Hash((int)(u * 90f), (int)(v * 90f), seed + 23);
                float glassValue = 0.3f + shard * 0.28f;
                return new Color(glassValue * 0.85f, glassValue * 0.95f, glassValue * 1.05f, 1f);
            }

            // 正常玻璃：上暗下亮 + 斜向反光（整体提亮，室内看起来才不像黑洞）
            float sky = Mathf.Lerp(0.34f, 0.58f, Mathf.Pow(v, 1.4f));
            float reflection = Mathf.Clamp01(1f - Mathf.Abs((u - v) * 2.6f - 0.1f));
            float value = sky + reflection * 0.16f;

            float dirt = Fbm(u, v, 6, 2, seed + 31);
            if (dirt > 0.66f) value -= (dirt - 0.66f) * 0.25f;

            return new Color(value * 0.82f, value * 0.94f, value * 1.06f, 1f);
        }

        private static Color GlassDoorPixel(float u, float v, int seed)
        {
            const float side = 0.06f;
            const float top = 0.05f;
            const float bottom = 0.14f;

            if (u < side || u > 1f - side || v < bottom || v > 1f - top)
            {
                return new Color(0.14f, 0.15f, 0.16f, 1f);
            }

            // 上下两块玻璃之间的横档
            if (Mathf.Abs(v - 0.62f) < 0.016f) return new Color(0.19f, 0.2f, 0.21f, 1f);

            float sky = Mathf.Lerp(0.34f, 0.62f, Mathf.Pow(v, 1.2f));
            float reflection = Mathf.Clamp01(1f - Mathf.Abs((u - v) * 2.2f));
            float value = sky + reflection * 0.18f;

            // 横向金属把手
            if (v > 0.44f && v < 0.465f && u > 0.16f && u < 0.84f)
            {
                return new Color(0.72f, 0.73f, 0.75f, 1f);
            }

            // 底部踢脚板
            if (v < bottom + 0.06f) return new Color(0.24f, 0.25f, 0.26f, 1f);

            return new Color(value * 0.8f, value * 0.92f, value * 1.05f, 1f);
        }

        private static Color RollerPixel(float u, float v, int seed)
        {
            // 左右导轨
            if (u < 0.05f || u > 0.95f) return new Color(0.26f, 0.27f, 0.28f, 1f);

            int stripe = Mathf.FloorToInt(v * 22f);
            float shade = (stripe & 1) == 0 ? 0.46f : 0.38f;

            float grain = Hash((int)(u * 256f), (int)(v * 256f), seed) - 0.5f;
            float value = shade + grain * 0.03f;

            // 锈斑
            float rust = Fbm(u, v, 5, 3, seed + 11);
            Color color = new Color(value * 0.97f, value * 0.99f, value * 1.02f, 1f);
            if (rust > 0.7f)
            {
                float t = Mathf.Clamp01((rust - 0.7f) * 4f);
                color = Color.Lerp(color, new Color(0.42f, 0.26f, 0.14f, 1f), t * 0.55f);
            }

            // 底部磨损
            if (v < 0.1f) color *= 0.82f;

            // 横向分隔线
            if (Mathf.Repeat(v * 22f, 1f) < 0.08f) color *= 0.86f;

            return color;
        }

        #endregion

        #region 贴图生成：屋顶 / 金属 / 涂鸦 / 招牌底板

        private static Color[] CreateRoof(int seed)
        {
            var pixels = new Color[Size * Size];

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float v = (y + 0.5f) / Size;

                    float grain = Hash(x, y, seed) - 0.5f;
                    float patch = Fbm(u, v, 4, 3, seed + 5) - 0.5f;

                    float value = 0.22f + grain * 0.03f + patch * 0.05f;

                    // 接缝：每 1m 一条（512px 覆盖 4m）
                    if (y % 128 < 3 || x % 128 < 3) value *= 0.72f;

                    // 积水/油渍
                    float stain = Fbm(u, v, 6, 2, seed + 17);
                    if (stain > 0.68f) value *= 0.82f;

                    value = Mathf.Clamp01(value);
                    pixels[y * Size + x] = new Color(value, value * 1.01f, value * 1.04f, 1f);
                }
            }

            return pixels;
        }

        private static Color[] CreateMetal(int seed)
        {
            var pixels = new Color[Size * Size];

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float v = (y + 0.5f) / Size;

                    // 竖向拉丝（横向一维无缝噪声）
                    float brushed = ValueNoise(u, 0.5f, 64, seed) - 0.5f;
                    float blotch = Fbm(u, v, 5, 3, seed + 7) - 0.5f;
                    float value = 0.55f + brushed * 0.07f + blotch * 0.05f;

                    Color color = new Color(value * 0.98f, value, value * 1.03f, 1f);

                    float rust = Fbm(u, v, 7, 3, seed + 19);
                    if (rust > 0.82f)
                    {
                        float t = Mathf.Clamp01((rust - 0.82f) * 5f);
                        color = Color.Lerp(color, new Color(0.38f, 0.24f, 0.14f, 1f), t * 0.5f);
                    }

                    pixels[y * Size + x] = color;
                }
            }

            return pixels;
        }

        /// <summary>涂鸦：透明底 + 几条粗笔画 + 喷漆颗粒。贴到墙上作为破败装饰。</summary>
        private static Color[] CreateGraffiti(int seed, int variant)
        {
            var pixels = new Color[Size * Size];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color(0f, 0f, 0f, 0f);

            Color[] palette =
            {
                new Color(0.68f, 0.11f, 0.07f, 1f),
                new Color(0.9f, 0.89f, 0.85f, 1f),
                new Color(0.07f, 0.07f, 0.08f, 1f),
                new Color(0.82f, 0.68f, 0.12f, 1f),
            };

            int strokes = 3 + variant % 2;
            for (int s = 0; s < strokes; s++)
            {
                float x0 = 0.15f + Hash(s, variant, seed) * 0.7f;
                float y0 = 0.2f + Hash(s, variant + 5, seed) * 0.6f;
                float x1 = 0.15f + Hash(s, variant + 11, seed) * 0.7f;
                float y1 = 0.2f + Hash(s, variant + 17, seed) * 0.6f;
                float radius = 0.02f + Hash(s, variant + 23, seed) * 0.026f;
                Color color = palette[(int)(Hash(s, variant + 29, seed) * palette.Length) % palette.Length];

                DrawStroke(pixels, x0, y0, x1, y1, radius, color, seed + s * 31);
            }

            // 一个喷漆色块
            float cx = 0.25f + Hash(variant, 41, seed) * 0.5f;
            float cy = 0.3f + Hash(variant, 43, seed) * 0.4f;
            float rx = 0.1f + Hash(variant, 47, seed) * 0.08f;
            float ry = 0.06f + Hash(variant, 53, seed) * 0.06f;
            Color blob = palette[(variant + 2) % palette.Length];
            blob.a = 0.55f;

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float v = (y + 0.5f) / Size;
                    float dx = (u - cx) / rx;
                    float dy = (v - cy) / ry;
                    if (dx * dx + dy * dy < 1f)
                    {
                        int index = y * Size + x;
                        pixels[index] = Blend(pixels[index], blob);
                    }
                }
            }

            return pixels;
        }

        private static void DrawStroke(Color[] pixels, float x0, float y0, float x1, float y1, float radius, Color color, int seed)
        {
            float minX = Mathf.Min(x0, x1) - radius - 0.03f;
            float maxX = Mathf.Max(x0, x1) + radius + 0.03f;
            float minY = Mathf.Min(y0, y1) - radius - 0.03f;
            float maxY = Mathf.Max(y0, y1) + radius + 0.03f;

            int px0 = Mathf.Clamp(Mathf.FloorToInt(minX * Size), 0, Size - 1);
            int px1 = Mathf.Clamp(Mathf.CeilToInt(maxX * Size), 0, Size - 1);
            int py0 = Mathf.Clamp(Mathf.FloorToInt(minY * Size), 0, Size - 1);
            int py1 = Mathf.Clamp(Mathf.CeilToInt(maxY * Size), 0, Size - 1);

            Vector2 a = new Vector2(x0, y0) * Size;
            Vector2 b = new Vector2(x1, y1) * Size;
            float r = radius * Size;

            for (int y = py0; y <= py1; y++)
            {
                for (int x = px0; x <= px1; x++)
                {
                    float distance = DistanceToSegment(new Vector2(x, y), a, b);
                    if (distance > r + 4f) continue;

                    float alpha = distance <= r ? 1f : 1f - (distance - r) / 4f;
                    float speck = Hash(x, y, seed);
                    if (alpha < 1f && speck < 0.45f) continue;

                    Color paint = color;
                    paint.a = Mathf.Clamp01(alpha * (0.75f + speck * 0.25f));
                    int index = y * Size + x;
                    pixels[index] = Blend(pixels[index], paint);
                }
            }
        }

        private static Color Blend(Color under, Color over)
        {
            float alpha = Mathf.Clamp01(over.a);
            float outAlpha = alpha + under.a * (1f - alpha);
            if (outAlpha <= 0.0001f) return new Color(0f, 0f, 0f, 0f);

            Color result = (over * alpha + under * under.a * (1f - alpha)) / outAlpha;
            result.a = outAlpha;
            return result;
        }

        private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lengthSquared = ab.sqrMagnitude;
            if (lengthSquared < 0.0001f) return Vector2.Distance(point, a);
            float t = Mathf.Clamp01(Vector2.Dot(point - a, ab) / lengthSquared);
            return Vector2.Distance(point, a + ab * t);
        }

        private static Color[] CreateSignPanel(int seed, Color baseColor, Color borderColor)
        {
            var pixels = new Color[SignPanelWidth * SignPanelHeight];

            for (int y = 0; y < SignPanelHeight; y++)
            {
                for (int x = 0; x < SignPanelWidth; x++)
                {
                    bool border = x < 4 || y < 4 || x >= SignPanelWidth - 4 || y >= SignPanelHeight - 4;
                    Color color = border ? borderColor : baseColor;

                    // 轻微噪点与横向划痕
                    float grain = Hash(x, y, seed) - 0.5f;
                    color *= 1f + grain * 0.035f;

                    if (!border && Hash(x / 3, y, seed + 11) > 0.988f) color *= 0.86f;

                    // 四角铆钉
                    if (IsNearCorner(x, y, 9)) color = Color.Lerp(color, new Color(0.8f, 0.8f, 0.82f, 1f), 0.8f);

                    color.a = 1f;
                    pixels[y * SignPanelWidth + x] = color;
                }
            }

            return pixels;
        }

        private static bool IsNearCorner(int x, int y, int offset)
        {
            const int radius = 3;
            int[] xs = { offset, SignPanelWidth - 1 - offset };
            int[] ys = { offset, SignPanelHeight - 1 - offset };

            foreach (int cx in xs)
            {
                foreach (int cy in ys)
                {
                    int dx = x - cx;
                    int dy = y - cy;
                    if (dx * dx + dy * dy <= radius * radius) return true;
                }
            }

            return false;
        }

        #region 现代风格贴图

        /// <summary>白色抹灰：细腻白底 + 极轻噪点 + 横向分缝。</summary>
        private static Color[] CreateWhitePlaster(int seed)
        {
            var pixels = new Color[Size * Size];

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float v = (y + 0.5f) / Size;

                    float blotch = Fbm(u, v, 5, 3, seed) - 0.5f;
                    float fine = Hash(x, y, seed + 11) - 0.5f;
                    float value = 0.95f + blotch * 0.02f + fine * 0.008f;

                    if (y % 256 < 2) value *= 0.955f;
                    if (x % 512 < 2 && y % 256 > 6) value *= 0.97f;

                    value = Mathf.Clamp01(value);
                    pixels[y * Size + x] = new Color(value, value, value * 0.995f, 1f);
                }
            }

            return pixels;
        }

        /// <summary>玻璃幕墙单元：金属边框 + 内部分格 + 玻璃反射；emission 用同图做夜间内透。</summary>
        private static Color[] CreateFacadeGlass(int seed)
        {
            var pixels = new Color[Size * Size];

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float v = (y + 0.5f) / Size;

                    const float frame = 0.055f;
                    bool isFrame = u < frame || u > 1f - frame || v < frame || v > 1f - frame;
                    bool isMullion = !isFrame && (Mathf.Abs(u - 0.5f) < 0.012f || Mathf.Abs(v - 0.5f) < 0.012f);

                    if (isFrame || isMullion)
                    {
                        float metal = 0.6f + (Hash(x, y, seed + 3) - 0.5f) * 0.04f;
                        if (isMullion) metal *= 0.86f;
                        pixels[y * Size + x] = new Color(metal * 0.98f, metal, metal * 1.03f, 1f);
                        continue;
                    }

                    float sky = Mathf.Lerp(0.26f, 0.5f, Mathf.Pow(v, 1.25f));
                    float reflection = Mathf.Clamp01(1f - Mathf.Abs((u - v) * 2.3f + 0.15f));
                    float value = sky + reflection * 0.2f;

                    float dirt = Fbm(u, v, 8, 2, seed + 19);
                    if (dirt > 0.72f) value *= 0.88f;

                    pixels[y * Size + x] = new Color(value * 0.82f, value * 0.94f, value * 1.1f, 1f);
                }
            }

            return pixels;
        }

        /// <summary>浅灰金属板：横向分缝 + 细拉丝。</summary>
        private static Color[] CreateLightMetal(int seed)
        {
            var pixels = new Color[Size * Size];

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float v = (y + 0.5f) / Size;

                    float brushed = ValueNoise(u, 0.5f, 64, seed) - 0.5f;
                    float blotch = Fbm(u, v, 5, 3, seed + 7) - 0.5f;
                    float value = 0.73f + brushed * 0.05f + blotch * 0.04f;
                    if (y % 128 < 2) value *= 0.9f;

                    value = Mathf.Clamp01(value);
                    pixels[y * Size + x] = new Color(value * 0.99f, value, value * 1.01f, 1f);
                }
            }

            return pixels;
        }

        /// <summary>植被：深绿底 + 叶簇噪点，用于屋顶绿篱与花坛。</summary>
        private static Color[] CreateGreenery(int seed)
        {
            var pixels = new Color[Size * Size];
            Color deep = new Color(0.1f, 0.24f, 0.1f, 1f);
            Color light = new Color(0.3f, 0.5f, 0.2f, 1f);

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float v = (y + 0.5f) / Size;

                    float clump = Fbm(u, v, 6, 3, seed);
                    float leaf = Fbm(u, v, 24, 2, seed + 17);
                    float t = Mathf.Clamp01(clump * 0.75f + leaf * 0.55f - 0.15f);
                    Color color = Color.Lerp(deep, light, t);

                    float speck = Hash(x, y, seed + 31);
                    if (speck > 0.94f) color *= 0.7f;

                    pixels[y * Size + x] = color;
                }
            }

            return pixels;
        }

        /// <summary>现代招牌底板：纯黑 + 细白框 + 无铆钉。</summary>
        private static Color[] CreateModernSignPanel(int seed)
        {
            var pixels = new Color[SignPanelWidth * SignPanelHeight];

            for (int y = 0; y < SignPanelHeight; y++)
            {
                for (int x = 0; x < SignPanelWidth; x++)
                {
                    bool outer = x < 3 || y < 3 || x >= SignPanelWidth - 3 || y >= SignPanelHeight - 3;
                    bool inner = x == 8 || y == 8 || x == SignPanelWidth - 9 || y == SignPanelHeight - 9;

                    Color color = new Color(0.055f, 0.06f, 0.07f, 1f);
                    if (outer) color = new Color(0.82f, 0.84f, 0.86f, 1f);
                    else if (inner) color = new Color(0.32f, 0.33f, 0.35f, 1f);

                    float grain = Hash(x, y, seed) - 0.5f;
                    color *= 1f + grain * 0.03f;
                    color.a = 1f;
                    pixels[y * SignPanelWidth + x] = color;
                }
            }

            return pixels;
        }

        #endregion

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

        #region 材质与资产写入

        private struct MaterialSpec
        {
            public string name;
            public Texture2D mainTex;
            public float metallic;
            public float glossiness;
            public float vertexTint;
            public Texture2D emissionMap;
            public Color emissionColor;
            public float emissionStrength;
            public bool transparentBase;
            public float fadeAlpha;
        }

        private static MaterialSpec Material(
            string name,
            Texture2D mainTex,
            float metallic,
            float glossiness,
            float vertexTint,
            Texture2D emissionMap = null,
            Color? emissionColor = null,
            float emissionStrength = 0f,
            bool transparentBase = false,
            float fadeAlpha = 0.22f)
        {
            return new MaterialSpec
            {
                name = name,
                mainTex = mainTex,
                metallic = metallic,
                glossiness = glossiness,
                vertexTint = vertexTint,
                emissionMap = emissionMap,
                emissionColor = emissionColor ?? Color.black,
                emissionStrength = emissionStrength,
                transparentBase = transparentBase,
                fadeAlpha = fadeAlpha,
            };
        }

        private static void SaveBoth(MaterialSpec spec)
        {
            if (spec.transparentBase)
            {
                // 涂鸦这类本身就要透明的材质：主版本也用 Fade 着色器
                SaveMaterial(spec, BuildingAssetPaths.ShaderFade, spec.fadeAlpha, spec.name);
                SaveMaterial(spec, BuildingAssetPaths.ShaderFade, spec.fadeAlpha * 0.55f, spec.name + "_Fade");
                return;
            }

            SaveMaterial(spec, BuildingAssetPaths.ShaderOpaque, 1f, spec.name);
            SaveMaterial(spec, BuildingAssetPaths.ShaderFade, spec.fadeAlpha, spec.name + "_Fade");
        }

        private static void SaveMaterial(MaterialSpec spec, string shaderName, float alpha, string assetName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogError($"[{nameof(BuildingAssetBuilder)}] 找不到着色器 {shaderName}，请先让 Unity 完成导入。");
                return;
            }

            bool fade = shaderName == BuildingAssetPaths.ShaderFade;
            string path = $"{BuildingAssetPaths.MaterialFolder}/{assetName}.mat";

            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            material.SetTexture("_MainTex", spec.mainTex);
            material.SetColor("_Color", Color.white);
            material.SetFloat("_Metallic", spec.metallic);
            material.SetFloat("_Glossiness", spec.glossiness);
            material.SetFloat("_VertexTint", spec.vertexTint);
            material.SetTexture("_EmissionMap", spec.emissionMap != null ? spec.emissionMap : Texture2D.blackTexture);
            material.SetColor("_EmissionColor", spec.emissionColor);
            material.SetFloat("_EmissionStrength", spec.emissionStrength);
            if (fade) material.SetFloat("_Alpha", alpha);

            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            material.enableInstancing = true;

            EditorUtility.SetDirty(material);
        }

        private static Texture2D SaveTexture(
            string name,
            Color[] pixels,
            int width,
            int height,
            TextureWrapMode wrap = TextureWrapMode.Repeat,
            bool transparent = false)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.SetPixels(pixels);
            texture.Apply(false, false);

            string path = $"{BuildingAssetPaths.MaterialFolder}/{name}.png";
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.wrapMode = wrap;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = true;
            importer.sRGBTexture = true;
            importer.anisoLevel = 4;
            importer.maxTextureSize = Mathf.Max(width, height);
            importer.textureCompression = TextureImporterCompression.CompressedHQ;

            if (transparent)
            {
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = true;
            }

            importer.SaveAndReimport();

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf)) return;

            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        #endregion
    }
}
