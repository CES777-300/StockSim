namespace StockSim.Core
{
    public enum Side
    {
        Buy,
        Sell
    }

    public enum OrderType
    {
        Market,
        Limit,
        StopLoss,
        TakeProfit
    }

    public enum OrderStatus
    {
        Open,
        Filled,
        Cancelled,
        Rejected
    }

    public sealed class Order
    {
        public int Id;
        public string Ticker;
        public Side Side;
        public OrderType Type;
        public int Quantity;
        public Money LimitPrice;
        public OrderStatus Status;
        public Money ReservedCash;
        public int TradingDayIndex;
        public int MinuteOfDay;
        public bool LimitQueue;
    }

    public sealed class Fill
    {
        public string DateText, Context;
        public Money? DayClose;
        // 平仓分摊的建仓费用及已实现净损益。建仓回单没有平仓损益。
        public Money OpeningFee;
        public Money? ClosedPnl;
        public string Ticker;
        public int Id;
        public int OrderId;
        public int TradingDayIndex;
        public int MinuteOfDay;
        // 下单时刻（不是成交时刻）。事件响应只认消息发布后才下的单：
        // 提前挂好的限价单碰巧在消息日成交，不算数。市价/立即成交单 = 成交时刻。
        public int PlacedDay = -1;
        public int PlacedMinute = -1;
        public Side Side;
        public int Quantity;
        public Money Price;
        public Money Fee;
    }
}
