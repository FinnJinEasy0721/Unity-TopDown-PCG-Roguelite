using UnityEngine;

namespace TopDown.UI.Radial
{
    /// <summary>
    /// 轮盘专用的程序化贴图：45° 扇区（填充 + 描边）、中心圆环、向下箭头光标。
    /// 与 HUD 美术同一套做法——运行时生成、HideFlags.DontSave，
    /// 不依赖任何美术资源，改配色只需要改 <see cref="TopDown.UI.Hud.HudTheme"/>。
    /// </summary>
    public static class RadialMenuArt
    {
        /// <summary>扇区贴图对应的 UI 尺寸（正方形），槽位 RectTransform 也按这个值摆。</summary>
        public const float SlotSize = 600f;

        private const int SectorTextureSize = 512;
        private const int CircleTextureSize = 256;
        private const int ArrowTextureSize = 64;

        private static Sprite sectorFill;
        private static Sprite sectorOutline;
        private static Sprite circleFill;
        private static Sprite circleOutline;
        private static Sprite dashedRing;
        private static Sprite targetRing;
        private static Sprite arrowValid;
        private static Sprite arrowInvalid;

        /// <summary>内半径 150 / 外半径 300（按 600 UI 单位换算到 512 贴图）。</summary>
        public static Sprite SectorFill
        {
            get
            {
                if (sectorFill == null) sectorFill = BuildSector("RadialSectorFill", false);
                return sectorFill;
            }
        }

        public static Sprite SectorOutline
        {
            get
            {
                if (sectorOutline == null) sectorOutline = BuildSector("RadialSectorOutline", true);
                return sectorOutline;
            }
        }

        public static Sprite CircleFill
        {
            get
            {
                if (circleFill == null) circleFill = BuildCircle("RadialCircleFill", false);
                return circleFill;
            }
        }

        public static Sprite CircleOutline
        {
            get
            {
                if (circleOutline == null) circleOutline = BuildCircle("RadialCircleOutline", true);
                return circleOutline;
            }
        }

        /// <summary>虚线圆环：轮盘外圈缓慢旋转的装饰环。</summary>
        public static Sprite DashedRing
        {
            get
            {
                if (dashedRing == null) dashedRing = BuildDashedRing("RadialDashedRing");
                return dashedRing;
            }
        }

        /// <summary>较粗的瞄准脉冲环：空投落点提示用，细圆环在亮路面上几乎看不见。</summary>
        public static Sprite TargetRing
        {
            get
            {
                if (targetRing == null) targetRing = BuildTargetRing("RadialTargetRing");
                return targetRing;
            }
        }

        /// <summary>合法落点的向下箭头（白色 + 黑描边）。</summary>
        public static Sprite ArrowValid
        {
            get
            {
                if (arrowValid == null) arrowValid = BuildArrow("RadialArrowValid", new Color(0.96f, 0.97f, 0.94f, 1f));
                return arrowValid;
            }
        }

        /// <summary>非法落点的向下箭头（警戒红 + 黑描边）。</summary>
        public static Sprite ArrowInvalid
        {
            get
            {
                if (arrowInvalid == null) arrowInvalid = BuildArrow("RadialArrowInvalid", new Color(0.92f, 0.18f, 0.10f, 1f));
                return arrowInvalid;
            }
        }

        // ───────────────────────── 扇区 ─────────────────────────

