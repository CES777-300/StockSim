namespace StockSim.Core
{
    public sealed class CancelOrderCommand : ICommand
    {
        public readonly int OrderId;

        public CancelOrderCommand(int orderId)
        {
            OrderId = orderId;
        }

        public CommandResult Apply(GameSimulation simulation)
        {
            return simulation.CancelOrder(OrderId);
        }
    }
}
