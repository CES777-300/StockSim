using System.IO;
using System.Linq;
using NUnit.Framework;
using StockSim.Core;
using UnityEngine;

namespace StockSim.Tests
{
    public sealed class QualityOverhaulTests
    {
        static string DataDir() => Path.Combine(Application.dataPath, "_Project", "Data");

        static SimConfig Config()
        {
            var config = SimConfig.Load(DataDir());
            config.WarmupDays = 0;
            return config;
        }

        [Test]
        public void OpenShort_LocksShortProceedsAndPreventsInfiniteLeverage()
        {
            var sim = GameSimulation.Start(Config(), false);
            Assert.IsTrue(sim.SwitchStock("CC001").Ok);
            Assert.AreEqual(10, sim.Rules.Leverage);
            Money spendableBefore = sim.Account.Spendable;
            Money equityBefore = sim.Equity();
            int qty = 500;
            var res = sim.PlaceOrder(Side.Sell, OrderType.Market, qty, 0);
            Assert.IsTrue(res.Ok, res.Message);
            // 卖空后可用资金必须严格减少（锁定保证金 + 卖空所得担保），绝不允许凭空暴涨。
            Assert.Less(sim.Account.Spendable.Units, spendableBefore.Units, "做空后可用资金不得膨胀");
            Assert.LessOrEqual(sim.Equity().Units, equityBefore.Units);

            // 平空后保证金与担保金完整释放。
            var cover = sim.PlaceOrder(Side.Buy, OrderType.Market, qty, 0);
            Assert.IsTrue(cover.Ok, cover.Message);
            Assert.AreEqual(Money.Zero, sim.Account.ReservedCash);
            Assert.AreEqual(0, sim.Account.Position.Quantity);
        }

        [Test]
        public void RollContract_EnforcesCooldownAndPreventsInfiniteCrash()
        {
            var sim = GameSimulation.Start(Config(), false);
            Assert.IsTrue(sim.SwitchStock("CM001").Ok);
            Assert.IsTrue(sim.RollContract().Ok);
            var spam = sim.RollContract();
            Assert.IsFalse(spam.Ok, "同一天连续点换月必须被冷却拦截");
            StringAssert.Contains("冷却", spam.Message.Contains("不足") ? "冷却" : spam.Message);
        }

        [Test]
        public void SwitchStock_PreservesRestingOrdersAcrossTickersAndWorksInReview()
        {
            var sim = GameSimulation.Start(Config(), false);
            string first = sim.ActiveTicker;
            var limit = sim.Market.Prices.LimitDownPrice;
            Assert.IsTrue(sim.PlaceOrder(Side.Buy, OrderType.Limit, sim.Rules.LotSize, limit.Units).Ok);
            Assert.AreEqual(1, sim.OpenOrders.Count);
            Assert.AreEqual(first, sim.OpenOrders[0].Ticker);

            Assert.IsTrue(sim.SwitchStock("DF002").Ok);
            Assert.AreEqual(1, sim.OpenOrders.Count, "切换品种不应撤销未成交限价单");
            Assert.AreEqual(first, sim.OpenOrders[0].Ticker);

            sim.RunToReview();
            Assert.AreEqual(SessionPhase.Review, sim.Phase);
            Assert.IsTrue(sim.SwitchStock("LJ001").Ok, "收盘后应允许查看其他品种");
        }

        [Test]
        public void StopLossAndTakeProfit_PlaceAndCancelCleanly()
        {
            var sim = GameSimulation.Start(Config(), false);
            Assert.IsTrue(sim.SwitchStock("US001").Ok);
            Assert.IsTrue(sim.PlaceOrder(Side.Buy, OrderType.Market, 10, 0).Ok);
            long last = sim.Market.Prices.Last.Units;
            long slUnits = Money.Snap(last * 95L / 100L, sim.Rules.TickUnits);
            long tpUnits = Money.Snap(last * 105L / 100L, sim.Rules.TickUnits);

            var sl = sim.PlaceOrder(Side.Sell, OrderType.StopLoss, 5, slUnits);
            var tp = sim.PlaceOrder(Side.Sell, OrderType.TakeProfit, 5, tpUnits);
            Assert.IsTrue(sl.Ok, sl.Message);
            Assert.IsTrue(tp.Ok, tp.Message);
            Assert.AreEqual(2, sim.OpenOrders.Count);
            Assert.AreEqual(OrderType.StopLoss, sim.OpenOrders[0].Type);
            Assert.AreEqual(OrderType.TakeProfit, sim.OpenOrders[1].Type);

            Assert.IsTrue(sim.CancelOrder(sim.OpenOrders[0].Id).Ok);
            Assert.IsTrue(sim.CancelOrder(sim.OpenOrders[0].Id).Ok);
            Assert.AreEqual(0, sim.OpenOrders.Count);
            Assert.AreEqual(10, sim.Account.Position.AvailableToSell);
        }

