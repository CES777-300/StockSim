using System;

namespace StockSim.Core
{
    /// <summary>
    /// 一次调研的结论。分析师只看得到公开新闻，调研能看到他们看不到的东西：
    /// 下一份季报大概高还是低、管理层可不可信、加密和大宗的合理价在哪。估计有误差，信息网技能越高误差越小。
    /// </summary>
    public sealed class ResearchNote
    {
        public int Day;
        /// <summary>预计下一份季报相对一致预期的偏差（上市公司）。</summary>
        public int EarningsSurpriseBps;
        /// <summary>合理价相对现价的偏差（所有品种）。</summary>
        public int FairGapBps;
        public int ErrorBps;
        public bool BooksLookOff;
        public bool HasEarnings;
    }

    public sealed partial class GameSimulation
    {
        public const int ResearchCooldownDays = 5;

        public CommandResult Research(string ticker)
        {
            Note(new ResearchCommand(ticker));
            Book book = _books.Find(ticker);
            if (book == null)
                return CommandResult.Fail("没有这只股票");
            if (Imprisoned)
                return CommandResult.Fail("服刑期间不能调研");
            if (_day - book.ResearchDay < ResearchCooldownDays)
                return CommandResult.Fail("刚调研过，" + (ResearchCooldownDays - (_day - book.ResearchDay)) + " 个交易日后再去");
            Money fee = ResearchFee;
            if (Account.Spendable.Units < fee.Units)
                return CommandResult.Fail("调研费不够（" + fee.ToYuanString() + " 元）");

            Account.Cash -= fee;
            book.ResearchDay = _day;
            var random = new PcgRandom(book.Seed ^ (ulong)(_day + 3) * 0x94D049BB133111EBUL);
            int error = ResearchErrorBps;
            var note = new ResearchNote { Day = _day, ErrorBps = error };

            long last = book.Engine.Prices.Last.Units;
            long fairGap = last <= 0 ? 0 : (book.Engine.Prices.Fair.Units - last) * 10000L / last;
            note.FairGapBps = (int)fairGap + random.Range(-error, error + 1);

            if (book.Operations != null)
            {
                note.HasEarnings = true;
                int surprise = EarningsCalendar.SurpriseBps(book.Operations.Profit, book.ConsensusProfit);
                note.EarningsSurpriseBps = surprise + random.Range(-error, error + 1);
                for (int i = 0; i < book.People.Count; i++)
                    book.People[i].Reveal();
                Executive chief = Management.Chief0(book.People);
                // 账目疑点：造假的公司大概率露出马脚，信息网越高越容易看出来。
                bool crooked = book.FraudInflated || (chief != null && chief.TryGetIntegrity(out int integrity) && integrity < Executive.FraudThreshold);
                note.BooksLookOff = crooked && random.Range(0, 100) < 60 + _researchLevel * 13;
            }
            book.Research = note;
            return CommandResult.Success("调研完成：" + book.Name);
        }

        public Money ResearchFee => Money.FromUnits(_researchFee.Units * (4 - _researchLevel) / 4);

        public int ResearchErrorBps => Math.Max(100, _researchErrorBps * (10 - 3 * _researchLevel) / 10);

        public static string Describe(Book book)
        {
            ResearchNote note = book == null ? null : book.Research;
            if (note == null)
                return "还没调研过。";
            var text = new System.Text.StringBuilder();
            if (note.HasEarnings)
            {
                text.Append("下一份季报：");
                text.Append(Lean(note.EarningsSurpriseBps, "高于", "低于", "接近")).Append("一致预期");
                text.Append("（约 ").Append(Bps(Math.Abs(note.EarningsSurpriseBps))).Append("，误差 ±").Append(Bps(note.ErrorBps)).Append("）\n");
            }
            text.Append("合理价：").Append(Lean(note.FairGapBps, "高于", "低于", "接近")).Append("现价");
            text.Append("（约 ").Append(Bps(Math.Abs(note.FairGapBps))).Append("）");
            if (note.BooksLookOff)
                text.Append("\n账目有疑点：应收和现金流对不上。");
            return text.ToString();
        }

        static string Lean(int bps, string up, string down, string flat)
        {
            if (bps > 150)
                return up;
            if (bps < -150)
                return down;
            return flat;
        }

        static string Bps(int bps)
        {
            return (bps / 100) + "." + (bps % 100).ToString("00") + "%";
        }
    }
}
