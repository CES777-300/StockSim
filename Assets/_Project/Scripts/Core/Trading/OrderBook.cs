using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    public readonly struct BookLevel
    {
        public readonly Money Price;
        public readonly int Quantity;

        public BookLevel(Money price, int quantity)
        {
            Price = price;
            Quantity = quantity;
        }
    }

    public readonly struct BookTrade
    {
        public readonly Money Price;
        public readonly int Quantity;

        public BookTrade(Money price, int quantity)
        {
            Price = price;
            Quantity = quantity;
        }
    }

    /// <summary>
    /// 买卖十档。交叉时按对手挂单价成交，同价合并数量。
    /// </summary>
    public sealed class OrderBook
    {
        public const int Depth = 10;

        readonly List<BookLevel> _bids = new List<BookLevel>();
        readonly List<BookLevel> _asks = new List<BookLevel>();

        public IReadOnlyList<BookLevel> Bids => _bids;
        public IReadOnlyList<BookLevel> Asks => _asks;

        public void Clear()
        {
            _bids.Clear();
            _asks.Clear();
        }

        public void SeedLevel(Side side, Money price, int quantity)
        {
            if (quantity <= 0)
                return;
            Rest(side, price, quantity);
        }

        public bool Remove(Side side, Money price, int quantity)
        {
            if (quantity <= 0)
                return false;
            List<BookLevel> levels = side == Side.Buy ? _bids : _asks;
            for (int i = 0; i < levels.Count; i++)
            {
                if (levels[i].Price.Units != price.Units)
                    continue;
                int left = levels[i].Quantity - quantity;
                if (left <= 0)
                    levels.RemoveAt(i);
                else
                    levels[i] = new BookLevel(price, left);
                return true;
            }
            return false;
        }

        /// <summary>按市价扫单撮合：依次吃掉对手盘各档挂单，真实消耗盘口深度并返回逐档成交明细。</summary>
        public IReadOnlyList<BookTrade> MatchMarket(Side side, int quantity)
        {
            var trades = new List<BookTrade>();
            if (quantity <= 0)
                return trades;
            int remaining = quantity;
            List<BookLevel> opposite = side == Side.Buy ? _asks : _bids;
            while (remaining > 0 && opposite.Count > 0)
            {
                BookLevel resting = opposite[0];
                int filled = remaining < resting.Quantity ? remaining : resting.Quantity;
                trades.Add(new BookTrade(resting.Price, filled));
                remaining -= filled;
                int left = resting.Quantity - filled;
                if (left == 0)
                    opposite.RemoveAt(0);
                else
                    opposite[0] = new BookLevel(resting.Price, left);
            }
            return trades;
        }

        public static Money Vwap(IReadOnlyList<BookTrade> trades, Money fallback)
        {
            if (trades == null || trades.Count == 0)
                return fallback;
            long value = 0;
            long qty = 0;
            for (int i = 0; i < trades.Count; i++)
            {
                value += trades[i].Price.Units * trades[i].Quantity;
                qty += trades[i].Quantity;
            }
            return qty <= 0 ? fallback : Money.FromUnits(value / qty);
        }

        public IReadOnlyList<BookTrade> Submit(Side side, Money price, int quantity)
        {
            if (side != Side.Buy && side != Side.Sell)
                throw new ArgumentOutOfRangeException(nameof(side));

            var trades = new List<BookTrade>();
            if (quantity <= 0)
                return trades;

            int remaining = quantity;
            List<BookLevel> opposite = side == Side.Buy ? _asks : _bids;
            while (remaining > 0 && opposite.Count > 0 && Crosses(side, price, opposite[0].Price))
            {
                BookLevel resting = opposite[0];
                int filled = remaining < resting.Quantity ? remaining : resting.Quantity;
                trades.Add(new BookTrade(resting.Price, filled));
                remaining -= filled;
                int left = resting.Quantity - filled;
                if (left == 0)
                    opposite.RemoveAt(0);
                else
                    opposite[0] = new BookLevel(resting.Price, left);
            }

            if (remaining > 0)
                Rest(side, price, remaining);

            return trades;
        }

        static bool Crosses(Side incoming, Money incomingPrice, Money restingPrice)
        {
            if (incoming == Side.Buy)
                return incomingPrice >= restingPrice;
            return restingPrice >= incomingPrice;
        }

        void Rest(Side side, Money price, int quantity)
        {
            List<BookLevel> levels = side == Side.Buy ? _bids : _asks;
            int index = 0;
            while (index < levels.Count)
            {
                int compared = price.CompareTo(levels[index].Price);
                if (compared == 0)
                {
                    BookLevel level = levels[index];
                    levels[index] = new BookLevel(price, checked(level.Quantity + quantity));
                    return;
                }

                bool better = side == Side.Buy ? compared > 0 : compared < 0;
                if (better)
                    break;
                index++;
            }

            levels.Insert(index, new BookLevel(price, quantity));
            if (levels.Count > Depth)
                levels.RemoveAt(levels.Count - 1);
        }
    }
}