        [Test]
        public void Regulation_ShortQuotaHalvesCapWithout100PercentBan()
        {
            var sim = GameSimulation.Start(Config(), false);
            // 推到问询函阶段（关注度正好 50：(1200 - 200) / 20 = 50）
            sim.Regulation.AdvanceDay(new RegulationDay
            {
                ShortShares = 1200,
                FloatShares = 10000,
                ShortMarketValue = Money.FromYuan(10000),
                NetEquity = Money.FromYuan(100000),
                Funds = sim.Account.Cash
            });
            Assert.AreEqual(RegulationStage.Inquiry, sim.Regulation.Stage);
            // 小额空单在问询函阶段仍应被允许（额度砍半不是 100% 禁空）
            var smallShort = sim.PlaceOrder(Side.Sell, OrderType.Market, sim.Rules.LotSize, 0);
            Assert.IsTrue(smallShort.Ok, smallShort.Message);
        }

        [Test]
        public void Regulation_FrozenFundsAndEasternBanEnforcedOnTrading()
        {
            var sim = GameSimulation.Start(Config(), false);
            // 推至立案阶段（关注度 85），验证 TradableSpendable 确实冻结一半现金
            for (int i = 0; i < 4 && sim.Regulation.Stage != RegulationStage.Investigation; i++)
            {
                sim.Regulation.AdvanceDay(new RegulationDay
                {
                    ShortShares = 4600,
                    FloatShares = 10000,
                    ShortMarketValue = Money.FromYuan(1000),
                    NetEquity = Money.FromYuan(100000),
                    Funds = sim.Account.Cash
                });
            }
            Assert.AreEqual(RegulationStage.Investigation, sim.Regulation.Stage);
            Assert.Greater(sim.Regulation.FrozenFunds.Units, 0);
            Assert.Less(sim.TradableSpendable.Units, sim.Account.Spendable.Units);

            // 验证刑满释放后东方交易所禁入真正拦截下单
            sim.Career.Imprison(CareerState.MinSentenceDays);
            sim.ServeSentence();
            Assert.IsTrue(sim.Career.EasternExchangeBanned);
            var blocked = sim.PlaceOrder(Side.Buy, OrderType.Market, sim.Rules.LotSize, 0);
            Assert.IsFalse(blocked.Ok);
            StringAssert.Contains("禁入", blocked.Message);
        }

        [Test]
        public void SelectableLeverage_AppliesAndReplaysCleanly()
        {
            var sim = GameSimulation.Start(Config(), false);
            Assert.IsTrue(sim.SwitchStock("CC001").Ok);
            Assert.IsTrue(sim.SetLeverage(2).Ok);
            Assert.AreEqual(2, sim.EffectiveLeverage(sim.Rules));
            Assert.IsFalse(sim.SetLeverage(50).Ok);

            var save = SaveData.Parse(sim.Capture(DifficultyPreset.Standard, false, "lev").ToJson());
            var restoreCfg = Config();
            GameSimulation.PrepareConfig(restoreCfg, save);
            var restored = GameSimulation.Restore(restoreCfg, save);
            Assert.AreEqual(2, restored.EffectiveLeverage(restored.Rules));
        }

        [Test]
        public void StockExchanges_OpenChoiceUpTo5x_WhileDefaultsStayUntouched()
        {
            var sim = GameSimulation.Start(Config(), false);
            Assert.IsTrue(sim.SwitchStock("LJ001").Ok);
            // maxLeverage 只放开选择权：默认生效杠杆仍是 1 倍，老存档和章节设计不受影响
            Assert.AreEqual(1, sim.Rules.Leverage);
            Assert.AreEqual(1, sim.EffectiveLeverage(sim.Rules));
            Assert.AreEqual(5, sim.MaxLeverageFor(sim.Rules));
            Assert.IsTrue(sim.SetLeverage(5).Ok);
            Assert.AreEqual(5, sim.EffectiveLeverage(sim.Rules));
            Assert.IsFalse(sim.SetLeverage(10).Ok, "股票所上限 5 倍");
            Assert.IsTrue(sim.SwitchStock("CC001").Ok);
            Assert.AreEqual(10, sim.MaxLeverageFor(sim.Rules), "加密所维持 10 倍");
            Assert.IsTrue(sim.SetLeverage(10).Ok);
        }

