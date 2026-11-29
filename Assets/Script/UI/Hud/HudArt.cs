using UnityEngine;

namespace TopDown.UI.Hud
{
    /// <summary>
    /// HUD 的全部程序化贴图：斜切面板、键帽、屏幕角标、扫描线、噪点、受击反馈。
    /// 贴图只在首次使用时生成并缓存（HideFlags.DontSave），不产生任何美术资源依赖。
    /// </summary>
    public static class HudArt
    {
        private static Sprite chamferFill;
        private static Sprite chamferBorder;
        private static Sprite keyFill;
        private static Sprite keyBorder;
        private static Sprite bracket;
        private static Sprite white;
        private static Texture2D scanline;
        private static Texture2D noise;
        private static Sprite splatter;
        private static Sprite vignette;
        private static Sprite arc;

        public static Sprite ChamferFill
        {
            get
            {
                if (chamferFill == null) chamferFill = CreateChamfer("HudChamferFill", false);
                return chamferFill;
            }
        }

        public static Sprite ChamferBorder
        {
            get
            {
                if (chamferBorder == null) chamferBorder = CreateChamfer("HudChamferBorder", true);
                return chamferBorder;
            }
        }

        public static Sprite KeyFill
        {
            get
            {
                if (keyFill == null) keyFill = CreateChamfer("HudKeyFill", false, 32, 7, 10, 1.6f);
                return keyFill;
            }
        }

        public static Sprite KeyBorder
        {
            get
            {
                if (keyBorder == null) keyBorder = CreateChamfer("HudKeyBorder", true, 32, 7, 10, 1.6f);
                return keyBorder;
            }
        }

        /// <summary>槽位键位只显示数字，不再画方框。</summary>
        public static Sprite Bracket
        {
            get
            {
                if (bracket == null) bracket = CreateBracket();
                return bracket;
            }
        }

        public static Sprite White
        {
            get
            {
                if (white == null) white = CreateSolid();
                return white;
            }
        }

        public static Texture2D Scanline
        {
            get
            {
                if (scanline == null) scanline = CreateScanline();
                return scanline;
            }
        }

        public static Texture2D Noise
        {
            get
            {
                if (noise == null) noise = CreateNoise();
                return noise;
            }
        }

        public static Sprite Splatter
        {
            get
            {
                if (splatter == null) splatter = CreateSplatter();
                return splatter;
            }
        }

        public static Sprite Vignette
        {
            get
            {
                if (vignette == null) vignette = CreateVignette();
                return vignette;
            }
        }

        public static Sprite Arc
        {
            get
            {
                if (arc == null) arc = CreateArc();
                return arc;
            }
        }

        private static Sprite CreateSolid()
        {
            var texture = NewTexture(4, 4, "HudSolid");
            var pixels = new Color32[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 255);
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateChamfer(string name, bool border, int size = 64, int cut = 14, int slice = 20, float thickness = 2f)
        {
            var texture = NewTexture(size, size, name);
            var pixels = new Color32[size * size];

            Vector2[] outer = ChamferPolygon(size, cut);
            Vector2[] inner = ScalePolygon(outer, size, (size - thickness * 2f) / size);

            const int samples = 2;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float alpha = 0f;
                    for (int sy = 0; sy < samples; sy++)
                    {
                        for (int sx = 0; sx < samples; sx++)
                        {
                            var point = new Vector2(x + (sx + 0.5f) / samples, y + (sy + 0.5f) / samples);
                            if (!Inside(outer, point)) continue;

                            if (!border)
                            {
                                alpha += 1f / (samples * samples);
                            }
                            else if (!Inside(inner, point))
                            {
                                alpha += 1f / (samples * samples);
                            }
                        }
                    }

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha) * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();

            var border4 = new Vector4(slice, slice, slice, slice);
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border4);
        }

