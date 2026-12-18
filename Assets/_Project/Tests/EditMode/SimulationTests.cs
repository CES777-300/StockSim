using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using StockSim.Core;
using UnityEngine;

namespace StockSim.Tests
{
    public class SimulationTests
    {
        [Test]
        public void DivRound_HalfAwayFromZero()
        {
            Assert.AreEqual(3, Money.DivRound(5, 2));
            Assert.AreEqual(1, Money.DivRound(1, 2));
            Assert.AreEqual(-3, Money.DivRound(-5, 2));
            Assert.AreEqual(2503, Money.DivRound(250250, 100));
        }

        [Test]
        public void Commission_RoundsToFen_AndAppliesMinimum()
        {
            ExchangeRules rules = TestRules();
            Money small = FeeCalculator.Commission(Money.FromYuan(1001), rules);
            Assert.AreEqual(Money.FromYuan(5).Units, small.Units);

            Money notional = Money.FromUnits(1001000000L);
            Money fee = FeeCalculator.Commission(notional, rules);
            Assert.AreEqual(Money.FromFen(2503).Units, fee.Units);
        }

        [Test]
        public void Buy_DeductsNotionalAndMinimumCommission()
        {
            GameSimulation sim = Flat();
            CommandResult result = sim.PlaceOrder(Side.Buy, OrderType.Market, 100, 0);
            Assert.IsTrue(result.Ok, result.Message);
            Assert.AreEqual(1, sim.TodayFills.Count);
            Assert.AreEqual(100100L, sim.TodayFills[0].Price.Units);
            Assert.AreEqual(50000L, sim.TodayFills[0].Fee.Units);
            Assert.AreEqual(1000000000L - 10010000L - 50000L, sim.Account.Cash.Units);
            Assert.AreEqual(100, sim.Account.Position.Quantity);
            Assert.AreEqual(0, sim.Account.Position.AvailableToSell);
        }

        [Test]
        public void Sell_SameDay_IsRejected_NextDay_Succeeds()
        {
            GameSimulation sim = Flat();
            Assert.IsTrue(sim.PlaceOrder(Side.Buy, OrderType.Market, 100, 0).Ok);
            CommandResult rejected = sim.PlaceOrder(Side.Sell, OrderType.Market, 100, 0);
            Assert.IsFalse(rejected.Ok);

            Assert.IsTrue(sim.AdvanceToNextOpen());
            Assert.AreEqual(SessionPhase.Trading, sim.Phase);
            Assert.AreEqual(100, sim.Account.Position.AvailableToSell);
            CommandResult sold = sim.PlaceOrder(Side.Sell, OrderType.Market, 100, 0);
            Assert.IsTrue(sold.Ok, sold.Message);
            Assert.AreEqual(0, sim.Account.Position.Quantity);
        }

        [Test]
        public void OrderBook_EatenDepthRefillsGraduallyNotInstantly()
        {
            GameSimulation sim = GameSimulation.Start(Universe());
            Book book = sim.FindBook(sim.ActiveTicker);
            OrderBook live = sim.EnsureLiveOrderBook();
            int asks = 0;
            foreach (var level in live.Asks) asks += level.Quantity;
            Assert.Greater(asks, 0);

            sim.ConsumeBookLiquidity(Side.Buy, asks / 2 + 1);
            Assert.Less(book.AskDepthHealth, 0.6f, "扫掉一半卖盘深度，健康度要差不多腰斩");
            float hurt = book.AskDepthHealth;
            int lowWater = 0;
            foreach (var level in sim.EnsureLiveOrderBook().Asks) lowWater += level.Quantity;
            Assert.Less(lowWater, asks, "被吃掉的档位当下是真的没了");

            sim.Tick();
            sim.EnsureLiveOrderBook();
            Assert.Greater(book.AskDepthHealth, hurt, "过一分钟回填一部分");
            Assert.Less(book.AskDepthHealth, 1f, "但下一分钟不会满血复活");

            for (int i = 0; i < 5; i++) sim.Tick();
            sim.EnsureLiveOrderBook();
            Assert.AreEqual(1f, book.AskDepthHealth, "几分钟后深度自愈");
        }

