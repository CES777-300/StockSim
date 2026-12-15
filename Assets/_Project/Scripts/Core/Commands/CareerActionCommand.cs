namespace StockSim.Core
{
    public enum CareerAction
    {
        ReviewFill = 0,
        Graduate = 1,
        Accept = 2,
        HandOver = 3,
        Continue = 4,
        Cancel = 5,
        Correct = 6
    }

    /// <summary>回单、勘误和委托均按原件编号处理。连续点击旧按钮不能处理下一份。</summary>
    public sealed class CareerActionCommand : ICommand
    {
        public readonly CareerAction Action;
        public readonly string Contact;
        public readonly int Ticket;
        public readonly int Answer;

        public CareerActionCommand(CareerAction action, int ticket = 0, int answer = 0, string contact = "")
        {
            Action = action;
            Ticket = ticket;
            Answer = answer;
            Contact = contact ?? "";
        }

        public CommandResult Apply(GameSimulation simulation) => simulation.HandleCareerAction(this);
    }
}
