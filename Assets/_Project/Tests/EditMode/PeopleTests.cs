using System.IO;
using NUnit.Framework;
using StockSim.Core;
using UnityEngine;

namespace StockSim.Tests
{
    public class PeopleTests
    {
        [Test]
        public void Integrity_IsHidden_UntilResearch()
        {
            Executive ceo = new Executive("顾承川", "首席执行官", 27, "临江精密");
            Assert.IsFalse(ceo.IsRevealed);

            int leaked = 123;
            Assert.IsFalse(ceo.TryGetIntegrity(out leaked));
            Assert.AreEqual(0, leaked);
            Assert.AreEqual("顾承川", ceo.Name);
            Assert.AreEqual("首席执行官", ceo.Position);

            ceo.Reveal();
            Assert.IsTrue(ceo.IsRevealed);
            Assert.IsTrue(ceo.TryGetIntegrity(out int integrity));
            Assert.AreEqual(27, integrity);

            ceo.Reveal();
            Assert.IsTrue(ceo.TryGetIntegrity(out integrity));
            Assert.AreEqual(27, integrity);
        }

        [Test]
        public void Fire_CutsCapacity_ProfitFalls_ThenDurationEnds()
        {
            OperatingModel model = Plant();
            long baseline = model.Profit.Units;
            Assert.AreEqual(Money.FromYuan(10000).Units, model.Revenue.Units);
            Assert.AreEqual(Money.FromYuan(7000).Units, baseline);
            Assert.AreEqual(model.Volume * model.UnitPrice.Units, model.Revenue.Units);
            Assert.AreEqual(model.Revenue.Units - model.Cost.Units - model.Expense.Units, model.Profit.Units);

            ShadowReport frozen = ShadowReport.Freeze(model);
            Assert.AreEqual(7000, frozen.MarginBps);

            // 火灾：产能 −50%，持续 3 天。成本费用不动，销量被产能卡住。
            model.Apply(OperatingIndicator.Capacity, -5000, 3);
            Assert.AreEqual(500, model.Capacity);
            Assert.AreEqual(500, model.Volume);
            Assert.AreEqual(Money.FromYuan(2000).Units, model.Cost.Units);
            Assert.AreEqual(Money.FromYuan(1000).Units, model.Expense.Units);
            Assert.AreEqual(Money.FromYuan(5000).Units, model.Revenue.Units);
            Assert.AreEqual(Money.FromYuan(2000).Units, model.Profit.Units);
            Assert.Less(model.Profit.Units, baseline);
            Assert.AreEqual(baseline, frozen.Profit.Units);
            Assert.AreEqual(Money.FromYuan(10000).Units, frozen.Revenue.Units);

            model.TickDay();
            model.TickDay();
            Assert.AreEqual(Money.FromYuan(2000).Units, model.Profit.Units);

            model.TickDay();
            Assert.AreEqual(1000, model.Capacity);
            Assert.AreEqual(1000, model.Volume);
            Assert.AreEqual(baseline, model.Profit.Units);

            ShadowReport restored = ShadowReport.Freeze(model);
            Assert.AreEqual(frozen.Profit.Units, restored.Profit.Units);
            Assert.AreEqual(frozen.MarginBps, restored.MarginBps);
        }

        [Test]
        public void Shocks_RestoreOnlyTheirOwnDelta()
        {
            OperatingModel model = Plant();
            model.Apply(OperatingIndicator.Capacity, -2000, 1);
            model.Apply(OperatingIndicator.Capacity, -3000, 2);
            Assert.AreEqual(500, model.Capacity);
            Assert.AreEqual(Money.FromYuan(2000).Units, model.Profit.Units);

            model.TickDay();
            Assert.AreEqual(700, model.Capacity);
            Assert.AreEqual(Money.FromYuan(4000).Units, model.Profit.Units);

            model.TickDay();
            Assert.AreEqual(1000, model.Capacity);
            Assert.AreEqual(Money.FromYuan(7000).Units, model.Profit.Units);
        }

