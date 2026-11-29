using UnityEngine;

namespace TopDown.Environment
{
    /// <summary>建筑类型。街区排布按类型权重随机，类型同时决定立面语言与配色。</summary>
    public enum BuildingKind
    {
        Shop = 0,
        Bank = 1,
        Clinic = 2,
        Apartment = 3,
        Office = 4,
    }

    /// <summary>立面风格：经典旧城（砖墙/瓷砖）或现代（白墙/玻璃幕墙）。</summary>
    public enum BuildingStyle
    {
        Classic = 0,
        Modern = 1,
    }

    /// <summary>街区级风格：全经典 / 全现代 / 按比例混合。</summary>
    public enum BuildingStyleMode
    {
        Classic = 0,
        Modern = 1,
        Mixed = 2,
    }

    /// <summary>屋顶形式。Auto 按类型预设与随机种子决定。</summary>
    public enum BuildingRoofType
    {
        Auto = 0,
        Flat = 1,
        Pitched = 2,
    }

    /// <summary>墙面贴图风格。贴图本身带基色，类型只做轻微色偏。</summary>
    public enum BuildingWallStyle
    {
        Concrete = 0,
        Brick = 1,
        Plaster = 2,
        Tile = 3,
    }

    /// <summary>招牌底板样式。</summary>
    public enum BuildingSignStyle
    {
        Dark = 0,
        Red = 1,
        White = 2,
        /// <summary>现代：纯黑细框 + 白字 + 更强发光。</summary>
        Modern = 3,
    }

    /// <summary>
    /// 一类建筑的默认参数。组件上勾选「覆盖预设」后可以逐项改，
    /// 不勾时全部取自这里，所以换类型 = 换一整套立面语言。
    /// </summary>
    [System.Serializable]
    public struct BuildingPreset
    {
        public BuildingKind kind;
        public string displayName;

        [Header("层数")]
        public int minFloors;
        public int maxFloors;
        public float firstFloorHeight;
        public float floorHeight;

        [Header("平面尺寸")]
        public float minWidth;
        public float maxWidth;
        public float minDepth;
        public float maxDepth;

        [Header("立面")]
        public BuildingWallStyle wallStyle;
        public Color wallTint;
        public Color trimTint;
        public BuildingRoofType roofType;
        [Range(0f, 1f)] public float pitchedRoofChance;

        [Header("风格")]
        public BuildingStyle defaultStyle;
        public int modernMinFloors;
        public int modernMaxFloors;

        [Header("附属")]
        public bool awning;
        public bool rollerDoor;
        public bool columns;
        public bool fireEscape;
        public bool outdoorStairs;
        public bool balconies;
        public bool standingSign;

        [Header("默认观感")]
        [Range(0f, 1f)] public float defaultDamage;
        [Range(0f, 1f)] public float defaultLitRatio;

        [Header("街区权重")]
        [Min(0f)] public float streetWeight;
    }

