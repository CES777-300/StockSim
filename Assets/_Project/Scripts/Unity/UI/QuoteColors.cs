using UnityEngine;

namespace StockSim.Unity
{
    public static class QuoteColors
    {
        public static bool RedUp = true;

        static readonly Color Bright = Color.white;
        static readonly Color Dim = new Color32(167,167,167,255);
        public static readonly Color Flat = new Color32(205,205,205,255);

        public static Color Up => RedUp ? Bright : Dim;
        public static Color Down => RedUp ? Dim : Bright;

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
