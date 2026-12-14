using UnityEngine;

namespace StockSim.Unity
{
    /// <summary>
    /// 涨跌颜色只改这里。RedUp 为 true 时红涨绿跌，为 false 时绿涨红跌。
    /// </summary>
    public static class QuoteColors
    {
        public static bool RedUp = true;

        static readonly Color Red = new Color(1f, 0.435f, 0.485f, 1f);
        static readonly Color Green = new Color(0.16f, 0.835f, 0.654f, 1f);
        public static readonly Color Flat = new Color(0.82f, 0.84f, 0.86f, 1f);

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
