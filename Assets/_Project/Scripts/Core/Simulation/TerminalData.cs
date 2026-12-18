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

        public Money QuoteFill(Side side, int quantity)
        {
            Book book = ActiveBook();
            if (book.Drivers != null && Rules.SlippageLotsPerExtraTick > 0)
                return new ExecutionLadder(book, side, Clock).Price(quantity);
            var p = Market.Prices;
            return OrderExecutor.MarketFillPrice(p.Last, side, quantity, Rules, p.LimitUpPrice, p.LimitDownPrice);
        }

        // Older saves crossed limits against last, even when market orders slipped.
        internal Money LimitMatchPrice(Side side, int quantity, Money last) =>
            ActiveBook().Drivers == null ? last : QuoteFill(side, quantity);

        public Money QuoteLimit(Side side, int quantity, Money limit)
        {
            Money price = LimitMatchPrice(side, quantity, Market.Prices.Last);
            return OrderExecutor.IsMarketable(side, limit, price) ? price : limit;
        }

        public DepthBand? EstimateBand(Side side, int level)
        {
            if (level < 1 || level > 5) throw new ArgumentOutOfRangeException(nameof(level));
            int depth = Rules.SlippageLotsPerExtraTick;
            Book book = ActiveBook();
            if (book.Drivers != null && depth > 0) return new ExecutionLadder(book, side, Clock).Band(level);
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

        /// <summary>统计当前品种在指定价位和方向上玩家自己挂出的未成交限价单总量。</summary>
        public int PlayerRestingShares(Side side, Money price)
        {
            int total = 0;
            for (int i = 0; i < _orders.OpenOrders.Count; i++)
            {
                Order o = _orders.OpenOrders[i];
                if (o.Status != OrderStatus.Open || o.Type != OrderType.Limit)
                    continue;
                string ticker = string.IsNullOrEmpty(o.Ticker) ? ActiveTicker : o.Ticker;
                if (ticker == ActiveTicker && o.Side == side && o.LimitPrice.Units == price.Units)
                    total += o.Quantity;
            }
            return total;
        }

        /// <summary>刷新并获取当前品种的真实持久化十档撮合盘口（含涨跌停封单墙与玩家未成交限价单）。</summary>
        public OrderBook EnsureLiveOrderBook(Book book = null)
        {
            book = book ?? ActiveBook();
            if (book == null)
                return new OrderBook();
            int clockKey = _day * 1500 + _minute;
            if (book.BookClockKey == clockKey && (book.LiveBook.Bids.Count > 0 || book.LiveBook.Asks.Count > 0))
                return book.LiveBook;

            book.BookClockKey = clockKey;
            book.LiveBook.Clear();
            book.LimitUpSealShares = 0;
            book.LimitDownSealShares = 0;

            var p = book.Engine.Prices;
            bool hasLimit = p.EffectiveLimitBps > 0 && p.LimitUpPrice.Units > 0;
            bool atUp = hasLimit && p.Last.Units >= p.LimitUpPrice.Units;
            bool atDown = hasLimit && p.Last.Units <= p.LimitDownPrice.Units;
            int lot = Math.Max(1, book.Rules.LotSize);

            if (atUp)
            {
                // 涨停封板：买一挂出巨额封单，卖盘枯竭（仅零星散单或无挂单）
                long baseSeal = Math.Max(lot * 50L, book.FloatShares / 40L);
                int seal = (int)Math.Min(int.MaxValue / 2, baseSeal / lot * lot);
                book.LimitUpSealShares = seal;
                book.LiveBook.SeedLevel(Side.Buy, p.LimitUpPrice, seal);
                long tick = Math.Max(1, book.Rules.TickUnits);
                for (int i = 1; i <= 4; i++)
                {
                    long pr = p.LimitUpPrice.Units - tick * i;
                    if (pr >= p.LimitDownPrice.Units)
                        book.LiveBook.SeedLevel(Side.Buy, Money.FromUnits(pr), Math.Max(lot, seal / (i * 5)));
                }
            }
            else if (atDown)
            {
                // 核按钮跌停封死：卖一压出巨额跌停封单，买盘枯竭
                long baseSeal = Math.Max(lot * 50L, book.FloatShares / 40L);
                int seal = (int)Math.Min(int.MaxValue / 2, baseSeal / lot * lot);
                book.LimitDownSealShares = seal;
                book.LiveBook.SeedLevel(Side.Sell, p.LimitDownPrice, seal);
                long tick = Math.Max(1, book.Rules.TickUnits);
                for (int i = 1; i <= 4; i++)
                {
                    long pr = p.LimitDownPrice.Units + tick * i;
                    if (pr <= p.LimitUpPrice.Units)
                        book.LiveBook.SeedLevel(Side.Sell, Money.FromUnits(pr), Math.Max(lot, seal / (i * 5)));
                }
            }
            else
            {
                // 深度有记忆：每分钟只回填约 1/4 的缺口，大单打出的坑要几分钟才长回来。
                // 回填按真实经过的分钟数结算，不看盘口被刷新几次。
                int nowMinute = Clock.TradingDayIndex * 1440 + Clock.MinuteOfDay;
                if (book.DepthRecoverStamp < 0)
                    book.DepthRecoverStamp = nowMinute;
                int elapsed = nowMinute - book.DepthRecoverStamp;
                if (elapsed > 0)
                {
                    book.AskDepthHealth = Math.Min(1f, book.AskDepthHealth + 0.25f * elapsed);
                    book.BidDepthHealth = Math.Min(1f, book.BidDepthHealth + 0.25f * elapsed);
                    book.DepthRecoverStamp = nowMinute;
                }
                book.SyntheticAskShares = 0;
                book.SyntheticBidShares = 0;
                int prevAsk = 0, prevBid = 0;
                for (int level = 1; level <= 5; level++)
                {
                    DepthBand? ask = EstimateBandFor(book, Side.Buy, level);
                    if (ask.HasValue)
                    {
                        int delta = Math.Max(lot, ask.Value.Shares - prevAsk);
                        prevAsk = ask.Value.Shares;
                        int scaled = Math.Max(lot, (int)(delta * book.AskDepthHealth));
                        book.SyntheticAskShares += scaled;
                        book.LiveBook.SeedLevel(Side.Sell, ask.Value.Price, scaled);
                    }
                    DepthBand? bid = EstimateBandFor(book, Side.Sell, level);
                    if (bid.HasValue)
                    {
                        int delta = Math.Max(lot, bid.Value.Shares - prevBid);
                        prevBid = bid.Value.Shares;
                        int scaled = Math.Max(lot, (int)(delta * book.BidDepthHealth));
                        book.SyntheticBidShares += scaled;
                        book.LiveBook.SeedLevel(Side.Buy, bid.Value.Price, scaled);
                    }
                }
            }

            // 将玩家该品种所有未成交限价单真实挂入撮合簿
            for (int i = 0; i < _orders.OpenOrders.Count; i++)
            {
                Order o = _orders.OpenOrders[i];
                if (o.Status != OrderStatus.Open || o.Type != OrderType.Limit)
                    continue;
                string ticker = string.IsNullOrEmpty(o.Ticker) ? ActiveTicker : o.Ticker;
                if (ticker == book.Ticker)
                    book.LiveBook.SeedLevel(o.Side, o.LimitPrice, o.Quantity);
            }
            return book.LiveBook;
        }

        /// <summary>市价单真实消耗盘口深度，并按吃掉合成流动性的比例扣减健康度（下几分钟只部分回填）。</summary>
        public IReadOnlyList<BookTrade> ConsumeBookLiquidity(Side side, int quantity, Book book = null)
        {
            book = book ?? ActiveBook();
            OrderBook live = EnsureLiveOrderBook(book);
            int synthetic = side == Side.Buy ? book.SyntheticAskShares : book.SyntheticBidShares;
            var trades = live.MatchMarket(side, quantity);
            if (trades.Count > 0 && synthetic > 0)
            {
                int filled = 0;
                for (int i = 0; i < trades.Count; i++)
                    filled += trades[i].Quantity;
                float hit = Math.Min(1f, filled / (float)synthetic);
                if (side == Side.Buy)
                {
                    book.AskDepthHealth = Math.Max(0f, book.AskDepthHealth * (1f - hit));
                    book.SyntheticAskShares = Math.Max(0, book.SyntheticAskShares - filled);
                }
                else
                {
                    book.BidDepthHealth = Math.Max(0f, book.BidDepthHealth * (1f - hit));
                    book.SyntheticBidShares = Math.Max(0, book.SyntheticBidShares - filled);
                }
            }
            return trades;
        }

        DepthBand? EstimateBandFor(Book book, Side side, int level)
        {
            int depth = book.Rules.SlippageLotsPerExtraTick;
            if (book.Drivers != null && depth > 0)
                return new ExecutionLadder(book, side, Clock).Band(level);
            if (depth <= 0 && level > 1) return null;
            long batch = (long)Math.Max(1, depth) * Math.Max(1, book.Rules.LotSize);
            if (batch > int.MaxValue / level) return null;
            var p = book.Engine.Prices;
            Money Price(int n) => OrderExecutor.MarketFillPrice(p.Last, side, (int)(batch * n),
                book.Rules, p.LimitUpPrice, p.LimitDownPrice);
            Money price = Price(level);
            if (level > 1 && price.Units == Price(level - 1).Units) return null;
            bool capped = depth <= 0 || price.Units == (side == Side.Buy ? p.LimitUpPrice : p.LimitDownPrice).Units;
            return new DepthBand(price, (int)batch * level, capped);
        }

        public OrderBook SnapshotOrderBook() => EnsureLiveOrderBook(ActiveBook());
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
