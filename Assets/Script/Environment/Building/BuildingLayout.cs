using System.Collections.Generic;
using UnityEngine;

namespace TopDown.Environment
{
    public struct LayoutBox
    {
        public Vector3 min;
        public Vector3 max;
        public BuildingMaterialSlot slot;
        public Color color;
        public float tile;
    }

    public struct LayoutCylinder
    {
        public Vector3 baseCenter;
        public float radius;
        public float height;
        public int sides;
        public BuildingMaterialSlot slot;
        public Color color;
        public float tile;
    }

    public struct LayoutSlab
    {
        public Vector3 a;
        public Vector3 b;
        public Vector3 c;
        public Vector3 d;
        public BuildingMaterialSlot slot;
        public Color color;
        public float tile;
    }

    public struct LayoutTriangle
    {
        public Vector3 a;
        public Vector3 b;
        public Vector3 c;
        public Vector3 normal;
        public BuildingMaterialSlot slot;
        public Color color;
        public float tile;
    }

    /// <summary>墙面上的贴片：窗、门、卷帘门、涂鸦。UV 区间用于门窗图集的四个象限。</summary>
    public struct LayoutOpening
    {
        public Vector3 center;
        public Vector3 right;
        public Vector3 up;
        public float width;
        public float height;
        public Vector2 uvMin;
        public Vector2 uvMax;
        public Color color;
        public BuildingMaterialSlot slot;
    }

    /// <summary>招牌：需要独立贴图与材质，所以不并进主体网格。</summary>
    public struct LayoutSign
    {
        public Vector3 center;
        public Vector3 right;
        public Vector3 up;
        public float width;
        public float height;
        public string text;
        public BuildingSignStyle style;
        public float tilt;
    }

    /// <summary>一次生成的完整布局结果。</summary>
    public sealed class BuildingLayout
    {
        public readonly List<LayoutBox> Boxes = new List<LayoutBox>();
        public readonly List<LayoutCylinder> Cylinders = new List<LayoutCylinder>();
        public readonly List<LayoutSlab> Slabs = new List<LayoutSlab>();
        public readonly List<LayoutTriangle> Triangles = new List<LayoutTriangle>();
        public readonly List<LayoutOpening> Openings = new List<LayoutOpening>();
        public readonly List<LayoutSign> Signs = new List<LayoutSign>();

        public float Width;
        public float Depth;
        public float Height;
        public int Floors;
        public bool PitchedRoof;
        public int WindowCount;
        public int LitWindowCount;
        public int EntranceCount;

        public void AddBox(Vector3 min, Vector3 max, BuildingMaterialSlot slot, Color color, float tile)
        {
            Boxes.Add(new LayoutBox { min = min, max = max, slot = slot, color = color, tile = tile });
        }

        public void AddCylinder(Vector3 baseCenter, float radius, float height, int sides,
            BuildingMaterialSlot slot, Color color, float tile)
        {
            Cylinders.Add(new LayoutCylinder
            {
                baseCenter = baseCenter,
                radius = radius,
                height = height,
                sides = sides,
                slot = slot,
                color = color,
                tile = tile,
            });
        }

        public void AddSlab(Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            BuildingMaterialSlot slot, Color color, float tile)
        {
            Slabs.Add(new LayoutSlab { a = a, b = b, c = c, d = d, slot = slot, color = color, tile = tile });
        }

        public void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Vector3 normal,
            BuildingMaterialSlot slot, Color color, float tile)
        {
            Triangles.Add(new LayoutTriangle
            {
                a = a, b = b, c = c, normal = normal, slot = slot, color = color, tile = tile,
            });
        }

        public void AddOpening(Vector3 center, Vector3 right, Vector3 up, float width, float height,
            Vector2 uvMin, Vector2 uvMax, Color color, BuildingMaterialSlot slot)
        {
            Openings.Add(new LayoutOpening
            {
                center = center,
                right = right.normalized,
                up = up.normalized,
                width = width,
                height = height,
                uvMin = uvMin,
                uvMax = uvMax,
                color = color,
                slot = slot,
            });
        }