    /// <summary>五类建筑的默认预设。所有数值都可以在组件上覆盖。</summary>
    public static class BuildingPresets
    {
        public static BuildingPreset Get(BuildingKind kind)
        {
            switch (kind)
            {
                case BuildingKind.Bank:
                    return new BuildingPreset
                    {
                        kind = BuildingKind.Bank,
                        displayName = "银行",
                        minFloors = 2,
                        maxFloors = 4,
                        firstFloorHeight = 4.8f,
                        floorHeight = 4.2f,
                        minWidth = 14f,
                        maxWidth = 18f,
                        minDepth = 12f,
                        maxDepth = 16f,
                        wallStyle = BuildingWallStyle.Concrete,
                        wallTint = new Color(0.94f, 0.96f, 1f, 1f),
                        trimTint = new Color(0.66f, 0.69f, 0.74f, 1f),
                        roofType = BuildingRoofType.Flat,
                        pitchedRoofChance = 0f,
                        defaultStyle = BuildingStyle.Classic,
                        modernMinFloors = 4,
                        modernMaxFloors = 8,
                        awning = false,
                        rollerDoor = false,
                        columns = true,
                        fireEscape = false,
                        outdoorStairs = false,
                        balconies = false,
                        standingSign = true,
                        defaultDamage = 0.2f,
                        defaultLitRatio = 0.35f,
                        streetWeight = 0.12f,
                    };

                case BuildingKind.Clinic:
                    return new BuildingPreset
                    {
                        kind = BuildingKind.Clinic,
                        displayName = "诊所",
                        minFloors = 2,
                        maxFloors = 3,
                        firstFloorHeight = 4.2f,
                        floorHeight = 3.6f,
                        minWidth = 10f,
                        maxWidth = 14f,
                        minDepth = 9f,
                        maxDepth = 13f,
                        wallStyle = BuildingWallStyle.Tile,
                        wallTint = new Color(0.96f, 1f, 0.98f, 1f),
                        trimTint = new Color(0.34f, 0.64f, 0.6f, 1f),
                        roofType = BuildingRoofType.Auto,
                        pitchedRoofChance = 0.3f,
                        defaultStyle = BuildingStyle.Classic,
                        modernMinFloors = 3,
                        modernMaxFloors = 5,
                        awning = true,
                        rollerDoor = false,
                        columns = false,
                        fireEscape = false,
                        outdoorStairs = false,
                        balconies = false,
                        standingSign = false,
                        defaultDamage = 0.2f,
                        defaultLitRatio = 0.55f,
                        streetWeight = 0.18f,
                    };

                case BuildingKind.Apartment:
                    return new BuildingPreset
                    {
                        kind = BuildingKind.Apartment,
                        displayName = "居民楼",
                        minFloors = 3,
                        maxFloors = 8,
                        firstFloorHeight = 3.9f,
                        floorHeight = 3.4f,
                        minWidth = 8f,
                        maxWidth = 13f,
                        minDepth = 9f,
                        maxDepth = 14f,
                        wallStyle = BuildingWallStyle.Brick,
                        wallTint = new Color(1f, 0.98f, 0.95f, 1f),
                        trimTint = new Color(0.72f, 0.74f, 0.76f, 1f),
                        roofType = BuildingRoofType.Auto,
                        pitchedRoofChance = 0.6f,
                        defaultStyle = BuildingStyle.Classic,
                        modernMinFloors = 5,
                        modernMaxFloors = 10,
                        awning = false,
                        rollerDoor = false,
                        columns = false,
                        fireEscape = true,
                        outdoorStairs = true,
                        balconies = true,
                        standingSign = false,
                        defaultDamage = 0.25f,
                        defaultLitRatio = 0.45f,
                        streetWeight = 0.25f,
                    };

                case BuildingKind.Office:
                    return new BuildingPreset
                    {
                        kind = BuildingKind.Office,
                        displayName = "办公楼",
                        minFloors = 12,
                        maxFloors = 16,
                        firstFloorHeight = 5f,
                        floorHeight = 4f,
                        minWidth = 14f,
                        maxWidth = 22f,
                        minDepth = 12f,
                        maxDepth = 18f,
                        wallStyle = BuildingWallStyle.Plaster,
                        wallTint = new Color(0.98f, 0.98f, 0.98f, 1f),
                        trimTint = new Color(0.78f, 0.8f, 0.82f, 1f),
                        roofType = BuildingRoofType.Flat,
                        pitchedRoofChance = 0f,
                        defaultStyle = BuildingStyle.Modern,
                        modernMinFloors = 12,
                        modernMaxFloors = 16,
                        awning = false,
                        rollerDoor = false,
                        columns = false,
                        fireEscape = false,
                        outdoorStairs = false,
                        balconies = false,
                        standingSign = false,
                        defaultDamage = 0.05f,
                        defaultLitRatio = 0.6f,
                        streetWeight = 0.1f,
                    };

                default:
                    return new BuildingPreset
                    {
                        kind = BuildingKind.Shop,
                        displayName = "商店",
                        minFloors = 1,
                        maxFloors = 2,
                        firstFloorHeight = 4.2f,
                        floorHeight = 3.6f,
                        minWidth = 9f,
                        maxWidth = 14f,
                        minDepth = 8f,
                        maxDepth = 12f,
                        wallStyle = BuildingWallStyle.Brick,
                        wallTint = new Color(1f, 0.97f, 0.93f, 1f),
                        trimTint = new Color(0.76f, 0.78f, 0.8f, 1f),
                        roofType = BuildingRoofType.Flat,
                        pitchedRoofChance = 0f,
                        defaultStyle = BuildingStyle.Classic,
                        modernMinFloors = 2,
                        modernMaxFloors = 3,
                        awning = true,
                        rollerDoor = true,
                        columns = false,
                        fireEscape = false,
                        outdoorStairs = false,
                        balconies = false,
                        standingSign = true,
                        defaultDamage = 0.3f,
                        defaultLitRatio = 0.5f,
                        streetWeight = 0.45f,
                    };
            }
        }

