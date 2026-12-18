using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    /// <summary>
    /// 破产或出狱后重新赚本金：打工、自营考核、民间借贷、实盘赛，以及服刑快进。
    /// 每个交易日收盘结算一次（只在正式开局后，不在预热历史里跑）。
    /// </summary>
    public sealed partial class GameSimulation
    {
        public ComebackRules ComebackBook => _comebackRules;
        public ComebackState Comeback => _comeback;

        /// <summary>硬核模式：失败就是结局，没有打工、借贷、比赛、考核这些回本玩法。</summary>
        public bool Hardcore => _career != null && _career.Hardcore;

        const string NoComeback = "硬核模式没有回本玩法";

        public CommandResult TakeJob(string jobId)
        {
            Note(new TakeJobCommand(jobId));
            if (Hardcore)
                return CommandResult.Fail(NoComeback);
            JobOffer job = _comebackRules.FindJob(jobId);
            if (job == null)
                return CommandResult.Fail("没有这个岗位");
            if (Imprisoned)
                return CommandResult.Fail("服刑期间不能上班");
            if ((int)_career.Credit > (int)job.MinCredit)
                return CommandResult.Fail(job.Name + "要信用 " + job.MinCredit + " 以上");
            if (_comeback.FiredFrom == job.Id && _day <= _comeback.BlockedThrough)
                return CommandResult.Fail("解聘冷静期内，请先尝试其他岗位");
            if (_comeback.DutyDay == _day)
                return CommandResult.Fail("今天已执勤，请在结算后换岗");
            if (_comeback.Job?.Id != job.Id)
                _comeback.Satisfaction = 60;
            _comeback.Job = job;
            return CommandResult.Success("已上岗 · " + job.Name + (job.Id == "night_desk" && _updatedModel ? "，执勤后收盘结算，底薪 " : "，每日收盘结算，底薪 ") + job.Wage.ToYuanString() + " 元");
        }

        public CommandResult FinishShift(string jobId, int score, params int[] misprints)
        {
            return FinishShift(jobId, score, 0L, misprints);
        }

        public CommandResult FinishShift(string jobId, int score, long incomeUnits, params int[] misprints)
        {
            if (Phase != SessionPhase.Trading || Imprisoned || _comeback.Job?.Id != jobId || string.IsNullOrEmpty(jobId))
                return CommandResult.Fail("当前岗位不可执勤");
            if (_comeback.DutyDay == _day || score < 0 || score > 100)
                return CommandResult.Fail("本日班次已结束或成绩无效");
            if (!ValidProofs(jobId, score, misprints))
                return CommandResult.Fail("交班校样与成绩不一致。");
            Note(new ShiftCommand(jobId, score, incomeUnits, misprints));
            var state = _comeback;
            string jobName = state.Job.Name;
            int penalty = CareerProjects && jobId == "editor" ? EditorBonusPenalty : 0;
            state.DutyDay = _day;
            state.Satisfaction = Math.Max(0, Math.Min(100, state.Satisfaction + (score - 60) / 2));
            // 小游戏里报出来的收入是真钱：送几单得几单。封顶底薪两倍，只防伪造命令，不限制正常发挥。
            Money income = Money.FromUnits(Math.Max(0L, Math.Min(incomeUnits, state.Job.Wage.Units * 2L)));
            if (state.Satisfaction < 25)
            {
                state.FiredFrom = jobId;
                state.BlockedThrough = _day + 2;
                state.Job = null;
                state.ShiftBonus = Money.Zero;
                state.ShiftReport = "满意度低于 25，已被解聘。两个交易日后可重新应聘。";
            }
            else
            {
                // 高表现执勤发放 3 倍绩效奖金，且每累积 3 次高分执勤可修复一档信用评级。
                long mult = score >= 80 ? 3L : 1L;
                state.ShiftBonus = Money.FromUnits(state.Job.Wage.Units * state.Satisfaction * score * mult / 10000L);
                if (penalty > 0)
                    state.ShiftBonus = Money.FromUnits(state.ShiftBonus.Units * (100 - penalty) / 100);
                Money performance = state.ShiftBonus;
                state.ShiftBonus += income;
                string creditNote = "";
                if (score >= 80)
                {
                    state.GoodShifts++;
                    if (state.GoodShifts % 3 == 0 && _career.Credit != CreditGrade.A)
                    {
                        _career.Credit = ComebackState.Better(_career.Credit);
                        creditNote = "    信用修复至 " + _career.Credit;
                    }
                }
                state.ShiftReport = "满意度 " + state.Satisfaction + " / 100    底薪 " + state.Job.Wage.ToYuanString()
                    + " 元    奖金 " + performance.ToYuanString() + " 元"
                    + (income.Units > 0 ? "    跑单实收 " + income.ToYuanString() + " 元" : "")
                    + creditNote + "，收盘结算。";
            }
            if (CareerProjects)
            {
                if (penalty > 0) state.ShiftReport += " 旧稿未勘误，本班奖金扣减 " + penalty + "%。";
                if (jobId == "editor") state.ShiftReport += " " + PublishCorrections(score, misprints);
                LogCareer(jobName + "执勤 " + score + " 分。" + state.ShiftReport);
                string project = ProjectShift(jobId, score);
                if (project.Length > 0) state.ShiftReport += " " + project;
            }
            return CommandResult.Success(state.ShiftReport);
        }

        public CommandResult QuitJob()
        {
            Note(new QuitJobCommand());
            if (_comeback.Job == null)
                return CommandResult.Fail("现在没有工作");
            if (_comeback.DutyDay == _day)
                return CommandResult.Fail("请等本日工资结算后辞职");
            string name = _comeback.Job.Name;
            _comeback.Job = null;
            return CommandResult.Success("辞掉了" + name);
        }

        public CommandResult StartChallenge(string firmId)
        {
            Note(new StartChallengeCommand(firmId));
            if (Hardcore)
                return CommandResult.Fail(NoComeback);
            PropFirm firm = _comebackRules.FindFirm(firmId);
            if (firm == null)
                return CommandResult.Fail("没有这家公司");
            if (Imprisoned)
                return CommandResult.Fail("服刑期间不能参加考核");
            if (Chapter != null)
                return CommandResult.Fail("独立章节不接入外部考核资金");
            if (_comeback.Challenge != null)
                return CommandResult.Fail("已经在考核中");
            if (!_comeback.Passed(firm.Requires))
                return CommandResult.Fail("要先通过" + FirmName(firm.Requires));
            if (Account.Spendable.Units < firm.Fee.Units)
                return CommandResult.Fail("考核费不够");

            Account.Cash -= firm.Fee;
            Money own = Equity();
            Account.Cash += firm.Stake;
            Money start = Equity();
            _comeback.Challenge = new Challenge
            {
                Firm = firm,
                OwnEquity = own,
                StartEquity = start,
                PeakEquity = start,
                DaysLeft = firm.Days
            };
            return CommandResult.Success(firm.Name + "开始：公司拨了 " + firm.Stake.ToYuanString() + " 元");
        }

        public CommandResult Borrow(long amountUnits)
        {
            Note(new BorrowCommand(amountUnits));
            if (Hardcore)
                return CommandResult.Fail(NoComeback);
            if (amountUnits <= 0)
                return CommandResult.Fail("借款金额要大于 0");
            if (_comeback.LoanOverdue)
                return CommandResult.Fail("上一笔已经逾期，没人再借给你");
            Money limit = _comebackRules.Loan.LimitFor(_career.Credit);
            if (_comeback.LoanDebt.Units + amountUnits > limit.Units)
                return CommandResult.Fail("信用 " + _career.Credit + " 最多借 " + limit.ToYuanString() + " 元");
            if (_comeback.LoanDebt.Units == 0)
                _comeback.LoanDaysLeft = _comebackRules.Loan.Days;
            Money amount = Money.FromUnits(amountUnits);
            Inject(amount);
            _comeback.LoanDebt += amount;
            _comeback.EverBorrowed = true;
            return CommandResult.Success("从" + _comebackRules.Loan.Name + "借了 " + amount.ToYuanString() + " 元，" + _comeback.LoanDaysLeft + " 个交易日内还清");
        }

        public CommandResult RepayLoan()
        {
            Note(new RepayLoanCommand());
            if (_comeback.LoanDebt.Units <= 0)
                return CommandResult.Fail("没有欠款");
            long pay = Math.Min(Account.Spendable.Units, _comeback.LoanDebt.Units);
            if (pay <= 0)
                return CommandResult.Fail("没有可用现金");
            Inject(Money.FromUnits(-pay));
            _comeback.LoanDebt -= Money.FromUnits(pay);
            if (_comeback.LoanDebt.Units <= 0)
            {
                _comeback.LoanDebt = Money.Zero;
                _comeback.LoanOverdue = false;
                return CommandResult.Success("借款还清了");
            }
            return CommandResult.Success("还了 " + Money.FromUnits(pay).ToYuanString() + " 元，还欠 " + _comeback.LoanDebt.ToYuanString() + " 元");
        }

        public CommandResult JoinContest()
        {
            Note(new JoinContestCommand());
            if (Hardcore)
                return CommandResult.Fail(NoComeback);
            ContestTerms terms = _comebackRules.Contest;
            if (Imprisoned)
                return CommandResult.Fail("服刑期间不能参赛");
            if (_comeback.Contest != null)
                return CommandResult.Fail("已经在比赛中");
            if (Account.Spendable.Units < terms.Fee.Units)
                return CommandResult.Fail("报名费不够");
            Inject(Money.Zero - terms.Fee);
            _comeback.Contest = new ContestEntry { StartEquity = Equity(), DaysLeft = terms.Days, TotalDays = terms.Days, StartDay = _day };
            return CommandResult.Success("报名" + terms.Name + "，" + terms.Days + " 个交易日后按收益率排名");
        }

        /// <summary>一口气把刑期过完。市场照常运行，出来时已是一两年后。</summary>
        public CommandResult ServeSentence()
        {
            Note(new ServeSentenceCommand());
            if (!_career.Imprisoned)
                return CommandResult.Fail("没有在服刑");
            int served = 0;
            int guard = CareerState.MaxSentenceDays + 5;
            while (_career.Imprisoned && guard-- > 0)
            {
                if (Phase == SessionPhase.Trading)
                    RunToReview();
                RollToNextOpen();
                served++;
            }
            return CommandResult.Success("服刑 " + served + " 个交易日，出狱了");
        }

        void Release()
        {
            if (_regulation != null)
                _regulation.Release();
            CareerNotice = "刑满释放。东方交易所仍然禁入，现金是 0，信用 " + _career.Credit
                + "。去「生涯」页找份工作、借一笔钱，或参加自营考核，把本金赚回来。";
        }

        void TickComeback()
        {
            if (Imprisoned)
            {
                _comeback.Job = null;
                _comeback.Challenge = null;
                _comeback.Contest = null;
            }

            if (_comeback.Job != null && (!_updatedModel || _comeback.Job.Id != "night_desk" || _comeback.DutyDay == _day))
            {
                Money pay = _comeback.Job.Wage + _comeback.ShiftBonus;
                Inject(pay);
                _comeback.Earned += pay;
                _comeback.ShiftReport = _comeback.Job.Name + "上次到账 " + pay.ToYuanString() + " 元";
            }
            _comeback.ShiftBonus = Money.Zero;

            TickLoan();
            TickChallenge();
            TickContest();
            TickProject();
        }

        void TickLoan()
        {
            if (_comeback.LoanDebt.Units <= 0)
                return;
            long interest = Money.DivRound(_comeback.LoanDebt.Units * _comebackRules.Loan.DailyBps, 10000L);
            _comeback.LoanDebt += Money.FromUnits(Math.Max(1L, interest));
            if (_comeback.LoanDaysLeft > 0)
                _comeback.LoanDaysLeft--;
            if (_comeback.LoanDaysLeft > 0)
                return;

            long take = Math.Min(Math.Max(0L, Account.Spendable.Units), _comeback.LoanDebt.Units);
            Inject(Money.FromUnits(-take));
            _comeback.LoanDebt -= Money.FromUnits(take);
            if (_comeback.LoanDebt.Units <= 0)
            {
                _comeback.LoanDebt = Money.Zero;
                _comeback.LoanOverdue = false;
                CareerNotice = "催收上门，把账户里的现金划走抵了欠款。账清了，但这件事传开了。";
                return;
            }
            if (!_comeback.LoanOverdue)
            {
                _comeback.LoanOverdue = true;
                _career.Credit = CreditGrade.D;
                CareerNotice = _comebackRules.Loan.Name + "的人在楼下等你。划走了 " + Money.FromUnits(take).ToYuanString()
                    + " 元，还欠 " + _comeback.LoanDebt.ToYuanString() + " 元，信用落到 D。之后每天收盘都会来划现金。";
            }
        }

        void TickChallenge()
        {
            Challenge challenge = _comeback.Challenge;
            if (challenge == null)
                return;
            Money equity = Equity() - challenge.Outside;
            if (equity.Units > challenge.PeakEquity.Units)
                challenge.PeakEquity = equity;
            challenge.DaysLeft--;
            int drawdown = ComebackState.Bps(challenge.PeakEquity - equity, challenge.Firm.Stake);
            int gain = ComebackState.Bps(equity - challenge.StartEquity, challenge.Firm.Stake);
            if (drawdown > challenge.Firm.MaxDrawdownBps)
                SettleChallenge(false, "回撤超过 " + Percent(challenge.Firm.MaxDrawdownBps));
            else if (gain >= challenge.Firm.TargetBps)
                SettleChallenge(true, "收益达到 " + Percent(challenge.Firm.TargetBps));
            else if (challenge.DaysLeft <= 0)
                SettleChallenge(false, "期限到了，收益只有 " + Percent(gain));
        }

        void SettleChallenge(bool passed, string why)
        {
            Challenge challenge = _comeback.Challenge;
            _comeback.Challenge = null;
            LiquidateAll();
            Money profit = Equity() - challenge.Outside - challenge.OwnEquity - challenge.Firm.Stake;
            Money firmTake;
            if (passed)
            {
                Money mine = Money.FromUnits(profit.Units * challenge.Firm.SplitBps / 10000L);
                firmTake = challenge.Firm.Stake + profit - mine;
                if (!_comeback.PassedFirms.Contains(challenge.Firm.Id))
                    _comeback.PassedFirms.Add(challenge.Firm.Id);
                _career.Credit = ComebackState.Better(_career.Credit);
                _comeback.Earned += mine;
                Account.Cash -= firmTake;
                CareerNotice = challenge.Firm.Name + "通过：" + why + "。持仓已平，你分到 " + mine.ToYuanString()
                    + " 元，信用回升到 " + _career.Credit + "。";
                return;
            }
            // Losses come out of the firm's stake first; any profit short of target stays with the firm.
            long take = Math.Max(0L, challenge.Firm.Stake.Units + profit.Units);
            firmTake = Money.FromUnits(take);
            Account.Cash -= firmTake;
            CareerNotice = challenge.Firm.Name + "没过：" + why + "。持仓已平，本金退回公司。";
        }

        void TickContest()
        {
            ContestEntry entry = _comeback.Contest;
            if (entry == null)
                return;
            entry.DaysLeft--;
            if (entry.DaysLeft > 0)
                return;
            _comeback.Contest = null;
            ContestTerms terms = _comebackRules.Contest;
            int returnBps = ComebackState.Bps(Equity() - entry.StartEquity, entry.StartEquity);
            int rank = ComebackState.ContestRank(returnBps, terms.Field, Seed ^ ((ulong)_day * 0x9E3779B97F4A7C15UL));
            string text = terms.Name + "结束：收益 " + Percent(returnBps) + "，" + terms.Field + " 人里排第 " + rank + "。";
            if (rank <= terms.Prizes.Count)
            {
                Money prize = terms.Prizes[rank - 1];
                Inject(prize);
                _comeback.Earned += prize;
                _comeback.ContestsWon++;
                text += "奖金 " + prize.ToYuanString() + " 元。";
            }
            CareerNotice = text;
        }

        /// <summary>从外面进出账户的钱。考核中单独记账，不算进交易收益。</summary>
        void Inject(Money amount)
        {
            Account.Cash += amount;
            if (_comeback.Challenge != null)
                _comeback.Challenge.Outside += amount;
        }

        /// <summary>按最新价把所有持仓（包括没在看的股票）折成现金，撤掉所有委托。</summary>
        void LiquidateAll()
        {
            _orders.CancelAll(this);
            RecordAutomaticClose(ActiveTicker, Account.Position, Market.Prices.Last, Money.Zero, "考核清仓");
            ReleaseShortCollateral(Account.Position);
            Account.Cash += PositionValue(Account.Position, Market.Prices.Last);
            PosSnap.Clear(Account.Position);
            var parked = new Position();
            foreach (KeyValuePair<string, PosSnap> pair in _positions)
            {
                if (pair.Key == ActiveTicker || pair.Value.Quantity == 0)
                    continue;
                Book book = _books.Find(pair.Key);
                if (book == null)
                    continue;
                pair.Value.CopyTo(parked);
                RecordAutomaticClose(pair.Key, parked, book.Engine.Prices.Last, Money.Zero, "考核清仓");
                ReleaseShortCollateral(parked);
                Account.Cash += PositionValue(parked, book.Engine.Prices.Last);
            }
            _positions.Clear();
        }

        void ReleaseShortCollateral(Position position)
        {
            if (position.Quantity >= 0)
                return;
            Account.ReservedCash -= Money.FromUnits(position.CostUnits + position.MarginUnits);
            if (Account.ReservedCash.Units < 0)
                Account.ReservedCash = Money.Zero;
        }

        string FirmName(string id)
        {
            PropFirm firm = _comebackRules.FindFirm(id);
            return firm == null ? id : firm.Name;
        }

        static string Percent(int bps)
        {
            string sign = bps < 0 ? "-" : "";
            int abs = Math.Abs(bps);
            return sign + (abs / 100) + "." + (abs % 100).ToString("00") + "%";
        }
    }
}
