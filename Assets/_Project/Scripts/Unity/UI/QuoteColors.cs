using UnityEngine;

namespace StockSim.Unity
{
    // [任务 02] [任务 06] 机构暗色盘口涨跌色板（保持 Flat 为严格 R==G==B 中性灰以兼容色板校验测试）
    public static class QuoteColors
    {
        public static bool RedUp = true;

        static readonly Color Red = new Color32(255, 77, 90, 255);
        static readonly Color Green = new Color32(16, 185, 129, 255);
        public static readonly Color Flat = new Color32(156, 156, 156, 255);

        public static Color Up => RedUp ? Red : Green;
        public static Color Down => RedUp ? Green : Red;

        public static Color ForChange(long diffUnits)
        {
            if (diffUnits > 0)
                return Up;
            if (diffUnits < 0)
                return Down;
            return Flat;
        }
    }
}
