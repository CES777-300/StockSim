using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StockSim.Core;
using UnityEngine;

namespace StockSim.Tests
{
    public sealed class CampaignRegressionTests
    {
        static SimConfig Config() => SimConfig.Load(Path.Combine(Application.dataPath, "_Project", "Data"));
        static GameSimulation Start(string id, int seed = 5)
        {
            var cfg = Config();
            cfg.Seed = (ulong)seed;
            cfg.Investigation = true;
            if (id != null) cfg.Chapters.Single(c => c.Id == id).Apply(cfg);
            DifficultyPreset.Apply(cfg, DifficultyPreset.Standard);
            return GameSimulation.Start(cfg);
        }
        static GameSimulation Restore(GameSimulation sim)
        {
            var save = SaveData.Parse(sim.Capture(DifficultyPreset.Standard, false, "test").ToJson());
            var config = Config();
            GameSimulation.PrepareConfig(config, save);
            return GameSimulation.Restore(config, save);
        }

        static void Liquidate(GameSimulation sim)
        {
            foreach (var book in sim.Books)
            {
                if (!sim.HasPosition(book.Ticker)) continue;
                Assert.IsTrue(sim.SwitchStock(book.Ticker).Ok);
                Assert.IsTrue(sim.PlaceOrder(Side.Sell, OrderType.Market, sim.Account.Position.Quantity, 0).Ok);
            }
            Assert.IsFalse(sim.Books.Any(b => sim.HasPosition(b.Ticker)));
        }

        [Test]
        public void FiveEras_TwelveSeedsEach_CashingOutAndWaitingNeverCompletesTheWholeStory()
        {
            int trials = 0, incorrect = 0;
            foreach (string id in new[] { "1929", "2009", "2017", "2000", "2100" })
            for (int seed = 1; seed <= 12; seed++)
            {
                var sim = Start(id, seed);
                Liquidate(sim);
                // Reproduce unattended play with the raw replay clock to bypass the new interactive stops.
                for (int day = 1; day <= sim.Chapter.Days; day++)
                {
                    sim.RunToReview();
                    if (id == "2017" && day == 3) Assert.IsTrue(sim.FileVerdict(true).Ok);
                    if (!sim.Finished) Assert.IsTrue(sim.AdvanceToNextOpen());
                }
                Assert.IsTrue(sim.Finished);
                Assert.IsFalse(sim.ReachedTarget, id + "/" + seed);
                Assert.IsFalse(sim.ChapterGoals.Single(g => g.Title == "剧情决定").Met);
                if (id == "2017" && !sim.Solved)
                {
                    incorrect++;
                    Assert.IsFalse(sim.ChapterGoals.Single(g => g.Title == "调查判断").Met);
                }
                trials++;
            }
            Assert.AreEqual(60, trials);
            Assert.Greater(incorrect, 0);
        }

        [Test]
        public void CashReady_DelegateStopsTwiceForDecisionsAndBeforeDisclosure_ThenSettlesOnRequest()
        {
            var sim = Start("1929");
            Liquidate(sim);
            Assert.AreEqual(JumpStop.Decision, sim.AdvancePlayer(PlayerJump.Week));
            Assert.IsFalse(sim.PlayerTick());
            Assert.IsTrue(new EraDecisionCommand(0, 0).Apply(sim).Ok);
            Assert.AreEqual(JumpStop.Decision, sim.AdvancePlayer(PlayerJump.Delegate));
            Assert.AreEqual(3, sim.RunDay);
            Assert.IsTrue(new EraDecisionCommand(1, 0).Apply(sim).Ok);
            Assert.AreEqual(JumpStop.Case, sim.AdvancePlayer(PlayerJump.Delegate));
            Assert.AreEqual("10:25", sim.Clock.TimeText);
            Assert.AreEqual(3, sim.Clues.Count);
            Assert.IsTrue(sim.MarkEvidence(2, EvidenceStance.Disputes));
            sim = Restore(sim);
            Assert.AreEqual(EvidenceStance.Disputes, sim.EvidenceAt(2));
            foreach (PlayerJump jump in System.Enum.GetValues(typeof(PlayerJump)))
                Assert.AreEqual(JumpStop.Case, sim.AdvancePlayer(jump));
            Assert.IsFalse(sim.PlayerTick());
            Assert.IsTrue(new WaiveCaseCommand().Apply(sim).Ok);
            Assert.IsFalse(sim.FileVerdict(false).Ok);
            Assert.IsFalse(sim.MarkEvidence(1, EvidenceStance.Supports));
            sim = Restore(sim);
            Assert.IsTrue(sim.CaseWaived);
            Assert.AreEqual(JumpStop.Decision, sim.AdvancePlayer(PlayerJump.Delegate));
            Assert.AreEqual(7, sim.RunDay);
            Assert.AreEqual(4, sim.Clues.Count);
            Assert.IsTrue(new EraDecisionCommand(2, 1).Apply(sim).Ok);
            Assert.IsTrue(sim.CanFinishEarly);
            Assert.IsTrue(new FinishEarlyCommand().Apply(sim).Ok);
            Assert.AreEqual(7, Restore(sim).RunDay);
            Assert.IsTrue(sim.Finished && sim.ReachedTarget);
        }

