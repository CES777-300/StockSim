using UnityEngine;

namespace StockSim.Unity
{
    public static class QuoteColors
    {
        public static bool RedUp = true;

        static readonly Color Red = new Color32(255, 86, 98, 255);
        static readonly Color Green = new Color32(34, 211, 133, 255);
        public static readonly Color Flat = new Color32(186, 186, 186, 255);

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
