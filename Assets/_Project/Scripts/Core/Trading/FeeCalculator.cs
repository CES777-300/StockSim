namespace StockSim.Core
{
    public static class FeeCalculator
    {
        public static Money Commission(Money notional, ExchangeRules rules)
        {
            long fen = Money.DivRound(
                notional.Units * rules.CommissionNumerator,
                (long)rules.CommissionDenominator * Money.UnitsPerFen);
            Money fee = Money.FromFen(fen);
            if (fee.Units < rules.MinCommission.Units)
                return rules.MinCommission;
            return fee;
        }

        public static Money Stamp(Money notional, Side side, ExchangeRules rules)
        {
            if (rules.StampOnSellOnly && side != Side.Sell)
                return Money.Zero;
            if (rules.StampNumerator == 0)
                return Money.Zero;

            long fen = Money.DivRound(
                notional.Units * rules.StampNumerator,
                (long)rules.StampDenominator * Money.UnitsPerFen);
            return Money.FromFen(fen);
        }

        public static Money Total(Money notional, Side side, ExchangeRules rules)
        {
            return Commission(notional, rules) + Stamp(notional, side, rules);
        }
    }
}
