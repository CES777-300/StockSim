namespace StockSim.Core
{
    public sealed class SwitchStockCommand : ICommand
    {
        public readonly string Ticker;

        public SwitchStockCommand(string ticker)
        {
            Ticker = ticker;
        }

        public CommandResult Apply(GameSimulation simulation)
        {
            return simulation.SwitchStock(Ticker);
        }
    }

    public sealed class RollContractCommand : ICommand
    {
        public CommandResult Apply(GameSimulation simulation)
        {
            return simulation.RollContract();
        }
    }

    public sealed class RecordedCommand
    {
        public int Day;
        public int Minute;
        /// <summary>下单时这一分钟是否已经走完（比如"下一事件"停在新闻那一分钟）。重放要停在同一个点。</summary>
        public bool Completed;
        public ICommand Command;
    }
}