        [Test]
        public void Price_DoesNotCrossDailyLimit()
        {
            SimConfig config = FlatConfig();
            config.Events.Add(new NewsEvent
            {
                TradingDayIndex = 0,
                MinuteOfDay = 570,
                FairDeltaBps = 5000,
                Headline = "暴涨",
                Major = true
            });
            GameSimulation sim = GameSimulation.Start(config);
            Assert.IsTrue(sim.AdvanceToNextEvent());
            Assert.LessOrEqual(sim.Market.Prices.Last.Units, sim.Market.Prices.LimitUpPrice.Units);
            Assert.GreaterOrEqual(sim.Market.Prices.Last.Units, sim.Market.Prices.LimitDownPrice.Units);
            Assert.AreEqual(sim.Market.Prices.LimitUpPrice.Units, sim.Market.Prices.Last.Units);
            Assert.Greater(sim.Market.Prices.Fair.Units, sim.Market.Prices.LimitUpPrice.Units);
        }

        [Test]
        public void LimitOrder_FillsWhenCloseCrosses()
        {
            SimConfig config = FlatConfig();
            config.Events.Add(new NewsEvent
            {
                TradingDayIndex = 0,
                MinuteOfDay = 600,
                FairDeltaBps = -500,
                Headline = "下跌",
                Major = true
            });
            GameSimulation sim = GameSimulation.Start(config);
            CommandResult placed = sim.PlaceOrder(Side.Buy, OrderType.Limit, 100, 98000L);
            Assert.IsTrue(placed.Ok, placed.Message);
            Assert.AreEqual(1, sim.OpenOrders.Count);

            Assert.IsTrue(sim.AdvanceToNextEvent());
            Assert.AreEqual(600, sim.Clock.MinuteOfDay);
            Assert.AreEqual(0, sim.OpenOrders.Count);
            Assert.AreEqual(1, sim.TodayFills.Count);
            Assert.AreEqual(95000L, sim.TodayFills[0].Price.Units);
            Assert.LessOrEqual(sim.TodayFills[0].Price.Units, 98000L);
        }

        [Test]
        public void History_EveryBookActuallyMoves()
        {
            GameSimulation sim = GameSimulation.Start(SimConfig.Load(DataDir()));
            for (int b = 0; b < sim.Books.Count; b += 25)
            {
                IReadOnlyList<Candle> daily = sim.Books[b].Engine.Daily;
                var closes = new HashSet<long>();
                var volumes = new HashSet<long>();
                for (int i = 0; i < daily.Count; i++)
                {
                    closes.Add(daily[i].Close.Units);
                    volumes.Add(daily[i].Volume);
                }
                string ticker = sim.Books[b].Ticker;
                Assert.Greater(closes.Count, daily.Count / 3, ticker + " 的收盘价几乎不变，随机数没往前走");
                Assert.Greater(volumes.Count, daily.Count / 2, ticker + " 每天成交量一样，随机数没往前走");
            }
        }

        [Test]
        public void History_FairValueDrifts()
        {
            GameSimulation sim = GameSimulation.Start(SimConfig.Load(DataDir()));
            int drifted = 0;
            for (int b = 0; b < sim.Books.Count; b++)
            {
                IReadOnlyList<Candle> daily = sim.Books[b].Engine.Daily;
                long first = daily[0].Close.Units;
                long last = daily[daily.Count - 1].Close.Units;
                if (System.Math.Abs(last - first) * 100L > first * 3L)
                    drifted++;
            }
            Assert.Greater(drifted, sim.Books.Count / 4, "90 天里大多数股票只在原价附近横盘");
        }

        [Test]
        public void Earnings_ScaleWithMarketCapAndReadablyFormatted()
        {
            OperatingModel model = EarningsCalendar.Plant(Money.FromYuan(20), 1000000L, 7UL);
            long profitYuan = model.Profit.Units / Money.UnitsPerYuan;
            Assert.AreEqual(20L * 1000000L / 80L, profitYuan, 2L);
            int margin = new ShadowReport(model.Revenue, model.Profit).MarginBps;
            Assert.GreaterOrEqual(margin, 590);
            Assert.LessOrEqual(margin, 2510);

            string headline = EarningsCalendar.Headline("测试", ShadowReport.Freeze(model), 0);
            StringAssert.DoesNotContain("bps", headline);
            StringAssert.Contains("万", headline);
            StringAssert.Contains("%", headline);
        }

