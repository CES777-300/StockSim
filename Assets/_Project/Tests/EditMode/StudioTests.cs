using System.IO;
using System.Linq;
using NUnit.Framework;
using StockSim.Core;
using UnityEngine;

namespace StockSim.Tests
{
    public sealed class StudioTests
    {
        static SimConfig Config() => SimConfig.Load(Path.Combine(Application.dataPath, "_Project", "Data"));

        static GameSimulation Launch(string id)
        {
            SimConfig config = Config();
            config.Chapters.Single(c => c.Id == id).Apply(config);
            config.Investigation = true;
            DifficultyPreset.Apply(config, DifficultyPreset.Standard);
            return GameSimulation.Start(config, false);
        }

        static GameSimulation Reload(GameSimulation live)
        {
            SaveData save = SaveData.Parse(live.Capture(DifficultyPreset.Standard, false, "studio").ToJson());
            SimConfig config = Config();
            GameSimulation.PrepareConfig(config, save);
            return GameSimulation.Restore(config, save);
        }

        [Test]
        public void EveryScenario_DeliversItsThreeStoriesAndStopsAtTheLastClose()
        {
            var chapters = Config().Chapters;
            Assert.AreEqual(5, chapters.Count(c => !c.Theme));
            // [任务 10a] 验证菜单保留二十个独立专题，逐个运行到结局。
            Assert.AreEqual(20, chapters.Count(c => c.Theme));
            Assert.AreEqual(25, chapters.Select(c => c.Id).Distinct().Count());
            foreach (var chapter in chapters)
            {
                var sim = Launch(chapter.Id);
                Assert.AreEqual(1, sim.RunDay, chapter.Title);
                Assert.AreEqual(chapter.Start.ToString(), sim.Clock.Date.ToString(), chapter.Title);
                for (int day = 1; day <= chapter.Days; day++)
                {
                    sim.RunToReview();
                    Assert.AreEqual(day, sim.RunDay, chapter.Title);
                    Assert.AreEqual(day == chapter.Days, sim.Finished, chapter.Title);
                    Assert.AreEqual(day < chapter.Days, sim.AdvanceToNextOpen(), chapter.Title);
                }
                Assert.AreEqual(4, sim.Clues.Count, chapter.Title);
                Assert.AreEqual(chapter.Days, sim.ClosingEquity.Count, chapter.Title);
                Assert.IsFalse(sim.ReachedTarget, "No fills in " + chapter.Title);
                var events = sim.NewsTape.Where(n => n.ArchetypeId.StartsWith("story:")).ToList();
                CollectionAssert.AreEqual(chapter.Events, events.Select(n => n.Headline), chapter.Title);
                for (int i = 0; i < 3; i++)
                {
                    Assert.AreEqual("SC0" + (i + 1), events[i].Ticker, chapter.Title);
                    Assert.AreEqual(1, events[i].AffectedCount, chapter.Title);
                    Assert.Greater(events[i].Before.Units, 0, chapter.Title);
                    Assert.Greater(events[i].After.Units, 0, chapter.Title);
                }
            }
        }

        [Test]
        public void InvestigationAndTwoTickers_ReplayWithoutDuplicatingTheDiary()
        {
            var sim = Launch("2017");
            Assert.IsFalse(sim.FileVerdict(true).Ok);
            for (int i = 0; i < 90; i++) sim.Tick();
            Assert.AreEqual(1, sim.Clues.Count);
            Assert.IsTrue(sim.FileVerdict(false).Ok);
            Assert.IsFalse(sim.FileVerdict(true).Ok);
            Assert.IsTrue(sim.PlaceOrder(Side.Buy, OrderType.Market, 2, 0).Ok);
            sim.Tick();
            // The 2017 custody documents concern the payment provider.
            Assert.AreEqual("SC03", sim.Clues[0].Ticker);
            Assert.IsTrue(sim.SwitchStock(sim.Clues[0].Ticker).Ok);
            Assert.IsTrue(sim.PlaceOrder(Side.Buy, OrderType.Market, 10, 0).Ok);
            sim.Tick();
            Assert.IsTrue(sim.AdvanceToNextOpen());
            var back = Reload(sim);
            Assert.AreEqual("2017", back.Chapter.Id);
            Assert.AreEqual(false, back.Verdict);
            Assert.AreEqual(sim.VerdictAt, back.VerdictAt);
            CollectionAssert.AreEqual(new[]{"SC01", "SC03"}, back.Trades.Select(f => f.Ticker));
            CollectionAssert.AreEqual(sim.Trades.Select(f => f.Context), back.Trades.Select(f => f.Context));
            Assert.IsTrue(back.Trades.All(t => !string.IsNullOrEmpty(t.Context)));
            Assert.IsTrue(back.Trades.All(t => t.DayClose.HasValue));
            Assert.AreNotEqual(back.Trades[0].DayClose, back.Trades[1].DayClose);
            CollectionAssert.AreEqual(sim.Trades.Select(f => f.DayClose), back.Trades.Select(f => f.DayClose));
            for (int i = 0; i < 4; i++)
            {
                Assert.IsTrue(sim.AdvanceToNextOpen());
                Assert.IsTrue(back.AdvanceToNextOpen());
            }
            Assert.AreEqual(4, back.Clues.Count);
            Assert.IsFalse(back.FileVerdict(true).Ok);
            Assert.AreEqual(sim.Solved, back.Solved);
            CollectionAssert.AreEqual(sim.ClosingEquity, back.ClosingEquity);
            Assert.AreEqual(sim.Equity().Units, back.Equity().Units);
        }

