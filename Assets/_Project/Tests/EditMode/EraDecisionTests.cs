using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StockSim.Core;
using UnityEngine;

namespace StockSim.Tests
{
    public sealed class EraDecisionTests
    {
        static SimConfig Config() => SimConfig.Load(Path.Combine(Application.dataPath, "_Project", "Data"));

        static GameSimulation Launch(string id, bool campaign = true)
        {
            var config = Config();
            config.Seed = 5;
            config.CampaignV3 = campaign;
            config.Investigation = !campaign; // 新章节自行开启，旧版按存档选择。
            config.Chapters.Single(c => c.Id == id).Apply(config);
            DifficultyPreset.Apply(config, DifficultyPreset.Standard);
            return GameSimulation.Start(config);
        }

        static GameSimulation Reload(GameSimulation live)
        {
            var save = SaveData.Parse(live.Capture(DifficultyPreset.Standard, false, "era").ToJson());
            var config = Config();
            GameSimulation.PrepareConfig(config, save);
            return GameSimulation.Restore(config, save);
        }

        static void SellOpeningHoldings(GameSimulation sim)
        {
            foreach (string ticker in new[] { "SC01", "SC02" })
            {
                Assert.IsTrue(sim.SwitchStock(ticker).Ok);
                Assert.IsTrue(sim.PlaceOrder(Side.Sell, OrderType.Market, sim.Account.Position.Quantity, 0).Ok);
            }
            Assert.GreaterOrEqual(sim.ChapterTurnoverUnits, sim.ChapterRequiredTurnoverUnits);
        }

        static void Day(GameSimulation sim, int day)
        {
            while (sim.RunDay < day) Assert.IsTrue(sim.AdvanceToNextOpen());
        }

        static void Choose(GameSimulation sim, int stage, int option)
        {
            Assert.AreEqual(stage, sim.CurrentDecision.Stage);
            var command = new EraDecisionCommand(stage, option);
            Assert.IsTrue(command.Apply(sim).Ok);
            Assert.IsFalse(command.Apply(sim).Ok, "同一份决定不可提交两次");
            Assert.IsFalse(sim.PendingDecision);
        }

        [Test]
        public void FiveEras_MakeFifteenDifferentDecisionsAndPublishBothBranches()
        {
            var titles = new HashSet<string>();
            foreach (string id in new[] { "1929", "2009", "2017", "2000", "2100" })
            {
                var releases = new HashSet<string>();
                foreach (int side in new[] { 0, 1 })
                {
                    var sim = Launch(id);
                    Assert.IsTrue(sim.Investigation);
                    Assert.IsFalse(new EraDecisionCommand(1, 0).Apply(sim).Ok);
                    Assert.IsFalse(new EraDecisionCommand(0, 2).Apply(sim).Ok);
                    for (int k = 0; k < 3; k++)
                    {
                        Day(sim, new[] { 1, 3, 7 }[k]);
                        var card = sim.CurrentDecision;
                        Assert.AreEqual(sim.RunDay, card.Day);
                        if (side == 0) Assert.IsTrue(titles.Add(card.Title), id);
                        Assert.AreNotEqual(card.ChoiceA, card.ChoiceB);
                        Assert.AreNotEqual(card.ResultA, card.ResultB);
                        Choose(sim, k, side);
                        StringAssert.Contains(side == 0 ? card.ChoiceA : card.ChoiceB, sim.StorySummary);
                        Assert.IsTrue(sim.AdvanceToNextOpen());
                        sim.RunToReview();
                        var news = sim.NewsTape.Single(n => n.ArchetypeId == "era:" + id + ":" + k + ":" + side);
                        Assert.AreEqual(1, news.AffectedCount, news.Headline);
                        Assert.AreNotEqual(0, news.FairDeltaBps);
                        Assert.IsTrue(releases.Add(news.Headline), news.Headline);
                    }
                    Assert.AreEqual(3, sim.CommandLog.Count(c => c.Command is EraDecisionCommand));
                    Assert.IsFalse(sim.ReachedTarget, "故事分支不能代替成交条件");
                }
            }
            Assert.AreEqual(15, titles.Count);
        }

