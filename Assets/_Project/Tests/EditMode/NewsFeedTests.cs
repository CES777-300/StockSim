using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using StockSim.Core;
using UnityEngine;

namespace StockSim.Tests
{
    public class NewsFeedTests
    {
        [Test]
        public void News_KeepsFlowingOnEveryExchange()
        {
            GameSimulation sim = Start();
            int firstDay = sim.Clock.TradingDayIndex;
            for (int day = 0; day < 40; day++)
            {
                sim.RunToReview();
                sim.AdvanceToNextOpen();
            }
            var exchanges = new HashSet<string>();
            int late = 0;
            IReadOnlyList<NewsEvent> tape = sim.NewsTape;
            for (int i = 0; i < tape.Count; i++)
            {
                if (tape[i].TradingDayIndex > firstDay + 30)
                    late++;
                Book book = string.IsNullOrEmpty(tape[i].Ticker) ? null : sim.FindBook(tape[i].Ticker);
                exchanges.Add(book != null ? book.Rules.Id : tape[i].Exchange);
            }
            Assert.Greater(late, 50, "开局一个多月后还要有新闻");
            foreach (string id in new[] { "dongfang", "xindalu", "xiangjiang", "crypto", "dazong" })
                Assert.IsTrue(exchanges.Contains(id), id + " 没有新闻");
        }

        [Test]
        public void Popups_OnlyCarryRelevantNews()
        {
            GameSimulation sim = Start();
            var seen = new List<NewsEvent>();
            for (int day = 0; day < 10; day++)
            {
                while (sim.Phase == SessionPhase.Trading)
                {
                    sim.Tick();
                    seen.AddRange(sim.Inbox);
                    sim.AcknowledgeAllInbox();
                }
                sim.AdvanceToNextOpen();
            }
            Assert.Greater(seen.Count, 0);
            for (int i = 0; i < seen.Count; i++)
            {
                NewsEvent item = seen[i];
                if (item.Major && item.ArchetypeId.StartsWith("story:"))
                    continue;
                if (!string.IsNullOrEmpty(item.Ticker))
                    Assert.AreEqual(sim.ActiveTicker, item.Ticker, "没持有也没在看的股票不该弹窗");
                else
                    Assert.AreEqual(sim.Rules.Id, item.Exchange, "别的交易所的板块和宏观新闻不该弹窗");
            }
        }

        [Test]
        public void SameSeed_SameNews()
        {
            GameSimulation a = Start();
            GameSimulation b = Start();
            for (int day = 0; day < 5; day++)
            {
                a.RunToReview();
                a.AdvanceToNextOpen();
                b.RunToReview();
                b.AdvanceToNextOpen();
            }
            Assert.AreEqual(a.NewsTape.Count, b.NewsTape.Count);
            for (int i = 0; i < a.NewsTape.Count; i++)
                Assert.AreEqual(a.NewsTape[i].Headline, b.NewsTape[i].Headline);
        }

        [Test]
        public void CostUpNews_RaisesCostAndLowersPrice()
        {
            GameSimulation sim = Start();
            Book book = sim.FindBook("LJ001");
            Money cost = book.Operations.Cost;
            Money fair = book.Engine.Prices.Fair;
            var item = new NewsEvent { Ticker = "LJ001", Metric = "原料成本", FairDeltaBps = -120, MetricSign = 1, DurationDays = 10 };
            NewsDispatcher.Apply(item, sim.Books, new bool[sim.Books.Count]);
            Assert.Greater(book.Operations.Cost.Units, cost.Units, "成本上升的新闻要让成本往上走");
            Assert.Less(book.Engine.Prices.Fair.Units, fair.Units);

            Money volume = Money.FromUnits(book.Operations.Volume);
            NewsDispatcher.Apply(new NewsEvent { Ticker = "LJ001", Metric = "市场情绪", FairDeltaBps = 300, DurationDays = 10 }, sim.Books, new bool[sim.Books.Count]);
            Assert.AreEqual(volume.Units, book.Operations.Volume, "情绪新闻不改经营数据");
        }

        [Test]
        public void Storylines_TenCompaniesFireOnTradingMinutesAndMovePrices()
        {
            SimConfig config = SimConfig.Load(Path.Combine(Application.dataPath, "_Project", "Data"));
            Assert.GreaterOrEqual(config.StoryTitles.Count, 10);
            var tickers = new HashSet<string>();
            foreach (StockListing listing in config.Listings)
                tickers.Add(listing.Ticker);
            int beats = 0;
            foreach (NewsEvent item in config.Events)
            {
                if (item.ArchetypeId == null || !item.ArchetypeId.StartsWith("story:"))
                    continue;
                beats++;
                Assert.IsTrue(tickers.Contains(item.Ticker), item.Ticker + " 不在上市名单里");
                Assert.Greater(item.TradingDayIndex, config.WarmupDays, "主线要在开局之后发生");
                Assert.AreEqual(item.MinuteOfDay, SimConfig.TradingMinute(config.Rules, item.MinuteOfDay), item.Headline);
            }
            Assert.GreaterOrEqual(beats, 50);

            GameSimulation sim = GameSimulation.Start(config, true);
            Money before = sim.FindBook("DF003").Engine.Prices.Fair;
            bool fired = false;
            for (int day = 0; day < 40; day++)
            {
                while (sim.Phase == SessionPhase.Trading)
                {
                    sim.Tick();
                    foreach (NewsEvent item in sim.Inbox)
                        fired |= item.ArchetypeId == "story:DF003" && item.Headline.Contains("三期达到主要终点");
                    sim.AcknowledgeAllInbox();
                }
                sim.AdvanceToNextOpen();
            }
            Assert.IsTrue(fired, "青禾医药第 36 天的三期结果应该已经发生");
            Assert.AreNotEqual(before.Units, sim.FindBook("DF003").Engine.Prices.Fair.Units);
        }

        [Test]
        public void CryptoAndCommodities_DoNotPublishEarnings()
        {
            GameSimulation sim = Start();
            Assert.IsNull(sim.FindBook("CC001").Operations);
            Assert.IsNull(sim.FindBook("CM001").Operations);
            Assert.IsNotNull(sim.FindBook("LJ001").Operations);
        }

        static GameSimulation Start()
        {
            return GameSimulation.Start(SimConfig.Load(Path.Combine(Application.dataPath, "_Project", "Data")), true);
        }
    }
}
