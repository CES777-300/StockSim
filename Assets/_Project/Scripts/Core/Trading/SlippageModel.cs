using System;

namespace StockSim.Core
{
    public static class SlippageModel
    {
        public static int TickCount(int quantity, ExchangeRules rules)
        {
            int lots = Math.Max(1, quantity / Math.Max(1, rules.LotSize));
            int extra = 0;
            if (rules.SlippageLotsPerExtraTick > 0)
                extra = (lots - 1) / rules.SlippageLotsPerExtraTick;
            return 1 + extra;
        }

        public static Money Apply(Money price, Side side, int quantity, ExchangeRules rules, Money limitUp, Money limitDown)
        {
            long delta = rules.TickUnits * TickCount(quantity, rules);
            long raw = side == Side.Buy ? price.Units + delta : price.Units - delta;
            if (raw > limitUp.Units)
                raw = limitUp.Units;
            if (raw < limitDown.Units)
                raw = limitDown.Units;
            raw = Money.Snap(raw, rules.TickUnits);
            return Money.FromUnits(raw);
        }
    }
}