        [Test]
        public void Railway_OneShareShowsExactShortfallAndLiquidatingAloneOnlyProtectsCapital()
        {
            var sim = Launch("1929");
            Assert.IsTrue(sim.PlaceOrder(Side.Sell, OrderType.Market, 1, 0).Ok);
            var turnover = sim.ChapterGoals.Single(g => g.Title == "累计成交额");
            Assert.IsFalse(turnover.Met);
            StringAssert.Contains("20000.00", sim.Chapter.Requirements(true));
            StringAssert.Contains("20%", turnover.Required);
            StringAssert.Contains((Money.FromYuan(20000) - sim.Trades.Single().Price).ToYuanString(), turnover.Reason);
            Assert.IsFalse(sim.CanDelegate);
            SellOpeningHoldings(sim);
            Assert.IsTrue(sim.CanDelegate);
            Assert.IsFalse(new FinishEarlyCommand().Apply(sim).Ok);
            Day(sim, 12);
            sim.RunToReview();
            StringAssert.Contains("保底", sim.ChapterOutcome);
            StringAssert.Contains("错过", sim.ChapterGoals.Single(g => g.Title == "剧情决定").Reason);
            StringAssert.Contains("松岭铁路", sim.EraEpilogue);
            Assert.IsFalse(sim.ReachedTarget);
        }

        [Test]
        public void Railway_HouseholdPledgeUsesAvailableCashAndReviewSettlementDoesNotCloseTwice()
        {
            var sim = Launch("1929");
            Choose(sim, 0, 0);
            SellOpeningHoldings(sim);
            Assert.AreEqual(Money.FromYuan(30000), sim.HouseholdReserve);
            Day(sim, 3);
            Choose(sim, 1, 1);
            Day(sim, 7);
            Choose(sim, 2, 1);
            Assert.IsFalse(sim.CanFinishEarly, "第七日：决定后果与第三条主线尚未落地，剧情未落幕");
            long price = sim.Market.Prices.Last.Units - sim.Rules.TickUnits;
            int quantity = (int)(Money.FromYuan(80000).Units / price);
            Assert.IsTrue(sim.PlaceOrder(Side.Buy, OrderType.Limit, quantity, price).Ok);
            Assert.IsFalse(sim.ChapterGoals.Single(g => g.Title == "家庭现金").Met);
            Assert.IsFalse(sim.CanFinishEarly);
            Assert.IsTrue(sim.CancelOrder(sim.OpenOrders.Single().Id).Ok);
            sim.RunToReview();
            Assert.IsFalse(new FinishEarlyCommand().Apply(sim).Ok, "第七日结算仍被剧情落幕拦截");
            Day(sim, 9);
            sim.RunToReview();
            Assert.IsTrue(sim.NewsTape.Any(n => n.ArchetypeId == "era:1929:2:1"), "已亲眼看到最后决定的市场后果");
            Assert.IsTrue(new FinishEarlyCommand().Apply(sim).Ok);
            Assert.AreEqual(9, sim.ClosingEquity.Count);
            StringAssert.Contains("家庭储备", sim.EraEpilogue);
            StringAssert.Contains("以货抵欠", sim.EraEpilogue);
            var back = Reload(sim);
            Assert.IsTrue(back.FinishedEarly);
            Assert.AreEqual(sim.EraEpilogue, back.EraEpilogue);
            CollectionAssert.AreEqual(sim.ClosingEquity, back.ClosingEquity);
        }