        [Test]
        public void Bank_CommandsChangeCardsThroughTheQueue()
        {
            GameSimulation sim = GameSimulation.Start(SimConfig.Load(DataDir()), true);
            var queue = new CommandQueue();
            int before = sim.Banking.Cards.Count;
            queue.Enqueue(new OpenBankCardCommand("jiangzuo", "credit"));
            CommandResult opened = queue.Drain(sim);
            Assert.IsTrue(opened.Ok, opened.Message);
            Assert.AreEqual(before + 1, sim.Banking.Cards.Count);

            queue.Enqueue(new UseBankCardCommand("jiangzuo", "savings"));
            CommandResult used = queue.Drain(sim);
            Assert.IsTrue(used.Ok, used.Message);
            Assert.AreEqual("savings", sim.Banking.ActiveKind);
        }

        [Test]
        public void SameSeed_ProducesSameClose()
        {
            string dir = DataDir();
            SimConfig firstConfig = SimConfig.Load(dir);
            SimConfig secondConfig = SimConfig.Load(dir);
            GameSimulation a = GameSimulation.Start(firstConfig);
            GameSimulation b = GameSimulation.Start(secondConfig);
            Assert.AreEqual(90, a.DailyHistory.Count);
            Assert.AreEqual(a.DailyHistory[89].Close.Units, b.DailyHistory[89].Close.Units);

            var buy = new PlaceOrderCommand(Side.Buy, OrderType.Market, 100, 0);
            new CommandQueue().Enqueue(buy);
            var queueA = new CommandQueue();
            var queueB = new CommandQueue();
            queueA.Enqueue(new PlaceOrderCommand(Side.Buy, OrderType.Market, 100, 0));
            queueB.Enqueue(new PlaceOrderCommand(Side.Buy, OrderType.Market, 100, 0));
            queueA.Drain(a);
            queueB.Drain(b);
            for (int i = 0; i < 30; i++)
            {
                a.Tick();
                b.Tick();
            }
            Assert.AreEqual(a.Market.Prices.Last.Units, b.Market.Prices.Last.Units);
        }

        [Test]
        public void SkipToEvent_LandsOnEventMinute()
        {
            SimConfig config = FlatConfig();
            config.Events.Add(new NewsEvent
            {
                TradingDayIndex = 0,
                MinuteOfDay = 615,
                FairDeltaBps = 100,
                Headline = "订单超预期",
                Major = true
            });
            GameSimulation sim = GameSimulation.Start(config);
            Assert.IsTrue(sim.AdvanceToNextEvent());
            Assert.AreEqual(615, sim.Clock.MinuteOfDay);
            Assert.AreEqual(0, sim.Clock.TradingDayIndex);
            Assert.AreEqual(1, sim.Inbox.Count);
            Assert.AreEqual("订单超预期", sim.Inbox[0].Headline);
            Assert.AreEqual(615, sim.TodayMinutes[sim.TodayMinutes.Count - 1].MinuteOfDay);
        }

        [Test]
        public void HoldToClose_MatchesIndependentFormula()
        {
            SimConfig config = FlatConfig();
            config.Events.Add(new NewsEvent
            {
                TradingDayIndex = 0,
                MinuteOfDay = 571,
                FairDeltaBps = 1000,
                Headline = "上调",
                Major = true
            });
            GameSimulation sim = GameSimulation.Start(config);
            Assert.IsTrue(sim.PlaceOrder(Side.Buy, OrderType.Market, 100, 0).Ok);
            sim.RunToReview();
            Assert.AreEqual(SessionPhase.Review, sim.Phase);

            DayReview review = sim.BuildReview();
            Fill fill = sim.TodayFills[0];
            long expected = (review.Day.Close.Units - fill.Price.Units) * fill.Quantity - fill.Fee.Units;
            Assert.AreEqual(110000L, review.Day.Close.Units);
            Assert.AreEqual(100100L, fill.Price.Units);
            Assert.AreEqual(expected, review.Outcomes[0].HoldToClosePnl.Units);
            Assert.AreEqual(940000L, review.TotalHoldToClosePnl.Units);
            StringAssert.Contains("拿到收盘", review.Outcomes[0].Text);
        }

