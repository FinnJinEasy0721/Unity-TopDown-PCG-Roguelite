using UnityEngine;

namespace TopDown.UI
{
    /// <summary>
    /// 菜单美术：所有贴图在运行时程序化生成（纸面、撕边、桌面、地图、印章、胶带、颗粒、暗角），
    /// 因此不依赖任何图片资产，也不会改动项目里的共享材质。生成结果静态缓存并标记 DontSave。
    /// 所有随机都使用固定种子，保证每次进入菜单看到的是同一张纸。
    /// </summary>
    public static class MenuArt
    {
        /// <summary>地图目标点的归一化位置（左下为原点），放置图钉与绘制红色路线时共用。</summary>
        public static readonly Vector2 MapObjectiveAnchor = new Vector2(0.615f, 0.445f);

        private static Sprite paperSheet;
        private static Sprite tornSheet;
        private static Sprite dossierSheet;
        private static Sprite desk;
        private static Sprite skyline;
        private static Sprite grainOverlay;
        private static Sprite vignette;
        private static Sprite coffeeRing;
        private static Sprite tape;
        private static Sprite stampRing;
        private static Sprite mapPaper;
        private static Sprite pin;
        private static Sprite inkLine;
        private static Sprite dashedLine;
        private static Sprite arrow;
        private static Sprite softCircle;
        private static Sprite scanBand;
        private static Sprite panelScrim;

        /// <summary>整张面板底色与卡片底色：深色玻璃，卡片略亮一档以便从底色里浮起来。</summary>
        private static readonly Color NoticeSheetColor = new Color(0.040f, 0.046f, 0.052f);
        private static readonly Color NoticeCardColor = new Color(0.058f, 0.066f, 0.073f);

        public static Sprite PaperSheet
        {
            get { if (paperSheet == null) paperSheet = BuildPaperSheet(384); return paperSheet; }
        }

        /// <summary>通告卡片底板（384，硬切边 + 黑框），用于面板卡片。</summary>
        public static Sprite TornSheet
        {
            get { if (tornSheet == null) tornSheet = BuildNoticeSheet(384, NoticeCardColor, true); return tornSheet; }
        }

        /// <summary>整张通告纸（1024），只给主菜单底板用，避免拉伸出现接缝。</summary>
        public static Sprite DossierSheet
        {
            get { if (dossierSheet == null) dossierSheet = BuildNoticeSheet(1024, NoticeSheetColor, false); return dossierSheet; }
        }

        public static Sprite Desk
        {
            get { if (desk == null) desk = BuildDesk(384); return desk; }
        }

        /// <summary>冷灰蓝的城市天际线剪影：天空渐变 + 地平线雾 + 三层楼宇 + 零星窗灯。</summary>
        public static Sprite Skyline
        {
            get { if (skyline == null) skyline = BuildSkyline(1280, 720); return skyline; }
        }

        public static Sprite Grain
        {
            get { if (grainOverlay == null) grainOverlay = BuildGrain(256); return grainOverlay; }
        }

        public static Sprite Vignette
        {
            get { if (vignette == null) vignette = BuildVignette(256); return vignette; }
        }

        public static Sprite CoffeeRing
        {
            get { if (coffeeRing == null) coffeeRing = BuildCoffeeRing(256); return coffeeRing; }
        }

        public static Sprite Tape
        {
            get { if (tape == null) tape = BuildTape(176, 58); return tape; }
        }

        public static Sprite StampRing
        {
            get { if (stampRing == null) stampRing = BuildStampRing(384); return stampRing; }
        }

        public static Sprite MapPaper
        {
            get { if (mapPaper == null) mapPaper = BuildMap(1024); return mapPaper; }
        }

        public static Sprite Pin
        {
            get { if (pin == null) pin = BuildPin(72); return pin; }
        }

        /// <summary>手绘横线（下划线、分隔线用），白色便于用 Image.color 叠色。</summary>
        public static Sprite InkLine
        {
            get { if (inkLine == null) inkLine = BuildInkLine(256, 10); return inkLine; }
        }

        public static Sprite DashedLine
        {
            get { if (dashedLine == null) dashedLine = BuildDashedLine(256, 6); return dashedLine; }
        }

        public static Sprite Arrow
        {
            get { if (arrow == null) arrow = BuildArrow(28); return arrow; }
        }

        public static Sprite SoftCircle
        {
            get { if (softCircle == null) softCircle = BuildSoftCircle(96); return softCircle; }
        }

        /// <summary>横向扫光条：中间亮、两侧渐隐，竖着拉满面板高度即是一条扫描光带。</summary>
        public static Sprite ScanBand
        {
            get { if (scanBand == null) scanBand = BuildScanBand(160, 8); return scanBand; }
        }

        /// <summary>面板内的暗衬：底部最重、往上逐渐透明，用来压住城市实拍保证文字对比。</summary>
        public static Sprite PanelScrim
        {
            get { if (panelScrim == null) panelScrim = BuildPanelScrim(8, 256); return panelScrim; }
        }

        /// <summary>黄黑警戒胶带的单块纹理尺寸（1 纹理像素 = 1 UI 单位）。</summary>
        public const float HazardTileWidth = 192f;
        public const float HazardTileHeight = 16f;

        private static Texture2D hazardTexture;

        /// <summary>
        /// 黄黑 45° 警戒胶带纹理。必须用 RawImage.uvRect 平铺：Image.Type.Tiled 会按 PPU
        /// 把切片重新缩放，斜纹角度会歪掉，整条会变成一块纯色。
        /// </summary>
        public static Texture2D HazardTexture
        {
            get
            {
                if (hazardTexture == null)
                    hazardTexture = BuildHazardTexture((int)HazardTileWidth, (int)HazardTileHeight);
                return hazardTexture;
            }
        }

        // ───────────────────────── 纸面 ─────────────────────────

