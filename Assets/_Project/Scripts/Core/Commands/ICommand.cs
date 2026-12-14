namespace StockSim.Core
{
    public readonly struct CommandResult
    {
        public readonly bool Ok;
        public readonly string Message;

        public CommandResult(bool ok, string message)
        {
            Ok = ok;
            Message = message;
        }

        public static CommandResult Success(string message)
        {
            return new CommandResult(true, message);
        }

        public static CommandResult Fail(string message)
        {
            return new CommandResult(false, message);
        }
    }

    public interface ICommand
    {
        CommandResult Apply(GameSimulation simulation);
    }
}
