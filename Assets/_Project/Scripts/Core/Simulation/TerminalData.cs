using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    // Project one price band from the same lot thresholds used by market fills.
    // Shares is the upper quantity in the band, never a claim about an external order book.
    public readonly struct DepthBand
    {
        public readonly Money Price;
        public readonly int Shares;
        public readonly bool Capped;
        public DepthBand(Money price, int shares, bool capped)
        {
            Price = price;
            Shares = shares;
            Capped = capped;
        }
    }

    public sealed partial class GameSimulation
    {
        public bool HasPosition(string ticker) => Holds(ticker);

        public Position PositionSnapshot(string ticker)
        {
            var result = new Position();
            if (ticker == ActiveTicker) PosSnap.From(Account.Position).CopyTo(result);
            else if (_positions.TryGetValue(ticker, out PosSnap saved)) saved.CopyTo(result);
            return result;
        }

        public DepthBand? EstimateBand(Side side, int level)
        {
            if (level < 1 || level > 5) throw new ArgumentOutOfRangeException(nameof(level));
            int depth = Rules.SlippageLotsPerExtraTick;
            if (depth <= 0 && level > 1) return null;
            long batch = (long)Math.Max(1, depth) * Math.Max(1, Rules.LotSize);
            if (batch > int.MaxValue / level) return null;
            var p = Market.Prices;
            Money Price(int n) => OrderExecutor.MarketFillPrice(p.Last, side, (int)(batch * n),
                Rules, p.LimitUpPrice, p.LimitDownPrice);
            Money price = Price(level);
            if (level > 1 && price.Units == Price(level-1).Units) return null;
            bool capped = depth <= 0 || price.Units == (side == Side.Buy ? p.LimitUpPrice : p.LimitDownPrice).Units;
            return new DepthBand(price, (int)batch * level, capped);
        }
    }

    public static class ChartIntervals
    {
        // A price bar cannot span a break, even if it falls inside a calendar interval.
        public static int Start(int minute, int interval, ExchangeRules rules)
        {
            if (interval <= 1) return minute;
            foreach (var session in rules.Sessions)
                if (minute >= session.OpenMinute && minute < session.CloseMinute)
                    return minute - (minute - session.OpenMinute) % interval;
            return minute;
        }

        public static List<Candle> Fold(IReadOnlyList<Candle> minutes, int interval, ExchangeRules rules)
        {
            var result = new List<Candle>();
            foreach (var item in minutes)
            {
                int start = Start(item.MinuteOfDay, interval, rules);
                int last = result.Count - 1;
                if (last < 0 || result[last].TradingDayIndex != item.TradingDayIndex || result[last].MinuteOfDay != start)
                {
                    var first = item;
                    first.MinuteOfDay = start;
                    result.Add(first);
                    continue;
                }
                var bar = result[last];
                if (bar.High.Units < item.High.Units) bar.High = item.High;
                if (bar.Low.Units > item.Low.Units) bar.Low = item.Low;
                bar.Close = item.Close;
                bar.Volume += item.Volume;
                result[last] = bar;
            }
            return result;
        }
    }
}