        private static Sprite BuildSector(string name, bool outline)
        {
            int size = SectorTextureSize;
            var pixels = new Color32[size * size];

            float center = (size - 1) * 0.5f;
            float unit = size / SlotSize;
            float inner = 150f * unit;
            float outer = 300f * unit;
            float halfAngle = 22.5f;
            float edgeSoftness = 1.4f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float radius = Mathf.Sqrt(dx * dx + dy * dy);

                    float radialDistance = Mathf.Min(radius - inner, outer - radius);
                    if (radialDistance < -edgeSoftness)
                    {
                        pixels[y * size + x] = new Color32(255, 255, 255, 0);
                        continue;
                    }

                    float angle = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                    float delta = Mathf.DeltaAngle(90f, angle);
                    float angularDistance = (halfAngle - Mathf.Abs(delta)) * Mathf.Deg2Rad * Mathf.Max(radius, 1f);

                    float distance = Mathf.Min(radialDistance, angularDistance);
                    float coverage = Mathf.Clamp01(Mathf.Min(radialDistance, angularDistance) / edgeSoftness);
                    if (distance < 0f) coverage = 0f;

                    float alpha;
                    if (outline)
                    {
                        float rim = 1f - Mathf.Clamp01(distance / 3.2f);
                        alpha = coverage * rim;
                    }
                    else
                    {
                        alpha = coverage;
                    }

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha) * 255f));
                }
            }

            return CreateSprite(name, size, pixels);
        }

        // ───────────────────────── 圆环 ─────────────────────────

        private static Sprite BuildCircle(string name, bool outline)
        {
            int size = CircleTextureSize;
            var pixels = new Color32[size * size];

            float center = (size - 1) * 0.5f;
            float radius = size * 0.5f - 2f;
            float edgeSoftness = 1.4f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float distance = radius - Mathf.Sqrt(dx * dx + dy * dy);

                    float alpha;
                    if (outline)
                    {
                        alpha = Mathf.Clamp01(distance / edgeSoftness) * (1f - Mathf.Clamp01((distance - 2.4f) / 1.6f));
                    }
                    else
                    {
                        alpha = Mathf.Clamp01(distance / edgeSoftness);
                    }

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha) * 255f));
                }
            }

            return CreateSprite(name, size, pixels);
        }

        // ───────────────────────── 虚线环 / 瞄准环 ─────────────────────────

        private static Sprite BuildDashedRing(string name)
        {
            int size = 512;
            var pixels = new Color32[size * size];

            float center = (size - 1) * 0.5f;
            float inner = 236f;
            float outer = 250f;
            const int dashes = 20;
            const float dashAngle = 360f / dashes;
            const float filledAngle = dashAngle * 0.6f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float radius = Mathf.Sqrt(dx * dx + dy * dy);

                    float radialDistance = Mathf.Min(radius - inner, outer - radius);
                    if (radialDistance < -1.5f)
                    {
                        pixels[y * size + x] = new Color32(255, 255, 255, 0);
                        continue;
                    }

                    float angle = Mathf.Repeat(Mathf.Atan2(dy, dx) * Mathf.Rad2Deg, 360f);
                    float withinDash = Mathf.Repeat(angle, dashAngle);

                    float angularDistance = withinDash <= filledAngle
                        ? Mathf.Min(withinDash, filledAngle - withinDash)
                        : Mathf.Min(withinDash - filledAngle, dashAngle - withinDash);

                    float arcDistance = angularDistance * Mathf.Deg2Rad * Mathf.Max(radius, 1f);
                    float distance = Mathf.Min(radialDistance, arcDistance);
                    float alpha = Mathf.Clamp01(distance / 1.3f);

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            return CreateSprite(name, size, pixels);
        }

        private static Sprite BuildTargetRing(string name)
        {
            int size = 256;
            var pixels = new Color32[size * size];

            float center = (size - 1) * 0.5f;
            float inner = 106f;
            float outer = 124f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float radius = Mathf.Sqrt(dx * dx + dy * dy);

                    float distance = Mathf.Min(radius - inner, outer - radius);
                    float alpha = Mathf.Clamp01(distance / 1.6f);

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }

            return CreateSprite(name, size, pixels);
        }

        // ───────────────────────── 箭头光标 ─────────────────────────
        private static Sprite BuildArrow(string name, Color fill)
        {
            int size = ArrowTextureSize;
            var solid = new bool[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // 贴图 y=0 在下、y=63 在上：箭尖必须放在底部，箭头才是向下指。
                    // 箭杆：宽 10px，从 y=26 到 y=52；箭头：底边 y=28、尖角 y=2
                    bool stem = x >= 27 && x <= 37 && y >= 26 && y <= 52;
                    bool head = y >= 2 && y <= 28;
                    if (head)
                    {
                        float halfWidth = Mathf.Lerp(0f, 20f, Mathf.InverseLerp(2f, 28f, y));
                        head = Mathf.Abs(x - 32f) <= halfWidth;
                    }

                    solid[y * size + x] = stem || head;
                }
            }

            var pixels = new Color32[size * size];
            Color border = new Color(0.03f, 0.035f, 0.04f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (solid[y * size + x])
                    {
                        pixels[y * size + x] = fill;
                        continue;
                    }

                    bool nearSolid = false;
                    for (int oy = -3; oy <= 3 && !nearSolid; oy++)
                    {
                        for (int ox = -3; ox <= 3; ox++)
                        {
                            int nx = x + ox;
                            int ny = y + oy;
                            if (nx < 0 || ny < 0 || nx >= size || ny >= size) continue;
                            if (!solid[ny * size + nx]) continue;

                            nearSolid = true;
                            break;
                        }
                    }

                    pixels[y * size + x] = nearSolid ? border : new Color32(0, 0, 0, 0);
                }
            }

            return CreateSprite(name, size, pixels);
        }

        private static Sprite CreateSprite(string name, int size, Color32[] pixels)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };

            texture.SetPixels32(pixels);
            texture.Apply();

            var sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            sprite.name = name;
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }
    }
}
