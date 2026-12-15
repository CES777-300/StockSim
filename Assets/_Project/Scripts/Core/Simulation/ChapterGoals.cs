using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed class ChapterGoal
    {
        public readonly string Title, Current, Required, Reason;
        public readonly bool Met;

        internal ChapterGoal(string title, string current, string required, bool met, string reason)
        {
            Title = title;
            Current = current;
            Required = required;
            Met = met;
            Reason = met ? "" : reason;
        }
    }

    // 章节卡、开局简报、盘中进度、结算和提前交卷都从同一份规则取值。
    internal readonly struct ChapterRules
    {
        public static readonly Money InitialCash = Money.FromYuan(100000);
        public const int TurnoverPercent = 20;
        public readonly Money Target, Turnover;
        public readonly bool Decisions, Reserve, Verdict, CorrectVerdict;

        public ChapterRules(Scenario chapter, bool campaign, Money startingCash)
        {
            Target = Money.FromUnits((startingCash.Units * (chapter?.Target ?? 0) + 99) / 100);
            Turnover = Money.FromUnits(startingCash.Units * TurnoverPercent / 100);
            Decisions = campaign && chapter != null && !chapter.Theme;
            Reserve = Decisions && chapter.Id == "1929";
            Verdict = chapter?.Id == "2017";
            CorrectVerdict = Verdict && campaign;
        }

        public string Describe()
        {
            string text = "考核净值 ≥ " + Target.ToYuanString() + " 元，至少成交 1 笔，累计成交额 ≥ "
                + Turnover.ToYuanString() + " 元（本金 " + TurnoverPercent + "%）。";
            if (Decisions) text += "完整结局还需在第 " + EraDecision.DaysText + " 日各作一次决定。";
            if (Reserve) text += "结算时留足首日选定的家庭现金，扣除债务和外部收入。";
            if (Verdict) text += "第 5 日 10:30 前提交调查判断" + (CorrectVerdict ? "并答对。" : "。");
            return text;
        }
    }

    public sealed class FinishEarlyCommand : ICommand
    {
        public CommandResult Apply(GameSimulation simulation) => simulation.FinishChapterEarly();
    }

    public sealed partial class GameSimulation
    {
        ChapterRules Goals => new ChapterRules(Chapter, CampaignV3, StartingCash);
        public long ChapterRequiredTurnoverUnits => Goals.Turnover.Units;

        // 委托仅代为推进时间。提前结算才会撤单、按此刻的报价封账。
        public bool FinishedEarly { get; private set; }
        public bool CanDelegate => CampaignV3 && _live && !Finished && CheckChapter(financesOnly: true);
        public bool CanFinishEarly => CampaignV3 && _live && !Finished && ReachedTarget;
        public bool ReachedTarget => CheckChapter();

        // 承诺只在家庭账本记一笔目标，允许中途周转，最后要能从交易账户实际取出。
        Money HouseholdCash => FenFloor((BankCashAvailable - _banking.Debt - _comeback.LoanDebt - _comeback.Earned).Units);

        public List<ChapterGoal> ChapterGoals
        {
            get
            {
                var list = new List<ChapterGoal>(6);
                CheckChapter(list);
                return list;
            }
        }

        // 委托逐分钟检查是否满足提前交卷条件，只有界面请求清单时才格式化文本。
        bool CheckChapter(List<ChapterGoal> list = null, bool financesOnly = false)
        {
            if (Chapter == null) return false;
            var rules = Goals;
            bool met = Trades.Count > 0;
            void Amount(string name, Money current, Money expected, bool turnover = false)
            {
                bool enough = current >= expected;
                met &= enough;
                if (list == null) return;
                string suffix = turnover ? "（本金 " + ChapterRules.TurnoverPercent + "%）" : "";
                list.Add(new ChapterGoal(name, current.ToYuanString(), "≥ " + expected.ToYuanString() + " 元" + suffix,
                    enough, enough ? "" : "还差 " + (expected - current).ToYuanString() + " 元"));
            }

            Amount("考核净值", ChapterEquity, rules.Target);
            list?.Add(new ChapterGoal("实际成交", Trades.Count + " 笔", "≥ 1 笔", Trades.Count > 0, "未成交，委托不计入"));
            Amount("累计成交额", Money.FromUnits(ChapterTurnoverUnits), rules.Turnover, true);
            if (financesOnly || (!met && list == null)) return met;

            if (rules.Decisions)
            {
                int done = 0;
                var missing = list == null ? null : new List<string>();
                for (int i = 0; i < _eraPicks.Length; i++)
                {
                    if (_eraPicks[i] >= 0) done++;
                    else if (missing != null)
                    {
                        int day = EraDecision.DayOf(i);
                        missing.Add("第 " + day + " 日" + (day < RunDay ? "错过" : day == RunDay ? "待答" : "待开启"));
                    }
                }
                met &= done == _eraPicks.Length;
                list?.Add(new ChapterGoal("剧情决定", done + " / " + _eraPicks.Length, "第 " + EraDecision.DaysText + " 日",
                    done == _eraPicks.Length, string.Join("、", missing)));
            }
            if (rules.Reserve)
            {
                if (HouseholdReserve == Money.Zero)
                {
                    met = false;
                    list?.Add(new ChapterGoal("家庭现金", HouseholdCash.ToYuanString(), "首日选定", false,
                        RunDay > 1 ? "未约定储备" : "请先决定留多少现金"));
                }
                else Amount("家庭现金", HouseholdCash, HouseholdReserve);
            }
            if (rules.Verdict)
            {
                bool passed = rules.CorrectVerdict ? Solved : Verdict.HasValue;
                met &= passed;
                if (list != null)
                {
                    bool announced = Clues.Count >= 4;
                    string state = CaseWaived ? "已放弃" : !Verdict.HasValue ? (announced ? "逾期" : "未提交")
                        : !announced ? "已提交" : Solved ? "正确" : "错误";
                    string reason = CaseWaived ? "本局已放弃核查" : !announced ? (Verdict.HasValue ? "等待公告" : "去手记提交")
                        : Verdict.HasValue ? "判断与公告不符" : "错过公告前的提交期限";
                    list.Add(new ChapterGoal("调查判断", state, "第 5 日 10:30 前提交" + (rules.CorrectVerdict ? "并答对" : ""),
                        passed, reason));
                }
            }
            return met;
        }

        public string ChapterOutcome
        {
            get
            {
                if (Chapter == null) return "";
                if (ReachedTarget) return FinishedEarly ? "完整达成 · 提前结算" : "完整达成";
                if (Goals.Decisions && CheckChapter(financesOnly: true))
                    return Finished ? "保底结局 · 守住资金" : "资金目标已达 · 剧情待完成";
                return Finished ? "未达成" : "目标进行中";
            }
        }

        internal CommandResult FinishChapterEarly()
        {
            if (!CanFinishEarly) return CommandResult.Fail("完整目标尚未满足，或本章已经结算");
            Note(new FinishEarlyCommand());
            if (Phase == SessionPhase.Trading)
            {
                // 不能调用 EnterReview 或快进到日末，否则会多走行情、重复结息或发薪。
                _orders.CancelAll(this);
                foreach (var fill in _orders.TodayFills)
                    fill.DayClose = FindBook(fill.Ticker)?.Engine.Prices.Last;
                ClosingEquity.Add(Equity());
                Phase = SessionPhase.Review;
            }
            FinishedEarly = true;
            return CommandResult.Success("已按 " + Clock.TimeText + " 的报价结算，未成交委托已撤销。");
        }
    }
}
