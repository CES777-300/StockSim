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
            if (sim.IsHalted)
                return CommandResult.Fail("熔断，这个市场今天暂停交易");
            string blocked;
            if (!sim.Banking.CanTrade(sim.BankBook, sim.Rules.Id, out blocked))
                return CommandResult.Fail(blocked);
            if (quantity <= 0 || quantity % sim.Rules.LotSize != 0)
                return CommandResult.Fail("数量必须是 " + sim.Rules.LotSize + " 股的整数倍");

            Money last = sim.Market.Prices.Last;
            Money limit = Money.FromUnits(limitPriceUnits);
            if (type == OrderType.Limit)
            {
                if (limitPriceUnits % sim.Rules.TickUnits != 0)
                    return CommandResult.Fail("价格必须对齐最小变动");
                if (limit.Units > sim.Market.Prices.LimitUpPrice.Units || limit.Units < sim.Market.Prices.LimitDownPrice.Units)
                    return CommandResult.Fail("价格超出涨跌停");
            }

            bool chaseLimitUp = type == OrderType.Market || limit.Units >= sim.Market.Prices.LimitUpPrice.Units;
            if (side == Side.Buy && chaseLimitUp && AtLimitUp(sim))
                return QueueAtLimitUp(sim, quantity);

            if (side == Side.Sell && quantity > sim.Account.Position.AvailableToSell)
            {
                if (sim.Account.Position.Quantity > 0 || !sim.Rules.AllowShort)
                    return CommandResult.Fail("可卖数量不足。当天买入的股票下一个交易日才能卖");
            }

            bool marketable = type == OrderType.Market || OrderExecutor.IsMarketable(side, limit, last);
            if (marketable)
            {
                Money fillPrice = type == OrderType.Market
                    ? OrderExecutor.MarketFillPrice(last, side, quantity, sim.Rules, sim.Market.Prices.LimitUpPrice, sim.Market.Prices.LimitDownPrice)
                    : last;
                return FillNow(sim, side, quantity, fillPrice);
            }

            if (side == Side.Buy)
            {
                Money notional = limit * quantity;
                Money fee = sim.TradeFee(notional, Side.Buy);
                Money reserve = notional + fee;
                if (sim.Account.Spendable.Units < reserve.Units)
                    return CommandResult.Fail("现金不足");
                sim.Account.ReservedCash += reserve;
                Order order = NewOrder(sim, side, type, quantity, limit);
                order.ReservedCash = reserve;
                _openOrders.Add(order);
                return CommandResult.Success("限价买入已委托");
            }

            sim.Account.Position.ReservedSell += quantity;
            _openOrders.Add(NewOrder(sim, side, type, quantity, limit));
            return CommandResult.Success("限价卖出已委托");
        }

        public CommandResult Cancel(GameSimulation sim, int orderId)
        {
            for (int i = 0; i < _openOrders.Count; i++)
            {
                Order order = _openOrders[i];
                if (order.Id != orderId || order.Status != OrderStatus.Open)
                    continue;
                Release(sim, order);
                order.Status = OrderStatus.Cancelled;
                _openOrders.RemoveAt(i);
                return CommandResult.Success("已撤单");
            }
            return CommandResult.Fail("找不到可撤的委托");
        }

        public void MatchResting(GameSimulation sim, Candle candle)
        {
            Money close = candle.Close;
            int lot = sim.Rules.LotSize < 1 ? 1 : sim.Rules.LotSize;
            int room = (int)(candle.Volume / 80L);
            if (room < 0)
                room = 0;
            room = room / lot * lot;
            for (int i = _openOrders.Count - 1; i >= 0; i--)
            {
                Order order = _openOrders[i];
                if (order.Status != OrderStatus.Open)
                    continue;
                if (order.LimitQueue)
                {
                    if (close.Units < sim.Market.Prices.LimitUpPrice.Units)
                    {
                        Release(sim, order);
                        order.Status = OrderStatus.Cancelled;
                        _openOrders.RemoveAt(i);
                        continue;
                    }
                    if (room < order.Quantity)
                        continue;
                    room -= order.Quantity;
                    Release(sim, order);
                    CommandResult queued = FillNow(sim, order.Side, order.Quantity, sim.Market.Prices.LimitUpPrice);
                    if (!queued.Ok)
                    {
                        sim.Account.ReservedCash += order.ReservedCash;
                        continue;
                    }
                    order.Status = OrderStatus.Filled;
                    _openOrders.RemoveAt(i);
                    continue;
                }
                if (!OrderExecutor.LimitCrossed(order.Side, close, order.LimitPrice))
                    continue;

                Release(sim, order);
                CommandResult result = FillNow(sim, order.Side, order.Quantity, close);
                if (!result.Ok)
                {
                    if (order.Side == Side.Buy)
                        sim.Account.ReservedCash += order.ReservedCash;
                    else
                        sim.Account.Position.ReservedSell += order.Quantity;
                    continue;
                }

                order.Status = OrderStatus.Filled;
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
                Release(sim, order);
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
            long tick = book.Rules.TickUnits < 1 ? 1 : book.Rules.TickUnits;
            long before = book.Engine.Prices.Last.Units;
            book.Engine.Prices.ApplyFairDelta(signed);
            long gapTicks = book.Engine.Prices.Fair.Units / tick - before / tick;
            book.Engine.Prices.Nudge((int)(gapTicks / 2));
        }

        CommandResult FillNow(GameSimulation sim, Side side, int quantity, Money price)
        {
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
                int leverage = sim.Rules.Leverage < 1 ? 1 : sim.Rules.Leverage;
                Money total = leverage > 1
                    ? Money.FromUnits(notional.Units / leverage) + fee
                    : notional + fee;
                if (sim.Account.Spendable.Units < total.Units)
                {
                    Money gap = total - sim.Account.Spendable;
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
                int leverage = sim.Rules.Leverage < 1 ? 1 : sim.Rules.Leverage;
                if (leverage > 1)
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

            _todayFills.Add(new Fill
            {
                Ticker = sim.ActiveTicker,
                Id = _nextFillId++,
                TradingDayIndex = sim.Clock.TradingDayIndex,
                MinuteOfDay = sim.Clock.MinuteOfDay,
                Side = side,
                Quantity = quantity,
                Price = price,
                Fee = fee
            });
            sim.LogTrade(_todayFills[_todayFills.Count - 1]);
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
                int allowed = sim.Regulation.ApplyShortQuota(quantity);
                if (allowed < quantity)
                    return CommandResult.Fail("监管把做空额度砍半了");
            }
            int leverage = sim.Rules.Leverage < 1 ? 1 : sim.Rules.Leverage;
            long marginUnits = notional.Units / leverage;
            Money need = Money.FromUnits(marginUnits) + fee;
            if (sim.Account.Spendable.Units < need.Units)
                return CommandResult.Fail("保证金不足");
            sim.Account.Cash += notional - fee;
            sim.Account.ReservedCash += Money.FromUnits(marginUnits);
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
            sim.Account.ReservedCash -= Money.FromUnits(marginPart);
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

        CommandResult QueueAtLimitUp(GameSimulation sim, int quantity)
        {
            Money limit = sim.Market.Prices.LimitUpPrice;
            Money notional = limit * quantity;
            Money fee = sim.TradeFee(notional, Side.Buy);
            Money reserve = notional + fee;
            if (sim.Account.Spendable.Units < reserve.Units)
                return CommandResult.Fail("现金不足");
            sim.Account.ReservedCash += reserve;
            Order order = NewOrder(sim, Side.Buy, OrderType.Limit, quantity, limit);
            order.ReservedCash = reserve;
            order.LimitQueue = true;
            _openOrders.Add(order);
            return CommandResult.Success("涨停排队");
        }

        static void Release(GameSimulation sim, Order order)
        {
            if (order.Side == Side.Buy)
                sim.Account.ReservedCash -= order.ReservedCash;
            else if (order.Status == OrderStatus.Open)
                sim.Account.Position.ReservedSell -= order.Quantity;
        }
    }
}