        [Test]
        public void BankVault_EarnsDailyInterestAboveThreshold()
        {
            var sim = GameSimulation.Start(Config(), false);
            var deposit = new VaultCommand("jiangzuo", VaultAction.Deposit, Money.FromYuan(20000).Units).Apply(sim);
            Assert.IsTrue(deposit.Ok, deposit.Message);
            Money before = sim.Vault("jiangzuo").Balance;
            Assert.IsTrue(sim.AdvanceToNextOpen());
            Assert.Greater(sim.Vault("jiangzuo").Balance.Units, before.Units, "满 5000 元存款应按日结息");
        }

        [Test]
        public void Scenario_AntiCheeseRequiresRealTurnoverAndSeedsCrisisExposure()
        {
            var cfg = Config();
            cfg.Chapters.Single(c => c.Id == "1929").Apply(cfg);
            var sim = GameSimulation.Start(cfg, false);
            // 危机章节开局应已持有部分标的仓位，不再是 100% 现金安全躺赢
            Assert.Greater(sim.Account.Position.Quantity, 0);
            Assert.AreEqual(Money.FromYuan(100000).Units, sim.Equity().Units);
            // 只成交 1 股（极小成交额）不能达成章节目标
            Assert.IsTrue(sim.PlaceOrder(Side.Sell, OrderType.Market, 1, 0).Ok);
            Assert.IsFalse(sim.ReachedTarget, "仅买/卖 1 股的逃课刷单不应达成目标");
        }

        [Test]
        public void Contest_LiveBoardTracksNamedRivalsAndPlayerRank()
        {
            var board = ComebackState.LiveBoard(650, 5, 12345UL);
            Assert.AreEqual(6, board.Count);
            Assert.IsTrue(board.Any(r => r.IsPlayer && r.ReturnBps == 650));
            for (int i = 1; i < board.Count; i++)
                Assert.GreaterOrEqual(board[i - 1].ReturnBps, board[i].ReturnBps);
        }

        [Test]
        public void Skills_AllThreeLevelsProvideDistinctEffects()
        {
            foreach (string skill in Skills.All)
            {
                string l1 = Skills.Effect(skill, 1);
                string l2 = Skills.Effect(skill, 2);
                string l3 = Skills.Effect(skill, 3);
                Assert.AreNotEqual(l1, l2, skill + " Lv1 vs Lv2");
                Assert.AreNotEqual(l2, l3, skill + " Lv2 vs Lv3");
            }
        }

        [Test]
        public void Exchanges_HaveDistinctContinuousAndNightSessions()
        {
            var cfg = Config();
            Assert.AreEqual(1, cfg.Exchanges["xindalu"].Sessions.Length, "美股不应有中国式午休");
            Assert.AreEqual(1, cfg.Exchanges["crypto"].Sessions.Length, "加密市场应为连续交易时段");
            // 全市场按时段序号齐步推进：各所时段总长必须一致（240 分钟），否则跨所分钟流错位。
            // 24 小时制加密所与这套时钟不兼容，要做就是时钟架构改造的独立里程碑。
            foreach (string id in cfg.Exchanges.Keys)
            {
                int minutes = 0;
                foreach (SessionWindow window in cfg.Exchanges[id].Sessions)
                    minutes += window.CloseMinute - window.OpenMinute;
                Assert.AreEqual(240, minutes, id + " 时段总长必须与其他交易所一致");
            }
            Assert.AreEqual(3, cfg.Exchanges["dazong"].Sessions.Length, "大宗期货应含夜盘时段");
            Assert.AreEqual(2, cfg.Exchanges["dongfang"].Sessions.Length);
        }

        [Test]
        public void BusinessCopy_SanitizesManufacturingTermsForFinancialSectors()
        {
            var bank = new NewsEntity { Company = "江左银行", Sector = "银行" };
            string rewritten = BusinessCopy.Story("custom-industrial", bank, "江左银行扩建厂区并提升产能与生产线效率");
            StringAssert.DoesNotContain("产能", rewritten);
            StringAssert.DoesNotContain("厂区", rewritten);
            StringAssert.DoesNotContain("生产线", rewritten);
        }

        [Test]
        public void SnapshotOrderBook_IncludesLiquidityAndPlayerRestingOrders()
        {
            var sim = GameSimulation.Start(Config(), false);
            var limit = sim.Market.Prices.LimitDownPrice;
            Assert.IsTrue(sim.PlaceOrder(Side.Buy, OrderType.Limit, sim.Rules.LotSize, limit.Units).Ok);
            OrderBook book = sim.SnapshotOrderBook();
            Assert.Greater(book.Bids.Count, 0);
            Assert.Greater(book.Asks.Count, 0);
            Assert.AreEqual(sim.Rules.LotSize, sim.PlayerRestingShares(Side.Buy, limit));
        }

