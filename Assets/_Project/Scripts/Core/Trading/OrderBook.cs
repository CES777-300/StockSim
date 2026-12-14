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
