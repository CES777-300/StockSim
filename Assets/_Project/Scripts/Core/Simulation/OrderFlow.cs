using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed class OrderFlow
    {
        readonly List<Order> _openOrders = new List<Order>();
        readonly List<Fill> _todayFills = new List<Fill>();
        int _nextOrderId = 1;
        int _nextFillId = 1;

        public IReadOnlyList<Order> OpenOrders => _openOrders;
        public IReadOnlyList<Fill> TodayFills => _todayFills;
        public int OpenCount => _openOrders.Count;

        public void ClearFills()
        {
            _todayFills.Clear();
        }

        public CommandResult Place(GameSimulation sim, Side side, OrderType type, int quantity, long limitPriceUnits)
        {
            if (sim.Phase != SessionPhase.Trading)
                return CommandResult.Fail("当前不在交易时段");
            if (sim.Imprisoned)
                return CommandResult.Fail("已经入狱，不能交易");
            if (sim.Career != null && sim.Career.IsExchangeBanned(sim.Rules.Id))
                return CommandResult.Fail("东方交易所仍在禁入期内，请转战其他市场");
            if (sim.IsHalted)
                return CommandResult.Fail("熔断，这个市场今天暂停交易");
            string blocked;
            if (!sim.Banking.CanTrade(sim.BankBook, sim.Rules.Id, out blocked))
                return CommandResult.Fail(blocked);
            if (quantity <= 0 || quantity % sim.Rules.LotSize != 0)
                return CommandResult.Fail("数量必须是 " + sim.Rules.LotSize + " 股的整数倍");

            Money last = sim.Market.Prices.Last;
            Money limit = Money.FromUnits(limitPriceUnits);
            bool conditional = type == OrderType.StopLoss || type == OrderType.TakeProfit;
            if (type == OrderType.Limit || conditional)
            {
                if (limitPriceUnits <= 0 || limitPriceUnits % sim.Rules.TickUnits != 0)
                    return CommandResult.Fail("价格必须对齐最小变动");
                if (limit.Units > sim.Market.Prices.LimitUpPrice.Units || limit.Units < sim.Market.Prices.LimitDownPrice.Units)
                    return CommandResult.Fail("价格超出涨跌停");
            }

            if (conditional)
                return PlaceConditional(sim, side, type, quantity, limit);

            bool chaseLimitUp = type == OrderType.Market || limit.Units >= sim.Market.Prices.LimitUpPrice.Units;
            if (side == Side.Buy && chaseLimitUp && AtLimitUp(sim))
                return QueueAtLimitUp(sim, quantity);

            bool panicLimitDown = type == OrderType.Market || limit.Units <= sim.Market.Prices.LimitDownPrice.Units;
            if (side == Side.Sell && panicLimitDown && AtLimitDown(sim) && sim.Account.Position.Quantity > 0)
            {
                if (quantity > sim.Account.Position.AvailableToSell)
                    return CommandResult.Fail("可卖数量不足。当天买入的股票下一个交易日才能卖");
                return QueueAtLimitDown(sim, quantity);
            }

            if (side == Side.Sell && quantity > sim.Account.Position.AvailableToSell)
            {
                if (sim.Account.Position.Quantity > 0 || !sim.Rules.AllowShort)
                    return CommandResult.Fail("可卖数量不足。当天买入的股票下一个交易日才能卖");
            }

            Money fillPrice = type == OrderType.Market
                ? sim.QuoteFill(side, quantity)
                : sim.LimitMatchPrice(side, quantity, last);
            if (type == OrderType.Market || OrderExecutor.IsMarketable(side, limit, fillPrice))
                return FillNow(sim, side, quantity, fillPrice);

            if (side == Side.Buy)
            {
                Money notional = limit * quantity;
                Money fee = sim.TradeFee(notional, Side.Buy);
                int leverage = sim.EffectiveLeverage(sim.Rules);
                Money reserve = (leverage > 1 && sim.Account.Position.Quantity >= 0)
                    ? Money.FromUnits(notional.Units / leverage) + fee
                    : notional + fee;
                if (sim.TradableSpendable.Units < reserve.Units)
                    return CommandResult.Fail("可用现金不足");
                sim.Account.ReservedCash += reserve;
                Order order = NewOrder(sim, side, type, quantity, limit);
                order.ReservedCash = reserve;
                _openOrders.Add(order);
                sim.EnsureLiveOrderBook().SeedLevel(side, limit, quantity);
                return CommandResult.Success("限价买入已委托");
            }

            if (sim.Account.Position.Quantity > 0)
                sim.Account.Position.ReservedSell += quantity;
            _openOrders.Add(NewOrder(sim, side, type, quantity, limit));
            sim.EnsureLiveOrderBook().SeedLevel(side, limit, quantity);
            return CommandResult.Success("限价卖出已委托");
        }

        CommandResult PlaceConditional(GameSimulation sim, Side side, OrderType type, int quantity, Money trigger)
        {
            if (side == Side.Sell)
            {
                if (sim.Account.Position.Quantity > 0)
                {
                    if (quantity > sim.Account.Position.AvailableToSell)
                        return CommandResult.Fail("可卖数量不足，无法挂出条件卖单");
                    sim.Account.Position.ReservedSell += quantity;
                }
                else if (!sim.Rules.AllowShort)
                {
                    return CommandResult.Fail("当前无持仓且该市场不支持做空");
                }
            }
            else
            {
                if (sim.Account.Position.Quantity < 0)
                {
                    int shortSize = -sim.Account.Position.Quantity;
                    if (quantity > shortSize)
                        return CommandResult.Fail("平空条件单数量不能超过当前空仓");
                }
                else
                {
                    Money notional = trigger * quantity;
                    Money fee = sim.TradeFee(notional, Side.Buy);
                    int leverage = sim.EffectiveLeverage(sim.Rules);
                    Money reserve = leverage > 1 ? Money.FromUnits(notional.Units / leverage) + fee : notional + fee;
                    if (sim.TradableSpendable.Units < reserve.Units)
                        return CommandResult.Fail("可用现金不足，无法预留条件买单资金");
                    sim.Account.ReservedCash += reserve;
                    Order buyCond = NewOrder(sim, side, type, quantity, trigger);
                    buyCond.ReservedCash = reserve;
                    _openOrders.Add(buyCond);
                    return CommandResult.Success((type == OrderType.StopLoss ? "止损买单" : "止盈买单") + "已挂出 @ " + trigger.ToYuanString());
                }
            }
            Order order = NewOrder(sim, side, type, quantity, trigger);
            _openOrders.Add(order);
            string label = (type == OrderType.StopLoss ? "止损" : "止盈") + (side == Side.Buy ? "平空单" : "卖单");
            return CommandResult.Success(label + "已挂出 @ " + trigger.ToYuanString());
        }

        public CommandResult Cancel(GameSimulation sim, int orderId)
        {
            for (int i = 0; i < _openOrders.Count; i++)
            {
                Order order = _openOrders[i];
                if (order.Id != orderId || order.Status != OrderStatus.Open)
                    continue;
                sim.RunInBookContext(order.Ticker, () =>
                {
                    Release(sim, order);
                    if (order.Type == OrderType.Limit)
                        sim.EnsureLiveOrderBook().Remove(order.Side, order.LimitPrice, order.Quantity);
                });
                order.Status = OrderStatus.Cancelled;
                _openOrders.RemoveAt(i);
                return CommandResult.Success("已撤单");
            }
            return CommandResult.Fail("找不到可撤的委托");
        }

        public void MatchResting(GameSimulation sim, Candle activeCandle)
        {
            var rooms = new Dictionary<string, int>();
            for (int i = _openOrders.Count - 1; i >= 0; i--)
            {
                Order order = _openOrders[i];
                if (order.Status != OrderStatus.Open)
                    continue;
                string ticker = string.IsNullOrEmpty(order.Ticker) ? sim.ActiveTicker : order.Ticker;
                Book book = sim.FindBook(ticker);
                if (book == null)
                    continue;
                Candle candle = ticker == sim.ActiveTicker
                    ? activeCandle
                    : (book.Engine.Today.Count > 0 ? book.Engine.Today[book.Engine.Today.Count - 1] : activeCandle);

                sim.RunInBookContext(ticker, () =>
                {
                    if (sim.IsHalted)
                    {
                        Release(sim, order);
                        order.Status = OrderStatus.Cancelled;
                        _openOrders.RemoveAt(i);
                        return;
                    }
                    int lot = sim.Rules.LotSize < 1 ? 1 : sim.Rules.LotSize;
                    if (!rooms.TryGetValue(ticker, out int room))
                    {
                        room = (int)(candle.Volume / 80L);
                        if (room < 0) room = 0;
                        room = room / lot * lot;
                        rooms[ticker] = room;
                    }

                    if (order.LimitQueue)
                    {
                        bool sellQueue = order.Side == Side.Sell;
                        if (!sellQueue && candle.Close.Units < sim.Market.Prices.LimitUpPrice.Units)
                        {
                            Release(sim, order);
                            order.Status = OrderStatus.Cancelled;
                            _openOrders.RemoveAt(i);
                            return;
                        }
                        if (sellQueue && candle.Close.Units > sim.Market.Prices.LimitDownPrice.Units)
                        {
                            // 撬板开板，立刻按当前可成交价卖出逃生！
                            Release(sim, order);
                            CommandResult escaped = FillNow(sim, Side.Sell, order.Quantity, sim.QuoteFill(Side.Sell, order.Quantity), order);
                            if (!escaped.Ok)
                            {
                                RestoreReservation(sim, order);
                                return;
                            }
                            order.Status = OrderStatus.Filled;
                            _openOrders.RemoveAt(i);
                            return;
                        }
                        if (room < order.Quantity)
                            return;
                        rooms[ticker] = room - order.Quantity;
                        Release(sim, order);
                        Money sealPrice = sellQueue ? sim.Market.Prices.LimitDownPrice : sim.Market.Prices.LimitUpPrice;
                        CommandResult queued = FillNow(sim, order.Side, order.Quantity, sealPrice, order);
                        if (!queued.Ok)
                        {
                            RestoreReservation(sim, order);
                            return;
                        }
                        order.Status = OrderStatus.Filled;
                        _openOrders.RemoveAt(i);
                        return;
                    }

                    if (order.Type == OrderType.StopLoss || order.Type == OrderType.TakeProfit)
                    {
                        bool triggered;
                        if (order.Type == OrderType.StopLoss)
                            triggered = order.Side == Side.Sell
                                ? candle.Low.Units <= order.LimitPrice.Units
                                : candle.High.Units >= order.LimitPrice.Units;
                        else
                            triggered = order.Side == Side.Sell
                                ? candle.High.Units >= order.LimitPrice.Units
                                : candle.Low.Units <= order.LimitPrice.Units;
                        if (!triggered)
                            return;
                        Release(sim, order);
                        Money execPrice = sim.QuoteFill(order.Side, order.Quantity);
                        CommandResult condResult = FillNow(sim, order.Side, order.Quantity, execPrice, order);
                        if (!condResult.Ok)
                        {
                            RestoreReservation(sim, order);
                            return;
                        }
                        order.Status = OrderStatus.Filled;
                        _openOrders.RemoveAt(i);
                        return;
                    }

                    // 限价单按分钟内的极值（最低价/最高价）判定触达，不再只盯收盘价漏单。
                    Money touch = order.Side == Side.Buy ? candle.Low : candle.High;
                    bool wickedThrough = OrderExecutor.LimitCrossed(order.Side, touch, order.LimitPrice);
                    Money executable = sim.LimitMatchPrice(order.Side, order.Quantity, candle.Close);
                    bool closedThrough = OrderExecutor.LimitCrossed(order.Side, executable, order.LimitPrice);
                    if (!wickedThrough && !closedThrough)
                        return;

                    Money fillAt = closedThrough ? executable : order.LimitPrice;
                    Release(sim, order);
                    CommandResult result = FillNow(sim, order.Side, order.Quantity, fillAt, order);
                    if (!result.Ok)
                    {
                        RestoreReservation(sim, order);
                        return;
                    }

                    order.Status = OrderStatus.Filled;
                    _openOrders.RemoveAt(i);
                });
            }
        }

        public void CancelExchange(GameSimulation sim, string exchangeId)
        {
            for (int i = _openOrders.Count - 1; i >= 0; i--)
            {
                Order order = _openOrders[i];
                if (order.Status != OrderStatus.Open)
                    continue;
                Book book = sim.FindBook(order.Ticker);
                if (book == null || book.Rules.Id != exchangeId)
                    continue;
                sim.RunInBookContext(order.Ticker, () => Release(sim, order));
                order.Status = OrderStatus.Cancelled;
                _openOrders.RemoveAt(i);
            }
        }

        public void CancelAll(GameSimulation sim)
        {
            for (int i = 0; i < _openOrders.Count; i++)
            {
                Order order = _openOrders[i];
                if (order.Status != OrderStatus.Open)
                    continue;
                sim.RunInBookContext(order.Ticker, () => Release(sim, order));
                order.Status = OrderStatus.Cancelled;
            }
            _openOrders.Clear();
        }

        public void ApplyImpact(GameSimulation sim, Side side, int quantity)
        {
            Book book = sim.FindBook(sim.ActiveTicker);
            if (book == null || book.FloatShares <= 0 || sim.ImpactNumerator <= 0 || quantity <= 0)
                return;
            long bps = quantity * (long)sim.ImpactNumerator / book.FloatShares;
            if (side == Side.Sell)
                bps *= sim.SellImpactMultiplier;
            if (bps > 1500)
                bps = 1500;
            if (bps <= 0)
                return;
            int signed = side == Side.Buy ? (int)bps : -(int)bps;
            if (book.Drivers != null)
            {
                book.Drivers.OnFill(signed);
                return;
            }
            long tick = book.Rules.TickUnits < 1 ? 1 : book.Rules.TickUnits;
            long before = book.Engine.Prices.Last.Units;
            book.Engine.Prices.ApplyFairDelta(signed);
            long gapTicks = book.Engine.Prices.Fair.Units / tick - before / tick;
            book.Engine.Prices.Nudge((int)(gapTicks / 2));
        }

        CommandResult FillNow(GameSimulation sim, Side side, int quantity, Money price, Order origin = null)
        {
            int previousQuantity = sim.Account.Position.Quantity;
            long previousCost = sim.Account.Position.CostUnits;
            Money notional = price * quantity;
            Money fee = sim.TradeFee(notional, side);
            if (side == Side.Buy && sim.Account.Position.Quantity < 0)
            {
                CommandResult covered = CoverShort(sim, quantity, price, notional, fee);
                if (!covered.Ok)
                    return covered;
            }
            else if (side == Side.Buy)
            {
                int leverage = sim.EffectiveLeverage(sim.Rules);
                Money total = leverage > 1
                    ? Money.FromUnits(notional.Units / leverage) + fee
                    : notional + fee;
                if (sim.TradableSpendable.Units < total.Units)
                {
                    Money gap = total - sim.TradableSpendable;
                    if (!sim.Banking.TryBorrow(gap, sim.Equity()))
                        return CommandResult.Fail("现金不足");
                    sim.Account.Cash -= total - gap;
                }
                else
                {
                    sim.Account.Cash -= total;
                }
                if (leverage > 1)
                    sim.Account.Position.MarginUnits += (total - fee).Units;
                sim.Account.Position.Quantity += quantity;
                if (sim.Rules.TPlusDays > 0)
                    sim.Account.Position.LockedToday += quantity;
                sim.Account.Position.CostUnits += notional.Units;
                ApplyImpact(sim, Side.Buy, quantity);
            }
            else if (sim.Account.Position.Quantity <= 0)
            {
                CommandResult opened = OpenShort(sim, quantity, price, notional, fee);
                if (!opened.Ok)
                    return opened;
            }
            else
            {
                if (quantity > sim.Account.Position.AvailableToSell)
                    return CommandResult.Fail("可卖数量不足。当天买入的股票下一个交易日才能卖");
                bool leveragedLong = sim.Account.Position.MarginUnits > 0;
                if (leveragedLong)
                {
                    CommandResult closed = CloseLeveragedLong(sim, quantity, price, notional, fee);
                    if (!closed.Ok)
                        return closed;
                }
                else
                {
                    Money proceeds = notional - fee;
                    if (sim.Account.Cash.Units + proceeds.Units < 0)
                        return CommandResult.Fail("卖出后现金为负");
                    sim.Account.Cash += proceeds;
                    int remaining = sim.Account.Position.Quantity - quantity;
                    if (remaining <= 0)
                    {
                        sim.Account.Position.CostUnits = 0;
                        sim.Account.Position.Quantity = 0;
                    }
                    else
                    {
                        long removed = sim.Account.Position.CostUnits * quantity / sim.Account.Position.Quantity;
                        sim.Account.Position.CostUnits -= removed;
                        sim.Account.Position.Quantity = remaining;
                    }
                    ApplyImpact(sim, Side.Sell, quantity);
                }
            }

            // 真实消耗当前持久化撮合盘口上的对手挂单深度，被打掉的流动性按分钟缓慢回填
            sim.ConsumeBookLiquidity(side, quantity);

            _todayFills.Add(new Fill
            {
                Ticker = sim.ActiveTicker,
                Id = _nextFillId++,
                TradingDayIndex = sim.Clock.TradingDayIndex,
                MinuteOfDay = sim.Clock.MinuteOfDay,
                PlacedDay = origin != null ? origin.TradingDayIndex : sim.Clock.TradingDayIndex,
                PlacedMinute = origin != null ? origin.MinuteOfDay : sim.Clock.MinuteOfDay,
                Side = side,
                Quantity = quantity,
                Price = price,
                Fee = fee
            });
            sim.LogTrade(_todayFills[_todayFills.Count - 1]);
            sim.RecordClosedPnl(_todayFills[_todayFills.Count - 1], previousQuantity, previousCost);
            sim.ObserveFill(side, quantity, price);
            string verb = side == Side.Buy ? "买入" : "卖出";
            return CommandResult.Success(verb + "成交 " + quantity + " 股 @ " + price.ToYuanString());
        }

        CommandResult OpenShort(GameSimulation sim, int quantity, Money price, Money notional, Money fee)
        {
            if (!sim.Rules.AllowShort)
                return CommandResult.Fail("这个市场不能做空");
            if (sim.Imprisoned)
                return CommandResult.Fail("已经入狱，不能交易");
            if (sim.Regulation != null && sim.Rules.Id == "dongfang")
            {
                if (!sim.Regulation.CanOpenShort)
                    return CommandResult.Fail("监管限制开新空");
                Book activeBook = sim.FindBook(sim.ActiveTicker);
                int baseCap = activeBook != null && activeBook.FloatShares > 0
                    ? (int)Math.Min(int.MaxValue, Math.Max(sim.Rules.LotSize * 10L, activeBook.FloatShares * 5L / 100L))
                    : sim.Rules.LotSize * 1000;
                int allowedCap = sim.Regulation.ApplyShortQuota(baseCap);
                int currentShort = sim.Account.Position.Quantity < 0 ? -sim.Account.Position.Quantity : 0;
                if (currentShort + quantity > allowedCap)
                    return CommandResult.Fail("监管将融券额度收紧至 " + allowedCap + " 股");
            }
            int leverage = sim.EffectiveLeverage(sim.Rules);
            long marginUnits = notional.Units / leverage;
            Money need = Money.FromUnits(marginUnits) + fee;
            if (sim.TradableSpendable.Units < need.Units)
                return CommandResult.Fail("保证金不足");
            // 卖空所得现金必须全额锁定作交割担保，叠加初始保证金，避免无限套娃做空。
            sim.Account.Cash += notional - fee;
            sim.Account.ReservedCash += notional + Money.FromUnits(marginUnits);
            sim.Account.Position.MarginUnits += marginUnits;
            sim.Account.Position.Quantity -= quantity;
            sim.Account.Position.CostUnits += notional.Units;
            ApplyImpact(sim, Side.Sell, quantity);
            return CommandResult.Success("做空成交 " + quantity + " 股 @ " + price.ToYuanString());
        }

        CommandResult CoverShort(GameSimulation sim, int quantity, Money price, Money notional, Money fee)
        {
            int size = -sim.Account.Position.Quantity;
            if (quantity > size)
                return CommandResult.Fail("平空数量超过空仓");
            long marginPart = size == 0 ? 0 : sim.Account.Position.MarginUnits * quantity / size;
            long costPart = size == 0 ? 0 : sim.Account.Position.CostUnits * quantity / size;
            sim.Account.Cash -= notional + fee;
            sim.Account.ReservedCash -= Money.FromUnits(costPart + marginPart);
            if (sim.Account.ReservedCash.Units < 0)
                sim.Account.ReservedCash = Money.Zero;
            sim.Account.Position.MarginUnits -= marginPart;
            sim.Account.Position.CostUnits -= costPart;
            sim.Account.Position.Quantity += quantity;
            if (sim.Account.Position.Quantity == 0)
            {
                sim.Account.Position.CostUnits = 0;
                sim.Account.Position.MarginUnits = 0;
            }
            ApplyImpact(sim, Side.Buy, quantity);
            return CommandResult.Success("平空成交 " + quantity + " 股 @ " + price.ToYuanString());
        }

        CommandResult CloseLeveragedLong(GameSimulation sim, int quantity, Money price, Money notional, Money fee)
        {
            int size = sim.Account.Position.Quantity;
            long marginPart = sim.Account.Position.MarginUnits * quantity / size;
            long costPart = sim.Account.Position.CostUnits * quantity / size;
            sim.Account.Cash += Money.FromUnits(notional.Units - costPart + marginPart) - fee;
            sim.Account.Position.MarginUnits -= marginPart;
            sim.Account.Position.CostUnits -= costPart;
            sim.Account.Position.Quantity -= quantity;
            if (sim.Account.Position.Quantity == 0)
            {
                sim.Account.Position.CostUnits = 0;
                sim.Account.Position.MarginUnits = 0;
            }
            ApplyImpact(sim, Side.Sell, quantity);
            return CommandResult.Success("卖出成交 " + quantity + " 股 @ " + price.ToYuanString());
        }

        Order NewOrder(GameSimulation sim, Side side, OrderType type, int quantity, Money limit)
        {
            return new Order
            {
                Id = _nextOrderId++,
                Ticker = sim.ActiveTicker,
                Side = side,
                Type = type,
                Quantity = quantity,
                LimitPrice = limit,
                Status = OrderStatus.Open,
                TradingDayIndex = sim.Clock.TradingDayIndex,
                MinuteOfDay = sim.Clock.MinuteOfDay
            };
        }

        static bool AtLimitUp(GameSimulation sim)
        {
            return sim.Market.Prices.EffectiveLimitBps > 0
                && sim.Market.Prices.LimitUpPrice.Units > 0
                && sim.Market.Prices.Last.Units >= sim.Market.Prices.LimitUpPrice.Units;
        }

        static bool AtLimitDown(GameSimulation sim)
        {
            return sim.Market.Prices.EffectiveLimitBps > 0
                && sim.Market.Prices.LimitDownPrice.Units > 0
                && sim.Market.Prices.Last.Units <= sim.Market.Prices.LimitDownPrice.Units;
        }

        CommandResult QueueAtLimitUp(GameSimulation sim, int quantity)
        {
            Money limit = sim.Market.Prices.LimitUpPrice;
            Money notional = limit * quantity;
            Money fee = sim.TradeFee(notional, Side.Buy);
            Money reserve = notional + fee;
            if (sim.TradableSpendable.Units < reserve.Units)
                return CommandResult.Fail("可用现金不足");
            sim.Account.ReservedCash += reserve;
            Order order = NewOrder(sim, Side.Buy, OrderType.Limit, quantity, limit);
            order.ReservedCash = reserve;
            order.LimitQueue = true;
            _openOrders.Add(order);
            sim.EnsureLiveOrderBook().SeedLevel(Side.Buy, limit, quantity);
            return CommandResult.Success("涨停封板排队中（等待卖盘释放）");
        }

        CommandResult QueueAtLimitDown(GameSimulation sim, int quantity)
        {
            Money limit = sim.Market.Prices.LimitDownPrice;
            sim.Account.Position.ReservedSell += quantity;
            Order order = NewOrder(sim, Side.Sell, OrderType.Limit, quantity, limit);
            order.LimitQueue = true;
            _openOrders.Add(order);
            sim.EnsureLiveOrderBook().SeedLevel(Side.Sell, limit, quantity);
            return CommandResult.Success("跌停核按钮封死！卖单已排队，等待撬板或承接盘");
        }

        static void Release(GameSimulation sim, Order order)
        {
            if (order.ReservedCash.Units > 0)
            {
                sim.Account.ReservedCash -= order.ReservedCash;
                if (sim.Account.ReservedCash.Units < 0)
                    sim.Account.ReservedCash = Money.Zero;
            }
            else if (order.Side == Side.Sell && order.Status == OrderStatus.Open && sim.Account.Position.ReservedSell >= order.Quantity)
            {
                sim.Account.Position.ReservedSell -= order.Quantity;
            }
        }

        static void RestoreReservation(GameSimulation sim, Order order)
        {
            if (order.ReservedCash.Units > 0)
                sim.Account.ReservedCash += order.ReservedCash;
            else if (order.Side == Side.Sell && sim.Account.Position.Quantity > 0)
                sim.Account.Position.ReservedSell += order.Quantity;
        }
    }
}