        private static Sprite BuildPaperSheet(int size)
        {
            Texture2D tex = NewTexture(size, size, "MenuPaperSheet");
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;
                    Color c = PaperColor(u, v, 17, 0.2f);

                    float stain = Mathf.Max(
                        Blob(u, v, 0.18f, 0.74f, 0.19f),
                        Blob(u, v, 0.82f, 0.24f, 0.14f) * 0.8f);
                    c = Color.Lerp(c, new Color(0.60f, 0.47f, 0.30f), stain * 0.18f);
                    c.a = 1f;
                    px[y * size + x] = c;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, false);
            return ToSprite(tex, Vector4.zero);
        }

        /// <summary>
        /// 深色面板：冷灰玻璃 + 印刷安全网格 + 轻微光斑。片卡模式在四边压 2px 浅色描边，
        /// 让卡片能从整张衬底上"跳"出来。
        /// </summary>
        private static Sprite BuildNoticeSheet(int size, Color baseColor, bool framed)
        {
            Texture2D tex = NewTexture(size, size, framed ? "MenuNoticeCard" : "MenuNoticeSheet");
            var px = new Color[size * size];
            Color border = new Color(0.72f, 0.78f, 0.74f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;

                    float broad = Fbm(u * 2.4f, v * 2.4f, 97, 4);
                    float fine = Mathf.PerlinNoise(u * 210f + 11f, v * 210f + 5f);

                    Color c = Color.Lerp(baseColor * 0.90f, baseColor * 1.20f, broad);
                    c = Color.Lerp(c, c * 1.05f, fine * 0.5f);

                    // 印刷安全网格：32 格一道 1px 冷白细线
                    if (x % 32 == 0 || y % 32 == 0)
                        c = Color.Lerp(c, new Color(0.44f, 0.50f, 0.47f), 0.09f);

                    float stain = Blob(u, v, framed ? 0.74f : 0.78f, framed ? 0.28f : 0.22f, 0.20f) * 0.5f
                                  + Blob(u, v, 0.18f, 0.72f, 0.16f) * 0.5f;
                    c = Color.Lerp(c, new Color(0.10f, 0.13f, 0.12f), stain * 0.22f);
                    c.a = 1f;

                    if (framed)
                    {
                        int edge = Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y));
                        if (edge < 2)
                        {
                            c = Color.Lerp(c, border, edge == 0 ? 0.30f : 0.62f);
                        }
                    }

