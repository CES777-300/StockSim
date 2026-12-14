using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed class CommandQueue
    {
        readonly Queue<ICommand> _pending = new Queue<ICommand>();

        public void Enqueue(ICommand command)
        {
            _pending.Enqueue(command);
        }

        public CommandResult Drain(GameSimulation simulation)
        {
            CommandResult last = CommandResult.Success("");
            while (_pending.Count > 0)
                last = _pending.Dequeue().Apply(simulation);
            return last;
        }
    }
}