        [Test]
        public void Distort_RaisesProfit_OnlyBelow40()
        {
            ShadowReport report = new ShadowReport(Money.FromYuan(10000), Money.FromYuan(1000));
            Executive honest = new Executive("温知衡", "首席执行官", 40);
            Executive crooked = new Executive("顾承川", "首席执行官", 39);
            Assert.IsFalse(crooked.IsRevealed);

            for (ulong seed = 1; seed <= 24; seed++)
            {
                PcgRandom honestRandom = new PcgRandom(seed);
                PcgRandom untouched = honestRandom;
                ShadowReport clean = honest.Distort(report, ref honestRandom);
                Assert.AreEqual(report.Profit.Units, clean.Profit.Units);
                Assert.AreEqual(report.Revenue.Units, clean.Revenue.Units);
                Assert.AreEqual(report.MarginBps, clean.MarginBps);
                Assert.AreEqual(untouched.NextUInt(), honestRandom.NextUInt());

                PcgRandom crookedRandom = new PcgRandom(seed);
                long originalProfit = report.Profit.Units;
                ShadowReport dirty = crooked.Distort(report, ref crookedRandom);
                Assert.AreEqual(report.Revenue.Units, dirty.Revenue.Units);
                Assert.Greater(dirty.Profit.Units, originalProfit);
                Assert.Greater(dirty.MarginBps, report.MarginBps);
                Assert.AreEqual(originalProfit, report.Profit.Units);
            }

            Assert.IsFalse(crooked.TryGetIntegrity(out int leaked));
            Assert.AreEqual(0, leaked);

            Executive cleanBoard = new Executive("沈纸年", "董事长", 100);
            PcgRandom boardRandom = new PcgRandom(7);
            ShadowReport boardReport = cleanBoard.Distort(report, ref boardRandom);
            Assert.AreEqual(report.Profit.Units, boardReport.Profit.Units);

            Executive severe = new Executive("乔晚灯", "首席财务官", 0);
            PcgRandom severeRandom = new PcgRandom(7);
            ShadowReport cooked = severe.Distort(report, ref severeRandom);
            Assert.Greater(cooked.Profit.Units, report.Profit.Units);
        }

        [Test]
        public void Distort_SameSeed_SameProfit()
        {
            ShadowReport report = new ShadowReport(Money.FromYuan(8000), Money.FromYuan(500));
            Executive first = new Executive("顾承川", "首席执行官", 12, "临江精密");
            Executive second = new Executive("顾承川", "首席执行官", 12, "临江精密");

            PcgRandom leftRandom = new PcgRandom(20260318UL);
            PcgRandom rightRandom = new PcgRandom(20260318UL);
            ShadowReport left = first.Distort(report, ref leftRandom);
            ShadowReport right = second.Distort(report, ref rightRandom);
            Assert.AreEqual(left.Revenue.Units, right.Revenue.Units);
            Assert.AreEqual(left.Profit.Units, right.Profit.Units);
            Assert.AreEqual(left.MarginBps, right.MarginBps);
            Assert.Greater(left.Profit.Units, report.Profit.Units);

            bool varied = false;
            for (ulong seed = 1; seed <= 24; seed++)
            {
                PcgRandom again = new PcgRandom(20260318UL);
                ShadowReport repeat = first.Distort(report, ref again);
                Assert.AreEqual(left.Profit.Units, repeat.Profit.Units);

                PcgRandom otherRandom = new PcgRandom(seed);
                ShadowReport other = second.Distort(report, ref otherRandom);
                if (other.Profit.Units != left.Profit.Units)
                    varied = true;
            }

            Assert.IsTrue(varied);
        }

        [Test]
        public void Margin_UsesIntegerBps()
        {
            ShadowReport report = new ShadowReport(Money.FromUnits(3), Money.FromUnits(1));
            Assert.AreEqual((int)Money.DivRound(10000L, 3L), report.MarginBps);
            Assert.AreEqual(3333, report.MarginBps);
        }

        [Test]
        public void SampleFile_LoadsLinjiangCeo_IntegrityHiddenUntilReveal()
        {
            string path = Path.Combine(Application.dataPath, "_Project", "Data", "people", "sample.json");
            ExecutiveRoster roster = ExecutiveRoster.ReadFile(path);
            Assert.AreEqual("临江精密", roster.CompanyName);
            Assert.AreEqual("LJ001", roster.Ticker);
            Assert.AreEqual(1, roster.Executives.Count);

            Executive ceo = roster.Executives[0];
            Assert.AreEqual("顾承川", ceo.Name);
            Assert.AreEqual("首席执行官", ceo.Position);
            Assert.AreEqual("临江精密", ceo.CompanyName);
            Assert.IsFalse(ceo.TryGetIntegrity(out int hidden));
            Assert.AreEqual(0, hidden);

            ceo.Reveal();
            Assert.IsTrue(ceo.TryGetIntegrity(out int integrity));
            Assert.AreEqual(27, integrity);
            Assert.Less(integrity, Executive.FraudThreshold);
        }

        static OperatingModel Plant()
        {
            return new OperatingModel(
                1000,
                Money.FromYuan(10),
                Money.FromYuan(2000),
                Money.FromYuan(1000),
                1000);
        }
    }
}
