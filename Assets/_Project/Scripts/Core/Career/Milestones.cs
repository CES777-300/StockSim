using System.Collections.Generic;

namespace StockSim.Core
{
    /// <summary>一局里的统计，用来判成就和结局。由界面层每天收盘和每次成交后更新。</summary>
    public sealed class RunStats
    {
        public int StartDay;
        public Money PeakEquity;
        public readonly HashSet<string> TradedExchanges = new HashSet<string>();
        public int Fills;
        public int Researches;
        public bool EverBankrupt;
        public bool EverJailed;
        public bool EverLiquidated;
        public bool ProfitableDay;

        public void Observe(GameSimulation sim)
        {
            Money equity = sim.Equity();
            if (equity.Units > PeakEquity.Units)
                PeakEquity = equity;
            if (sim.Career.Bankrupt)
                EverBankrupt = true;
            if (sim.Career.Imprisoned)
                EverJailed = true;
            if (sim.Liquidations > 0)
                EverLiquidated = true;
        }
    }

    public sealed class MilestoneText
    {
        public string Id;
        public string Name;
        public string Text;
    }

    /// <summary>成就和结局的判定。名字和文案在 Data/milestones.json。</summary>
    public static class Milestones
    {
        public const long Freedom = 100000000L * Money.UnitsPerYuan;
        public const long Abroad = 10000000L * Money.UnitsPerYuan;
        public const int OrdinaryDays = 1250;

        public static readonly string[] AchievementIds =
        {
            "first_fill", "first_research", "ten_percent", "double", "million", "ten_million", "five_exchanges",
            "foreign_card", "emigrate", "credit_card", "bankrupt", "jailed", "free_again", "back_from_ruin",
            "prop_1", "prop_all", "contest_prize", "liquidated", "loan_cleared", "one_year", "watch_short",
            "shorted", "museum_three", "era_all", "theme_all", "chapters_all"
        };

        public static readonly string[] EndingIds = { "freedom", "comeback", "abroad", "desk", "ordinary", "iron_bars", "wiped_out", "historian" };

        /// <summary>章节通关成就是跨局的，按档案里的通关记录和章节清单判定。</summary>
        public static List<string> ChapterAchieved(Profile profile, IReadOnlyList<Scenario> chapters)
        {
            int era = 0, eraTotal = 0, theme = 0, themeTotal = 0;
            CountChapters(profile, chapters, ref era, ref eraTotal, ref theme, ref themeTotal);
            var hits = new List<string>();
            void Hit(string id, bool when)
            {
                if (when && !profile.Achievements.Contains(id))
                    hits.Add(id);
            }
            Hit("era_all", eraTotal > 0 && era >= eraTotal);
            Hit("theme_all", themeTotal > 0 && theme >= themeTotal);
            Hit("chapters_all", eraTotal > 0 && themeTotal > 0 && era >= eraTotal && theme >= themeTotal);
            return hits;
        }

        /// <summary>档案里的通关记录覆盖了全部章节（年代 + 专题）。</summary>
        public static bool AllChaptersCleared(Profile profile, IReadOnlyList<Scenario> chapters)
        {
            int era = 0, eraTotal = 0, theme = 0, themeTotal = 0;
            CountChapters(profile, chapters, ref era, ref eraTotal, ref theme, ref themeTotal);
            return eraTotal > 0 && themeTotal > 0 && era >= eraTotal && theme >= themeTotal;
        }

        static void CountChapters(Profile profile, IReadOnlyList<Scenario> chapters,
            ref int era, ref int eraTotal, ref int theme, ref int themeTotal)
        {
            if (chapters == null)
                return;
            for (int i = 0; i < chapters.Count; i++)
            {
                bool cleared = profile.ChaptersCleared.Contains(chapters[i].Id);
                if (chapters[i].Theme)
                {
                    themeTotal++;
                    if (cleared) theme++;
                }
                else
                {
                    eraTotal++;
                    if (cleared) era++;
                }
            }
        }

