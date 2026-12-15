namespace StockSim.Core
{
    // Numeric values are part of the save format.
    public enum VaultAction
    {
        Deposit = 0, Withdraw = 1, Transfer = 2, Limit = 3, Goal = 4,
        Lock = 5, Unlock = 6, Review = 7, Special = 8
    }

    public sealed class VaultCommand : ICommand
    {
        public readonly string BankId;
        public readonly VaultAction Action;
        public readonly long AmountUnits;
        public readonly string TargetId;

        public VaultCommand(string bankId, VaultAction action, long amountUnits = 0, string targetId = "")
        {
            BankId = bankId ?? "";
            Action = action;
            AmountUnits = amountUnits;
            TargetId = targetId ?? "";
        }

        public CommandResult Apply(GameSimulation simulation) => simulation.RunVault(this);
    }
}
