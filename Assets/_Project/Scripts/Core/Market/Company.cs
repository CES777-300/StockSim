namespace StockSim.Core
{
    public sealed class Company
    {
        public string Name;
        public string Ticker;
    }

    public sealed class Stock
    {
        public Company Company;
        public string ExchangeId;
        public Money StartPrice;
    }

    public sealed class StockListing
    {
        public string Ticker;
        public string Name;
        public string ExchangeId;
        public Money StartPrice;
        public long FloatShares;
        public string Sector = "其他";
        public string Board = "main";
        public int LimitBps = -1;
    }
}
