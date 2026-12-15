using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    /// <summary>打工岗位。每个交易日收盘发一次工资。</summary>
    public sealed class JobOffer
    {
        public string Id;
        public string Name;
        public Money Wage;
        public CreditGrade MinCredit;
        public string Note;
    }

    /// <summary>
    /// 自营交易公司考核：公司把一笔本金借给你，在期限内赚到目标且回撤不超线就算通过。
    /// 通过后按分成拿利润，信用升一档；失败时亏损先由公司本金承担。
    /// </summary>
    public sealed class PropFirm
    {
        public string Id;
        public string Name;
        public Money Stake;
        public Money Fee;
        public int TargetBps;
        public int MaxDrawdownBps;
        public int Days;
        public int SplitBps;
        public string Requires;
    }

    public sealed class LoanTerms
    {
        public string Name = "民间借贷";
        public readonly Dictionary<CreditGrade, Money> Limits = new Dictionary<CreditGrade, Money>();
        public int DailyBps = 30;
        public int Days = 30;

        public Money LimitFor(CreditGrade grade)
        {
            return Limits.TryGetValue(grade, out Money limit) ? limit : Money.Zero;
        }
    }

    public sealed class ContestTerms
    {
        public string Name = "实盘赛";
        public Money Fee;
        public int Days = 10;
        public int Field = 50;
        public readonly List<Money> Prizes = new List<Money>();
    }

    public sealed class ComebackRules
    {
        public readonly List<JobOffer> Jobs = new List<JobOffer>();
        public readonly List<PropFirm> Firms = new List<PropFirm>();
        public LoanTerms Loan = new LoanTerms();
        public ContestTerms Contest = new ContestTerms();

        public static ComebackRules Empty()
        {
            return new ComebackRules();
        }

        public static ComebackRules Read(JsonValue root)
        {
            var rules = new ComebackRules();
            if (root.Has("jobs"))
            {
                List<JsonValue> jobs = root.Require("jobs").Array;
                for (int i = 0; i < jobs.Count; i++)
                {
                    JsonValue item = jobs[i];
                    rules.Jobs.Add(new JobOffer
                    {
                        Id = item.Require("id").AsString(),
                        Name = item.Require("name").AsString(),
                        Wage = Money.FromUnits(item.Require("wageUnits").AsLong()),
                        MinCredit = Grade(item.Has("minCredit") ? item.Require("minCredit").AsString() : "D"),
                        Note = item.Has("note") ? item.Require("note").AsString() : ""
                    });
                }
            }
            if (root.Has("firms"))
            {
                List<JsonValue> firms = root.Require("firms").Array;
                for (int i = 0; i < firms.Count; i++)
                {
                    JsonValue item = firms[i];
                    rules.Firms.Add(new PropFirm
                    {
                        Id = item.Require("id").AsString(),
                        Name = item.Require("name").AsString(),
                        Stake = Money.FromUnits(item.Require("stakeUnits").AsLong()),
                        Fee = Money.FromUnits(item.Require("feeUnits").AsLong()),
                        TargetBps = item.Require("targetBps").AsInt(),
                        MaxDrawdownBps = item.Require("maxDrawdownBps").AsInt(),
                        Days = item.Require("days").AsInt(),
                        SplitBps = item.Require("splitBps").AsInt(),
                        Requires = item.Has("requires") ? item.Require("requires").AsString() : ""
                    });
                }
            }
            if (root.Has("loan"))
            {
                JsonValue loan = root.Require("loan");
                rules.Loan.Name = loan.Require("name").AsString();
                rules.Loan.DailyBps = loan.Require("dailyBps").AsInt();
                rules.Loan.Days = loan.Require("days").AsInt();
                foreach (KeyValuePair<string, JsonValue> pair in loan.Require("limits").Object)
                    rules.Loan.Limits[Grade(pair.Key)] = Money.FromUnits(pair.Value.AsLong());
            }
            if (root.Has("contest"))
            {
                JsonValue contest = root.Require("contest");
                rules.Contest.Name = contest.Require("name").AsString();
                rules.Contest.Fee = Money.FromUnits(contest.Require("feeUnits").AsLong());
                rules.Contest.Days = contest.Require("days").AsInt();
                rules.Contest.Field = contest.Require("field").AsInt();
                List<JsonValue> prizes = contest.Require("prizes").Array;
                for (int i = 0; i < prizes.Count; i++)
                    rules.Contest.Prizes.Add(Money.FromUnits(prizes[i].AsLong()));
            }
            return rules;
        }

        public JobOffer FindJob(string id)
        {
            for (int i = 0; i < Jobs.Count; i++)
            {
                if (Jobs[i].Id == id)
                    return Jobs[i];
            }
            return null;
        }

        public PropFirm FindFirm(string id)
        {
            for (int i = 0; i < Firms.Count; i++)
            {
                if (Firms[i].Id == id)
                    return Firms[i];
            }
            return null;
        }

        public static CreditGrade Grade(string text)
        {
            switch (text)
            {
                case "A":
                    return CreditGrade.A;
                case "B":
                    return CreditGrade.B;
                case "C":
                    return CreditGrade.C;
                default:
                    return CreditGrade.D;
            }
        }
    }

    /// <summary>考核进行中的状态。</summary>
    public sealed class Challenge
    {
        public PropFirm Firm;
        public Money OwnEquity;
        public Money StartEquity;
        public Money PeakEquity;
        public int DaysLeft;
        /// <summary>考核期间从外面进出的钱（工资、奖金、借款、还款），不算交易收益。</summary>
        public Money Outside;
    }

    public readonly struct ContestStanding
    {
        public readonly string Name;
        public readonly int ReturnBps;
        public readonly bool IsPlayer;
        public ContestStanding(string name, int returnBps, bool isPlayer)
        {
            Name = name;
            ReturnBps = returnBps;
            IsPlayer = isPlayer;
        }
    }

    /// <summary>比赛进行中的状态。</summary>
    public sealed class ContestEntry
    {
        public Money StartEquity;
        public int DaysLeft;
        public int TotalDays;
        public int StartDay;
    }

    /// <summary>重新赚本金这一块的全部状态：工作、考核、借贷、比赛。</summary>
    public sealed class ComebackState
    {
        public JobOffer Job;
        public int Satisfaction = 60;
        public int DutyDay = -1;
        public int BlockedThrough = -1;
        public string FiredFrom = "";
        public Money ShiftBonus;
        public string ShiftReport = "";
        public Challenge Challenge;
        public ContestEntry Contest;
        public Money LoanDebt;
        public int LoanDaysLeft;
        public bool LoanOverdue;
        public bool EverBorrowed;
        public readonly List<string> PassedFirms = new List<string>();
        public int ContestsWon;
        public int GoodShifts;
        public Money Earned;

        public bool Passed(string firmId)
        {
            return string.IsNullOrEmpty(firmId) || PassedFirms.Contains(firmId);
        }

        /// <summary>
        /// 比赛结算：用种子生成其他选手的收益，返回名次（1 起）。
        /// 选手收益是 4 个 ±6% 均匀数之和，大致是 ±12% 的钟形分布。
        /// </summary>
        public static int ContestRank(int myReturnBps, int field, ulong seed)
        {
            var rng = new PcgRandom(seed);
            int rank = 1;
            for (int i = 0; i < field - 1; i++)
            {
                int bps = 0;
                for (int k = 0; k < 4; k++)
                    bps += rng.Range(-600, 601);
                if (bps > myReturnBps)
                    rank++;
            }
            return rank;
        }

        static readonly string[] RivalNames = { "短线游资 · 林骁", "量化私募 · 深蓝七号", "价值老将 · 陈伯", "波动猎手 · 苏岚", "民间黑马 · 阿哲" };

        /// <summary>生成实盘赛期间每日实时演进的对手榜单，用于生涯页即时追踪排名。</summary>
        public static List<ContestStanding> LiveBoard(int myReturnBps, int elapsedDays, ulong seed)
        {
            var rows = new List<ContestStanding>(RivalNames.Length + 1);
            int days = Math.Max(1, elapsedDays);
            for (int i = 0; i < RivalNames.Length; i++)
            {
                var rng = new PcgRandom(seed ^ ((ulong)(i + 1) * 0x9E3779B97F4A7C15UL));
                int bps = 0;
                for (int d = 0; d < days; d++)
                    bps += rng.Range(-220, 265);
                rows.Add(new ContestStanding(RivalNames[i], bps, false));
            }
            rows.Add(new ContestStanding("你（当前账号）", myReturnBps, true));
            rows.Sort((a, b) => b.ReturnBps.CompareTo(a.ReturnBps));
            return rows;
        }

        public static CreditGrade Better(CreditGrade grade)
        {
            switch (grade)
            {
                case CreditGrade.D:
                    return CreditGrade.C;
                case CreditGrade.C:
                    return CreditGrade.B;
                default:
                    return CreditGrade.A;
            }
        }

        public static int Bps(Money part, Money whole)
        {
            if (whole.Units == 0)
                return 0;
            return (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, part.Units * 10000L / whole.Units));
        }
    }
}