        [Test]
        public void CancelLimit_ReleasesReservedCash()
        {
            GameSimulation sim = Flat();
            long cash = sim.Account.Cash.Units;
            Assert.IsTrue(sim.PlaceOrder(Side.Buy, OrderType.Limit, 100, 95000L).Ok);
            Assert.Less(sim.Account.Spendable.Units, cash);
            int id = sim.OpenOrders[0].Id;
            var queue = new CommandQueue();
            queue.Enqueue(new CancelOrderCommand(id));
            CommandResult result = queue.Drain(sim);
            Assert.IsTrue(result.Ok, result.Message);
            Assert.AreEqual(0, sim.OpenOrders.Count);
            Assert.AreEqual(cash, sim.Account.Spendable.Units);
            Assert.AreEqual(cash, sim.Account.Cash.Units);
        }

        [Test]
        public void JsonConfig_LoadsDongfangAndCompany()
        {
            SimConfig config = SimConfig.Load(DataDir());
            Assert.AreEqual("东方交易所", config.Rules.Name);
            Assert.AreEqual(100, config.Rules.LotSize);
            Assert.AreEqual("临江精密", config.Company.Name);
            Assert.GreaterOrEqual(config.Events.Count, 10, "手写主线新闻");
            Assert.IsNotNull(config.News, "每日新闻由模板引擎生成");
            Assert.AreEqual(1000000000L, config.StartingCash.Units);
            Assert.AreEqual(90, config.WarmupDays);
            Assert.GreaterOrEqual(config.Listings.Count, 400);
            Assert.IsNotNull(config.Stories);
            Assert.IsNotNull(config.Stories.FindByTrigger("bankruptcy"));
        }

        [Test]
        public void ZeroCash_AtReview_RaisesBankruptcyNotice()
        {
            GameSimulation sim = Flat();
            sim.Account.Cash = Money.Zero;
            sim.RunToReview();
            Assert.IsTrue(sim.Career.Bankrupt);
            Assert.AreEqual(CreditGrade.B, sim.Career.Credit);
            StringAssert.Contains("破产", sim.CareerNotice);
            StringAssert.Contains("止损", sim.CareerNotice);
        }

        [Test]
        public void NewBoard_CanSellOnTheSameDay()
        {
            SimConfig config = FlatConfig();
            config.Rules.TPlusDays = 0;
            GameSimulation sim = GameSimulation.Start(config);
            Assert.IsTrue(sim.PlaceOrder(Side.Buy, OrderType.Market, 100, 0).Ok);
            CommandResult sold = sim.PlaceOrder(Side.Sell, OrderType.Market, 100, 0);
            Assert.IsTrue(sold.Ok, sold.Message);
            Assert.AreEqual(0, sim.Account.Position.Quantity);
        }

        [Test]
        public void LargeSell_MovesPriceMoreThanTheSameBuy()
        {
            SimConfig config = FlatConfig();
            config.FloatShares = 200000;
            config.ImpactNumerator = 10000;
            config.SellImpactMultiplier = 2;
            config.Listings.Clear();
            GameSimulation buySim = GameSimulation.Start(config);
            long before = buySim.Market.Prices.Last.Units;
            CommandResult bought = buySim.PlaceOrder(Side.Buy, OrderType.Market, 5000, 0);
            Assert.IsTrue(bought.Ok, bought.Message);
            long buyMove = buySim.Market.Prices.Last.Units - before;

            SimConfig sellConfig = FlatConfig();
            sellConfig.FloatShares = 200000;
            sellConfig.ImpactNumerator = 10000;
            sellConfig.SellImpactMultiplier = 2;
            sellConfig.Rules.TPlusDays = 0;
            GameSimulation sellSim = GameSimulation.Start(sellConfig);
            CommandResult seedBuy = sellSim.PlaceOrder(Side.Buy, OrderType.Market, 5000, 0);
            Assert.IsTrue(seedBuy.Ok, seedBuy.Message);
            long afterBuy = sellSim.Market.Prices.Last.Units;
            CommandResult sold = sellSim.PlaceOrder(Side.Sell, OrderType.Market, 5000, 0);
            Assert.IsTrue(sold.Ok, sold.Message);
            long sellMove = afterBuy - sellSim.Market.Prices.Last.Units;
            Assert.Greater(buyMove, 0);
            Assert.Greater(sellMove, buyMove);
        }