        [Test]
        public void SandboxOverrides_RoundTripAndChangeTheSimulation()
        {
            var settings = new SandboxSettings();
            foreach (var option in SandboxSettings.Options) settings.Overrides.Add(option.Id, 1);
            var copy = SandboxSettings.Read(JsonValue.Parse(settings.ToJson()));
            Assert.AreEqual(24, copy.Overrides.Count);
            var config = Config();
            copy.Apply(config);
            Assert.AreEqual(0, config.ResearchFee.Units);
            Assert.AreEqual(0, config.ImpactNumerator);
            Assert.AreEqual(2, config.NewsEveryDays);
            Assert.AreEqual(1500, config.EventImpulseBps);
            Assert.AreEqual(0, config.Rules.MinCommission.Units);
            Assert.AreEqual(Money.FromYuan(375), config.Comeback.FindJob("night_desk").Wage);
        }

        [Test]
        public void FinancialServices_NewsUsesServiceLanguageWithoutChangingTheAccountingModel()
        {
            var company = new NewsEntity { Company = "知港保险", Sector = "保险" };
            string headline = BusinessCopy.Story("price-war", company, "出厂价下降");
            StringAssert.Contains("平均保费", headline);
            StringAssert.DoesNotContain("出厂价", headline);
            Assert.AreEqual("服务费率", BusinessCopy.Metric("出厂价", "银行"));
            Assert.AreEqual("出厂价", BusinessCopy.Metric("出厂价", "工业制造"));
            Assert.AreEqual("服务能力", BusinessCopy.Metric("产能", "证券"));
        }

        [Test]
        public void Case_HasBothOutcomesAndTheThirdClueSupportsTheAnnouncement()
        {
            var results = new System.Collections.Generic.HashSet<bool>();
            for (ulong seed = 1; seed <= 32 && results.Count < 2; seed++)
            {
                var config = Config();
                config.Chapters[0].Apply(config);
                config.Investigation = true;
                config.Seed = seed;
                var sim = GameSimulation.Start(config);
                for (int i = 0; i < 3; i++) sim.AdvanceToNextOpen();
                Assert.AreEqual(3, sim.Clues.Count);
                // 15,000 billed less unredeemable notes must cover 12,000 debt interest.
                bool confirmed = sim.Clues[2].Headline.Contains("2000 元");
                Assert.IsTrue(sim.FileVerdict(confirmed).Ok);
                sim.AdvanceToNextOpen();
                sim.RunToReview();
                Assert.IsTrue(sim.Solved);
                results.Add(confirmed);
            }
            Assert.AreEqual(2, results.Count);
        }

        [Test]
        public void NightDesk_PaysOnlyOnceForAttendanceThenDismissesPoorPerformance()
        {
            var sim = Launch("1929");
            Assert.IsTrue(sim.TakeJob("night_desk").Ok);
            Assert.IsTrue(sim.AdvanceToNextOpen());
            Assert.AreEqual(Money.Zero, sim.Comeback.Earned);
            Assert.IsTrue(sim.FinishShift("night_desk", 100).Ok);
            Assert.IsFalse(sim.FinishShift("night_desk", 100).Ok);
            Assert.IsTrue(sim.AdvanceToNextOpen());
            Assert.AreEqual(Money.FromYuan(2550), sim.Comeback.Earned);
            sim = Reload(sim);
            Assert.AreEqual(80, sim.Comeback.Satisfaction);
            for (int i = 0; i < 2; i++)
            {
                Assert.IsTrue(sim.FinishShift("night_desk", 0).Ok);
                Assert.IsTrue(sim.AdvanceToNextOpen());
            }
            Assert.IsNull(sim.Comeback.Job);
            Assert.IsFalse(sim.TakeJob("night_desk").Ok);
            Assert.IsTrue(sim.TakeJob("rider").Ok);
        }
    }
}
