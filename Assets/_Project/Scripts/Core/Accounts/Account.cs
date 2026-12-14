namespace StockSim.Core
{
    public sealed class Position
    {
        public int Quantity;
        public int LockedToday;
        public int ReservedSell;
        public long CostUnits;

        public int AvailableToSell => Quantity <= 0 ? 0 : Quantity - LockedToday - ReservedSell;

        public Money AverageCost
        {
            get
            {
                int size = Quantity < 0 ? -Quantity : Quantity;
                if (size <= 0)
                    return Money.Zero;
                return Money.FromUnits(CostUnits / size);
            }
        }

        public void SettleNewDay()
        {
            LockedToday = 0;
        }

        public long MarginUnits;

        public Money UnrealizedPnl(Money price)
        {
            if (Quantity > 0)
                return Money.FromUnits(price.Units * Quantity - CostUnits);
            if (Quantity < 0)
                return Money.FromUnits(CostUnits - price.Units * (-Quantity));
            return Money.Zero;
        }
    }

    public sealed class Account
    {
        public Money Cash;
        public Money ReservedCash;
        public readonly Position Position = new Position();

        public Money Spendable => Cash - ReservedCash;
    }
}