        [Test]
        public void GrowthBoard_UsesTwentyPercent_AndKeepsTPlusOne()
        {
            SimConfig config = SimConfig.Load(DataDir());
            config.WarmupDays = 0;
            GameSimulation sim = GameSimulation.Start(config);
            CommandResult switched = sim.SwitchStock("XB101");
            Assert.IsTrue(switched.Ok, switched.Message);
            Assert.AreEqual("dongfang", sim.Rules.Id);
            Assert.AreEqual(1, sim.Rules.TPlusDays);
            Assert.AreEqual(2000, sim.Market.Prices.EffectiveLimitBps);
            Assert.IsTrue(sim.PlaceOrder(Side.Buy, OrderType.Market, 100, 0).Ok);
            Assert.IsFalse(sim.PlaceOrder(Side.Sell, OrderType.Market, 100, 0).Ok);
        }

        [Test]
        public void Short_OnXindalu_ThenCover()
        {
            SimConfig config = SimConfig.Load(DataDir());
            config.WarmupDays = 0;
            GameSimulation sim = GameSimulation.Start(config);
            Assert.IsTrue(sim.SwitchStock("US001").Ok);
            Assert.AreEqual(0, sim.Rules.TPlusDays);
            Assert.IsTrue(sim.Rules.AllowShort);
            long cash = sim.Account.Cash.Units;
            CommandResult opened = sim.PlaceOrder(Side.Sell, OrderType.Market, 100, 0);
            Assert.IsTrue(opened.Ok, opened.Message);
            Assert.Less(sim.Account.Position.Quantity, 0);
            Assert.Greater(sim.Account.Cash.Units, cash);
            CommandResult covered = sim.PlaceOrder(Side.Buy, OrderType.Market, 100, 0);
            Assert.IsTrue(covered.Ok, covered.Message);
            Assert.AreEqual(0, sim.Account.Position.Quantity);
        }

        [Test]
        public void Commodity_Roll_MovesTheFairPrice()
        {
            SimConfig config = SimConfig.Load(DataDir());
            config.WarmupDays = 0;
            GameSimulation sim = GameSimulation.Start(config);
            Assert.IsTrue(sim.SwitchStock("CM002").Ok);
            long before = sim.Market.Prices.Fair.Units;
            CommandResult rolled = sim.RollContract();
            Assert.IsTrue(rolled.Ok, rolled.Message);
            Assert.Less(sim.Market.Prices.Fair.Units, before);
            Assert.IsFalse(sim.SwitchStock("LJ001").Ok == false);
            CommandResult denied = sim.RollContract();
            Assert.IsFalse(denied.Ok);
        }

        [Test]
        public void Xindalu_HasNoDailyLimit_AndCircuitBreaker()
        {
            SimConfig config = SimConfig.Load(DataDir());
            ExchangeRules rules = config.Exchanges["xindalu"];
            Assert.AreEqual(0, rules.LimitBps);
            Assert.AreEqual(700, rules.CircuitBreakerBps);
            Assert.AreEqual(0, rules.TPlusDays);
            Assert.IsTrue(rules.AllowShort);
        }

        [Test]
        public void CircuitBreaker_HaltsTheExchange()
        {
            SimConfig config = FlatConfig();
            config.Rules = TestRules();
            config.Rules.Id = "xindalu";
            config.Rules.LimitBps = 0;
            config.Rules.TPlusDays = 0;
            config.Rules.AllowShort = true;
            config.Rules.CircuitBreakerBps = 700;
            config.Rules.LotSize = 1;
            config.EventImpulseBps = 10000;
            config.Events.Add(new NewsEvent
            {
                TradingDayIndex = 0,
                MinuteOfDay = 570,
                FairDeltaBps = -2000,
                Headline = "指数急跌",
                Major = true
            });
            GameSimulation sim = GameSimulation.Start(config);
            Assert.IsTrue(sim.AdvanceToNextEvent());
            Assert.IsTrue(sim.IsHalted);
            CommandResult blocked = sim.PlaceOrder(Side.Buy, OrderType.Market, 1, 0);
            Assert.IsFalse(blocked.Ok);
            StringAssert.Contains("熔断", blocked.Message);
        }

