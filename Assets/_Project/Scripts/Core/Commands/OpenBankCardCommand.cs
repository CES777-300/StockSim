namespace StockSim.Core
{
    public sealed class OpenBankCardCommand : ICommand
    {
        public readonly string BankId;
        public readonly string Kind;

        public OpenBankCardCommand(string bankId, string kind)
        {
            BankId = bankId;
            Kind = kind;
        }

        public CommandResult Apply(GameSimulation simulation)
        {
            return simulation.OpenBankCard(BankId, Kind);
        }
    }

    public sealed class UseBankCardCommand : ICommand
    {
        public readonly string BankId;
        public readonly string Kind;

        public UseBankCardCommand(string bankId, string kind)
        {
            BankId = bankId;
            Kind = kind;
        }

        public CommandResult Apply(GameSimulation simulation)
        {
            return simulation.UseBankCard(BankId, Kind);
        }
    }

    public sealed class EmigrateCommand : ICommand
    {
        public CommandResult Apply(GameSimulation simulation)
        {
            return simulation.Emigrate();
        }
    }
}