        private static Sprite CreateBracket()
        {
            const int size = 44;
            const int thickness = 3;
            const int length = 28;

            var texture = NewTexture(size, size, "HudBracket");
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool horizontal = y < thickness && x < length;
                    bool vertical = x < thickness && y < length;
                    if (!horizontal && !vertical) continue;

                    pixels[y * size + x] = new Color32(255, 255, 255, 255);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0f, 0f), 100f);
        }

        private static Texture2D CreateScanline()
        {
            var texture = NewTexture(4, 4, "HudScanline");
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Repeat;

            var pixels = new Color32[16];
            for (int y = 0; y < 4; y++)
            {
                byte alpha = (byte)(y < 2 ? 255 : 0);
                for (int x = 0; x < 4; x++) pixels[y * 4 + x] = new Color32(255, 255, 255, alpha);
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        private static Texture2D CreateNoise()
        {
            const int size = 128;
            var texture = NewTexture(size, size, "HudNoise");
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Repeat;

            var random = new System.Random(20261110);
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                float value = (float)random.NextDouble();
                pixels[i] = new Color32(255, 255, 255, (byte)(Mathf.Pow(value, 2.2f) * 255f));
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        private static Sprite CreateSplatter(int size = 256)
        {
            var texture = NewTexture(size, size, "HudSplat");
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;

            var random = new System.Random(1337);
            const int blobCount = 9;
            var centers = new Vector2[blobCount];
            var radii = new float[blobCount];

            float half = size * 0.5f;
            for (int i = 0; i < blobCount; i++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float distance = Mathf.Lerp(0.55f, 1.02f, (float)random.NextDouble()) * half;
                centers[i] = new Vector2(half, half) + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                radii[i] = Mathf.Lerp(0.06f, 0.16f, (float)random.NextDouble()) * size;
            }

            const int dropCount = 22;
            var drops = new Vector2[dropCount];
            var dropRadii = new float[dropCount];
            for (int i = 0; i < dropCount; i++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float distance = Mathf.Lerp(0.45f, 1.05f, (float)random.NextDouble()) * half;
                drops[i] = new Vector2(half, half) + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                dropRadii[i] = Mathf.Lerp(1.2f, 4.5f, (float)random.NextDouble());
            }

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var point = new Vector2(x + 0.5f, y + 0.5f);
                    float alpha = 0f;

                    for (int i = 0; i < blobCount; i++)
                    {
                        float distance = Vector2.Distance(point, centers[i]);
                        if (distance >= radii[i]) continue;

                        float value = Mathf.Pow(1f - distance / radii[i], 1.8f);
                        if (value > alpha) alpha = value;
                    }

                    for (int i = 0; i < dropCount; i++)
                    {
                        float distance = Vector2.Distance(point, drops[i]);
                        if (distance >= dropRadii[i]) continue;

                        float value = Mathf.Pow(1f - distance / dropRadii[i], 0.8f) * 0.9f;
                        if (value > alpha) alpha = value;
                    }

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha) * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateVignette(int size = 256)
        {
            var texture = NewTexture(size, size, "HudVignette");
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;

            float half = size * 0.5f;
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float radius = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 1.15f, radius));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateArc(int size = 256)
        {
            var texture = NewTexture(size, size, "HudArc");
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;

            float half = size * 0.5f;
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float radius = Mathf.Sqrt(dx * dx + dy * dy);

                    float band = Mathf.Exp(-Mathf.Pow((radius - 0.56f) / 0.035f, 2f));
                    float angle = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                    float delta = Mathf.Abs(Mathf.DeltaAngle(90f, angle));
                    float span = Mathf.Clamp01(1f - delta / 32f);

                    float alpha = Mathf.Clamp01(band * span);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Texture2D NewTexture(int width, int height, string name)
        {
            return new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = name,
                hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
        }

        private static Vector2[] ChamferPolygon(float size, float cut)
        {
            return new[]
            {
                new Vector2(cut, 0f),
                new Vector2(size, 0f),
                new Vector2(size, size - cut),
                new Vector2(size - cut, size),
                new Vector2(0f, size),
                new Vector2(0f, cut),
            };
        }

        private static Vector2[] ScalePolygon(Vector2[] polygon, float size, float factor)
        {
            var center = new Vector2(size * 0.5f, size * 0.5f);
            var result = new Vector2[polygon.Length];
            for (int i = 0; i < polygon.Length; i++)
            {
                result[i] = center + (polygon[i] - center) * factor;
            }

            return result;
        }

        private static bool Inside(Vector2[] polygon, Vector2 point)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
            {
                bool intersects = polygon[i].y > point.y != polygon[j].y > point.y &&
                                  point.x < (polygon[j].x - polygon[i].x) * (point.y - polygon[i].y) /
                                  (polygon[j].y - polygon[i].y) + polygon[i].x;
                if (intersects) inside = !inside;
            }

            return inside;
        }
    }
}