        [Test]
        public void LimitUp_QueuesThenFills()
        {
            SimConfig config = FlatConfig();
            config.BaseVolume = 16000;
            config.EventImpulseBps = 10000;
            config.Events.Add(new NewsEvent
            {
                TradingDayIndex = 0,
                MinuteOfDay = 570,
                FairDeltaBps = 5000,
                Headline = "封板",
                Major = true
            });
            GameSimulation sim = GameSimulation.Start(config);
            Assert.IsTrue(sim.AdvanceToNextEvent());
            CommandResult queued = sim.PlaceOrder(Side.Buy, OrderType.Market, 100, 0);
            Assert.IsTrue(queued.Ok, queued.Message);
            StringAssert.Contains("排队", queued.Message);
            Assert.AreEqual(0, sim.Account.Position.Quantity);
            sim.Tick();
            sim.Tick();
            Assert.AreEqual(100, sim.Account.Position.Quantity);
            Assert.AreEqual(0, sim.OpenOrders.Count);
        }

        [Test]
        public void LimitUp_BreakCancelsTheQueue()
        {
            SimConfig config = FlatConfig();
            config.BaseVolume = 0;
            config.EventImpulseBps = 10000;
            config.Events.Add(new NewsEvent
            {
                TradingDayIndex = 0,
                MinuteOfDay = 570,
                FairDeltaBps = 5000,
                Headline = "封板",
                Major = true
            });
            config.Events.Add(new NewsEvent
            {
                TradingDayIndex = 0,
                MinuteOfDay = 571,
                FairDeltaBps = -8000,
                Headline = "炸板",
                Major = true
            });
            GameSimulation sim = GameSimulation.Start(config);
            long cash = sim.Account.Cash.Units;
            Assert.IsTrue(sim.AdvanceToNextEvent());
            Assert.IsTrue(sim.PlaceOrder(Side.Buy, OrderType.Market, 100, 0).Ok);
            Assert.IsTrue(sim.AdvanceToNextEvent());
            Assert.AreEqual(0, sim.Account.Position.Quantity);
            Assert.AreEqual(0, sim.OpenOrders.Count);
            Assert.AreEqual(cash, sim.Account.Cash.Units);
        }

        [Test]
        public void AllFiveExchanges_ShareOneSimulation()
        {
            SimConfig config = SimConfig.Load(DataDir());
            config.WarmupDays = 0;
            GameSimulation sim = GameSimulation.Start(config);
            var ids = new HashSet<string>();
            for (int i = 0; i < sim.Books.Count; i++)
                ids.Add(sim.Books[i].Rules.Id);
            Assert.IsTrue(ids.Contains("dongfang"));
            Assert.IsTrue(ids.Contains("xindalu"));
            Assert.IsTrue(ids.Contains("xiangjiang"));
            Assert.AreEqual("xiangjiang", ExchangeIds.Canonical("xiangiang"));
            Assert.AreEqual("xiangjiang", ExchangeIds.Canonical("xiangjiang"));
            Assert.IsTrue(ids.Contains("crypto"));
            Assert.IsTrue(ids.Contains("dazong"));
            Assert.AreEqual(5, ids.Count);
            Assert.GreaterOrEqual(sim.Books.Count, 300);
        }

        [Test]
        public void EveryExchange_HasFifteenOrMoreSectors()
        {
            SimConfig config = SimConfig.Load(DataDir());
            config.WarmupDays = 0;
            GameSimulation sim = GameSimulation.Start(config);
            var quotes = new List<SectorQuote>();
            sim.CollectSectors(quotes);
            foreach (string exchange in new[] { "dongfang", "xindalu", "xiangjiang", "crypto", "dazong" })
            {
                int sectors = 0;
                for (int i = 0; i < quotes.Count; i++)
                {
                    if (quotes[i].ExchangeId != exchange)
                        continue;
                    sectors++;
                    Assert.GreaterOrEqual(quotes[i].Count, 2, exchange + " " + quotes[i].Sector);
                }
                Assert.GreaterOrEqual(sectors, 15, exchange + " 板块不足 15 个");
            }
            AssertSector(quotes, "dongfang", new[] { "银行", "机械设备", "半导体" }, 8);
        }

        [Test]
        public void DongfangShort_RaisesRegulationAttention()
        {
            SimConfig config = FlatConfig();
            config.Rules.AllowShort = true;
            config.Rules.TPlusDays = 0;
            config.Regulation = RegulationState.LoadFile(Path.Combine(DataDir(), "regulation.json"));
            GameSimulation sim = GameSimulation.Start(config);
            Assert.AreEqual(0, sim.Regulation.Attention);
            Assert.IsTrue(sim.PlaceOrder(Side.Sell, OrderType.Market, 100, 0).Ok);
            Assert.IsTrue(sim.AdvanceToNextOpen());
            Assert.Greater(sim.Regulation.Attention, 0);
            Assert.IsFalse(sim.Imprisoned);
        }

