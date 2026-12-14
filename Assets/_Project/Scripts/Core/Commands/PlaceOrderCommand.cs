namespace StockSim.Core
{
    public sealed class PlaceOrderCommand : ICommand
    {
        public readonly Side Side;
        public readonly OrderType Type;
        public readonly int Quantity;
        public readonly long LimitPriceUnits;

        public PlaceOrderCommand(Side side, OrderType type, int quantity, long limitPriceUnits)
        {
            Side = side;
            Type = type;
            Quantity = quantity;
            LimitPriceUnits = limitPriceUnits;
        }

        public CommandResult Apply(GameSimulation simulation)
        {
            return simulation.PlaceOrder(Side, Type, Quantity, LimitPriceUnits);
        }
    }
}
