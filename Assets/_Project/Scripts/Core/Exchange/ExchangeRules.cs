namespace StockSim.Core
{
    public static class ExchangeIds
    {
        public const string Xiangjiang = "xiangjiang";

        public static string Canonical(string id)
        {
            if (id == "xiangiang")
                return Xiangjiang;
            return id ?? "";
        }
    }

    public struct SessionWindow
    {
        public int OpenMinute;
        public int CloseMinute;
    }

    public enum SessionPhase
    {
        Trading,
        Review
    }

    public sealed class ExchangeRules
    {
        public string Id;
        public string Name;
        public int LotSize;
        public int LimitBps;
        public long TickUnits;
        public int CommissionNumerator;
        public int CommissionDenominator;
        public Money MinCommission;
        public int StampNumerator;
        public int StampDenominator;
        public bool StampOnSellOnly;
        public int SlippageLotsPerExtraTick;
        public int TPlusDays = 1;
        public bool AllowShort;
        public int Leverage = 1;
        /// <summary>玩家可选杠杆上限（0 = 跟随 Leverage/卖空推导）。Leverage 是默认生效倍数，MaxLeverage 只是放开选择权。</summary>
        public int MaxLeverage;
        public bool CanRoll;
        public int CircuitBreakerBps;
        public SessionWindow[] Sessions;

        public int FirstOpenMinute => Sessions[0].OpenMinute;

        public int ReviewMinute => Sessions[Sessions.Length - 1].CloseMinute;

        public bool IsTradingMinute(int minute)
        {
            for (int i = 0; i < Sessions.Length; i++)
            {
                if (minute >= Sessions[i].OpenMinute && minute < Sessions[i].CloseMinute)
                    return true;
            }
            return false;
        }

        public bool TryNextTradingMinute(int current, out int next)
        {
            for (int i = 0; i < Sessions.Length; i++)
            {
                SessionWindow window = Sessions[i];
                if (current < window.OpenMinute || current >= window.CloseMinute)
                    continue;

                if (current + 1 < window.CloseMinute)
                {
                    next = current + 1;
                    return true;
                }

                if (i + 1 < Sessions.Length)
                {
                    next = Sessions[i + 1].OpenMinute;
                    return true;
                }

                next = ReviewMinute;
                return false;
            }

            next = ReviewMinute;
            return false;
        }

        public int SessionIndex(int minute)
        {
            int index = 0;
            for (int i = 0; i < Sessions.Length; i++)
            {
                SessionWindow window = Sessions[i];
                int length = window.CloseMinute - window.OpenMinute;
                if (minute >= window.OpenMinute && minute < window.CloseMinute)
                    return index + (minute - window.OpenMinute);
                if (minute < window.OpenMinute)
                    return -1;
                index += length;
            }
            return -1;
        }

        public int MinuteAtSessionIndex(int index)
        {
            if (index < 0)
                return FirstOpenMinute;
            int offset = index;
            for (int i = 0; i < Sessions.Length; i++)
            {
                SessionWindow window = Sessions[i];
                int length = window.CloseMinute - window.OpenMinute;
                if (offset < length)
                    return window.OpenMinute + offset;
                offset -= length;
            }
            return ReviewMinute - 1;
        }

        public Money LimitUp(Money previousClose)
        {
            return LimitUp(previousClose, LimitBps);
        }

        public Money LimitUp(Money previousClose, int limitBps)
        {
            int bps = limitBps <= 0 ? 10000 : limitBps;
            long raw = previousClose.Units * (10000L + bps) / 10000L;
            return Money.FromUnits(Money.Snap(raw, TickUnits));
        }

        public Money LimitDown(Money previousClose)
        {
            return LimitDown(previousClose, LimitBps);
        }

        public Money LimitDown(Money previousClose, int limitBps)
        {
            int bps = limitBps <= 0 ? 9000 : limitBps;
            if (bps > 9000)
                bps = 9000;
            long raw = previousClose.Units * (10000L - bps) / 10000L;
            if (raw < TickUnits)
                raw = TickUnits;
            return Money.FromUnits(Money.Snap(raw, TickUnits));
        }
    }
}