        [Test]
        public void SwitchStock_DoesNotChangeOtherCandles()
        {
            SimConfig stayConfig = Universe();
            SimConfig hopConfig = Universe();
            GameSimulation stay = GameSimulation.Start(stayConfig);
            GameSimulation hop = GameSimulation.Start(hopConfig);
            var rng = new PcgRandom(99UL);
            int hops = 0;
            for (int day = 0; day < 30; day++)
            {
                if (hops < 20)
                {
                    Book pick = hop.Books[rng.Range(0, hop.Books.Count)];
                    var queue = new CommandQueue();
                    queue.Enqueue(new SwitchStockCommand(pick.Ticker));
                    Assert.IsTrue(queue.Drain(hop).Ok, pick.Ticker);
                    hops++;
                }
                Assert.IsTrue(stay.AdvanceToNextOpen());
                Assert.IsTrue(hop.AdvanceToNextOpen());
            }

            Assert.AreEqual(20, hops);
            AssertCandlesMatch(stay, hop);
        }

        [Test]
        public void News_MovesOnlyItsTicker()
        {
            SimConfig config = FlatConfig();
            config.Exchanges[config.Rules.Id] = config.Rules;
            config.Company.Ticker = "AAA";
            config.Listings.Add(Listing("AAA", "甲", config.Rules.Id));
            config.Listings.Add(Listing("BBB", "乙", config.Rules.Id));
            config.Events.Add(new NewsEvent
            {
                TradingDayIndex = 0,
                MinuteOfDay = 570,
                FairDeltaBps = 4000,
                Headline = "甲公司利好",
                Major = true,
                Ticker = "AAA"
            });
            GameSimulation sim = GameSimulation.Start(config);
            long aaaStart = sim.FindBook("AAA").Engine.Prices.Last.Units;
            long bbbStart = sim.FindBook("BBB").Engine.Prices.Last.Units;
            Assert.IsTrue(sim.AdvanceToNextEvent());
            Assert.Greater(sim.FindBook("AAA").Engine.Prices.Last.Units, aaaStart);
            Assert.AreEqual(bbbStart, sim.FindBook("BBB").Engine.Prices.Last.Units);
        }

        [Test]
        public void CommandLog_ReplayMatchesAccountAndCandles()
        {
            GameSimulation live = GameSimulation.Start(TinyUniverse());
            string[] tickers = { "AAA", "BBB", "CCC", "BBB", "AAA" };
            for (int i = 0; i < tickers.Length; i++)
            {
                if (live.Phase != SessionPhase.Trading)
                    Assert.IsTrue(live.AdvanceToNextOpen());
                var queue = new CommandQueue();
                queue.Enqueue(new SwitchStockCommand(tickers[i]));
                CommandResult switched = queue.Drain(live);
                Assert.IsTrue(switched.Ok, switched.Message);
                for (int tick = 0; tick < 8 && live.Phase == SessionPhase.Trading; tick++)
                    live.Tick();
            }

            if (live.Phase != SessionPhase.Trading)
                Assert.IsTrue(live.AdvanceToNextOpen());
            var queueBuy = new CommandQueue();
            queueBuy.Enqueue(new PlaceOrderCommand(Side.Buy, OrderType.Market, live.Rules.LotSize, 0));
            CommandResult bought = queueBuy.Drain(live);
            Assert.IsTrue(bought.Ok, bought.Message);
            for (int day = 0; day < 5; day++)
                Assert.IsTrue(live.AdvanceToNextOpen());

            GameSimulation replay = GameSimulation.Start(TinyUniverse());
            var copy = new List<RecordedCommand>();
            for (int i = 0; i < live.CommandLog.Count; i++)
                copy.Add(live.CommandLog[i]);
            replay.PlayLog(copy);
            Assert.IsTrue(replay.CatchUp(live.Clock));
            Assert.AreEqual(live.Account.Cash.Units, replay.Account.Cash.Units);
            Assert.AreEqual(live.Account.Position.Quantity, replay.Account.Position.Quantity);
            Assert.AreEqual(live.ActiveTicker, replay.ActiveTicker);
            AssertCandlesMatch(live, replay);
        }

