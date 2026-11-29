using TMPro;
using UnityEngine;

namespace TopDown.Environment
{
    /// <summary>
    /// 招牌名字表：每类建筑一组中文名，生成时按种子取一个。
    /// 单栋组件可以直接覆盖 signText，所以这张表只负责「不用手填时的默认名字」。
    /// </summary>
    [CreateAssetMenu(menuName = "TopDown/Building Sign Table", fileName = "BuildingSignTable")]
    public sealed class BuildingSignTable : ScriptableObject
    {
        [Header("商店")]
        public string[] shopNames =
        {
            "星辉便利店", "永丰超市", "老陈五金", "平安药房", "福兴杂货", "金鹏电器",
            "旺角茶餐厅", "时代文具", "新光洗衣", "百惠日杂", "宏发建材", "佳味面包房",
        };

        [Header("银行")]
        public string[] bankNames =
        {
            "城建银行", "兴业储蓄所", "中正银行", "民生信用社", "华信银行", "城东支行",
        };

        [Header("诊所")]
        public string[] clinicNames =
        {
            "仁和诊所", "康宁医疗", "百姓门诊", "安宁齿科", "济民诊所", "新民卫生站",
        };

        [Header("居民楼")]
        public string[] apartmentNames =
        {
            "望江公寓", "幸福里", "纺织新村", "梧桐苑", "红旗宿舍", "滨河家园", "东风里",
        };

        [Header("办公楼")]
        public string[] officeNames =
        {
            "城建集团", "华信大厦", "时代中心", "金融港", "江湾国际", "启元科技",
        };

        [Header("招牌字体与配色")]
        public TMP_FontAsset signFont;
        public Color textColor = new Color(0.96f, 0.95f, 0.92f, 1f);

        /// <summary>按类型与种子取一个名字；表为空时退回类型名。</summary>
        public string Pick(BuildingKind kind, int seed)
        {
            string[] pool = GetPool(kind);
            if (pool == null || pool.Length == 0) return BuildingPresets.DisplayName(kind);

            int index = Mathf.Abs(seed) % pool.Length;
            return string.IsNullOrWhiteSpace(pool[index]) ? BuildingPresets.DisplayName(kind) : pool[index];
        }

        public string[] GetPool(BuildingKind kind)
        {
            switch (kind)
            {
                case BuildingKind.Bank: return bankNames;
                case BuildingKind.Clinic: return clinicNames;
                case BuildingKind.Apartment: return apartmentNames;
                case BuildingKind.Office: return officeNames;
                default: return shopNames;
            }
        }
    }
}
