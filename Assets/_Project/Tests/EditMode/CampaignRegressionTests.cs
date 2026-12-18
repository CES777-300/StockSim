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
            // 投递时间有 ±15 分钟种子抖动，提醒必须锚定实际公告时刻而不是写死 10:25。
            string[] clockParts = sim.Clock.TimeText.Split(':');
            int stoppedAt = int.Parse(clockParts[0]) * 60 + int.Parse(clockParts[1]);
            Assert.AreEqual(sim.CaseDeadlineMinute - 5, stoppedAt, "提醒必须落在截稿前 5 分钟");
            Assert.AreEqual(3, sim.Clues.Count, "提醒时最终公告不应已发布");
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
            Assert.AreEqual(stoppedAt + 5, sim.Clues[3].MinuteOfDay, "公告在提醒 5 分钟后才发布");
            Assert.IsTrue(new EraDecisionCommand(2, 1).Apply(sim).Ok);
            Assert.IsFalse(sim.CanFinishEarly, "第七日刚做完决定：后果和第三条主线还没落地，不能提前结算");
            Assert.AreEqual(JumpStop.Ready, sim.AdvancePlayer(PlayerJump.Delegate), "主线全部落地后，委托推进应停在可结算");
            Assert.GreaterOrEqual(sim.RunDay, 9, "1929 第三条主线报道在第 9 日，结算不能更早");
            Assert.IsTrue(sim.NewsTape.Any(n => n.ArchetypeId == "era:1929:2:1"), "已亲眼看到最后决定的市场后果");
            Assert.IsTrue(sim.CanFinishEarly);
            Assert.IsTrue(new FinishEarlyCommand().Apply(sim).Ok);
            Assert.AreEqual(sim.RunDay, Restore(sim).RunDay);
            Assert.IsTrue(sim.Finished && sim.ReachedTarget);
        }

        [Test]
        public void CaseDeadline_ReminderAlwaysPrecedesDisclosure_VerdictStillOpen()
        {
            // 锐评复现：公告时间带 ±15 分钟抖动，而提醒曾写死 10:25。
            // 抖动为负时玩家被提醒的那一刻公告已发布、提交已关闭（100 个种子里 34 个中招）。
            // 修复后：任何种子下，被提醒时都还没收卷，都能提交判断。
            foreach (string id in new[] { "1929", "2009", "2017", "2000", "2100", "theme41", "theme44" })
            for (int seed = 1; seed <= 30; seed++)
            {
                var sim = Start(id, seed);
                string label = id + "/" + seed;
                JumpStop stop = sim.AdvancePlayer(PlayerJump.Week);
                int guard = 0;
                while (stop == JumpStop.Decision && guard++ < 10)
                {
                    Assert.IsTrue(new EraDecisionCommand(sim.CurrentDecision.Stage, 0).Apply(sim).Ok, label);
                    stop = sim.AdvancePlayer(PlayerJump.Week);
                }
                Assert.AreEqual(JumpStop.Case, stop, label + " 截稿日必须先停在截稿提醒，而不是直接收卷");
                Assert.AreEqual(3, sim.Clues.Count, label + " 被提醒时最终公告不应已发布");
                Assert.IsTrue(sim.FileVerdict(true).Ok, label + " 被提醒时必须还能提交判断");
                Assert.IsFalse(sim.CaseDue, label + " 提交后提醒应解除，时间可继续推进");
            }
        }

        [Test]
        public void CaseSkeletons_VerdictDayAndClueSchedule_VaryPerChapter()
        {
            // 锐评：十份考卷共用同一副骨架。现在截稿日和材料排期都由章节数据驱动。
            Assert.AreEqual(5, Start("1929").CaseVerdictDay, "未配置的章节维持第五日截稿");
            Assert.AreEqual(6, Start("2000").CaseVerdictDay);
            Assert.AreEqual(4, Start("2100").CaseVerdictDay);
            Assert.AreEqual(4, Start("theme44").CaseVerdictDay);
            Assert.AreEqual(5, Start("theme60").CaseVerdictDay);
            Assert.AreEqual(2, Start("theme60").CaseClueDay(0), "theme60 首份材料第二日才投递");
            Assert.AreEqual(1, Start("theme44").CaseClueDay(0), "theme44 首日即有材料");

            // 早截稿的章节，提醒与收卷都跟着提前：theme44 第四日停在截稿，提交后公告当天发布。
            var early = Start("theme44");
            Assert.AreEqual(JumpStop.Case, early.AdvancePlayer(PlayerJump.Week));
            Assert.AreEqual(4, early.RunDay);
            Assert.AreEqual(3, early.Clues.Count, "第四日提醒时公告不应已发布");
            Assert.IsTrue(early.FileVerdict(true).Ok);
            early.AdvancePlayer(PlayerJump.Close);
            Assert.AreEqual(4, early.Clues.Count, "第四日收盘前公告应已发布");

            // 第六日截稿的 2000：第五日不会收卷，调查窗口开到第六日提醒。
            var late = Start("2000");
            JumpStop stop = late.AdvancePlayer(PlayerJump.Week);
            int guard = 0;
            while (stop == JumpStop.Decision && guard++ < 10)
            {
                Assert.IsTrue(new EraDecisionCommand(late.CurrentDecision.Stage, 0).Apply(late).Ok);
                stop = late.AdvancePlayer(PlayerJump.Week);
            }
            Assert.AreEqual(JumpStop.Case, stop);
            Assert.AreEqual(6, late.RunDay);
            Assert.IsTrue(late.FileVerdict(true).Ok);

            // theme60：第一日整章没有调查材料；一路推进，第五日截稿提醒照常出现。
            var spaced = Start("theme60");
            spaced.AdvancePlayer(PlayerJump.Close);
            Assert.AreEqual(0, spaced.Clues.Count, "theme60 第一日收盘前不应有材料");
            Assert.AreEqual(JumpStop.Case, spaced.AdvancePlayer(PlayerJump.Week));
            Assert.AreEqual(5, spaced.RunDay);
            Assert.AreEqual(3, spaced.Clues.Count);
            Assert.IsTrue(spaced.FileVerdict(false).Ok);

            // 读档重放后，排期与截稿日由同种子确定性重建，UI 预告不变。
            var restored = Restore(early);
            Assert.AreEqual(4, restored.CaseVerdictDay);
            Assert.AreEqual(early.CaseDeadlineText, restored.CaseDeadlineText);
            Assert.AreEqual(early.CasePlanText(2), restored.CasePlanText(2));
        }

        [Test]
        public void Theme_RespondingToMainEventsOnTheirDay_CountsTowardTheGoal()
        {
            var sim = Start("theme41");
            var goal = sim.ChapterGoals.Single(g => g.Title == "事件响应");
            Assert.IsFalse(goal.Met);
            Assert.IsFalse(string.IsNullOrEmpty(goal.Reason), "未响应时要说明还差哪些");

            var responded = new HashSet<string>();
            int guard = 0;
            while (!sim.Finished && guard++ < 20000)
            {
                if (sim.Phase == SessionPhase.Trading)
                {
                    foreach (var news in sim.NewsTape)
                    {
                        if (news.ArchetypeId == null ||
                            !news.ArchetypeId.StartsWith("story:" + sim.Chapter.Id, System.StringComparison.Ordinal))
                            continue;
                        if (news.TradingDayIndex != sim.Clock.TradingDayIndex || responded.Contains(news.ArchetypeId))
                            continue;
                        Assert.IsTrue(sim.SwitchStock(news.Ticker).Ok);
                        CommandResult buy = sim.PlaceOrder(Side.Buy, OrderType.Market, 100, 0);
                        Assert.IsTrue(buy.Ok, buy.Message);
                        responded.Add(news.ArchetypeId);
                    }
                    sim.Tick();
                }
                else if (!sim.AdvanceToNextOpen()) break;
            }
            Assert.AreEqual(3, responded.Count, "专题三条主线消息都该被响应到");
            Assert.IsTrue(sim.ChapterGoals.Single(g => g.Title == "事件响应").Met);
        }

        [Test]
        public void ThemedCase_IssueTimesJitterBySeedAndStayInSession()
        {
            var minutes = new HashSet<int>();
            for (int seed = 1; seed <= 6; seed++)
            {
                var sim = Start("theme41", seed);
                NewsEvent lead = null;
                int guard = 0;
                while (lead == null && guard++ < 20000)
                {
                    foreach (var news in sim.NewsTape)
                    {
                        if (news.ArchetypeId == "case:0") { lead = news; break; }
                    }
                    if (lead == null) sim.Tick();
                }
                Assert.NotNull(lead, "首条案件线索应当见报");
                Assert.GreaterOrEqual(lead.MinuteOfDay, 590, "抖动后仍应在开盘之后");
                Assert.LessOrEqual(lead.MinuteOfDay, 620, "抖动后仍应在午休之前");
                minutes.Add(lead.MinuteOfDay);
            }
            Assert.GreaterOrEqual(minutes.Count, 2, "不同种子的投递时间不应完全一样");
        }

        [Test]
        public void EventResponse_RestingOrderPlacedBeforeNews_DoesNotCount()
        {
            var sim = Start("theme41");
            NewsEvent story = null;
            int guard = 0;
            while (story == null && guard++ < 20000)
            {
                foreach (var news in sim.NewsTape)
                    if (news.ArchetypeId == "story:theme41-0") { story = news; break; }
                if (story == null) sim.Tick();
            }
            Assert.NotNull(story, "第一条主线应当见报");
            Assert.AreEqual("0 / 2", sim.ChapterGoals.Single(g => g.Title == "事件响应").Current);

            // 锐评场景：开盘就挂好的限价单，消息发布后碰巧成交——这不是响应，是考勤机误判。
            sim.Trades.Add(new Fill
            {
                Ticker = story.Ticker, TradingDayIndex = story.TradingDayIndex,
                MinuteOfDay = story.MinuteOfDay + 30, PlacedDay = story.TradingDayIndex, PlacedMinute = 570,
                Side = Side.Buy, Quantity = 100, Price = Money.FromYuan(10)
            });
            Assert.AreEqual("0 / 2", sim.ChapterGoals.Single(g => g.Title == "事件响应").Current,
                "发布前挂好、碰巧成交的单不算响应");

            // 消息发布后才下单并当日成交：这才是对消息的回应。
            sim.Trades.Add(new Fill
            {
                Ticker = story.Ticker, TradingDayIndex = story.TradingDayIndex,
                MinuteOfDay = story.MinuteOfDay + 31, PlacedDay = story.TradingDayIndex, PlacedMinute = story.MinuteOfDay + 5,
                Side = Side.Buy, Quantity = 100, Price = Money.FromYuan(10)
            });
            Assert.AreEqual("1 / 2", sim.ChapterGoals.Single(g => g.Title == "事件响应").Current,
                "发布后才下单并成交，算响应");
        }

        [Test]
        public void EventResponse_ResearchAndStanceOnNewsDay_Count_AndSurviveReplay()
        {
            var sim = Start("theme41");
            NewsEvent first = null;
            int guard = 0;
            while (first == null && guard++ < 20000)
            {
                foreach (var news in sim.NewsTape)
                    if (news.ArchetypeId == "story:theme41-0") { first = news; break; }
                if (first == null) sim.Tick();
            }
            Assert.NotNull(first);
            // 当日付费调研：认真核查消息标的，算响应。
            Assert.IsTrue(sim.Research(first.Ticker).Ok);
            Assert.AreEqual("1 / 2", sim.ChapterGoals.Single(g => g.Title == "事件响应").Current, "当日调研算响应");

            // 推进到第二条主线见报
            NewsEvent second = null;
            guard = 0;
            while (second == null && guard++ < 20000)
            {
                foreach (var news in sim.NewsTape)
                    if (news.ArchetypeId == "story:theme41-1") { second = news; break; }
                if (second == null)
                {
                    if (sim.Phase == SessionPhase.Trading) sim.Tick();
                    else Assert.IsTrue(sim.AdvanceToNextOpen());
                }
            }
            Assert.NotNull(second);
            Assert.IsFalse(new StoryStanceCommand("story:theme41-2", 1).Apply(sim).Ok, "未发布的消息不能批注");
            // 当日批注：认真读过、判断后按兵不动，同样有游戏价值。
            Assert.IsTrue(new StoryStanceCommand(second.ArchetypeId, 0).Apply(sim).Ok);
            Assert.AreEqual((int?)0, sim.StoryStance(second.ArchetypeId));
            var goal = sim.ChapterGoals.Single(g => g.Title == "事件响应");
            Assert.IsTrue(goal.Met, "调研 + 批注应凑齐两条响应：" + goal.Reason);

            // 批注是命令：读档重放后响应记录不丢。
            var restored = Restore(sim);
            Assert.AreEqual((int?)0, restored.StoryStance(second.ArchetypeId));
            Assert.IsTrue(restored.ChapterGoals.Single(g => g.Title == "事件响应").Met);
        }

        [Test]
        public void Theme_BuyAndHoldWithoutEventResponse_CannotPass()
        {
            var sim = Start("theme41");
            // 开盘抢跑一笔，然后装死六天：成交额和笔数都达标，唯独事件响应不达标。
            Assert.IsTrue(sim.PlaceOrder(Side.Buy, OrderType.Market, 1000, 0).Ok);
            int guard = 0;
            while (!sim.Finished && guard++ < 20000)
            {
                if (sim.Phase == SessionPhase.Trading) sim.Tick();
                else if (!sim.AdvanceToNextOpen()) break;
            }
            Assert.IsTrue(sim.Finished);
            Assert.IsFalse(sim.ReachedTarget, "买入装死不该再通关专题考核");
            Assert.IsFalse(sim.ChapterGoals.Single(g => g.Title == "事件响应").Met);
        }

        [Test]
        public void Theme_PaidResearchLeaksARealDirectionalHint()
        {
            var sim = Start("theme41");
            string ticker = sim.Books.First(b => b.Name == sim.CaseCompany).Ticker;
            Assert.AreEqual(JumpStop.Case, sim.AdvancePlayer(PlayerJump.Week), "先等到第一条案件线索");
            Assert.IsTrue(sim.Research(ticker).Ok);
            string lead = sim.FindBook(ticker).Research.CaseLead;
            StringAssert.Contains("独家暗访", lead, "付费暗访要给方向暗示，不能只复读公开指南");
            StringAssert.Contains(sim.CaseGuide, lead, "公开核验指南仍然保留在案情摘要里");
        }

        [Test]
        public void Theme_SolvedCasePaysRefundAndInformerBonus_WrongPaysNothing()
        {
            var yes = Start("theme41");
            var no = Start("theme41");
            long fee = yes.ResearchFee.Units;
            foreach (var sim in new[] { yes, no })
            {
                Assert.IsTrue(sim.Research("SC01").Ok, "交调研费");
                Assert.AreEqual(JumpStop.Case, sim.AdvancePlayer(PlayerJump.Week));
            }
            Assert.IsTrue(yes.FileVerdict(true).Ok);
            Assert.IsTrue(no.FileVerdict(false).Ok);
            foreach (var sim in new[] { yes, no })
                Assert.AreEqual(JumpStop.Ending, sim.AdvancePlayer(PlayerJump.Week));

            Assert.AreNotEqual(yes.Solved, no.Solved, "同种子一真一假必有一方答对");
            var solved = yes.Solved ? yes : no;
            var wrong = yes.Solved ? no : yes;
            long expected = fee + Money.FromYuan(3000).Units;
            Assert.AreEqual(expected, solved.CaseReward.Units, "答对：调研费全退 + 线人奖金");
            Assert.AreEqual(0L, wrong.CaseReward.Units, "答错：一分没有");
            Assert.AreEqual(expected, solved.Equity().Units - wrong.Equity().Units, "同种子下净值差正好等于奖励");
            StringAssert.Contains("案件奖励", solved.CaseReview);
            StringAssert.DoesNotContain("案件奖励", wrong.CaseReview);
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
            // [任务 10a] 全集应覆盖 20 个独立题材，每个题材仍验证两条结论和后续来信。
            Assert.AreEqual(20, questions.Count);
            Assert.AreEqual(40, letters.Count);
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
        public void Mentor_RemembersReturnedReceipts_AndEscalatesFeedback()
        {
            var cfg = Config();
            cfg.Seed = 5;
            cfg.CampaignV3 = true;
            cfg.Investigation = true;
            DifficultyPreset.Apply(cfg, DifficultyPreset.Standard);
            var sim = GameSimulation.Start(cfg);

            Assert.IsTrue(sim.PlaceOrder(Side.Buy, OrderType.Market, sim.Rules.LotSize, 0).Ok);
            Assert.IsTrue(sim.AdvanceToNextOpen());
            Assert.IsTrue(sim.PlaceOrder(Side.Sell, OrderType.Market, sim.Rules.LotSize, 0).Ok);
            var receipt = sim.MentorReceipt;
            Assert.NotNull(receipt, "平仓后导师应收到可复核的回单");

            int correct = (int)GameSimulation.ClassifyReceipt(receipt);
            var wrong = new CareerActionCommand(CareerAction.ReviewFill, receipt.Id, (correct + 1) % 4);
            CommandResult first = wrong.Apply(sim);
            Assert.IsTrue(first.Ok);
            StringAssert.Contains("退回了回单", first.Message);
            Assert.NotNull(sim.MentorReceipt, "答错不该吞掉回单");

            CommandResult second = wrong.Apply(sim);
            Assert.IsTrue(second.Ok);
            StringAssert.Contains("第二次退回", second.Message, "林澈应该记得这是第几次退回");

            var pass = new CareerActionCommand(CareerAction.ReviewFill, receipt.Id, correct).Apply(sim);
            Assert.IsTrue(pass.Ok, pass.Message);
            StringAssert.Contains("退回 2 次后改正", sim.CareerLog[sim.CareerLog.Count - 1]);

            // 读档重放后，林澈仍然记得退回次数
            var restored = Restore(sim);
            Assert.AreEqual(sim.MentorReviews, restored.MentorReviews);
            Assert.IsTrue(restored.PlaceOrder(Side.Buy, OrderType.Market, restored.Rules.LotSize, 0).Ok);
            Assert.IsTrue(restored.AdvanceToNextOpen());
            Assert.IsTrue(restored.PlaceOrder(Side.Sell, OrderType.Market, restored.Rules.LotSize, 0).Ok);
            var next = restored.MentorReceipt;
            Assert.NotNull(next);
            int correctNext = (int)GameSimulation.ClassifyReceipt(next);
            var wrongNext = new CareerActionCommand(CareerAction.ReviewFill, next.Id, (correctNext + 1) % 4);
            StringAssert.Contains("还是同一个错", wrongNext.Apply(restored).Message,
                "第三次答错时，重放后的导师仍应记得前两次");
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
