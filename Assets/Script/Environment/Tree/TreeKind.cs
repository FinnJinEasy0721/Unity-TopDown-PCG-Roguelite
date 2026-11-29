using UnityEngine;

namespace TopDown.Environment
{
    /// <summary>可生成的树种。绘制工具会从中随机挑一种，每种有独立的默认高度与配色。</summary>
    public enum TreeKind
    {
        Broadleaf = 0,
        Conifer = 1,
        DeadTree = 2,
        Palm = 3,
        Bush = 4,
    }

    /// <summary>
    /// 各树种的默认尺寸与配色。全部按「常规行道树尺度」给出：
    /// 阔叶 6~9m、针叶 7~12m、枯树 4~7m、棕榈 6~9m、灌木 0.6~1.4m。
    /// </summary>
    public static class TreeDefaults
    {
        public const int KindCount = 5;

        public static TreeKind[] AllKinds =
        {
            TreeKind.Broadleaf,
            TreeKind.Conifer,
            TreeKind.DeadTree,
            TreeKind.Palm,
            TreeKind.Bush,
        };

        public static Vector2 HeightRange(TreeKind kind)
        {
            switch (kind)
            {
                case TreeKind.Conifer: return new Vector2(7f, 12f);
                case TreeKind.DeadTree: return new Vector2(4f, 7f);
                case TreeKind.Palm: return new Vector2(6f, 9f);
                case TreeKind.Bush: return new Vector2(0.6f, 1.4f);
                default: return new Vector2(6f, 9f);
            }
        }

        /// <summary>树干根部半径：按高度比例估算，树干粗细永远和树高匹配。</summary>
        public static float AutoTrunkRadius(TreeKind kind, float height)
        {
            switch (kind)
            {
                case TreeKind.Conifer: return height * 0.021f;
                case TreeKind.DeadTree: return height * 0.030f;
                case TreeKind.Palm: return height * 0.024f;
                case TreeKind.Bush: return height * 0.055f;
                default: return height * 0.026f;
            }
        }

        public static Color BarkColor(TreeKind kind)
        {
            switch (kind)
            {
                case TreeKind.Conifer: return new Color(0.255f, 0.207f, 0.168f, 1f);
                case TreeKind.DeadTree: return new Color(0.315f, 0.285f, 0.245f, 1f);
                case TreeKind.Palm: return new Color(0.415f, 0.385f, 0.315f, 1f);
                case TreeKind.Bush: return new Color(0.310f, 0.265f, 0.205f, 1f);
                default: return new Color(0.300f, 0.247f, 0.200f, 1f);
            }
        }

        public static Color LeafColor(TreeKind kind)
        {
            switch (kind)
            {
                case TreeKind.Conifer: return new Color(0.128f, 0.278f, 0.160f, 1f);
                case TreeKind.DeadTree: return new Color(0.350f, 0.320f, 0.280f, 1f);
                case TreeKind.Palm: return new Color(0.292f, 0.500f, 0.178f, 1f);
                case TreeKind.Bush: return new Color(0.258f, 0.398f, 0.170f, 1f);
                default: return new Color(0.238f, 0.420f, 0.160f, 1f);
            }
        }

        public static string DisplayName(TreeKind kind)
        {
            switch (kind)
            {
                case TreeKind.Conifer: return "针叶";
                case TreeKind.DeadTree: return "枯树";
                case TreeKind.Palm: return "棕榈";
                case TreeKind.Bush: return "灌木";
                default: return "阔叶";
            }
        }
    }
}
