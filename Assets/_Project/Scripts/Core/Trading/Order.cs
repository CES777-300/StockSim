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
        Limit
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
        public string Ticker;
        public int Id;
        public int OrderId;
        public int TradingDayIndex;
        public int MinuteOfDay;
        public Side Side;
        public int Quantity;
        public Money Price;
        public Money Fee;
    }
}
