using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed class FillOutcome
    {
        public Fill Fill;
        public Money HoldToClosePnl;
        public string Text;
    }

    public sealed class DayReview
    {
        public Candle Day;
        public readonly List<FillOutcome> Outcomes = new List<FillOutcome>();
        public Money TotalHoldToClosePnl;
        public Money OpeningEquity, ClosingEquity, CarryChange, FillFees, ExternalIncome, AutomaticComparison, OtherChange;
        public Money NetChange => ClosingEquity - OpeningEquity;
        public Money MarketChange => CarryChange + TotalHoldToClosePnl + AutomaticComparison;
        public readonly List<string> Attribution = new List<string>();

        public static Money HoldToClose(Fill fill, Money close)
        {
            long gross = (close.Units - fill.Price.Units) * fill.Quantity;
            if (fill.Side == Side.Sell)
                gross = -gross;
            return Money.FromUnits(gross - fill.Fee.Units);
        }

        public static DayReview FromFills(Candle day, IReadOnlyList<Fill> fills, System.Func<string, Money> closeOf = null)
        {
            var review = new DayReview();
            review.Day = day;
            long total = 0;
            for (int i = 0; i < fills.Count; i++)
            {
                Fill fill = fills[i];
                Money pnl = HoldToClose(fill, closeOf == null ? day.Close : closeOf(fill.Ticker));
                total += pnl.Units;
                string verb = fill.Side == Side.Buy ? "买入" : "卖出";
                string compare = fill.Side == Side.Buy ? "若拿到收盘" : "相对拿到收盘";
                review.Outcomes.Add(new FillOutcome
                {
                    Fill = fill,
                    HoldToClosePnl = pnl,
                    Text = fill.Ticker + "  " + verb + " " + fill.Quantity + " 股 @ " + fill.Price.ToYuanString()
                        + "  " + compare + "  " + pnl.ToSignedYuanString()
                        + (fill.ClosedPnl.HasValue ? "    本笔平仓净利  " + fill.ClosedPnl.Value.ToSignedYuanString() : "")
                });
            }
            review.TotalHoldToClosePnl = Money.FromUnits(total);
            return review;
        }
    }
}