        public static List<string> Achieved(GameSimulation sim, RunStats stats, Profile profile)
        {
            var hits = new List<string>();
            Money equity = sim.Equity();
            long start = sim.StartingCash.Units;
            void Hit(string id, bool when)
            {
                if (when && !profile.Achievements.Contains(id))
                    hits.Add(id);
            }

            Hit("first_fill", stats.Fills > 0);
            Hit("first_research", stats.Researches > 0);
            Hit("ten_percent", start > 0 && equity.Units * 10 >= start * 11);
            Hit("double", start > 0 && equity.Units >= start * 2);
            Hit("million", equity.Units >= 1000000L * Money.UnitsPerYuan);
            Hit("ten_million", equity.Units >= Abroad);
            Hit("five_exchanges", stats.TradedExchanges.Count >= 5);
            Hit("foreign_card", HasForeignCard(sim));
            Hit("emigrate", sim.Banking.Emigrated);
            Hit("credit_card", sim.Banking.ActiveKind == "credit" && sim.Banking.Debt.Units > 0);
            Hit("bankrupt", stats.EverBankrupt);
            Hit("jailed", stats.EverJailed);
            Hit("free_again", stats.EverJailed && !sim.Imprisoned);
            Hit("back_from_ruin", stats.EverBankrupt && !sim.Career.Bankrupt && equity.Units >= start);
            Hit("prop_1", sim.Comeback.PassedFirms.Count >= 1);
            Hit("prop_all", sim.ComebackBook.Firms.Count > 0 && sim.Comeback.PassedFirms.Count >= sim.ComebackBook.Firms.Count);
            Hit("contest_prize", sim.Comeback.ContestsWon > 0);
            Hit("liquidated", stats.EverLiquidated);
            Hit("loan_cleared", sim.Comeback.EverBorrowed && sim.Comeback.LoanDebt.Units == 0);
            Hit("one_year", sim.Clock.TradingDayIndex - stats.StartDay >= 250);
            Hit("watch_short", sim.Regulation != null && sim.Regulation.Attention >= 30);
            Hit("shorted", sim.Account.Position.Quantity < 0);
            Hit("museum_three", profile.Museum.Count >= 3);
            return hits;
        }

        /// <summary>这一局走到了哪个结局；还没有就返回 null。已经拿到过的结局不重复触发。chaptersAll = 档案已覆盖全部章节。</summary>
        public static string Ending(GameSimulation sim, RunStats stats, ICollection<string> reachedThisRun, bool chaptersAll = false)
        {
            Money equity = sim.Equity();
            string Pick(string id, bool when) => when && !reachedThisRun.Contains(id) ? id : null;

            return Pick("iron_bars", sim.Career.GameOver && sim.Career.Imprisoned)
                ?? Pick("wiped_out", sim.Career.GameOver && !sim.Career.Imprisoned)
                ?? Pick("freedom", equity.Units >= Freedom)
                ?? Pick("comeback", (stats.EverBankrupt || stats.EverJailed) && equity.Units >= sim.StartingCash.Units * 2)
                ?? Pick("historian", chaptersAll)
                ?? Pick("abroad", sim.Banking.Emigrated && equity.Units >= Abroad)
                ?? Pick("desk", sim.ComebackBook.Firms.Count > 0 && sim.Comeback.PassedFirms.Count >= sim.ComebackBook.Firms.Count)
                ?? Pick("ordinary", sim.Clock.TradingDayIndex - stats.StartDay >= OrdinaryDays);
        }

        public static bool EndsRun(string ending)
        {
            return ending == "iron_bars" || ending == "wiped_out";
        }

        static bool HasForeignCard(GameSimulation sim)
        {
            for (int i = 0; i < sim.Banking.Cards.Count; i++)
            {
                BankBrand bank = sim.BankBook.Find(sim.Banking.Cards[i].BankId);
                if (bank != null && bank.CountryId != "dongfang")
                    return true;
            }
            return false;
        }

        public static List<MilestoneText> Read(JsonValue root, string key)
        {
            var list = new List<MilestoneText>();
            if (!root.Has(key))
                return list;
            List<JsonValue> items = root.Require(key).Array;
            for (int i = 0; i < items.Count; i++)
            {
                list.Add(new MilestoneText
                {
                    Id = items[i].Require("id").AsString(),
                    Name = items[i].Require("name").AsString(),
                    Text = items[i].Require("text").AsString()
                });
            }
            return list;
        }
    }
}