                    px[y * size + x] = c;
                }
            }

            tex.SetPixels(px);
            tex.Apply(false, false);
            return ToSprite(tex, Vector4.zero);
        }

        private static Sprite BuildDesk(int size)
        {
            Texture2D tex = NewTexture(size, size, "MenuDesk");
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;

                    // 沥青颗粒：粗砂决定大块明暗，细砂补一层噪点
                    float coarse = Fbm(u * 5.5f, v * 5.5f, 211, 4);
                    float fine = Mathf.PerlinNoise(u * 190f + 3f, v * 190f + 9f);
                    float grain = Mathf.Clamp01(coarse * 0.72f + fine * 0.28f);

                    Color c = Color.Lerp(
                        new Color(0.036f, 0.036f, 0.041f),
                        new Color(0.118f, 0.115f, 0.121f),
                        grain);

                    // 街面分块：每三分之一的接缝压暗
                    float seamX = Mathf.Abs(Mathf.Repeat(u * 3f, 1f) - 0.5f);
                    float seamY = Mathf.Abs(Mathf.Repeat(v * 3f, 1f) - 0.5f);
                    float seam = Mathf.Max(Mathf.Clamp01(1f - seamX * 30f), Mathf.Clamp01(1f - seamY * 30f));
                    c *= Mathf.Lerp(1f, 0.52f, seam * 0.6f);

                    // 右下角透出的红色警灯溢光
                    float glow = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(u, v), new Vector2(0.87f, 0.13f)) / 0.64f);
                    c += new Color(0.30f, 0.032f, 0.02f) * (glow * glow);

                    // 中间略亮、四角压暗
                    float dist = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f));
                    c *= Mathf.Lerp(1.06f, 0.5f, Mathf.Clamp01(dist * 1.45f));
                    c.a = 1f;
                    px[y * size + x] = c;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, false);
            return ToSprite(tex, Vector4.zero);
        }

        // ───────────────────────── 天际线 ─────────────────────────

        /// <summary>
        /// 城市天际线剪影：冷灰蓝渐变天空 + 地平线柔光带 + 远/中/近三层楼宇（远亮近暗）
        /// + 零星窗灯。生成 1280×720 后由 Image 拉伸到全屏，轻微柔化反而更像远景。
        /// </summary>
        private static Sprite BuildSkyline(int width, int height)
        {
            Texture2D tex = NewTexture(width, height, "MenuSkyline");
            var px = new Color32[width * height];

            Color bottom = new Color(0.012f, 0.016f, 0.021f);
            Color horizon = new Color(0.082f, 0.104f, 0.128f);
            Color top = new Color(0.020f, 0.028f, 0.038f);
            Color fog = new Color(0.095f, 0.120f, 0.148f);
            const float horizonV = 0.26f;

            // 1. 天空：垂直渐变 + 低频云层 + 地平线柔光
            for (int y = 0; y < height; y++)
            {
                float v = y / (float)(height - 1);
                Color baseColor = v < horizonV
                    ? Color.Lerp(bottom, horizon, Mathf.SmoothStep(0f, 1f, v / horizonV))
                    : Color.Lerp(horizon, top, Mathf.SmoothStep(0f, 1f, (v - horizonV) / (1f - horizonV)));

                float haze = Mathf.Clamp01(1f - Mathf.Abs(v - horizonV) / 0.20f);
                baseColor = Color.Lerp(baseColor, fog, haze * haze * 0.32f);

                for (int x = 0; x < width; x++)
                {
                    // 低频云：横向拉长的柔和明暗（不是像素噪点）
                    float cloud = Mathf.PerlinNoise(x * 0.0011f + 4.3f, v * 1.7f) * 0.6f
                                  + Mathf.PerlinNoise(x * 0.0027f + 11.7f, v * 3.4f) * 0.4f;

                    Color color = baseColor;
                    color.r += (cloud - 0.5f) * 0.014f;
                    color.g += (cloud - 0.5f) * 0.017f;
                    color.b += (cloud - 0.5f) * 0.020f;
                    color.a = 1f;
                    px[y * width + x] = color;
                }
            }

            // 2. 三层楼宇：远层偏亮、近层偏暗，绘制顺序让近处盖住底部
            var rng = new Rng(20261114);
            for (int layer = 0; layer < 3; layer++)
            {
                float minH = 0.045f + layer * 0.005f;
                float maxH = 0.130f - layer * 0.012f;
                Color body = Color.Lerp(
                    new Color(0.050f, 0.060f, 0.072f),
                    new Color(0.015f, 0.019f, 0.024f),
                    layer / 2f);

                int x = -30;
                while (x < width + 30)
                {
                    int w = Mathf.RoundToInt(rng.Range(14f, 52f) + layer * 6f);
                    int buildingHeight = Mathf.RoundToInt(rng.Range(minH, maxH) * height);
                    int gap = Mathf.RoundToInt(rng.Range(1f, 8f));

                    int left = Mathf.Max(0, x);
                    int right = Mathf.Min(width, x + w);
                    int topY = Mathf.Min(height - 1, buildingHeight);

                    for (int yy = 0; yy < topY; yy++)
                    {
                        int row = yy * width;
                        for (int xx = left; xx < right; xx++) px[row + xx] = body;
                    }

                    // 楼顶：退台或天线
                    float roll = rng.Value;
                    if (roll > 0.72f)
                    {
                        int inset = Mathf.RoundToInt(w * 0.22f);
                        int stepHeight = Mathf.RoundToInt(rng.Range(3f, 9f));
                        int stepTop = Mathf.Min(height - 1, topY + stepHeight);
                        for (int yy = topY; yy < stepTop; yy++)
                        {
                            int row = yy * width;
                            for (int xx = Mathf.Max(0, left + inset); xx < Mathf.Min(width, right - inset); xx++) px[row + xx] = body;
                        }
                        topY = stepTop;
                    }
                    else if (roll > 0.60f)
                    {
                        int mastX = left + w / 2;
                        int mastTop = Mathf.Min(height - 1, topY + Mathf.RoundToInt(rng.Range(8f, 26f)));
                        if (mastX >= 0 && mastX < width)
                        {
                            for (int yy = topY; yy < mastTop; yy++) px[yy * width + mastX] = body;
                        }
                        topY = mastTop;
                    }

                    if (layer > 0) AddWindows(px, width, height, left, right, topY, ref rng);

                    x += w + gap;
                }
            }

            // 3. 底部压一层雾，让楼群与地面融合
            int fogHeight = Mathf.RoundToInt(height * 0.16f);
            for (int y = 0; y < fogHeight; y++)
            {
                float alpha = (1f - y / (float)fogHeight) * 0.28f;
                int row = y * width;
                for (int x = 0; x < width; x++)
                {
                    Color color = px[row + x];
                    color = Color.Lerp(color, fog, alpha);
                    color.a = 1f;
                    px[row + x] = color;
                }
            }

            tex.SetPixels32(px);
            tex.Apply(false, false);
            return ToSprite(tex, Vector4.zero);
        }

        private static void AddWindows(Color32[] px, int width, int height, int left, int right, int topY, ref Rng rng)
        {
            int count = Mathf.RoundToInt(rng.Range(2f, 7f));
            Color warm = new Color(0.86f, 0.72f, 0.40f, 1f);
            Color cool = new Color(0.66f, 0.78f, 0.88f, 1f);

            for (int i = 0; i < count; i++)
            {
                int x = Mathf.RoundToInt(rng.Range(left + 3f, right - 5f));
                int y = Mathf.RoundToInt(rng.Range(4f, Mathf.Max(5f, topY - 6f)));
                if (x < 0 || x >= width - 2 || y < 0 || y >= height - 3) continue;

                Color color = rng.Value > 0.45f ? warm : cool;
                color.a = rng.Range(0.35f, 0.80f);
                SetWindow(px, width, height, x, y, color);
            }
        }

        private static void SetWindow(Color32[] px, int width, int height, int x, int y, Color color)
        {
            for (int dy = 0; dy < 2; dy++)
            {
                for (int dx = 0; dx < 2; dx++)
                {
                    int xx = x + dx;
                    int yy = y + dy;
                    if (xx < 0 || xx >= width || yy < 0 || yy >= height) continue;

                    int index = yy * width + xx;
                    Color behind = px[index];
                    px[index] = Color.Lerp(behind, color, color.a);
                }
            }
        }

        // ───────────────────────── 叠加层 ─────────────────────────

        private static Sprite BuildGrain(int size)
        {
            Texture2D tex = NewTexture(size, size, "MenuGrain");
            var px = new Color[size * size];
            var rng = new Rng(7717);
            for (int i = 0; i < px.Length; i++)
            {
                float n = rng.Value;
                float a = Mathf.Abs(n - 0.5f) * 0.18f;
                px[i] = n > 0.5f
                    ? new Color(0.98f, 0.98f, 0.98f, a)
                    : new Color(0.08f, 0.08f, 0.08f, a);
            }
            tex.SetPixels(px);
            tex.Apply(false, false);
            return ToSprite(tex, Vector4.zero);
        }

        private static Sprite BuildVignette(int size)
        {
            Texture2D tex = NewTexture(size, size, "MenuVignette");
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)(size - 1);
                    float v = y / (float)(size - 1);
                    float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
                    float a = Mathf.SmoothStep(0.38f, 1.02f, d) * 0.72f;
                    px[y * size + x] = new Color(0.02f, 0.015f, 0.01f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, false);
            return ToSprite(tex, Vector4.zero);
        }

        private static Sprite BuildCoffeeRing(int size)
        {
            Texture2D tex = NewTexture(size, size, "MenuCoffeeRing");
            var px = new Color[size * size];
            var rng = new Rng(4412);
            float cx = size * 0.5f;
            float cy = size * 0.5f;
            float r = size * 0.34f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - cx;
                    float dy = y - cy;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);

                    float ring = Mathf.Clamp01(1f - Mathf.Abs(d - r) / (size * 0.022f));
                    float broken = 0.45f + 0.55f * Mathf.PerlinNoise(ang * 2.4f + 10f, 3.3f);
                    float alpha = ring * broken * 0.13f;

                    // 内侧淡淡的水渍
                    if (d < r)
                    {
                        float inner = Mathf.Clamp01(1f - d / r);
                        alpha = Mathf.Max(alpha, inner * inner * 0.03f);
                    }

                    px[y * size + x] = new Color(0.34f, 0.34f, 0.33f, Mathf.Clamp01(alpha + rng.Value * 0.004f));
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, false);
            return ToSprite(tex, Vector4.zero);
        }

        private static Sprite BuildTape(int width, int height)
        {
            Texture2D tex = NewTexture(width, height, "MenuTape");
            var px = new Color[width * height];
            var rng = new Rng(9091);

            var edgeTop = new float[width];
            var edgeBottom = new float[width];
            var edgeLeft = new float[height];
            var edgeRight = new float[height];
            for (int i = 0; i < width; i++)
            {
                edgeTop[i] = 1f + EdgeNoise(i / (float)width, 2.2f) * 4f;
                edgeBottom[i] = 1f + EdgeNoise(i / (float)width, 6.6f) * 4f;
            }
            for (int i = 0; i < height; i++)
            {
                edgeLeft[i] = 1f + EdgeNoise(i / (float)height, 3.9f) * 6f;
                edgeRight[i] = 1f + EdgeNoise(i / (float)height, 8.4f) * 6f;
            }

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float d = Mathf.Min(
                        Mathf.Min(x - edgeLeft[y], width - 1 - x - edgeRight[y]),
                        Mathf.Min(y - edgeBottom[x], height - 1 - y - edgeTop[x]));
                    float alpha = Mathf.Clamp01(d / 1.4f) * 0.72f;
                    if (alpha <= 0.001f)
                    {
                        px[y * width + x] = Color.clear;
                        continue;
                    }

                    float streak = Mathf.PerlinNoise(x * 0.06f, y * 1.8f);
                    Color c = Color.Lerp(
                        new Color(0.30f, 0.30f, 0.305f),
                        new Color(0.19f, 0.19f, 0.195f),
                        streak);
                    c.a = alpha * (0.85f + rng.Value * 0.15f);
                    px[y * width + x] = c;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, false);
            return ToSprite(tex, Vector4.zero);
        }

        private static Sprite BuildStampRing(int size)
        {
            Texture2D tex = NewTexture(size, size, "MenuStampRing");
            var px = new Color[size * size];
            float cx = size * 0.5f;
            float cy = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - cx;
                    float dy = y - cy;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);

                    // 主环 + 内环，半径带轻微抖动，模拟印章压印不匀
                    float wobble = (Mathf.PerlinNoise(ang * 3.1f + 4f, 1.7f) - 0.5f) * 2.4f;
                    float outer = Mathf.Clamp01(1f - Mathf.Abs(d - (size * 0.415f + wobble)) / (size * 0.011f));
                    float inner = Mathf.Clamp01(1f - Mathf.Abs(d - (size * 0.365f + wobble)) / (size * 0.005f));

                    float alpha = Mathf.Max(outer, inner * 0.8f);

                    // 环上的断墨（轻微，保证圆环仍读得出来）
                    float ink = 0.5f + 0.5f * Mathf.PerlinNoise(ang * 5.7f + 12f, d * 0.06f);
                    alpha *= Mathf.Lerp(0.74f, 1f, ink);

                    if (alpha <= 0.001f)
                    {
                        px[y * size + x] = Color.clear;
                        continue;
                    }
                    px[y * size + x] = new Color(0.86f, 0.26f, 0.17f, Mathf.Clamp01(alpha) * 0.95f);
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, false);
            return ToSprite(tex, Vector4.zero);
        }

        // ───────────────────────── 小件 ─────────────────────────

        private static Sprite BuildPin(int size)
        {
            Texture2D tex = NewTexture(size, size, "MenuPin");
            var px = new Color[size * size];
            float cx = size * 0.5f;
            float cy = size * 0.7f;
            float r = size * 0.2f;
            float tipY = size * 0.04f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - cx;
                    float dy = y + 0.5f - cy;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float cover = Mathf.Clamp01(r + 0.5f - d);

                    if (y + 0.5f < cy)
                    {
                        float t = Mathf.Clamp01((cy - (y + 0.5f)) / Mathf.Max(1f, cy - tipY));
                        float halfWidth = r * Mathf.Pow(1f - t, 0.85f);
                        if (t > 0.02f && t < 1f)
                            cover = Mathf.Max(cover, Mathf.Clamp01(halfWidth + 0.5f - Mathf.Abs(dx)));
                    }

                    if (cover <= 0.001f)
                    {
                        px[y * size + x] = Color.clear;
                        continue;
                    }

                    Color c = Color.Lerp(new Color(0.52f, 0.09f, 0.07f), new Color(0.70f, 0.17f, 0.12f), cover);
                    px[y * size + x] = new Color(c.r, c.g, c.b, cover);
                }
            }

            // 高光孔
            float hx = cx - r * 0.32f;
            float hy = cy + r * 0.34f;
            float hr = r * 0.34f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(hx, hy));
                    float cover = Mathf.Clamp01(hr + 0.5f - d);
                    if (cover <= 0f) continue;
                    int i = y * size + x;
                    Color baseColor = px[i];
                    Color hole = new Color(0.93f, 0.89f, 0.80f, 1f);
                    px[i] = Color.Lerp(baseColor, hole, cover * baseColor.a);
                }
            }

            tex.SetPixels(px);
            tex.Apply(false, false);
            return ToSprite(tex, Vector4.zero);
        }

        /// <summary>笔直的横线（分隔线/下划线用），白色便于用 Image.color 叠色。</summary>
        private static Sprite BuildInkLine(int width, int height)
        {
            Texture2D tex = NewTexture(width, height, "MenuInkLine");
            var px = new Color[width * height];
            for (int x = 0; x < width; x++)
            {
                float edgeFade = Mathf.Clamp01(Mathf.Min(x, width - 1 - x) / (width * 0.06f));
                for (int y = 0; y < height; y++)
                {
                    float d = Mathf.Abs(y + 0.5f - height * 0.5f);
                    float a = Mathf.Clamp01(1.2f + 0.5f - d) * edgeFade;
                    px[y * width + x] = a > 0f ? new Color(1f, 1f, 1f, a * 0.9f) : Color.clear;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, false);
            return ToSprite(tex, Vector4.zero);
        }

        private static Sprite BuildDashedLine(int width, int height)
        {
            Texture2D tex = NewTexture(width, height, "MenuDashedLine");
            var px = new Color[width * height];
            const float dash = 20f;
            const float gap = 12f;
            for (int x = 0; x < width; x++)
            {
                float phase = x % (dash + gap);
                float a = phase < dash ? 1f : 0f;
                if (a <= 0f) continue;
                for (int y = 0; y < height; y++)
                {
                    float d = Mathf.Abs(y + 0.5f - height * 0.5f);
                    float cover = Mathf.Clamp01(1.4f + 0.5f - d);
                    if (cover > 0f) px[y * width + x] = new Color(1f, 1f, 1f, cover);
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, false);
            return ToSprite(tex, Vector4.zero);
        }

        private static Sprite BuildArrow(int size)
        {
            Texture2D tex = NewTexture(size, size, "MenuArrow");
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)(size - 1);
                    float v = Mathf.Abs(y + 0.5f - size * 0.5f) / (size * 0.5f);
                    float limit = Mathf.Clamp01(1f - u);
                    float a = v <= limit ? 1f : 0f;
                    px[y * size + x] = a > 0f ? Color.white : Color.clear;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, false);
            return ToSprite(tex, Vector4.zero);
        }

        private static Sprite BuildSoftCircle(int size)
        {
            Texture2D tex = NewTexture(size, size, "MenuSoftCircle");
            var px = new Color[size * size];
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                    float a = Mathf.Clamp01(1f - d / r);
                    a = a * a;
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, false);
            return ToSprite(tex, Vector4.zero);
        }

        /// <summary>横向扫光条：中间亮、两侧完全透明，竖着拉满即是一条扫描光带。</summary>
        private static Sprite BuildScanBand(int width, int height)
        {
            Texture2D tex = NewTexture(width, height, "MenuScanBand");
            var px = new Color[width * height];
            for (int x = 0; x < width; x++)
            {
                float u = x / (float)(width - 1);
                float d = Mathf.Abs(u - 0.5f) * 2f;
                float a = Mathf.Pow(Mathf.Clamp01(1f - d), 2.6f);
                for (int y = 0; y < height; y++) px[y * width + x] = new Color(1f, 1f, 1f, a);
            }
            tex.SetPixels(px);
            tex.Apply(false, false);
            return ToSprite(tex, Vector4.zero);
        }

        /// <summary>面板内的暗衬：底部接近全黑、顶部几乎透明，把文字区从城市实拍里"压"出来。</summary>
        private static Sprite BuildPanelScrim(int width, int height)
        {
            Texture2D tex = NewTexture(width, height, "MenuPanelScrim");
            var px = new Color[width * height];
            Color dark = new Color(0.018f, 0.022f, 0.026f, 1f);
            for (int y = 0; y < height; y++)
            {
                float v = y / (float)(height - 1);
                float a = Mathf.Lerp(0.88f, 0.10f, Mathf.SmoothStep(0f, 1f, v));
                for (int x = 0; x < width; x++)
                {
                    Color c = dark;
                    c.a = a;
                    px[y * width + x] = c;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, false);
            return ToSprite(tex, Vector4.zero);
        }

        /// <summary>黄黑 45° 警戒胶带。宽高须让横向周期整除纹理宽，才能平铺不断纹。</summary>
        private static Texture2D BuildHazardTexture(int width, int height)
        {
            Texture2D tex = NewTexture(width, height, "MenuHazardStripe", TextureWrapMode.Repeat);
            tex.filterMode = FilterMode.Point;

            var px = new Color[width * height];
            Color dark = new Color(0.035f, 0.035f, 0.040f);
            Color amber = new Color(0.84f, 0.19f, 0.09f);

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int band = Mathf.FloorToInt((x + y) / (float)height) % 2;
                    px[y * width + x] = band == 0 ? dark : amber;
                }
            }

            tex.SetPixels(px);
            tex.Apply(false, false);
            return tex;
        }

        // ───────────────────────── 地图 ─────────────────────────

        private static Sprite BuildMap(int size)
        {
            Texture2D tex = NewTexture(size, size, "MenuMap");
            var px = new Color[size * size];
            var rng = new Rng(90210);

            // 1. 深色战术底图（边缘压暗）
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;
                    Color c = Color.Lerp(
                        new Color(0.045f, 0.055f, 0.062f),
                        new Color(0.098f, 0.115f, 0.124f),
                        Fbm(u * 2.1f, v * 2.1f, 137, 4));
                    float edge = Mathf.Max(Mathf.Abs(u - 0.5f), Mathf.Abs(v - 0.5f)) * 2f;
                    c = Color.Lerp(c, new Color(0.012f, 0.016f, 0.020f), Mathf.Pow(Mathf.Clamp01(edge), 3.2f) * 0.55f);
                    c.a = 1f;
                    px[y * size + x] = c;
                }
            }

            Color ink = new Color(0.58f, 0.63f, 0.60f);
            Color inkSoft = new Color(0.36f, 0.40f, 0.38f);
            Color route = new Color(0.90f, 0.24f, 0.16f);

            // 2. 折痕
            DrawCrease(px, size, 0.333f, true);
            DrawCrease(px, size, 0.667f, true);
            DrawCrease(px, size, 0.372f, false);
            DrawCrease(px, size, 0.715f, false);

            // 3. 图廓与网格
            StrokeRect(px, size, new Rect(size * 0.035f, size * 0.035f, size * 0.93f, size * 0.93f), 1.6f, ink, 0.30f);
            StrokeRect(px, size, new Rect(size * 0.055f, size * 0.055f, size * 0.89f, size * 0.89f), 0.9f, ink, 0.18f);
            for (int i = 1; i < 20; i++)
            {
                float p = i / 20f;
                DrawLine(px, size, new Vector2(p * size, size * 0.055f), new Vector2(p * size, size * 0.945f), 0.45f, ink, 0.085f);
                DrawLine(px, size, new Vector2(size * 0.055f, p * size), new Vector2(size * 0.945f, p * size), 0.45f, ink, 0.085f);
            }
            for (int i = 1; i < 5; i++)
            {
                float p = i / 5f;
                DrawLine(px, size, new Vector2(p * size, size * 0.055f), new Vector2(p * size, size * 0.945f), 0.8f, ink, 0.14f);
                DrawLine(px, size, new Vector2(size * 0.055f, p * size), new Vector2(size * 0.945f, p * size), 0.8f, ink, 0.14f);
            }

            // 4. 城市街区（左下与中部）
            for (int i = 0; i < 26; i++)
            {
                float bw = rng.Range(0.025f, 0.075f);
                float bh = rng.Range(0.022f, 0.065f);
                float bx = rng.Range(0.09f, 0.56f - bw);
                float by = rng.Range(0.10f, 0.56f - bh);
                StrokeRect(px, size, new Rect(bx * size, by * size, bw * size, bh * size), 0.9f, ink, 0.34f);
                DrawHatch(px, size, new Rect(bx * size, by * size, bw * size, bh * size), 0.55f, ink, 0.095f);
            }

            // 5. 水系（右侧河道）
            Vector2[] river =
            {
                new Vector2(0.985f, 0.02f), new Vector2(0.90f, 0.16f), new Vector2(0.865f, 0.31f),
                new Vector2(0.905f, 0.46f), new Vector2(0.955f, 0.62f), new Vector2(0.93f, 0.80f),
                new Vector2(0.975f, 0.98f)
            };
            DrawPolyline(px, size, river, 13f, new Color(0.10f, 0.16f, 0.22f), 0.26f);
            DrawPolyline(px, size, river, 5f, new Color(0.14f, 0.22f, 0.28f), 0.18f);

            // 6. 主路
            Vector2[] highway =
            {
                new Vector2(0.02f, 0.78f), new Vector2(0.24f, 0.71f), new Vector2(0.46f, 0.655f),
                new Vector2(0.68f, 0.70f), new Vector2(0.88f, 0.665f), new Vector2(0.99f, 0.70f)
            };
            DrawPolyline(px, size, highway, 5.5f, new Color(0.82f, 0.86f, 0.84f), 0.5f);
            DrawPolyline(px, size, highway, 0.8f, ink, 0.26f);

            Vector2[][] roads =
            {
                new[] { new Vector2(0.115f, 0.06f), new Vector2(0.135f, 0.34f), new Vector2(0.30f, 0.47f), new Vector2(0.47f, 0.50f) },
                new[] { new Vector2(0.055f, 0.30f), new Vector2(0.26f, 0.275f), new Vector2(0.47f, 0.31f), new Vector2(0.70f, 0.30f) },
                new[] { new Vector2(0.245f, 0.60f), new Vector2(0.30f, 0.47f), new Vector2(0.34f, 0.28f), new Vector2(0.40f, 0.10f) },
                new[] { new Vector2(0.47f, 0.50f), new Vector2(0.56f, 0.44f), new Vector2(0.70f, 0.42f), new Vector2(0.85f, 0.44f) },
                new[] { new Vector2(0.06f, 0.55f), new Vector2(0.28f, 0.60f), new Vector2(0.47f, 0.50f) }
            };
            foreach (Vector2[] road in roads)
            {
                DrawPolyline(px, size, road, 3.2f, new Color(0.72f, 0.78f, 0.74f), 0.42f);
                DrawPolyline(px, size, road, 0.6f, inkSoft, 0.22f);
            }

            // 7. 等高线（右上丘陵）
            Color contour = new Color(0.34f, 0.40f, 0.37f);
            DrawWobbleRing(px, size, new Vector2(0.78f, 0.80f) * size, size * 0.115f, 0.16f, contour, 0.16f, 3);
            DrawWobbleRing(px, size, new Vector2(0.78f, 0.80f) * size, size * 0.078f, 0.18f, contour, 0.14f, 9);
            DrawWobbleRing(px, size, new Vector2(0.78f, 0.80f) * size, size * 0.045f, 0.2f, contour, 0.12f, 17);
            DrawWobbleRing(px, size, new Vector2(0.19f, 0.87f) * size, size * 0.085f, 0.2f, contour, 0.13f, 23);
            DrawWobbleRing(px, size, new Vector2(0.19f, 0.87f) * size, size * 0.05f, 0.22f, contour, 0.11f, 29);

            // 8. 红色进攻路线
            Vector2[] routePoints =
            {
                new Vector2(0.115f, 0.135f), new Vector2(0.235f, 0.245f), new Vector2(0.30f, 0.33f),
                new Vector2(0.40f, 0.35f), new Vector2(0.47f, 0.40f), new Vector2(0.545f, 0.415f),
                MapObjectiveAnchor
            };
            for (int i = 0; i < routePoints.Length - 1; i++)
            {
                DrawDashedLine(px, size, routePoints[i] * size, routePoints[i + 1] * size, 1.7f, 9f, 7f, route, 0.62f);
            }
            for (int i = 1; i < routePoints.Length - 1; i += 2)
            {
                Vector2 dir = (routePoints[i] - routePoints[i - 1]).normalized;
                Vector2 side = new Vector2(-dir.y, dir.x);
                Vector2 tip = routePoints[i] * size;
                DrawLine(px, size, tip, tip - dir * 11f + side * 6f, 1.6f, route, 0.6f);
                DrawLine(px, size, tip, tip - dir * 11f - side * 6f, 1.6f, route, 0.6f);
            }

            // 9. 目标点十字与环
            Vector2 obj = MapObjectiveAnchor * size;
            DrawWobbleRing(px, size, obj, size * 0.030f, 0.05f, route, 0.62f, 5);
            DrawWobbleRing(px, size, obj, size * 0.046f, 0.05f, route, 0.34f, 11);
            DrawLine(px, size, obj + new Vector2(-size * 0.038f, 0f), obj + new Vector2(size * 0.038f, 0f), 1.4f, route, 0.55f);
            DrawLine(px, size, obj + new Vector2(0f, -size * 0.038f), obj + new Vector2(0f, size * 0.038f), 1.4f, route, 0.55f);

            // 10. 陈旧污渍与墨点
            DrawBlotch(px, size, new Vector2(0.30f, 0.72f) * size, size * 0.055f, new Color(0.015f, 0.020f, 0.025f), 0.16f, 31);
            DrawBlotch(px, size, new Vector2(0.62f, 0.19f) * size, size * 0.038f, new Color(0.015f, 0.020f, 0.025f), 0.14f, 47);
            DrawBlotch(px, size, new Vector2(0.86f, 0.55f) * size, size * 0.03f, new Color(0.010f, 0.014f, 0.018f), 0.10f, 53);

            tex.SetPixels(px);
            tex.Apply(false, false);
            return ToSprite(tex, Vector4.zero);
        }

        private static void DrawCrease(Color[] px, int size, float t, bool vertical)
        {
            float p = t * size;
            Color shadow = new Color(0.005f, 0.008f, 0.010f);
            Color light = new Color(0.55f, 0.62f, 0.58f);
            for (int i = -4; i <= 4; i++)
            {
                float a = (1f - Mathf.Abs(i) / 5f);
                Color c = i < 0 ? shadow : light;
                float alpha = a * a * 0.10f;
                if (vertical)
                    DrawLine(px, size, new Vector2(p + i, 0f), new Vector2(p + i, size), 0.6f, c, alpha);
                else
                    DrawLine(px, size, new Vector2(0f, p + i), new Vector2(size, p + i), 0.6f, c, alpha);
            }
        }

        private static void DrawPolyline(Color[] px, int size, Vector2[] points, float halfWidth, Color color, float alpha)
        {
            for (int i = 0; i < points.Length - 1; i++)
            {
                DrawLine(px, size, points[i] * size, points[i + 1] * size, halfWidth, color, alpha);
            }
        }

        private static void DrawWobbleRing(Color[] px, int size, Vector2 center, float radius, float wobble, Color color, float alpha, int seed)
        {
            Vector2 prev = Vector2.zero;
            const int steps = 110;
            for (int i = 0; i <= steps; i++)
            {
                float ang = i / (float)steps * Mathf.PI * 2f;
                float n = Mathf.PerlinNoise(Mathf.Cos(ang) * 1.8f + seed, Mathf.Sin(ang) * 1.8f + seed * 0.7f);
                float r = radius * (1f + (n - 0.5f) * wobble);
                Vector2 p = center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
                if (i > 0) DrawLine(px, size, prev, p, 0.9f, color, alpha);
                prev = p;
            }
        }

        private static void DrawBlotch(Color[] px, int size, Vector2 center, float radius, Color color, float alpha, int seed)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(center.x - radius * 1.4f));
            int maxX = Mathf.Min(size - 1, Mathf.CeilToInt(center.x + radius * 1.4f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(center.y - radius * 1.4f));
            int maxY = Mathf.Min(size - 1, Mathf.CeilToInt(center.y + radius * 1.4f));
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), center);
                    float n = Mathf.PerlinNoise(x * 0.07f + seed, y * 0.07f + seed);
                    float r = radius * (0.75f + n * 0.5f);
                    float cover = Mathf.Clamp01(1f - d / r);
                    if (cover <= 0f) continue;
                    Blend(px, y * size + x, color, alpha * cover * cover);
                }
            }
        }

        private static void DrawHatch(Color[] px, int size, Rect rect, float spacing, Color color, float alpha)
        {
            float diag = rect.width + rect.height;
            for (float o = 0f; o < diag; o += spacing)
            {
                Vector2 a = new Vector2(rect.xMin + o, rect.yMin);
                Vector2 b = new Vector2(rect.xMin + o - rect.height, rect.yMax);
                DrawLineClipped(px, size, a, b, 0.4f, color, alpha, rect);
            }
        }

        private static void DrawLineClipped(Color[] px, int size, Vector2 a, Vector2 b, float halfWidth, Color color, float alpha, Rect clip)
        {
            Vector2 ab = b - a;
            float lenSq = Mathf.Max(0.0001f, ab.sqrMagnitude);
            Rect area = Rect.MinMaxRect(
                Mathf.Max(clip.xMin, Mathf.Min(a.x, b.x) - halfWidth),
                Mathf.Max(clip.yMin, Mathf.Min(a.y, b.y) - halfWidth),
                Mathf.Min(clip.xMax, Mathf.Max(a.x, b.x) + halfWidth),
                Mathf.Min(clip.yMax, Mathf.Max(a.y, b.y) + halfWidth));

            int minX = Mathf.Max(0, Mathf.FloorToInt(area.xMin));
            int maxX = Mathf.Min(size - 1, Mathf.CeilToInt(area.xMax));
            int minY = Mathf.Max(0, Mathf.FloorToInt(area.yMin));
            int maxY = Mathf.Min(size - 1, Mathf.CeilToInt(area.yMax));

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
                    float dist = Vector2.Distance(p, a + ab * t);
                    float cover = Mathf.Clamp01(halfWidth + 0.5f - dist);
                    if (cover <= 0f) continue;
                    Blend(px, y * size + x, color, alpha * cover);
                }
            }
        }

        private static void FillRect(Color[] px, int size, Rect rect, Color color, float alpha)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(rect.xMin));
            int maxX = Mathf.Min(size - 1, Mathf.CeilToInt(rect.xMax));
            int minY = Mathf.Max(0, Mathf.FloorToInt(rect.yMin));
            int maxY = Mathf.Min(size - 1, Mathf.CeilToInt(rect.yMax));
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Blend(px, y * size + x, color, alpha);
                }
            }
        }

        private static void StrokeRect(Color[] px, int size, Rect rect, float thickness, Color color, float alpha)
        {
            Vector2 a = new Vector2(rect.xMin, rect.yMin);
            Vector2 b = new Vector2(rect.xMax, rect.yMin);
            Vector2 c = new Vector2(rect.xMax, rect.yMax);
            Vector2 d = new Vector2(rect.xMin, rect.yMax);
            DrawLine(px, size, a, b, thickness, color, alpha);
            DrawLine(px, size, b, c, thickness, color, alpha);
            DrawLine(px, size, c, d, thickness, color, alpha);
            DrawLine(px, size, d, a, thickness, color, alpha);
        }

        // ───────────────────────── 基础绘制 ─────────────────────────

        private static void DrawLine(Color[] px, int size, Vector2 a, Vector2 b, float halfWidth, Color color, float alpha)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - halfWidth - 1f));
            int maxX = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + halfWidth + 1f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - halfWidth - 1f));
            int maxY = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + halfWidth + 1f));

            if (minX > maxX || minY > maxY) return;

            Vector2 ab = b - a;
            float lenSq = Mathf.Max(0.0001f, ab.sqrMagnitude);
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
                    float dist = Vector2.Distance(p, a + ab * t);
                    float cover = Mathf.Clamp01(halfWidth + 0.5f - dist);
                    if (cover <= 0f) continue;
                    Blend(px, y * size + x, color, alpha * cover);
                }
            }
        }

        private static void DrawDashedLine(Color[] px, int size, Vector2 a, Vector2 b, float halfWidth, float dash, float gap, Color color, float alpha)
        {
            float total = Vector2.Distance(a, b);
            if (total <= 0.001f) return;
            Vector2 dir = (b - a) / total;
            for (float t = 0f; t < total; t += dash + gap)
            {
                Vector2 s = a + dir * t;
                Vector2 e = a + dir * Mathf.Min(total, t + dash);
                DrawLine(px, size, s, e, halfWidth, color, alpha);
            }
        }

        private static void Blend(Color[] px, int index, Color color, float alpha)
        {
            if (alpha <= 0.0005f) return;
            Color dst = px[index];
            float a = Mathf.Clamp01(alpha * color.a);
            Color outColor = Color.Lerp(dst, color, a);
            outColor.a = Mathf.Max(dst.a, a);
            px[index] = outColor;
        }

        // ───────────────────────── 噪声工具 ─────────────────────────

        private static Color PaperColor(float u, float v, int seed, float age)
        {
            float broad = Fbm(u * 2.1f, v * 2.1f, seed, 4);
            float mid = Fbm(u * 7f + 3.3f, v * 7f + 1.7f, seed + 5, 3);
            float fiber = Mathf.PerlinNoise(u * 250f + seed, v * 9f + seed);

            Color light = new Color(0.925f, 0.886f, 0.796f);
            Color dark = new Color(0.792f, 0.729f, 0.606f);
            Color c = Color.Lerp(light, dark, Mathf.Clamp01(broad * 0.62f + mid * 0.32f));
            c = Color.Lerp(c, c * 0.975f, fiber * 0.7f);
            c = Color.Lerp(c, new Color(0.72f, 0.60f, 0.42f), age * 0.24f + mid * age * 0.12f);
            return c;
        }

        /// <summary>冷灰通告纸（地图衬底用），比暖色旧纸更接近印刷品。</summary>
        private static Color NoticeColor(float u, float v, int seed, float age)
        {
            float broad = Fbm(u * 2.1f, v * 2.1f, seed, 4);
            float mid = Fbm(u * 7f + 3.3f, v * 7f + 1.7f, seed + 5, 3);
            float fiber = Mathf.PerlinNoise(u * 250f + seed, v * 9f + seed);

            Color light = new Color(0.878f, 0.874f, 0.862f);
            Color dark = new Color(0.776f, 0.773f, 0.760f);
            Color c = Color.Lerp(light, dark, Mathf.Clamp01(broad * 0.62f + mid * 0.32f));
            c = Color.Lerp(c, c * 0.975f, fiber * 0.7f);
            c = Color.Lerp(c, new Color(0.66f, 0.66f, 0.645f), age * 0.22f + mid * age * 0.10f);
            return c;
        }

        private static float Fbm(float x, float y, int seed, int octaves)
        {
            float sum = 0f;
            float amp = 0.5f;
            float freq = 1f;
            for (int i = 0; i < octaves; i++)
            {
                sum += Mathf.PerlinNoise(x * freq + seed * 0.37f, y * freq + seed * 0.73f) * amp;
                freq *= 2.03f;
                amp *= 0.5f;
            }
            return Mathf.Clamp01(sum * 1.35f);
        }

        private static float Blob(float u, float v, float cx, float cy, float radius)
        {
            float d = Vector2.Distance(new Vector2(u, v), new Vector2(cx, cy));
            float n = Mathf.PerlinNoise(u * 6f + 3f, v * 6f + 8f);
            return Mathf.Pow(Mathf.Clamp01(1f - d / (radius * (0.7f + n * 0.7f))), 1.6f);
        }

        private static float EdgeNoise(float t, float seed)
        {
            float a = Mathf.PerlinNoise(t * 6f, seed);
            float b = Mathf.PerlinNoise(t * 26f, seed + 3.1f);
            float c = Mathf.PerlinNoise(t * 91f, seed + 7.7f);
            return Mathf.Clamp01(a * 0.55f + b * 0.3f + c * 0.22f);
        }

        // ───────────────────────── 资源工具 ─────────────────────────

        private static Texture2D NewTexture(int width, int height, string name, TextureWrapMode wrap = TextureWrapMode.Clamp)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = wrap,
                hideFlags = HideFlags.DontSave
            };
            return tex;
        }

        private static Sprite ToSprite(Texture2D tex, Vector4 border, float pixelsPerUnit = 100f)
        {
            Sprite sprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                pixelsPerUnit,
                0,
                SpriteMeshType.FullRect,
                border);
            sprite.name = tex.name;
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        /// <summary>固定种子的线性同余随机，保证每次生成的纸纹一致。</summary>
        private struct Rng
        {
            private uint state;

            public Rng(int seed)
            {
                state = (uint)seed * 747796405u + 2891336453u;
            }

            public float Value
            {
                get
                {
                    state = state * 1664525u + 1013904223u;
                    return (state >> 8) / 16777216f;
                }
            }

            public float Range(float min, float max)
            {
                return min + (max - min) * Value;
            }
        }
    }
}