        static void AssertCandlesMatch(GameSimulation a, GameSimulation b)
        {
            Assert.AreEqual(a.Books.Count, b.Books.Count);
            for (int i = 0; i < a.Books.Count; i++)
            {
                IReadOnlyList<Candle> left = a.Books[i].Engine.Daily;
                IReadOnlyList<Candle> right = b.Books[i].Engine.Daily;
                Assert.AreEqual(a.Books[i].Ticker, b.Books[i].Ticker);
                Assert.AreEqual(left.Count, right.Count, a.Books[i].Ticker);
                for (int c = 0; c < left.Count; c++)
                {
                    Assert.AreEqual(left[c].Open.Units, right[c].Open.Units, a.Books[i].Ticker + " open " + c);
                    Assert.AreEqual(left[c].High.Units, right[c].High.Units, a.Books[i].Ticker + " high " + c);
                    Assert.AreEqual(left[c].Low.Units, right[c].Low.Units, a.Books[i].Ticker + " low " + c);
                    Assert.AreEqual(left[c].Close.Units, right[c].Close.Units, a.Books[i].Ticker + " close " + c);
                    Assert.AreEqual(left[c].Volume, right[c].Volume, a.Books[i].Ticker + " vol " + c);
                }
            }
        }

        static SimConfig Universe()
        {
            SimConfig config = SimConfig.Load(DataDir());
            config.WarmupDays = 0;
            return config;
        }

        static SimConfig TinyUniverse()
        {
            SimConfig config = FlatConfig();
            config.Exchanges[config.Rules.Id] = config.Rules;
            config.Company.Ticker = "AAA";
            config.Listings.Add(Listing("AAA", "甲", config.Rules.Id));
            config.Listings.Add(Listing("BBB", "乙", config.Rules.Id));
            config.Listings.Add(Listing("CCC", "丙", config.Rules.Id));
            return config;
        }

        static StockListing Listing(string ticker, string name, string exchange)
        {
            return new StockListing
            {
                Ticker = ticker,
                Name = name,
                ExchangeId = exchange,
                StartPrice = Money.FromYuan(10),
                FloatShares = 100000,
                Sector = "工业"
            };
        }

        static void AssertSector(List<SectorQuote> quotes, string exchange, string[] sectors, int minimum = 20)
        {
            for (int i = 0; i < sectors.Length; i++)
            {
                bool found = false;
                for (int j = 0; j < quotes.Count; j++)
                {
                    if (quotes[j].ExchangeId != exchange || quotes[j].Sector != sectors[i])
                        continue;
                    found = true;
                    Assert.GreaterOrEqual(quotes[j].Count, minimum, exchange + " " + sectors[i]);
                }
                Assert.IsTrue(found, exchange + " 缺少板块 " + sectors[i]);
            }
        }

        static string DataDir()
        {
            return Path.Combine(Application.dataPath, "_Project", "Data");
        }

        static GameSimulation Flat()
        {
            return GameSimulation.Start(FlatConfig());
        }

        static SimConfig FlatConfig()
        {
            var config = new SimConfig();
            config.Rules = TestRules();
            config.Company = new Company { Name = "测试公司", Ticker = "TEST" };
            config.StartPrice = Money.FromYuan(10);
            config.StartingCash = Money.FromYuan(100000);
            config.Seed = 7;
            config.WarmupDays = 0;
            config.StartDate = new CivilDate(2026, 1, 5);
            config.PullNumerator = 0;
            config.PullDenominator = 10000;
            config.NoiseTicks = 0;
            config.WickTicks = 0;
            config.EventImpulseBps = 10000;
            config.BaseVolume = 1000;
            return config;
        }

        static ExchangeRules TestRules()
        {
            return new ExchangeRules
            {
                Id = "dongfang",
                Name = "东方交易所",
                LotSize = 100,
                LimitBps = 1000,
                TickUnits = 100,
                CommissionNumerator = 25,
                CommissionDenominator = 100000,
                MinCommission = Money.FromYuan(5),
                StampNumerator = 5,
                StampDenominator = 10000,
                StampOnSellOnly = true,
                SlippageLotsPerExtraTick = 10,
                Sessions = new[]
                {
                    new SessionWindow { OpenMinute = 570, CloseMinute = 690 },
                    new SessionWindow { OpenMinute = 780, CloseMinute = 900 }
                }
            };
        }
    }
}