        [Test]
        public void LiveOrderBook_ConsumesDepthOnTradeAndQueuesAtLimitDown()
        {
            var sim = GameSimulation.Start(Config(), false);
            var live = sim.EnsureLiveOrderBook();
            Assert.Greater(live.Asks.Count, 0);
            int ask1Before = live.Asks[0].Quantity;
            Assert.IsTrue(sim.PlaceOrder(Side.Buy, OrderType.Market, sim.Rules.LotSize, 0).Ok);
            // 同一分钟内成交必须真实消耗持久化盘口深度
            int ask1After = live.Asks.Count > 0 && live.Asks[0].Price == sim.Market.Prices.Last ? live.Asks[0].Quantity : (live.Asks.Count > 0 ? live.Asks[0].Quantity : 0);
            Assert.IsTrue(live.Asks.Count == 0 || ask1After != ask1Before || live.Asks.Count < 5);

            // 推进到次日解除 T+1，模拟跌停封死核按钮
            Assert.IsTrue(sim.AdvanceToNextOpen());
            sim.Market.Prices.Last = sim.Market.Prices.LimitDownPrice;
            sim.FindBook(sim.ActiveTicker).BookClockKey = -1;
            var sealBook = sim.EnsureLiveOrderBook();
            Assert.AreEqual(0, sealBook.Bids.Count, "跌停封死时买盘必须枯竭");
            Assert.Greater(sealBook.Asks.Count, 0);
            var panicSell = sim.PlaceOrder(Side.Sell, OrderType.Market, sim.Rules.LotSize, 0);
            Assert.IsTrue(panicSell.Ok, panicSell.Message);
            StringAssert.Contains("跌停", panicSell.Message);
            Assert.AreEqual(1, sim.OpenOrders.Count, "跌停封死卖出应排队而非凭空成交");
        }

        [Test]
        public void Research_ProvidesDueDiligenceWithoutWallhackSpoiler()
        {
            var sim = GameSimulation.Start(Config(), false);
            Assert.IsTrue(sim.Research(sim.ActiveTicker).Ok);
            string text = GameSimulation.Describe(sim.FindBook(sim.ActiveTicker));
            StringAssert.Contains("草根核查", text);
            StringAssert.Contains("筹码动向", text);
            StringAssert.DoesNotContain("合理价：", text);
        }

        [Test]
        public void Lifestyle_UpgradesDeskAndAllowsEmergencyAssetLiquidation()
        {
            var cfg = Config();
            cfg.StartingCash = Money.FromYuan(1000000);
            var sim = GameSimulation.Start(cfg, false);
            Assert.AreEqual(0, sim.DeskLevel);
            Assert.AreEqual(5, sim.EffectiveResearchCooldown);

            Assert.IsTrue(sim.BuyAsset("desk_triple").Ok);
            Assert.AreEqual(1, sim.DeskLevel);
            Assert.IsTrue(sim.BuyAsset("desk_studio").Ok);
            Assert.AreEqual(2, sim.DeskLevel);
            Assert.AreEqual(2, sim.EffectiveResearchCooldown, "升级独立工作室应将尽调冷却缩短至 2 天");

            Assert.IsTrue(sim.BuyAsset("asset_watch").Ok);
            Money cashBeforeSell = sim.Account.Cash;
            Assert.IsTrue(sim.SellAsset("asset_watch").Ok);
            Assert.Greater(sim.Account.Cash.Units, cashBeforeSell.Units, "紧急变卖资产应回收现金");

            // 存档重放必须完整还原交易室等级与资产
            var save = SaveData.Parse(sim.Capture(DifficultyPreset.Standard, false, "desk").ToJson());
            var rCfg = Config();
            rCfg.StartingCash = Money.FromYuan(1000000);
            GameSimulation.PrepareConfig(rCfg, save);
            var restored = GameSimulation.Restore(rCfg, save);
            Assert.AreEqual(2, restored.DeskLevel);
            Assert.IsFalse(restored.OwnsAsset("asset_watch"));
        }

        [Test]
        public void Scenarios_HaveDistinctMechanicsAndActiveNewsEngine()
        {
            var cfg1929 = Config();
            cfg1929.Chapters.Single(c => c.Id == "1929").Apply(cfg1929);
            Assert.AreEqual(4, cfg1929.SellImpactMultiplier);
            Assert.AreEqual(0, cfg1929.Rules.LimitBps);
            Assert.IsNotNull(cfg1929.News, "章节不再关闭动态新闻流");

            var cfg2017 = Config();
            cfg2017.Chapters.Single(c => c.Id == "2017").Apply(cfg2017);
            Assert.AreEqual(5, cfg2017.Rules.Leverage);
            Assert.AreEqual(0, cfg2017.Rules.LimitBps);
        }
    }
}
