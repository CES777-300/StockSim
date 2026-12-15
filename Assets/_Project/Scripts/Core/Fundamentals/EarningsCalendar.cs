using System;

namespace StockSim.Core
{
    /// <summary>
    /// 季末公布影子财报，并按实际利润相对一致预期的偏差改股价。
    /// </summary>
    public static class EarningsCalendar
    {
        public const int MaxSurpriseBps = 2000;

        public static bool IsQuarterEnd(CivilDate date)
        {
            if (date.Month != 3 && date.Month != 6 && date.Month != 9 && date.Month != 12)
                return false;
            return TradingSession.NextWeekday(date).Month != date.Month;
        }

        public static int SurpriseBps(Money actual, Money consensus)
        {
            long denom = Math.Abs(consensus.Units);
            if (denom < 1)
                denom = 1;
            long bps = Money.DivRound((actual.Units - consensus.Units) * 10000L, denom);
            if (bps > MaxSurpriseBps)
                return MaxSurpriseBps;
            if (bps < -MaxSurpriseBps)
                return -MaxSurpriseBps;
            return (int)bps;
        }

        public static string Headline(string name, ShadowReport report, int surpriseBps)
        {
            string vs = "符合一致预期";
            if (surpriseBps > 50)
                vs = "高于一致预期";
            else if (surpriseBps < -50)
                vs = "低于一致预期";
            return name + "公布季报：营收 " + Big(report.Revenue) + "，净利润 " + Big(report.Profit)
                + "，净利率 " + Percent(report.MarginBps) + "，" + vs + "。";
        }

        /// <summary>金额写成"1.23 亿""4,560.00 万"这种读得懂的形式。</summary>
        public static string Big(Money money)
        {
            long yuan = money.Units / Money.UnitsPerYuan;
            long abs = Math.Abs(yuan);
            string sign = yuan < 0 ? "-" : "";
            if (abs >= 100000000L)
                return sign + (abs / 100000000L) + "." + ((abs % 100000000L) / 1000000L).ToString("00") + " 亿";
            if (abs >= 10000L)
                return sign + (abs / 10000L) + "." + ((abs % 10000L) / 100L).ToString("00") + " 万";
            return money.ToYuanString() + " 元";
        }

        static string Percent(int bps)
        {
            string sign = bps < 0 ? "-" : "";
            int abs = Math.Abs(bps);
            return sign + (abs / 100) + "." + (abs % 100).ToString("00") + "%";
        }

        /// <summary>情绪、估值、评级这类新闻只动股价，不改经营数据。</summary>
        public static bool IsOperating(string metric)
        {
            if (string.IsNullOrEmpty(metric))
                return true;
            return !(Has(metric, "情绪") || Has(metric, "估值") || Has(metric, "评级"));
        }

        public static OperatingIndicator IndicatorFor(string metric)
        {
            if (string.IsNullOrEmpty(metric))
                return OperatingIndicator.Volume;
            if (Has(metric, "产能") || Has(metric, "开工") || Has(metric, "负荷"))
                return OperatingIndicator.Capacity;
            if (Has(metric, "费用") || Has(metric, "租金"))
                return OperatingIndicator.Expense;
            if (Has(metric, "成本") || Has(metric, "不良") || Has(metric, "库存") || Has(metric, "燃油"))
                return OperatingIndicator.Cost;
            if (Has(metric, "价") || Has(metric, "息差") || Has(metric, "费率") || Has(metric, "价差"))
                return OperatingIndicator.UnitPrice;
            return OperatingIndicator.Volume;
        }

        /// <summary>
        /// 按流通市值与行业估值倍数初始化季度经营。旧版存档保留 20 倍。
        /// 销量固定 1000 份，产能留 20% 余量，成本和费用按 7:3 分。
        /// </summary>
        public static OperatingModel Plant(Money start, long floatShares, ulong seed, int multiple = 20)
        {
            long price = start.Units > 0 ? start.Units : Money.FromYuan(10).Units;
            long shares = floatShares > 0 ? floatShares : 1000000L;
            long quarterlyProfit = checked(price * shares) / (4L * Math.Max(1,multiple));
            long marginBps = 600L + (long)(seed % 1901UL);
            long revenue = quarterlyProfit * 10000L / marginBps;
            long spend = revenue - quarterlyProfit;
            const long volume = 1000L;
            Money unitPrice = Money.FromUnits(revenue / volume);
            Money cost = Money.FromUnits(spend * 7L / 10L);
            Money expense = Money.FromUnits(spend - spend * 7L / 10L);
            return new OperatingModel(volume, unitPrice, cost, expense, volume * 12L / 10L);
        }

        static bool Has(string text, string token)
        {
            return text.IndexOf(token, StringComparison.Ordinal) >= 0;
        }
    }
}
