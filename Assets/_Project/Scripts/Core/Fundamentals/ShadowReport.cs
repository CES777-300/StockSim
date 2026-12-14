using System;

namespace StockSim.Core
{
    /// <summary>
    /// 影子财报。冻结某一刻的营收、利润和利润率，之后经营指标再变也不改这份快照。
    /// </summary>
    public sealed class ShadowReport
    {
        public readonly Money Revenue;
        public readonly Money Profit;

        /// <summary>利润率，单位是基点。营收为 0 时是 0。10000 基点等于 100%。</summary>
        public readonly int MarginBps;

        public ShadowReport(Money revenue, Money profit)
        {
            Revenue = revenue;
            Profit = profit;
            MarginBps = ComputeMarginBps(revenue, profit);
        }

        public static ShadowReport Freeze(OperatingModel model)
        {
            if (model == null)
                throw new ArgumentNullException(nameof(model));
            return new ShadowReport(model.Revenue, model.Profit);
        }

        public override string ToString()
        {
            return "营收 " + Revenue.ToYuanString() + " 利润 " + Profit.ToYuanString() + " 利润率 " + MarginBps + "bps";
        }

        static int ComputeMarginBps(Money revenue, Money profit)
        {
            if (revenue.Units == 0)
                return 0;

            long bps = Money.DivRound(checked(profit.Units * 10000L), revenue.Units);
            if (bps > int.MaxValue)
                return int.MaxValue;
            if (bps < int.MinValue)
                return int.MinValue;
            return (int)bps;
        }
    }
}
