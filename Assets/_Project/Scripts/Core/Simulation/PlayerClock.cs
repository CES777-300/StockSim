using System;

namespace StockSim.Core
{
    public enum PlayerJump { NextEvent, Close, Open, Week, Delegate }
    public enum JumpStop { Event, Destination, Decision, Case, Ending, Risk, Ready, Nothing }

    public sealed class WaiveCaseCommand : ICommand
    {
        public CommandResult Apply(GameSimulation simulation) => simulation.WaiveCase();
    }

    public sealed partial class GameSimulation
    {
        public bool CaseWaived { get; private set; }
        public bool CaseOpen => Investigation && Clues.Count > 0 && Clues.Count < 4 &&
                                !Verdict.HasValue && !CaseWaived && !Finished;
        public bool CaseDue
        {
            get
            {
                if (!CaseOpen || RunDay != _caseVerdictDay || Phase != SessionPhase.Trading) return false;
                // Deadlines follow the issuer's session even while another market is on screen.
                // 锚定公告的实际发布分钟（含种子抖动），提醒永远比收卷早 5 分钟。
                var issuer = FindBook(Clues[0].Ticker);
                int deadline = (issuer?.Rules ?? _rules).SessionIndex(_caseReleaseMinute);
                return deadline < 0 ? _minute >= _caseReleaseMinute - 5 : _rules.SessionIndex(_minute) >= deadline - 5;
            }
        }
        public bool PlayerBlocked => PendingDecision || CaseDue;
        internal CommandResult WaiveCase()
        {
            if (!CaseOpen) return CommandResult.Fail("当前没有可以放弃的调查");
            Note(new WaiveCaseCommand());
            CaseWaived = true;
            VerdictAt = _date + "  " + Clock.TimeText;
            return CommandResult.Success("已放弃本期调查，仍可阅读后续公告");
        }

        // Playback and the warm-up engine use Tick directly. Every player speed and jump
        // goes through these checks, including the minute immediately before publication.
        public bool PlayerTick()
        {
            if (PlayerBlocked || Phase != SessionPhase.Trading || Finished) return false;
            Tick();
            return true;
        }

        public JumpStop AdvancePlayer(PlayerJump jump, Action onClose = null, Func<bool> mustStop = null)
        {
            if (jump == PlayerJump.Delegate && !CanDelegate) return JumpStop.Nothing;
            int target = _day + (jump == PlayerJump.Week ? 5 : jump == PlayerJump.NextEvent ?
                NextEventSearchDays : jump == PlayerJump.Delegate ? Chapter.Days : 1);
            for (int i = 0; i < 50000; i++)
            {
                if (Finished) return JumpStop.Ending;
                if (PendingDecision) return JumpStop.Decision;
                if (CaseDue) return JumpStop.Case;
                if (jump == PlayerJump.Delegate && CanFinishEarly) return JumpStop.Ready;
                if (Career.GameOver || Imprisoned || mustStop?.Invoke() == true) return JumpStop.Risk;
                if (Phase == SessionPhase.Review)
                {
                    if (jump == PlayerJump.Close) return JumpStop.Destination;
                    if (_day >= target || !RollToNextOpen()) return JumpStop.Nothing;
                    if (ActiveProject != null && ActiveProject.DueDay <= RunDay &&
                        (jump == PlayerJump.Week || jump == PlayerJump.NextEvent)) return JumpStop.Risk;
                    if (_day >= target && (jump == PlayerJump.Open || jump == PlayerJump.Week))
                        return PendingDecision ? JumpStop.Decision : JumpStop.Destination;
                    continue;
                }
                if (jump == PlayerJump.NextEvent && !_minuteCompleted)
                {
                    // Use the same session matching as the dispatcher. A wall-clock search
                    // misses foreign listings and can otherwise reveal the following bar.
                    int before = _inbox.Count;
                    CompleteMinute();
                    if (_inbox.Count > before) return JumpStop.Event;
                }
                Tick();
                if (Phase == SessionPhase.Review) onClose?.Invoke();
            }
            return JumpStop.Nothing;
        }
    }
}