        public void AddSign(Vector3 center, Vector3 right, Vector3 up, float width, float height,
            string text, BuildingSignStyle style, float tilt = 0f)
        {
            Signs.Add(new LayoutSign
            {
                center = center,
                right = right.normalized,
                up = up.normalized,
                width = width,
                height = height,
                text = text,
                style = style,
                tilt = tilt,
            });
        }
    }

    /// <summary>生成一栋楼所需的全部参数（预设已经与组件上的覆盖值合并好）。</summary>
    public struct BuildingRequest
    {
        public BuildingKind kind;
        public BuildingStyle style;
        public int floors;
        public float width;
        public float depth;
        public int seed;
        public float damage;
        public BuildingRoofType roof;
        public float pitchedRoofChance;
        public float litRatio;
        public string signText;
        public BuildingSignStyle signStyle;

        public BuildingWallStyle wallStyle;
        public Color wallTint;
        public Color trimTint;
        public float firstFloorHeight;
        public float floorHeight;

        public bool awning;
        public bool rollerDoor;
        public bool columns;
        public bool fireEscape;
        public bool outdoorStairs;
        public bool balconies;
        public bool standingSign;
    }

    /// <summary>
    /// 把参数解算成体块/窗/门/招牌/附属件。纯几何计算，不创建任何场景对象，
    /// 所以编辑器预览、运行时生成、预制体烘焙走的是同一套结果。
    /// </summary>
    public static class BuildingLayoutBuilder
    {
        // 门窗图集的四个象限
        private static readonly Vector2 UvWindowMin = new Vector2(0f, 0f);
        private static readonly Vector2 UvWindowMax = new Vector2(0.5f, 0.5f);
        private static readonly Vector2 UvBrokenMin = new Vector2(0.5f, 0f);
        private static readonly Vector2 UvBrokenMax = new Vector2(1f, 0.5f);
        private static readonly Vector2 UvGlassDoorMin = new Vector2(0f, 0.5f);
        private static readonly Vector2 UvGlassDoorMax = new Vector2(0.5f, 1f);
        private static readonly Vector2 UvRollerMin = new Vector2(0.5f, 0.5f);
        private static readonly Vector2 UvRollerMax = new Vector2(1f, 1f);

        private const float WallTile = 2f;
        private const float TrimTile = 1f;
        private const float RoofTile = 4f;
        private const float WallThickness = 0.4f;
        private const float SideWallThickness = 0.3f;

        public static BuildingLayout Build(BuildingRequest request)
        {
            var layout = new BuildingLayout();
            var rng = new System.Random(request.seed);

            float w = Mathf.Clamp(request.width, 5f, 24f);
            float d = Mathf.Clamp(request.depth, 5f, 20f);
            int floors = Mathf.Clamp(request.floors, 1, 18);
            float h1 = Mathf.Max(3f, request.firstFloorHeight);
            float fh = Mathf.Max(2.8f, request.floorHeight);
            float height = h1 + fh * Mathf.Max(0, floors - 1);

            layout.Width = w;
            layout.Depth = d;
            layout.Height = height;
            layout.Floors = floors;

            Color wallColor = new Color(request.wallTint.r, request.wallTint.g, request.wallTint.b, 0f);
            Color trimColor = new Color(request.trimTint.r, request.trimTint.g, request.trimTint.b, 0f);
            Color roofColor = new Color(1f, 1f, 1f, 0f);
            Color glassColor = new Color(0.9f, 0.95f, 1.04f, 0f);

            float doorWidth = Mathf.Min(DoorWidth(request.kind), w - 1.6f);
            float doorHeight = Mathf.Min(DoorHeight(request.kind, h1), h1 - 0.6f);

            if (request.style == BuildingStyle.Modern)
            {
                AddFirstFloor(layout, request, w, d, h1, doorWidth, doorHeight, wallColor, trimColor);
                AddModernUpper(layout, w, d, h1, fh, height, floors, wallColor, trimColor);
                AddModernRoof(layout, rng, w, d, height, wallColor, trimColor);
                AddModernEntrance(layout, request, w, d, h1, doorWidth, doorHeight, trimColor, glassColor);
                AddModernWindows(layout, request, rng, w, d, h1, fh, floors, glassColor);

                if (request.balconies && floors > 1)
                {
                    AddModernBalconies(layout, rng, w, d, h1, fh, floors, trimColor, glassColor);
                }

                AddSigns(layout, request, rng, w, d, h1, height, doorWidth, doorHeight);
                AddDamage(layout, request, rng, w, d, h1, height, floors, doorWidth, trimColor);
                return layout;
            }

            AddFirstFloor(layout, request, w, d, h1, doorWidth, doorHeight, wallColor, trimColor);
            AddUpperFloors(layout, request, w, d, h1, fh, height, floors, wallColor, trimColor);

            bool pitched = ResolvePitchedRoof(request, rng);
            layout.PitchedRoof = pitched;
            if (pitched)
            {
                AddPitchedRoof(layout, rng, w, d, height, wallColor, roofColor);
            }
            else
            {
                AddFlatRoof(layout, rng, w, d, height, wallColor, trimColor, roofColor);
            }

            AddEntrance(layout, request, w, d, h1, doorWidth, doorHeight, trimColor, glassColor);
            AddWindows(layout, request, rng, w, d, h1, fh, height, floors, wallColor, glassColor);

            if (request.columns) AddColumns(layout, request, w, d, doorWidth, trimColor);
            if (request.awning) AddAwning(layout, request, w, d, doorHeight, trimColor);
            if (request.balconies && floors > 1) AddBalconies(layout, rng, w, d, h1, fh, floors, trimColor);
            if (request.fireEscape) AddFireEscape(layout, rng, w, d, h1, fh, floors, trimColor);
            if (request.outdoorStairs && floors > 1) AddOutdoorStairs(layout, w, d, h1, trimColor);

            AddSigns(layout, request, rng, w, d, h1, height, doorWidth, doorHeight);
            AddDamage(layout, request, rng, w, d, h1, height, floors, doorWidth, trimColor);

            return layout;
        }

        #region 现代风格

        /// <summary>现代主体：白色方盒 + 每层细横线 + 每 4 层悬挑遮阳板 + 顶部退台。</summary>
        private static void AddModernUpper(
            BuildingLayout layout, float w, float d, float h1, float fh, float height, int floors,
            Color wallColor, Color trimColor)
        {
            if (floors <= 1) return;

            float halfW = w * 0.5f;
            float halfD = d * 0.5f;
            float setbackStart = floors >= 8 ? h1 + fh * (floors - 3) : height;

            layout.AddBox(
                new Vector3(-halfW, h1, -halfD),
                new Vector3(halfW, setbackStart, halfD),
                BuildingMaterialSlot.Wall, wallColor, WallTile);

            // 每层一条细横线
            for (int f = 1; f < floors; f++)
            {
                float y = h1 + (f - 1) * fh;
                if (y >= setbackStart - 0.01f) break;

                layout.AddBox(
                    new Vector3(-halfW - 0.04f, y - 0.05f, -halfD - 0.04f),
                    new Vector3(halfW + 0.04f, y, halfD + 0.04f),
                    BuildingMaterialSlot.Trim, trimColor, TrimTile);
            }

            // 每 4 层一条水平遮阳板（前后悬挑 0.7m）
            for (int f = 4; f < floors; f += 4)
            {
                float y = h1 + (f - 1) * fh;
                if (y >= setbackStart - 0.01f) break;

                layout.AddBox(
                    new Vector3(-halfW - 0.5f, y - 0.1f, halfD),
                    new Vector3(halfW + 0.5f, y, halfD + 0.7f),
                    BuildingMaterialSlot.Trim, trimColor, TrimTile);

                layout.AddBox(
                    new Vector3(-halfW - 0.5f, y - 0.1f, -halfD - 0.7f),
                    new Vector3(halfW + 0.5f, y, -halfD),
                    BuildingMaterialSlot.Trim, trimColor, TrimTile);
            }

            // 顶部退台
            if (setbackStart < height - 0.01f)
            {
                float inset = 0.6f;
                float halfW2 = Mathf.Max(2.5f, halfW - inset);
                float halfD2 = Mathf.Max(2.5f, halfD - inset);

                layout.AddBox(
                    new Vector3(-halfW, setbackStart - 0.06f, -halfD),
                    new Vector3(halfW, setbackStart, halfD),
                    BuildingMaterialSlot.Roof, Color.white, RoofTile);

                layout.AddBox(
                    new Vector3(-halfW2, setbackStart, -halfD2),
                    new Vector3(halfW2, height, halfD2),
                    BuildingMaterialSlot.Wall, wallColor, WallTile);

                AddRail(layout, new Vector3(-halfW, setbackStart, halfD - 0.22f),
                    new Vector3(halfW, setbackStart, halfD - 0.22f), trimColor, 1f);
                AddRail(layout, new Vector3(-halfW, setbackStart, -halfD + 0.22f),
                    new Vector3(halfW, setbackStart, -halfD + 0.22f), trimColor, 1f);
                AddRail(layout, new Vector3(-halfW + 0.22f, setbackStart, -halfD),
                    new Vector3(-halfW + 0.22f, setbackStart, halfD), trimColor, 1f);
                AddRail(layout, new Vector3(halfW - 0.22f, setbackStart, -halfD),
                    new Vector3(halfW - 0.22f, setbackStart, halfD), trimColor, 1f);
            }
        }

        /// <summary>现代屋顶：低女儿墙 + 金属护栏 + 绿篱 + 设备层。</summary>
        private static void AddModernRoof(
            BuildingLayout layout, System.Random rng, float w, float d, float height,
            Color wallColor, Color trimColor)
        {
            float halfW = w * 0.5f;
            float halfD = d * 0.5f;
            const float parapet = 0.45f;
            const float thick = 0.18f;

            layout.AddBox(
                new Vector3(-halfW, height, -halfD),
                new Vector3(halfW, height + 0.06f, halfD),
                BuildingMaterialSlot.Roof, Color.white, RoofTile);

            layout.AddBox(new Vector3(-halfW, height, halfD - thick), new Vector3(halfW, height + parapet, halfD),
                BuildingMaterialSlot.Wall, wallColor, WallTile);
            layout.AddBox(new Vector3(-halfW, height, -halfD), new Vector3(halfW, height + parapet, -halfD + thick),
                BuildingMaterialSlot.Wall, wallColor, WallTile);
            layout.AddBox(new Vector3(-halfW, height, -halfD + thick), new Vector3(-halfW + thick, height + parapet, halfD - thick),
                BuildingMaterialSlot.Wall, wallColor, WallTile);
            layout.AddBox(new Vector3(halfW - thick, height, -halfD + thick), new Vector3(halfW, height + parapet, halfD - thick),
                BuildingMaterialSlot.Wall, wallColor, WallTile);

            float railY = height + parapet;
            AddRail(layout, new Vector3(-halfW, railY, halfD - 0.09f), new Vector3(halfW, railY, halfD - 0.09f), trimColor, 0.9f);
            AddRail(layout, new Vector3(-halfW, railY, -halfD + 0.09f), new Vector3(halfW, railY, -halfD + 0.09f), trimColor, 0.9f);

            // 绿篱：女儿墙内侧一圈
            const float hedge = 0.5f;
            Color green = new Color(1f, 1f, 1f, 0f);
            layout.AddBox(new Vector3(-halfW + 0.3f, height + 0.06f, halfD - 1.0f),
                new Vector3(halfW - 0.3f, height + 0.06f + hedge, halfD - 0.3f),
                BuildingMaterialSlot.Greenery, green, 1f);
            layout.AddBox(new Vector3(-halfW + 0.3f, height + 0.06f, -halfD + 0.3f),
                new Vector3(halfW - 0.3f, height + 0.06f + hedge, -halfD + 1.0f),
                BuildingMaterialSlot.Greenery, green, 1f);

            // 设备：空调机组 / 通风管 / 电梯机房
            float margin = 1.6f;
            if (halfW - margin > 0.8f && halfD - margin > 0.8f)
            {
                int count = 2 + rng.Next(2);
                for (int i = 0; i < count; i++)
                {
                    float x = Range(rng, -halfW + margin, halfW - margin);
                    float z = Range(rng, -halfD + margin, halfD - margin);

                    switch (i % 3)
                    {
                        case 0:
                            layout.AddBox(new Vector3(x - 0.8f, height + 0.06f, z - 0.5f),
                                new Vector3(x + 0.8f, height + 0.9f, z + 0.5f),
                                BuildingMaterialSlot.Trim, trimColor, TrimTile);
                            break;
                        case 1:
                            layout.AddCylinder(new Vector3(x, height + 0.06f, z), 0.32f, 1.5f, 8,
                                BuildingMaterialSlot.Trim, trimColor, TrimTile);
                            break;
                        default:
                            layout.AddBox(new Vector3(x - 1.2f, height + 0.06f, z - 1.2f),
                                new Vector3(x + 1.2f, height + 2.4f, z + 1.2f),
                                BuildingMaterialSlot.Wall, wallColor, WallTile);
                            break;
                    }
                }
            }
        }

        /// <summary>现代首层：玻璃大堂 / 落地橱窗 + 金属雨棚 + 台阶。</summary>
        private static void AddModernEntrance(
            BuildingLayout layout, in BuildingRequest request, float w, float d, float h1,
            float doorWidth, float doorHeight, Color trimColor, Color glassColor)
        {
            float halfW = w * 0.5f;
            float halfD = d * 0.5f;

            AddEntrance(layout, request, w, d, h1, doorWidth, doorHeight, trimColor, glassColor);

            bool office = request.kind == BuildingKind.Office;
            float sill = office ? 0.25f : 0.45f;
            float glassHeight = Mathf.Min(office ? h1 - 1.2f : 2.8f, h1 - sill - 0.5f);

            if (glassHeight > 0.8f)
            {
                float sideWidth = halfW - doorWidth * 0.5f - 0.7f;
                if (sideWidth > 1.2f)
                {
                    var rng = new System.Random(request.seed + 17);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float cx = side * (doorWidth * 0.5f + 0.45f + sideWidth * 0.5f);
                        AddGlassBand(layout,
                            new Vector3(cx, sill + glassHeight * 0.5f, halfD + 0.02f),
                            Vector3.right, Vector3.up, sideWidth, glassHeight, 1f, rng, glassColor);
                    }
                }
            }

            // 金属雨棚
            float canopyY = doorHeight + 0.35f;
            layout.AddBox(
                new Vector3(-doorWidth * 0.5f - 0.9f, canopyY, halfD),
                new Vector3(doorWidth * 0.5f + 0.9f, canopyY + 0.12f, halfD + 1.4f),
                BuildingMaterialSlot.Trim, trimColor, TrimTile);

            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (doorWidth * 0.5f + 0.7f);
                layout.AddBox(
                    new Vector3(x - 0.04f, 0f, halfD + 1.28f),
                    new Vector3(x + 0.04f, canopyY, halfD + 1.36f),
                    BuildingMaterialSlot.Trim, trimColor, TrimTile);
            }

            // 台阶
            float stepWidth = doorWidth + 1.4f;
            layout.AddBox(new Vector3(-stepWidth * 0.5f, 0f, halfD + 0.5f),
                new Vector3(stepWidth * 0.5f, 0.12f, halfD + 1.0f),
                BuildingMaterialSlot.Trim, trimColor, TrimTile);
            layout.AddBox(new Vector3(-stepWidth * 0.5f, 0f, halfD + 0.02f),
                new Vector3(stepWidth * 0.5f, 0.24f, halfD + 0.5f),
                BuildingMaterialSlot.Trim, trimColor, TrimTile);
        }

        /// <summary>现代窗：每层连续玻璃窗带（竖梃 + 横档由幕墙贴图提供）。</summary>
        private static void AddModernWindows(
            BuildingLayout layout, in BuildingRequest request, System.Random rng,
            float w, float d, float h1, float fh, int floors, Color glassColor)
        {
            float halfW = w * 0.5f;
            float halfD = d * 0.5f;
            float litRatio = Mathf.Clamp01(request.litRatio);
            float setbackStart = floors >= 8 ? h1 + fh * (floors - 3) : float.MaxValue;

            for (int f = 1; f < floors; f++)
            {
                float baseY = h1 + (f - 1) * fh;
                bool inSetback = baseY >= setbackStart - 0.01f;
                float inset = inSetback ? 0.6f : 0f;

                float bandHeight = Mathf.Min(2.4f, fh - 1.0f);
                float sill = baseY + 0.8f;
                float centerY = sill + bandHeight * 0.5f;

                float frontWidth = w - 1.0f - inset * 2f;
                float sideWidth = d - 1.0f - inset * 2f;

                if (frontWidth > 1f)
                {
                    AddGlassBand(layout, new Vector3(0f, centerY, halfD - inset + 0.02f),
                        Vector3.right, Vector3.up, frontWidth, bandHeight, litRatio, rng, glassColor);
                    AddGlassBand(layout, new Vector3(0f, centerY, -halfD + inset - 0.02f),
                        Vector3.left, Vector3.up, frontWidth, bandHeight, litRatio, rng, glassColor);
                }

                if (sideWidth > 1f)
                {
                    AddGlassBand(layout, new Vector3(halfW - inset + 0.02f, centerY, 0f),
                        Vector3.back, Vector3.up, sideWidth, bandHeight, litRatio, rng, glassColor);
                    AddGlassBand(layout, new Vector3(-halfW + inset - 0.02f, centerY, 0f),
                        Vector3.forward, Vector3.up, sideWidth, bandHeight, litRatio, rng, glassColor);
                }
            }
        }

        /// <summary>一条玻璃窗带：按 2.4m 分格，每格独立决定是否亮灯。</summary>
        private static void AddGlassBand(
            BuildingLayout layout, Vector3 center, Vector3 right, Vector3 up,
            float bandWidth, float height, float litRatio, System.Random rng, Color glassColor)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt(bandWidth / 2.4f));
            float cell = bandWidth / count;
            float pane = Mathf.Max(0.6f, cell - 0.12f);

            for (int i = 0; i < count; i++)
            {
                float offset = -bandWidth * 0.5f + cell * (i + 0.5f);
                Vector3 paneCenter = center + right * offset;
                bool lit = rng.NextDouble() < litRatio;

                Color color = new Color(glassColor.r, glassColor.g, glassColor.b, lit ? 1f : 0f);
                layout.AddOpening(paneCenter, right, up, pane, height,
                    Vector2.zero, Vector2.one, color, BuildingMaterialSlot.Glass);

                layout.WindowCount++;
                if (lit) layout.LitWindowCount++;
            }
        }

        /// <summary>现代公寓阳台：悬挑板 + 金属框玻璃栏板。</summary>
        private static void AddModernBalconies(
            BuildingLayout layout, System.Random rng, float w, float d, float h1, float fh, int floors,
            Color trimColor, Color glassColor)
        {
            float halfD = d * 0.5f;

            for (int f = 1; f < floors; f++)
            {
                float baseY = h1 + (f - 1) * fh;

                for (int side = -1; side <= 1; side += 2)
                {
                    float cx = side * w * 0.25f;
                    float width = 2.4f;
                    float depth = 1.0f;

                    layout.AddBox(
                        new Vector3(cx - width * 0.5f, baseY + 0.02f, halfD),
                        new Vector3(cx + width * 0.5f, baseY + 0.16f, halfD + depth),
                        BuildingMaterialSlot.Trim, trimColor, TrimTile);

                    // 玻璃栏板
                    Color clear = new Color(glassColor.r, glassColor.g, glassColor.b, 0f);
                    layout.AddOpening(
                        new Vector3(cx, baseY + 0.72f, halfD + depth - 0.03f),
                        Vector3.right, Vector3.up, width - 0.1f, 1.0f,
                        Vector2.zero, Vector2.one, clear, BuildingMaterialSlot.Glass);

                    for (int s = -1; s <= 1; s += 2)
                    {
                        float x = cx + s * (width * 0.5f - 0.04f);
                        layout.AddBox(
                            new Vector3(x - 0.04f, baseY + 0.16f, halfD + depth - 0.06f),
                            new Vector3(x + 0.04f, baseY + 1.24f, halfD + depth + 0.02f),
                            BuildingMaterialSlot.Trim, trimColor, TrimTile);
                    }
                }
            }
        }

        /// <summary>轴对齐的护栏：横杆 + 3 根立柱。</summary>
        private static void AddRail(BuildingLayout layout, Vector3 a, Vector3 b, Color color, float height)
        {
            float length = Vector3.Distance(a, b);
            if (length < 0.4f) return;

            const float thickness = 0.05f;
            Vector3 mid = (a + b) * 0.5f + Vector3.up * height;

            layout.AddBox(
                new Vector3(Mathf.Min(a.x, b.x) - thickness, mid.y - thickness, Mathf.Min(a.z, b.z) - thickness),
                new Vector3(Mathf.Max(a.x, b.x) + thickness, mid.y + thickness, Mathf.Max(a.z, b.z) + thickness),
                BuildingMaterialSlot.Trim, color, TrimTile);

            for (int i = 0; i <= 2; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / 2f);
                layout.AddBox(
                    new Vector3(p.x - 0.04f, p.y, p.z - 0.04f),
                    new Vector3(p.x + 0.04f, p.y + height, p.z + 0.04f),
                    BuildingMaterialSlot.Trim, color, TrimTile);
            }
        }

        #endregion

        #region 主体

        private static void AddFirstFloor(
            BuildingLayout layout, in BuildingRequest request, float w, float d, float h1,
            float doorWidth, float doorHeight, Color wallColor, Color trimColor)
        {
            float halfW = w * 0.5f;
            float halfD = d * 0.5f;
            float inner = SideWallThickness;
            float front = WallThickness;

            // 地板（薄板，避免从门洞看穿到地面以下）
            layout.AddBox(
                new Vector3(-halfW + inner, -0.04f, -halfD + inner),
                new Vector3(halfW - inner, 0.02f, halfD - front),
                BuildingMaterialSlot.Trim, trimColor, TrimTile);

            // 正面：左右两段 + 门楣，中间留出真实门洞
            layout.AddBox(
                new Vector3(-halfW, 0f, halfD - front),
                new Vector3(-doorWidth * 0.5f, h1, halfD),
                BuildingMaterialSlot.Wall, wallColor, WallTile);

            layout.AddBox(
                new Vector3(doorWidth * 0.5f, 0f, halfD - front),
                new Vector3(halfW, h1, halfD),
                BuildingMaterialSlot.Wall, wallColor, WallTile);

            layout.AddBox(
                new Vector3(-doorWidth * 0.5f, doorHeight, halfD - front),
                new Vector3(doorWidth * 0.5f, h1, halfD),
                BuildingMaterialSlot.Wall, wallColor, WallTile);

            // 门洞内衬（左右 + 顶），深一点的颜色让凹进感更明显
            Color lining = new Color(trimColor.r * 0.55f, trimColor.g * 0.55f, trimColor.b * 0.55f, 0f);
            layout.AddBox(
                new Vector3(-doorWidth * 0.5f - 0.05f, 0f, halfD - front),
                new Vector3(-doorWidth * 0.5f + 0.05f, doorHeight, halfD - front + 0.1f),
                BuildingMaterialSlot.Trim, lining, TrimTile);
            layout.AddBox(
                new Vector3(doorWidth * 0.5f - 0.05f, 0f, halfD - front),
                new Vector3(doorWidth * 0.5f + 0.05f, doorHeight, halfD - front + 0.1f),
                BuildingMaterialSlot.Trim, lining, TrimTile);
            layout.AddBox(
                new Vector3(-doorWidth * 0.5f - 0.05f, doorHeight - 0.05f, halfD - front),
                new Vector3(doorWidth * 0.5f + 0.05f, doorHeight + 0.05f, halfD - front + 0.1f),
                BuildingMaterialSlot.Trim, lining, TrimTile);

            // 背面与两侧
            layout.AddBox(
                new Vector3(-halfW, 0f, -halfD),
                new Vector3(halfW, h1, -halfD + inner),
                BuildingMaterialSlot.Wall, wallColor, WallTile);

            layout.AddBox(
                new Vector3(-halfW, 0f, -halfD + inner),
                new Vector3(-halfW + inner, h1, halfD - front),
                BuildingMaterialSlot.Wall, wallColor, WallTile);

            layout.AddBox(
                new Vector3(halfW - inner, 0f, -halfD + inner),
                new Vector3(halfW, h1, halfD - front),
                BuildingMaterialSlot.Wall, wallColor, WallTile);

            // 门前台阶：两级薄板，纯装饰
            float stepDepth = 0.42f;
            float stepWidth = doorWidth + 0.7f;
            layout.AddBox(
                new Vector3(-stepWidth * 0.5f, 0f, halfD + stepDepth),
                new Vector3(stepWidth * 0.5f, 0.09f, halfD + stepDepth * 2f),
                BuildingMaterialSlot.Trim, trimColor, TrimTile);
            layout.AddBox(
                new Vector3(-stepWidth * 0.5f, 0f, halfD + 0.02f),
                new Vector3(stepWidth * 0.5f, 0.18f, halfD + stepDepth),
                BuildingMaterialSlot.Trim, trimColor, TrimTile);
        }

        private static void AddUpperFloors(
            BuildingLayout layout, in BuildingRequest request, float w, float d,
            float h1, float fh, float height, int floors,
            Color wallColor, Color trimColor)
        {
            if (floors <= 1) return;

            float halfW = w * 0.5f;
            float halfD = d * 0.5f;

            // 层间挑檐：让楼体有水平分层线
            layout.AddBox(
                new Vector3(-halfW - 0.1f, h1 - 0.16f, -halfD - 0.1f),
                new Vector3(halfW + 0.1f, h1, halfD + 0.1f),
                BuildingMaterialSlot.Wall, wallColor, WallTile);

            bool taper = floors >= 6;
            float taperStart = taper ? height - fh * 2f : height;

            layout.AddBox(
                new Vector3(-halfW, h1, -halfD),
                new Vector3(halfW, taperStart, halfD),
                BuildingMaterialSlot.Wall, wallColor, WallTile);

            if (taper && taperStart < height - 0.01f)
            {
                layout.AddBox(
                    new Vector3(-halfW + 0.3f, taperStart, -halfD + 0.3f),
                    new Vector3(halfW - 0.3f, height, halfD - 0.3f),
                    BuildingMaterialSlot.Wall, wallColor, WallTile);

                // 收分处的压顶
                layout.AddBox(
                    new Vector3(-halfW + 0.18f, taperStart - 0.12f, -halfD + 0.18f),
                    new Vector3(halfW - 0.18f, taperStart, halfD - 0.18f),
                    BuildingMaterialSlot.Trim, trimColor, TrimTile);
            }
        }

        private static void AddFlatRoof(
            BuildingLayout layout, System.Random rng, float w, float d, float height,
            Color wallColor, Color trimColor, Color roofColor)
        {
            float halfW = w * 0.5f;
            float halfD = d * 0.5f;

            // 屋面板
            layout.AddBox(
                new Vector3(-halfW, height, -halfD),
                new Vector3(halfW, height + 0.08f, halfD),
                BuildingMaterialSlot.Roof, roofColor, RoofTile);

            // 女儿墙
            const float parapet = 0.55f;
            const float thick = 0.2f;

            layout.AddBox(
                new Vector3(-halfW, height, halfD - thick),
                new Vector3(halfW, height + parapet, halfD),
                BuildingMaterialSlot.Wall, wallColor, WallTile);
            layout.AddBox(
                new Vector3(-halfW, height, -halfD),
                new Vector3(halfW, height + parapet, -halfD + thick),
                BuildingMaterialSlot.Wall, wallColor, WallTile);
            layout.AddBox(
                new Vector3(-halfW, height, -halfD + thick),
                new Vector3(-halfW + thick, height + parapet, halfD - thick),
                BuildingMaterialSlot.Wall, wallColor, WallTile);
            layout.AddBox(
                new Vector3(halfW - thick, height, -halfD + thick),
                new Vector3(halfW, height + parapet, halfD - thick),
                BuildingMaterialSlot.Wall, wallColor, WallTile);

            // 压顶：四周都加一圈，避免只有正面有一条
            Color capColor = trimColor;
            layout.AddBox(
                new Vector3(-halfW - 0.04f, height + parapet, halfD - thick - 0.04f),
                new Vector3(halfW + 0.04f, height + parapet + 0.07f, halfD + 0.04f),
                BuildingMaterialSlot.Trim, capColor, TrimTile);
            layout.AddBox(
                new Vector3(-halfW - 0.04f, height + parapet, -halfD - 0.04f),
                new Vector3(halfW + 0.04f, height + parapet + 0.07f, -halfD + thick + 0.04f),
                BuildingMaterialSlot.Trim, capColor, TrimTile);
            layout.AddBox(
                new Vector3(-halfW - 0.04f, height + parapet, -halfD + thick + 0.04f),
                new Vector3(-halfW + thick + 0.04f, height + parapet + 0.07f, halfD - thick - 0.04f),
                BuildingMaterialSlot.Trim, capColor, TrimTile);
            layout.AddBox(
                new Vector3(halfW - thick - 0.04f, height + parapet, -halfD + thick + 0.04f),
                new Vector3(halfW + 0.04f, height + parapet + 0.07f, halfD - thick - 0.04f),
                BuildingMaterialSlot.Trim, capColor, TrimTile);

            AddRoofEquipment(layout, rng, w, d, height + 0.08f, trimColor);
        }

        private static void AddRoofEquipment(
            BuildingLayout layout, System.Random rng, float w, float d, float roofY, Color trimColor)
        {
            float halfW = w * 0.5f;
            float halfD = d * 0.5f;
            float margin = 1.1f;

            if (halfW - margin < 0.4f || halfD - margin < 0.4f) return;

            int count = 1 + (int)(rng.NextDouble() * 3.0);
            for (int i = 0; i < count; i++)
            {
                float x = Range(rng, -halfW + margin, halfW - margin);
                float z = Range(rng, -halfD + margin, halfD - margin);

                switch (i % 3)
                {
                    case 0:
                        // 屋顶空调机组
                        layout.AddBox(
                            new Vector3(x - 0.7f, roofY, z - 0.45f),
                            new Vector3(x + 0.7f, roofY + 0.72f, z + 0.45f),
                            BuildingMaterialSlot.Trim, trimColor, TrimTile);
                        layout.AddBox(
                            new Vector3(x - 0.5f, roofY + 0.72f, z - 0.3f),
                            new Vector3(x + 0.5f, roofY + 0.78f, z + 0.3f),
                            BuildingMaterialSlot.Trim, trimColor, TrimTile);
                        break;

                    case 1:
                        // 水箱
                        layout.AddCylinder(
                            new Vector3(x, roofY, z), 0.62f, 1.25f, 8,
                            BuildingMaterialSlot.Trim, trimColor, TrimTile);
                        break;

                    default:
                        // 楼梯间
                        layout.AddBox(
                            new Vector3(x - 1.1f, roofY, z - 1.1f),
                            new Vector3(x + 1.1f, roofY + 2.3f, z + 1.1f),
                            BuildingMaterialSlot.Wall, trimColor, WallTile);
                        layout.AddBox(
                            new Vector3(x - 1.2f, roofY + 2.3f, z - 1.2f),
                            new Vector3(x + 1.2f, roofY + 2.42f, z + 1.2f),
                            BuildingMaterialSlot.Roof, Color.white, RoofTile);
                        break;
                }
            }
        }

        private static void AddPitchedRoof(
            BuildingLayout layout, System.Random rng, float w, float d, float height,
            Color wallColor, Color roofColor)
        {
            float halfW = w * 0.5f;
            float halfD = d * 0.5f;
            float eave = 0.35f;
            float spanZ = halfD + eave;
            float angle = Range(rng, 22f, 32f) * Mathf.Deg2Rad;
            float ridge = spanZ * Mathf.Tan(angle);

            float x0 = -halfW - eave;
            float x1 = halfW + eave;
            float y0 = height;
            float y1 = height + ridge;

            // 前坡
            layout.AddSlab(
                new Vector3(x0, y0, spanZ),
                new Vector3(x1, y0, spanZ),
                new Vector3(x1, y1, 0f),
                new Vector3(x0, y1, 0f),
                BuildingMaterialSlot.Roof, roofColor, RoofTile);

            // 后坡
            layout.AddSlab(
                new Vector3(x1, y0, -spanZ),
                new Vector3(x0, y0, -spanZ),
                new Vector3(x0, y1, 0f),
                new Vector3(x1, y1, 0f),
                BuildingMaterialSlot.Roof, roofColor, RoofTile);

            // 山墙三角
            float gx = halfW;
            layout.AddTriangle(
                new Vector3(gx, y0, -halfD),
                new Vector3(gx, y0, halfD),
                new Vector3(gx, y1, 0f),
                Vector3.right,
                BuildingMaterialSlot.Wall, wallColor, WallTile);

            layout.AddTriangle(
                new Vector3(-gx, y0, halfD),
                new Vector3(-gx, y0, -halfD),
                new Vector3(-gx, y1, 0f),
                Vector3.left,
                BuildingMaterialSlot.Wall, wallColor, WallTile);

            // 屋脊压顶
            layout.AddBox(
                new Vector3(x0 - 0.02f, y1 - 0.08f, -0.14f),
                new Vector3(x1 + 0.02f, y1 + 0.06f, 0.14f),
                BuildingMaterialSlot.Trim, new Color(0.52f, 0.53f, 0.55f, 0f), TrimTile);
        }

        #endregion

        #region 入口与窗

        private static void AddEntrance(
            BuildingLayout layout, in BuildingRequest request, float w, float d, float h1,
            float doorWidth, float doorHeight, Color trimColor, Color glassColor)
        {
            float halfD = d * 0.5f;
            float zDoor = halfD - WallThickness + 0.06f;

            bool roller = request.style == BuildingStyle.Classic
                          && request.kind == BuildingKind.Shop
                          && request.rollerDoor;
            Vector2 uvMin = roller ? UvRollerMin : UvGlassDoorMin;
            Vector2 uvMax = roller ? UvRollerMax : UvGlassDoorMax;

            layout.AddOpening(
                new Vector3(0f, doorHeight * 0.5f, zDoor),
                Vector3.right, Vector3.up,
                doorWidth - 0.18f, doorHeight - 0.1f,
                uvMin, uvMax,
                new Color(glassColor.r, glassColor.g, glassColor.b, 0f),
                BuildingMaterialSlot.Openings);
            layout.EntranceCount = 1;

            // 门框
            Color frame = new Color(trimColor.r * 0.7f, trimColor.g * 0.7f, trimColor.b * 0.7f, 0f);
            layout.AddBox(
                new Vector3(-doorWidth * 0.5f - 0.09f, 0f, halfD - 0.12f),
                new Vector3(-doorWidth * 0.5f, doorHeight + 0.09f, halfD + 0.04f),
                BuildingMaterialSlot.Trim, frame, TrimTile);
            layout.AddBox(
                new Vector3(doorWidth * 0.5f, 0f, halfD - 0.12f),
                new Vector3(doorWidth * 0.5f + 0.09f, doorHeight + 0.09f, halfD + 0.04f),
                BuildingMaterialSlot.Trim, frame, TrimTile);
            layout.AddBox(
                new Vector3(-doorWidth * 0.5f, doorHeight, halfD - 0.12f),
                new Vector3(doorWidth * 0.5f, doorHeight + 0.09f, halfD + 0.04f),
                BuildingMaterialSlot.Trim, frame, TrimTile);
        }

        private static void AddWindows(
            BuildingLayout layout, in BuildingRequest request, System.Random rng,
            float w, float d, float h1, float fh, float height, int floors,
            Color wallColor, Color glassColor)
        {
            GetWindowSize(request.kind, out float winW, out float winH);

            float halfW = w * 0.5f;
            float halfD = d * 0.5f;
            float doorWidth = Mathf.Min(DoorWidth(request.kind), w - 1.6f);
            float damage = Mathf.Clamp01(request.damage);
            float litRatio = Mathf.Clamp01(request.litRatio);

            // 首层：门两侧
            if (request.kind == BuildingKind.Shop && request.rollerDoor)
            {
                float available = halfW - doorWidth * 0.5f - 0.55f;
                float shopW = Mathf.Min(2.2f, available);
                if (shopW > 1.2f)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float cx = side * (doorWidth * 0.5f + 0.35f + shopW * 0.5f);
                        AddWindowAt(layout, new Vector3(cx, 0.55f + 0.95f, halfD + 0.012f),
                            Vector3.right, Vector3.up, shopW, 1.9f,
                            damage, litRatio, rng, glassColor, false);
                    }
                }
            }
            else
            {
                float available = halfW - doorWidth * 0.5f - 0.6f;
                float firstW = Mathf.Min(winW, available);
                if (firstW > 0.8f)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float cx = side * (doorWidth * 0.5f + 0.4f + firstW * 0.5f);
                        AddWindowAt(layout, new Vector3(cx, 1.0f + winH * 0.5f, halfD + 0.012f),
                            Vector3.right, Vector3.up, firstW, winH,
                            damage, litRatio, rng, glassColor, false);
                    }
                }
            }

            // 标准层
            int frontCount = Mathf.Clamp(Mathf.FloorToInt((w - 1.4f) / 2.7f), 2, 5);
            int backCount = Mathf.Max(1, frontCount - 1);
            int sideCount = Mathf.Clamp(Mathf.FloorToInt((d - 1.8f) / 3.4f), 1, 3);

            for (int f = 1; f < floors; f++)
            {
                float baseY = h1 + (f - 1) * fh;
                float sill = request.kind == BuildingKind.Apartment ? baseY + 0.22f : baseY + 0.95f;
                float floorWinH = request.kind == BuildingKind.Apartment
                    ? Mathf.Min(fh - 0.55f, 2.05f)
                    : winH;

                // 居民楼：正面固定两个阳台窗，其余类型均分
                if (request.kind == BuildingKind.Apartment && request.balconies)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        AddWindowAt(layout, new Vector3(side * w * 0.25f, sill + floorWinH * 0.5f, halfD + 0.012f),
                            Vector3.right, Vector3.up, 1.75f, floorWinH,
                            damage, litRatio, rng, glassColor, true);
                    }
                }
                else
                {
                    float usable = w - 1.4f;
                    float step = usable / frontCount;
                    for (int i = 0; i < frontCount; i++)
                    {
                        float cx = -usable * 0.5f + step * (i + 0.5f);
                        AddWindowAt(layout, new Vector3(cx, sill + floorWinH * 0.5f, halfD + 0.012f),
                            Vector3.right, Vector3.up, winW, floorWinH,
                            damage, litRatio, rng, glassColor, false);
                    }
                }

                // 背面
                float backUsable = w - 1.6f;
                float backStep = backUsable / backCount;
                for (int i = 0; i < backCount; i++)
                {
                    float cx = -backUsable * 0.5f + backStep * (i + 0.5f);
                    AddWindowAt(layout, new Vector3(cx, sill + floorWinH * 0.5f, -halfD - 0.012f),
                        Vector3.left, Vector3.up, winW, floorWinH,
                        damage, litRatio, rng, glassColor, false);
                }

                // 两侧
                float sideUsable = d - 1.8f;
                float sideStep = sideUsable / sideCount;
                for (int i = 0; i < sideCount; i++)
                {
                    float cz = -sideUsable * 0.5f + sideStep * (i + 0.5f);
                    AddWindowAt(layout, new Vector3(halfW + 0.012f, sill + floorWinH * 0.5f, cz),
                        Vector3.back, Vector3.up, winW, floorWinH,
                        damage, litRatio, rng, glassColor, false);
                    AddWindowAt(layout, new Vector3(-halfW - 0.012f, sill + floorWinH * 0.5f, cz),
                        Vector3.forward, Vector3.up, winW, floorWinH,
                        damage, litRatio, rng, glassColor, false);
                }
            }
        }

        private static void AddWindowAt(
            BuildingLayout layout, Vector3 center, Vector3 right, Vector3 up,
            float width, float height, float damage, float litRatio,
            System.Random rng, Color glassColor, bool balconyWindow)
        {
            bool broken = damage > 0.45f && rng.NextDouble() < (damage - 0.45f) * 1.3f;
            bool lit = !broken && rng.NextDouble() < litRatio;

            Vector2 uvMin = broken ? UvBrokenMin : UvWindowMin;
            Vector2 uvMax = broken ? UvBrokenMax : UvWindowMax;

            Color color = new Color(glassColor.r, glassColor.g, glassColor.b, lit ? 1f : 0f);
            layout.AddOpening(center, right, up, width, height, uvMin, uvMax, color, BuildingMaterialSlot.Openings);

            layout.WindowCount++;
            if (lit) layout.LitWindowCount++;

            // 窗台：只在首层以上、非阳台窗加，避免顶点数膨胀
            if (!balconyWindow)
            {
                Vector3 outward = Vector3.Cross(right, up).normalized;
                Vector3 sillCenter = center - up * (height * 0.5f + 0.06f) + outward * 0.04f;
                Vector3 halfRight = right * (width * 0.5f + 0.08f);
                Vector3 eave = up * 0.06f;

                layout.AddBox(
                    sillCenter - halfRight - eave,
                    sillCenter + halfRight + eave,
                    BuildingMaterialSlot.Trim, new Color(0.72f, 0.73f, 0.74f, 0f), TrimTile);
            }
        }

        #endregion

        #region 附属件

        private static void AddColumns(
            BuildingLayout layout, in BuildingRequest request, float w, float d,
            float doorWidth, Color trimColor)
        {
            float halfW = w * 0.5f;
            float halfD = d * 0.5f;
            float z = halfD + 1.35f;

            float inner = doorWidth * 0.5f + 1.1f;
            float outer = halfW - 0.9f;
            if (outer <= inner) return;

            float[] positions = { -outer, -inner, inner, outer };
            for (int i = 0; i < positions.Length; i++)
            {
                layout.AddCylinder(
                    new Vector3(positions[i], 0f, z), 0.16f, 3.4f, 8,
                    BuildingMaterialSlot.Trim, trimColor, TrimTile);

                // 柱础与柱头
                layout.AddBox(
                    new Vector3(positions[i] - 0.22f, 0f, z - 0.22f),
                    new Vector3(positions[i] + 0.22f, 0.18f, z + 0.22f),
                    BuildingMaterialSlot.Trim, trimColor, TrimTile);
                layout.AddBox(
                    new Vector3(positions[i] - 0.22f, 3.25f, z - 0.22f),
                    new Vector3(positions[i] + 0.22f, 3.42f, z + 0.22f),
                    BuildingMaterialSlot.Trim, trimColor, TrimTile);
            }

            // 门廊顶
            layout.AddBox(
                new Vector3(-halfW + 0.35f, 3.42f, halfD),
                new Vector3(halfW - 0.35f, 3.9f, z + 0.4f),
                BuildingMaterialSlot.Trim, trimColor, TrimTile);

            // 廊下台阶
            layout.AddBox(
                new Vector3(-halfW + 0.8f, 0f, halfD + 0.9f),
                new Vector3(halfW - 0.8f, 0.14f, halfD + 1.4f),
                BuildingMaterialSlot.Trim, trimColor, TrimTile);
        }

        private static void AddAwning(
            BuildingLayout layout, in BuildingRequest request, float w, float d,
            float doorHeight, Color trimColor)
        {
            float halfD = d * 0.5f;
            float y = doorHeight + 0.42f;
            float width = Mathf.Min(w * 0.7f, 8f);
            float depth = 1.25f;

            Color fabric = new Color(
                Mathf.Lerp(trimColor.r, 0.62f, 0.4f),
                Mathf.Lerp(trimColor.g, 0.16f, 0.4f),
                Mathf.Lerp(trimColor.b, 0.12f, 0.4f), 0f);

            // 雨棚板
            layout.AddBox(
                new Vector3(-width * 0.5f, y, halfD),
                new Vector3(width * 0.5f, y + 0.11f, halfD + depth),
                BuildingMaterialSlot.Trim, fabric, TrimTile);

            // 前缘下摆
            layout.AddBox(
                new Vector3(-width * 0.5f, y - 0.16f, halfD + depth - 0.06f),
                new Vector3(width * 0.5f, y, halfD + depth),
                BuildingMaterialSlot.Trim, fabric, TrimTile);

            // 落地立柱：放在雨棚两端，位于橱窗之前 1m 多，视觉上是门廊柱
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (width * 0.5f - 0.12f);
                layout.AddBox(
                    new Vector3(x - 0.09f, 0f, halfD + depth - 0.12f),
                    new Vector3(x + 0.09f, y, halfD + depth + 0.04f),
                    BuildingMaterialSlot.Trim, trimColor, TrimTile);
            }
        }

        private static void AddBalconies(
            BuildingLayout layout, System.Random rng, float w, float d,
            float h1, float fh, int floors, Color trimColor)
        {
            float halfD = d * 0.5f;

            for (int f = 1; f < floors; f++)
            {
                float baseY = h1 + (f - 1) * fh;

                for (int side = -1; side <= 1; side += 2)
                {
                    float cx = side * w * 0.25f;
                    float width = 2.15f;
                    float depth = 0.85f;

                    // 阳台板
                    layout.AddBox(
                        new Vector3(cx - width * 0.5f, baseY + 0.02f, halfD),
                        new Vector3(cx + width * 0.5f, baseY + 0.15f, halfD + depth),
                        BuildingMaterialSlot.Trim, trimColor, TrimTile);

                    // 栏杆：外侧薄板 + 两端立柱
                    float railY = baseY + 0.15f;
                    layout.AddBox(
                        new Vector3(cx - width * 0.5f, railY, halfD + depth - 0.05f),
                        new Vector3(cx + width * 0.5f, railY + 0.52f, halfD + depth),
                        BuildingMaterialSlot.Trim, trimColor, TrimTile);

                    for (int s = -1; s <= 1; s += 2)
                    {
                        float x = cx + s * (width * 0.5f - 0.05f);
                        layout.AddBox(
                            new Vector3(x - 0.05f, railY, halfD),
                            new Vector3(x + 0.05f, railY + 0.52f, halfD + depth),
                            BuildingMaterialSlot.Trim, trimColor, TrimTile);
                    }

                    // 阳台外的空调外机
                    if (rng.NextDouble() < 0.65)
                    {
                        float ax = cx + (side > 0 ? -1f : 1f) * 1.0f;
                        layout.AddBox(
                            new Vector3(ax - 0.42f, railY + 0.18f, halfD + 0.12f),
                            new Vector3(ax + 0.42f, railY + 0.7f, halfD + 0.62f),
                            BuildingMaterialSlot.Trim, trimColor, TrimTile);
                    }
                }
            }
        }

        private static void AddFireEscape(
            BuildingLayout layout, System.Random rng, float w, float d,
            float h1, float fh, int floors, Color trimColor)
        {
            if (floors < 2) return;

            float halfW = w * 0.5f;
            float halfD = d * 0.5f;
            float x = halfW - 0.95f;
            float depth = 0.7f;
            Color metal = new Color(trimColor.r * 0.85f, trimColor.g * 0.85f, trimColor.b * 0.85f, 0f);

            for (int f = 1; f < floors; f++)
            {
                float baseY = h1 + (f - 1) * fh;
                float y = baseY + 0.08f;

                // 平台
                layout.AddBox(
                    new Vector3(x - 0.75f, y, halfD),
                    new Vector3(x + 0.75f, y + 0.07f, halfD + depth),
                    BuildingMaterialSlot.Trim, metal, TrimTile);

                // 外侧栏杆
                layout.AddBox(
                    new Vector3(x - 0.75f, y + 0.07f, halfD + depth - 0.05f),
                    new Vector3(x + 0.75f, y + 0.62f, halfD + depth),
                    BuildingMaterialSlot.Trim, metal, TrimTile);

                // 斜梯：用 5 级小踏板近似
                if (f < floors - 1)
                {
                    for (int s = 0; s < 5; s++)
                    {
                        float t = s / 5f;
                        float sy = y + 0.07f + fh * t;
                        float sz = halfD + depth * (1f - t);
                        layout.AddBox(
                            new Vector3(x - 0.4f, sy, sz - 0.09f),
                            new Vector3(x + 0.4f, sy + 0.05f, sz + 0.09f),
                            BuildingMaterialSlot.Trim, metal, TrimTile);
                    }
                }
            }
        }

        private static void AddOutdoorStairs(
            BuildingLayout layout, float w, float d, float h1, Color trimColor)
        {
            float halfW = w * 0.5f;
            float halfD = d * 0.5f;
            float x = -halfW - 0.6f;

            int steps = Mathf.Max(6, Mathf.RoundToInt(h1 / 0.22f));
            float rise = h1 / steps;
            float run = 0.28f;
            float startZ = halfD - 1.2f;

            for (int s = 0; s < steps; s++)
            {
                float y = rise * (s + 1);
                float z = startZ - run * s;
                layout.AddBox(
                    new Vector3(x - 0.55f, 0f, z - run),
                    new Vector3(x + 0.55f, y, z),
                    BuildingMaterialSlot.Trim, trimColor, TrimTile);
            }

            // 楼梯平台
            layout.AddBox(
                new Vector3(x - 0.55f, 0f, startZ + 0.05f),
                new Vector3(x + 0.55f, h1, startZ + 0.75f),
                BuildingMaterialSlot.Trim, trimColor, TrimTile);
        }

        #endregion

        #region 招牌

        private static void AddSigns(
            BuildingLayout layout, in BuildingRequest request, System.Random rng,
            float w, float d, float h1, float height, float doorWidth, float doorHeight)
        {
            float halfW = w * 0.5f;
            float halfD = d * 0.5f;

            string text = string.IsNullOrWhiteSpace(request.signText) ? "SHOP" : request.signText;
            float tilt = request.damage > 0.65f ? Range(rng, -12f, 12f) : 0f;

            // 门头招牌：银行的首层门廊顶从 3.42 一直到 3.9，门头牌会嵌进去，
            // 所以银行只用楼顶匾额，其余类型保留门头牌。
            if (request.kind != BuildingKind.Bank)
            {
                bool modern = request.style == BuildingStyle.Modern;

                // 现代楼有金属雨棚，招牌放到雨棚上方；经典楼按有无雨棚决定
                float signY = modern
                    ? doorHeight + 1.6f
                    : doorHeight + (request.awning ? 1.65f : 0.92f);
                float signW = modern ? Mathf.Min(w * 0.55f, 7f) : Mathf.Min(w * 0.62f, 6.2f);
                float signH = modern ? 1f : 0.95f;
                Color panelColor = modern
                    ? new Color(0.06f, 0.06f, 0.07f, 0f)
                    : new Color(0.3f, 0.31f, 0.33f, 0f);

                // 底板
                layout.AddBox(
                    new Vector3(-signW * 0.5f - 0.08f, signY - signH * 0.5f - 0.08f, halfD),
                    new Vector3(signW * 0.5f + 0.08f, signY + signH * 0.5f + 0.08f, halfD + 0.1f),
                    BuildingMaterialSlot.Trim, panelColor, TrimTile);

                layout.AddSign(
                    new Vector3(0f, signY, halfD + 0.12f),
                    Vector3.right, Vector3.up, signW, signH,
                    text, request.signStyle, tilt);
            }

            // 银行楼顶匾额
            if (request.kind == BuildingKind.Bank)
            {
                float plaqueW = Mathf.Min(w * 0.52f, 7f);
                float plaqueH = 1.1f;
                float plaqueY = height + 0.55f + plaqueH * 0.5f;
                float plaqueZ = halfD - 0.35f;

                layout.AddBox(
                    new Vector3(-plaqueW * 0.5f - 0.1f, plaqueY - plaqueH * 0.5f - 0.1f, plaqueZ),
                    new Vector3(plaqueW * 0.5f + 0.1f, plaqueY + plaqueH * 0.5f + 0.1f, plaqueZ + 0.16f),
                    BuildingMaterialSlot.Trim, new Color(0.26f, 0.27f, 0.29f, 0f), TrimTile);

                layout.AddSign(
                    new Vector3(0f, plaqueY, plaqueZ + 0.19f),
                    Vector3.right, Vector3.up, plaqueW, plaqueH,
                    text, request.signStyle, tilt * 0.5f);

                // 支架
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = side * plaqueW * 0.35f;
                    layout.AddBox(
                        new Vector3(x - 0.06f, height + 0.55f, plaqueZ - 0.05f),
                        new Vector3(x + 0.06f, plaqueY + plaqueH * 0.5f, plaqueZ + 0.05f),
                        BuildingMaterialSlot.Trim, new Color(0.3f, 0.31f, 0.33f, 0f), TrimTile);
                }
            }

            // 诊所十字标志：几何十字，不依赖文字贴图
            if (request.kind == BuildingKind.Clinic)
            {
                float crossY = h1 + 0.85f;
                float crossZ = halfD + 0.06f;

                layout.AddBox(
                    new Vector3(-0.55f, crossY - 0.55f, crossZ),
                    new Vector3(0.55f, crossY + 0.55f, crossZ + 0.08f),
                    BuildingMaterialSlot.Trim, new Color(0.92f, 0.92f, 0.9f, 0f), TrimTile);

                Color red = new Color(0.62f, 0.08f, 0.06f, 0.55f);
                layout.AddBox(
                    new Vector3(-0.09f, crossY - 0.34f, crossZ + 0.08f),
                    new Vector3(0.09f, crossY + 0.34f, crossZ + 0.13f),
                    BuildingMaterialSlot.Trim, red, TrimTile);
                layout.AddBox(
                    new Vector3(-0.34f, crossY - 0.09f, crossZ + 0.08f),
                    new Vector3(0.34f, crossY + 0.09f, crossZ + 0.13f),
                    BuildingMaterialSlot.Trim, red, TrimTile);
            }

            // 居民楼：侧边竖牌
            if (request.kind == BuildingKind.Apartment)
            {
                float vx = -halfW + 0.85f;
                float vy = h1 + 1.35f;
                float vw = 0.62f;
                float vh = 2.1f;

                layout.AddBox(
                    new Vector3(vx - vw * 0.5f - 0.06f, vy - vh * 0.5f - 0.06f, halfD),
                    new Vector3(vx + vw * 0.5f + 0.06f, vy + vh * 0.5f + 0.06f, halfD + 0.09f),
                    BuildingMaterialSlot.Trim, new Color(0.26f, 0.27f, 0.29f, 0f), TrimTile);

                layout.AddSign(
                    new Vector3(vx, vy, halfD + 0.11f),
                    Vector3.right, Vector3.up, vw, vh,
                    text, request.signStyle, tilt);
            }

            // 商店门前立牌
            if (request.kind == BuildingKind.Shop && request.standingSign)
            {
                float sx = halfW - 1.0f;
                float sz = halfD + 1.55f;

                layout.AddBox(
                    new Vector3(sx - 0.05f, 0f, sz - 0.05f),
                    new Vector3(sx + 0.05f, 1.55f, sz + 0.05f),
                    BuildingMaterialSlot.Trim, new Color(0.3f, 0.31f, 0.33f, 0f), TrimTile);

                layout.AddBox(
                    new Vector3(sx - 0.42f, 0.35f, sz - 0.03f),
                    new Vector3(sx + 0.42f, 1.55f, sz + 0.03f),
                    BuildingMaterialSlot.Trim, new Color(0.3f, 0.31f, 0.33f, 0f), TrimTile);

                layout.AddSign(
                    new Vector3(sx, 0.95f, sz + 0.05f),
                    Vector3.right, Vector3.up, 0.75f, 1.1f,
                    text, request.signStyle, tilt * 1.5f);
            }
        }

        #endregion

        #region 破败

        private static void AddDamage(
            BuildingLayout layout, in BuildingRequest request, System.Random rng,
            float w, float d, float h1, float height, int floors,
            float doorWidth, Color trimColor)
        {
            float damage = Mathf.Clamp01(request.damage);
            if (damage < 0.35f) return;

            float halfW = w * 0.5f;
            float halfD = d * 0.5f;

            // 涂鸦：正面下部或侧面
            int graffitiCount = damage > 0.7f ? 2 : 1;
            for (int i = 0; i < graffitiCount; i++)
            {
                bool onSide = i % 2 == 1;
                float y = 0.9f + (float)rng.NextDouble() * Mathf.Min(1.6f, h1 - 1.4f);
                float size = 1.4f + (float)rng.NextDouble() * 0.7f;

                if (onSide)
                {
                    float side = rng.NextDouble() < 0.5 ? 1f : -1f;
                    float z = -halfD * 0.35f + (float)rng.NextDouble() * halfD * 0.7f;
                    layout.AddOpening(
                        new Vector3(side * (halfW + 0.015f), y, z),
                        side > 0 ? Vector3.back : Vector3.forward,
                        Vector3.up,
                        size, size * 0.62f,
                        Vector2.zero, Vector2.one,
                        new Color(1f, 1f, 1f, 1f),
                        BuildingMaterialSlot.Graffiti);
                }
                else
                {
                    float x = -halfW * 0.35f + (float)rng.NextDouble() * halfW * 0.7f;
                    layout.AddOpening(
                        new Vector3(x, y, halfD + 0.015f),
                        Vector3.right, Vector3.up,
                        size, size * 0.62f,
                        Vector2.zero, Vector2.one,
                        new Color(1f, 1f, 1f, 1f),
                        BuildingMaterialSlot.Graffiti);
                }
            }

            // 墙根杂物
            if (damage > 0.55f)
            {
                int count = 1 + (int)(rng.NextDouble() * 3.0);
                Color junk = new Color(0.42f, 0.43f, 0.45f, 0f);

                for (int i = 0; i < count; i++)
                {
                    float x = halfW - 0.7f - (float)rng.NextDouble() * Mathf.Max(0.5f, w - 1.4f);
                    float size = 0.35f + (float)rng.NextDouble() * 0.45f;
                    float z = halfD + 0.25f + (float)rng.NextDouble() * 0.5f;
                    layout.AddBox(
                        new Vector3(x - size * 0.5f, 0f, z - size * 0.5f),
                        new Vector3(x + size * 0.5f, size * (0.6f + (float)rng.NextDouble() * 0.8f), z + size * 0.5f),
                        BuildingMaterialSlot.Trim, junk, TrimTile);
                }
            }
        }

        #endregion

        #region 类型参数

        private static float DoorWidth(BuildingKind kind)
        {
            switch (kind)
            {
                case BuildingKind.Bank: return 2.2f;
                case BuildingKind.Clinic: return 1.8f;
                case BuildingKind.Apartment: return 1.6f;
                default: return 2.4f;
            }
        }

        private static float DoorHeight(BuildingKind kind, float firstFloorHeight)
        {
            float height = kind == BuildingKind.Bank ? 2.9f : 2.5f;
            return Mathf.Min(height, firstFloorHeight - 0.6f);
        }

        private static void GetWindowSize(BuildingKind kind, out float width, out float height)
        {
            switch (kind)
            {
                case BuildingKind.Bank:
                    width = 1.0f;
                    height = 1.9f;
                    break;
                case BuildingKind.Clinic:
                    width = 1.3f;
                    height = 1.2f;
                    break;
                case BuildingKind.Apartment:
                    width = 1.55f;
                    height = 1.45f;
                    break;
                default:
                    width = 1.65f;
                    height = 1.3f;
                    break;
            }
        }

        private static bool ResolvePitchedRoof(in BuildingRequest request, System.Random rng)
        {
            switch (request.roof)
            {
                case BuildingRoofType.Flat:
                    return false;
                case BuildingRoofType.Pitched:
                    return true;
                default:
                    return rng.NextDouble() < Mathf.Clamp01(request.pitchedRoofChance);
            }
        }

        private static float Range(System.Random rng, float min, float max)
        {
            return min + (float)rng.NextDouble() * (max - min);
        }

        #endregion
    }
}