        public static readonly BuildingKind[] All =
        {
            BuildingKind.Shop,
            BuildingKind.Bank,
            BuildingKind.Clinic,
            BuildingKind.Apartment,
            BuildingKind.Office,
        };

        public static string DisplayName(BuildingKind kind) => Get(kind).displayName;

        public static BuildingStyle DefaultStyle(BuildingKind kind) => Get(kind).defaultStyle;
    }

    /// <summary>生成物与资产的固定路径，运行时组件与编辑器工具共用。</summary>
    public static class BuildingAssetPaths
    {
        public const string MaterialFolder = "Assets/Art/Buildings";
        public const string SignFolder = "Assets/Art/Buildings/Signs";
        public const string PrefabFolder = "Assets/Prefabs/Buildings";
        public const string MeshFolder = "Assets/Prefabs/Buildings/Meshes";
        public const string DataFolder = "Assets/Data/Buildings";

        public const string WallConcrete = "Building_Wall_Concrete";
        public const string WallBrick = "Building_Wall_Brick";
        public const string WallPlaster = "Building_Wall_Plaster";
        public const string WallTile = "Building_Wall_Tile";
        public const string WallWhite = "Building_Wall_White";

        public const string Roof = "Building_Roof";
        public const string Metal = "Building_Metal";
        public const string MetalLight = "Building_Metal_Light";
        public const string Openings = "Building_Openings";
        public const string FacadeGlass = "Building_Facade_Glass";
        public const string Greenery = "Building_Greenery";
        public const string Graffiti = "Building_Graffiti";

        public const string SignPanelDark = "Building_SignPanel_Dark";
        public const string SignPanelRed = "Building_SignPanel_Red";
        public const string SignPanelWhite = "Building_SignPanel_White";
        public const string SignPanelModern = "Building_SignPanel_Modern";

        public const string ShaderOpaque = "TopDown/BuildingSurface";
        public const string ShaderFade = "TopDown/BuildingSurfaceFade";

        public static string WallMaterialName(BuildingWallStyle style)
        {
            switch (style)
            {
                case BuildingWallStyle.Concrete: return WallConcrete;
                case BuildingWallStyle.Plaster: return WallPlaster;
                case BuildingWallStyle.Tile: return WallTile;
                default: return WallBrick;
            }
        }

        public static string SignPanelName(BuildingSignStyle style)
        {
            switch (style)
            {
                case BuildingSignStyle.Red: return SignPanelRed;
                case BuildingSignStyle.White: return SignPanelWhite;
                case BuildingSignStyle.Modern: return SignPanelModern;
                default: return SignPanelDark;
            }
        }
    }

    /// <summary>网格用到的材质槽。新增槽一律追加在末尾，保证旧预制体的前 5 个槽位索引不变。</summary>
    public enum BuildingMaterialSlot
    {
        Wall = 0,
        Trim = 1,
        Roof = 2,
        Openings = 3,
        Graffiti = 4,
        Glass = 5,
        Greenery = 6,
    }
}