        [Test]
        public void AllThemedCases_HaveIndependentQuestionsClippingsAndFollowUps()
        {
            var questions = new HashSet<string>();
            var reports = new HashSet<string>();
            var deltas = new HashSet<string>();
            var letters = new HashSet<string>();
            foreach (var chapter in Config().Chapters.Where(c => c.Theme))
            {
                var sim = Start(chapter.Id);
                Assert.IsTrue(questions.Add(sim.CaseQuestion), chapter.Id);
                Assert.IsTrue(deltas.Add(string.Join(",", chapter.Changes)), chapter.Id);
                Assert.AreEqual(JumpStop.Case, sim.AdvancePlayer(PlayerJump.Week), chapter.Id);
                Assert.IsTrue(sim.FileVerdict(true).Ok);
                Assert.AreEqual(JumpStop.Ending, sim.AdvancePlayer(PlayerJump.Week));
                Assert.AreEqual(4, sim.Clues.Count);
                Assert.IsTrue(reports.Add(sim.Clues[2].Headline));
                Assert.IsNotEmpty(sim.CaseReview);
                Assert.IsNotEmpty(sim.CaseLetter);
                Assert.IsTrue(letters.Add(sim.CaseLetter));
                var other = Start(chapter.Id);
                Assert.AreEqual(JumpStop.Case, other.AdvancePlayer(PlayerJump.Week));
                Assert.IsTrue(other.FileVerdict(false).Ok);
                Assert.AreEqual(JumpStop.Ending, other.AdvancePlayer(PlayerJump.Week));
                Assert.IsTrue(letters.Add(other.CaseLetter));
                Assert.AreNotEqual(sim.Solved, other.Solved);
                Assert.AreEqual(3, sim.NewsTape.Count(n => n.ArchetypeId.StartsWith("chapter:")));
                Assert.AreEqual(3, sim.ReadOutlook().Count(i => i.Key.StartsWith("story:") && i.Published));
            }
            Assert.AreEqual(20, questions.Count);
        }

        [Test]
        public void Rider_25DaysWithoutOrders_WagesAreNotMentorProgress()
        {
            var sim = Start(null);
            Assert.IsTrue(sim.TakeJob("rider").Ok);
            for (int day = 1; day <= 25; day++)
            {
                sim.RunToReview();
                var review = sim.BuildReview();
                Assert.AreEqual(review.ExternalIncome, review.NetChange);
                Assert.AreEqual(Money.Zero, review.MarketChange);
                if (day < 25) Assert.IsTrue(sim.AdvanceToNextOpen());
            }
            Assert.AreEqual(0, sim.Trades.Count);
            Assert.IsFalse(sim.MentorGraduated || sim.CanGraduate);
            Assert.AreEqual(Money.Zero, sim.MentorProfit);
            StringAssert.Contains("首笔成交", sim.MentorHint);
            Assert.Greater(sim.Equity().Units, sim.StartingCash.Units);
        }

        [Test]
        public void DailyBalances_SeparateCarryCostsRealizedPnlAndAnnotations()
        {
            var sim = Start("1929");
            var opening = sim.Equity();
            Assert.IsTrue(sim.PlaceOrder(Side.Sell, OrderType.Market, 5, 0).Ok);
            var fill = sim.Trades.Single();
            Assert.IsTrue(sim.WriteTradeNote(fill.Id, "核对车站回单"));
            Assert.IsTrue(fill.ClosedPnl.HasValue);
            sim.RunToReview();
            var report = sim.BuildReview();
            Assert.AreEqual(opening, report.OpeningEquity);
            Assert.AreEqual(sim.Equity() - opening, report.NetChange);
            Assert.AreEqual(report.NetChange, report.MarketChange);
            Assert.AreEqual(fill.Fee, report.FillFees);
            Assert.AreEqual(fill.ClosedPnl.Value, sim.MentorProfit);
            Assert.GreaterOrEqual(report.Attribution.Count, 2);
            var restored = Restore(sim);
            Assert.AreEqual("核对车站回单", restored.TradeNote(fill.Id));
            CollectionAssert.AreEqual(report.Attribution, restored.BuildReview().Attribution);
        }

