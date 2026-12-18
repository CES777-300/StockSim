namespace StockSim.Core
{
    public sealed class ShiftCommand : ICommand
    {
        public readonly string JobId;
        public readonly int Score;

        /// <summary>执勤小游戏里真实挣到的钱（1/10000 元）。跑单飘字不再是表演，送多少真得多少。</summary>
        public readonly long IncomeUnits;
        readonly int[] _misprints;
        public System.Collections.Generic.IReadOnlyList<int> Misprints => _misprints ?? System.Array.Empty<int>();

        public ShiftCommand(string jobId, int score, params int[] misprints)
            : this(jobId, score, 0L, misprints)
        {
        }

        public ShiftCommand(string jobId, int score, long incomeUnits, params int[] misprints)
        {
            JobId = jobId;
            Score = score;
            IncomeUnits = incomeUnits;
            _misprints = misprints == null ? System.Array.Empty<int>() : (int[])misprints.Clone();
        }

        public CommandResult Apply(GameSimulation simulation) => simulation.FinishShift(JobId, Score, IncomeUnits, _misprints);
    }

    public sealed class TakeJobCommand : ICommand
    {
        public readonly string JobId;

        public TakeJobCommand(string jobId)
        {
            JobId = jobId;
        }

        public CommandResult Apply(GameSimulation simulation)
        {
            return simulation.TakeJob(JobId);
        }
    }

    public sealed class QuitJobCommand : ICommand
    {
        public CommandResult Apply(GameSimulation simulation)
        {
            return simulation.QuitJob();
        }
    }

    public sealed class StartChallengeCommand : ICommand
    {
        public readonly string FirmId;

        public StartChallengeCommand(string firmId)
        {
            FirmId = firmId;
        }

        public CommandResult Apply(GameSimulation simulation)
        {
            return simulation.StartChallenge(FirmId);
        }
    }

    public sealed class BorrowCommand : ICommand
    {
        public readonly long AmountUnits;

        public BorrowCommand(long amountUnits)
        {
            AmountUnits = amountUnits;
        }

        public CommandResult Apply(GameSimulation simulation)
        {
            return simulation.Borrow(AmountUnits);
        }
    }

    public sealed class RepayLoanCommand : ICommand
    {
        public CommandResult Apply(GameSimulation simulation)
        {
            return simulation.RepayLoan();
        }
    }

    public sealed class JoinContestCommand : ICommand
    {
        public CommandResult Apply(GameSimulation simulation)
        {
            return simulation.JoinContest();
        }
    }

    public sealed class ServeSentenceCommand : ICommand
    {
        public CommandResult Apply(GameSimulation simulation)
        {
            return simulation.ServeSentence();
        }
    }

    public sealed class ResearchCommand : ICommand
    {
        public readonly string Ticker;

        public ResearchCommand(string ticker)
        {
            Ticker = ticker;
        }

        public CommandResult Apply(GameSimulation simulation)
        {
            return simulation.Research(Ticker);
        }
    }
}
