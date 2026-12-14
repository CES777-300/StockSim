namespace StockSim.Core
{
    public static class OrderExecutor
    {
        public static Money MarketFillPrice(Money last, Side side, int quantity, ExchangeRules rules, Money limitUp, Money limitDown)
        {
            return SlippageModel.Apply(last, side, quantity, rules, limitUp, limitDown);
        }

        public static bool IsMarketable(Side side, Money limit, Money last)
        {
            if (side == Side.Buy)
                return limit.Units >= last.Units;
            return limit.Units <= last.Units;
        }

        public static bool LimitCrossed(Side side, Money close, Money limit)
        {
            if (side == Side.Buy)
                return close.Units <= limit.Units;
            return close.Units >= limit.Units;
        }
    }
}
