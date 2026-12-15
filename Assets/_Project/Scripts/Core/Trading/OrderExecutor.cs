using System;

namespace StockSim.Core
{
    // Each row is the all-in execution price for an order up to its cumulative
    // quantity. Reading a quote never consumes a tick or changes the market RNG.
    internal readonly struct ExecutionLadder
    {
        readonly Book _book;
        readonly Side _side;
        readonly int _lot, _gapOdds;
        readonly long _typicalLots;
        readonly ulong _seed;

        public ExecutionLadder(Book book, Side side, GameClock time)
        {
            _book = book;
            _side = side;
            _lot = Math.Max(1, book.Rules.LotSize);
            _seed = book.Seed ^ ((ulong)time.TradingDayIndex << 32) ^ (uint)time.MinuteOfDay ^
                    (side == Side.Sell ? 0x8F3D9A72C1B54E67UL : 0xBB67AE8584CAA73BUL);

            // Integer arithmetic keeps the same shape on every command-log replay.
            int size = 58;
            for (long x = book.FloatShares; x >= 50000 && size < 178; x /= 2) size += 12;
            var bars = book.Engine.Today;
            int n = Math.Min(8, bars.Count);
            long volume = 0;
            for (int i = 1; i <= n; i++)
                volume += Math.Min(int.MaxValue, Math.Max(0, bars[bars.Count - i].Volume));
            long typical = Math.Max(1, book.Engine.Prices.BaseVolume);
            int turnover = n == 0 ? 100 : 54 + (int)Math.Min(116, volume * 46 / n / typical);
            int volatility = book.Drivers.Volatility;
            int pressure = side == Side.Buy ? book.Drivers.Pressure : -book.Drivers.Pressure;
            int liquidity = Math.Max(30, 115 - volatility * 2 / 3 - pressure / 3);
            long scaled = book.Rules.SlippageLotsPerExtraTick * (long)size * turnover * liquidity;
            _typicalLots = Math.Max(1, Math.Min(int.MaxValue / (long)_lot, (scaled + 500000) / 1000000));
            _gapOdds = Math.Max(0, Math.Min(80, 12 + volatility / 3 + pressure / 5 + (200 - size - turnover) / 4));
        }

        public DepthBand? Band(int level) => Locate(level, 0);
        public Money Price(int quantity) => Locate(0, Math.Max(1, quantity)).Value.Price;

        DepthBand? Locate(int level, int quantity)
        {
            var p = _book.Engine.Prices;
            long tick = Math.Max(1, _book.Rules.TickUnits);
            int sign = _side == Side.Buy ? 1 : -1;
            Money edge = sign == 1 ? p.LimitUpPrice : p.LimitDownPrice;
            long maxTicks = Math.Max(0, sign * (edge.Units - p.Last.Units) / tick);
            long ticks = 0, total = 0;
            int lastLot = int.MaxValue / _lot * _lot;
            var noise = new PcgRandom(_seed);
            for (int i = 1; i <= 5; i++)
            {
                int shape = noise.Range(48, 125) + 9 * i;
                long shares = Math.Max(1, (_typicalLots * shape + 50) / 100) * _lot;
                total = Math.Min(lastLot, total + shares);
                ticks += noise.Range(0, 100) < _gapOdds ? 2 : 1;
                // Beyond the displayed ladder, extend at the fifth row's depth.
                if (i == 5 && quantity > total)
                    ticks += (quantity - total + shares - 1) / shares;
                bool capped = ticks >= maxTicks || total == lastLot;
                if (i == level || (level == 0 && (quantity <= total || i == 5 || capped)))
                {
                    Money price = Money.FromUnits(p.Last.Units + sign * Math.Min(ticks, maxTicks) * tick);
                    return new DepthBand(price, (int)total, capped);
                }
                if (capped) break;
            }
            return null;
        }
    }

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