        [Test]
        public void RefundInvestigation_OnlyCorrectVerdictCanFinishAndIntradaySnapshotReplays()
        {
            int solved = 0;
            foreach (bool vote in new[] { true, false })
            {
                var sim = Launch("2017");
                Choose(sim, 0, 1);
                SellOpeningHoldings(sim);
                Day(sim, 3);
                Choose(sim, 1, 0);
                Day(sim, 4);
                Assert.IsTrue(sim.FileVerdict(vote).Ok);
                Assert.IsFalse(sim.ChapterGoals.Single(g => g.Title == "调查判断").Met);
                Day(sim, 7);
                if (!sim.Solved) StringAssert.Contains("撤版", sim.CurrentDecision.Title);
                Choose(sim, 2, 0);
                Assert.IsTrue(sim.CanDelegate);
                Assert.IsFalse(sim.ReachedTarget, "第七日：决定后果与第三条主线尚未落地，剧情未落幕");
                if (!sim.Solved)
                {
                    Assert.IsFalse(new FinishEarlyCommand().Apply(sim).Ok);
                    Day(sim, 12);
                    sim.RunToReview();
                    Assert.IsFalse(sim.ReachedTarget);
                    StringAssert.Contains("不符", sim.ChapterGoals.Single(g => g.Title == "调查判断").Reason);
                    StringAssert.Contains("更正", sim.EraEpilogue);
                    continue;
                }
                solved++;
                // 推进到剧情落幕：2017 的决定后果与第三条主线都在第 8 日
                int beatGuard = 0;
                while (!sim.CanFinishEarly && beatGuard++ < 20000)
                {
                    if (sim.Phase == SessionPhase.Trading) sim.Tick();
                    else Assert.IsTrue(sim.AdvanceToNextOpen());
                }
                Assert.IsTrue(sim.CanFinishEarly, "主线全部落地后应能提前结算");
                Assert.GreaterOrEqual(sim.RunDay, 8, "2017 第三条主线报道在第 8 日，结算不能更早");
                Assert.IsTrue(sim.NewsTape.Any(n => n.ArchetypeId == "era:2017:2:0"), "已亲眼看到最后决定的市场后果");
                Assert.IsTrue(sim.ReachedTarget, "答对调查且剧情落幕后完整达成");
                for (int i = 0; i < 10; i++) sim.Tick();
                long price = sim.Market.Prices.Last.Units - sim.Rules.TickUnits;
                Assert.IsTrue(sim.PlaceOrder(Side.Buy, OrderType.Limit, 1, price).Ok);
                Assert.AreEqual(1, sim.OpenOrders.Count);
                string time = sim.Clock.TimeText;
                Money equity = sim.Equity();
                Assert.IsTrue(new FinishEarlyCommand().Apply(sim).Ok);
                Assert.Greater(sim.CaseReward.Units, 0L, "答对案件：线人奖金应在提前收官时入账");
                equity += sim.CaseReward;
                Assert.IsFalse(new FinishEarlyCommand().Apply(sim).Ok);
                Assert.IsFalse(sim.AdvanceToNextOpen());
                Assert.AreEqual(equity, sim.Equity(), "奖励只发一次，重复提前收官不再进账");
                Assert.AreEqual(0, sim.OpenOrders.Count);
                Assert.AreEqual(time, sim.Clock.TimeText);
                Assert.AreEqual(8, sim.ClosingEquity.Count, "第 8 日盘中结算：7 个日结 + 当刻净值");
                var back = Reload(sim);
                Assert.IsTrue(back.Finished && back.FinishedEarly && back.ReachedTarget);
                Assert.AreEqual(time, back.Clock.TimeText);
                Assert.AreEqual(equity, back.Equity());
                Assert.AreEqual(sim.StorySummary, back.StorySummary);
                Assert.AreEqual(sim.EraEpilogue, back.EraEpilogue);
                CollectionAssert.AreEqual(sim.ClosingEquity, back.ClosingEquity);
                CollectionAssert.AreEqual(sim.NewsTape.Select(n => n.Headline), back.NewsTape.Select(n => n.Headline));
            }
            Assert.AreEqual(1, solved);
        }

        [Test]
        public void PreviousVersion_KeepsSubmissionOnlyRuleAndNoDecisions()
        {
            var sim = Launch("2017", false);
            Assert.IsFalse(sim.PendingDecision);
            SellOpeningHoldings(sim);
            Day(sim, 2);
            Assert.IsTrue(sim.FileVerdict(true).Ok);
            Assert.IsTrue(sim.ReachedTarget);
            Assert.IsFalse(sim.CanFinishEarly);
            var back = Reload(sim);
            Assert.IsFalse(back.CampaignV3);
            Assert.IsTrue(back.ReachedTarget);
            Assert.IsFalse(back.PendingDecision);
            Assert.AreEqual(sim.Equity(), back.Equity());
        }
    }
}