        [Test]
        public void BuyingAndSellingAWorkstation_OpensAndClosesTheAssociatedResponsibility()
        {
            var sim = Start(null);
            var offer = ProjectOffer.Find("desk_triple");
            Assert.IsNotEmpty(sim.ProjectBlock(offer));
            Assert.IsTrue(sim.BuyAsset(offer.Id).Ok);
            Assert.AreEqual("", sim.ProjectBlock(offer));
            Assert.IsTrue(new CareerActionCommand(CareerAction.Accept, contact: offer.Id).Apply(sim).Ok);
            Assert.AreEqual(JumpStop.Risk, sim.AdvancePlayer(PlayerJump.Week));
            Assert.AreEqual(sim.RunDay, sim.ActiveProject.DueDay);
            Assert.IsTrue(sim.SellAsset(offer.Id).Ok);
            Assert.IsNull(sim.ActiveProject);
            Assert.AreEqual(0, sim.CompletedProjects(offer.Id));
            StringAssert.Contains("已出售", sim.CareerLog.Last());
            Assert.AreEqual(Money.Zero, sim.MentorProfit);
        }

        [Test]
        public void Editor_CorrectingACopyChangesTrustAndResistsDuplicateSubmission()
        {
            var sim = Start(null);
            Assert.IsTrue(sim.TakeJob("editor").Ok);
            Assert.IsTrue(sim.FinishShift("editor", 80).Ok);
            Assert.AreEqual(1, sim.CorrectionsPending);
            int prior = sim.EditorialTrust;
            var ticket = sim.NextCorrection.Ticket;
            Assert.IsTrue(new CareerActionCommand(CareerAction.Correct, ticket, 4).Apply(sim).Ok);
            Assert.AreEqual(1, sim.CorrectionsPending);
            var fix = new CareerActionCommand(CareerAction.Correct, ticket, 1);
            Assert.IsTrue(fix.Apply(sim).Ok);
            Assert.IsFalse(fix.Apply(sim).Ok);
            Assert.Greater(sim.EditorialTrust, prior);
            Assert.AreEqual(0, sim.CorrectionsPending);
            var copy = Restore(sim);
            Assert.AreEqual(sim.EditorialTrust, copy.EditorialTrust);
            Assert.AreEqual(0, copy.CorrectionsPending);
        }

        [Test]
        public void Career_RealShiftsCompleteFollowUpAndReproduceAfterLoad()
        {
            var sim = Start(null);
            Assert.IsTrue(new CareerActionCommand(CareerAction.Accept, contact: "route").Apply(sim).Ok);
            Assert.IsTrue(sim.TakeJob("rider").Ok);
            Assert.IsTrue(sim.FinishShift("rider", 85).Ok);
            int ticket = sim.ActiveProject.Ticket;
            Assert.AreEqual(ProjectStage.Decide, sim.ActiveProject.Stage);
            Assert.IsTrue(sim.AdvanceToNextOpen());
            Assert.IsTrue(new CareerActionCommand(CareerAction.Continue, ticket).Apply(sim).Ok);
            Assert.IsTrue(sim.TakeJob("assistant").Ok);
            Assert.IsTrue(sim.FinishShift("assistant", 90).Ok);
            Assert.IsNull(sim.ActiveProject);
            Assert.AreEqual(5, sim.ProjectPrestige);
            Assert.IsFalse(new CareerActionCommand(CareerAction.Continue, ticket).Apply(sim).Ok);
            Assert.AreEqual(1, sim.CompletedProjects("route"));
            var restored = Restore(sim);
            Assert.AreEqual(sim.ProjectNet, restored.ProjectNet);
            Assert.AreEqual(sim.ProjectPrestige, restored.ProjectPrestige);
            Assert.AreEqual(sim.Equity(), restored.Equity());
            CollectionAssert.AreEqual(sim.CareerLog, restored.CareerLog);
        }
    }
}
