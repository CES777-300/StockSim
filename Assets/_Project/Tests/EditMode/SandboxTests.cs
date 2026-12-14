using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using StockSim.Core;
using UnityEngine;

namespace StockSim.Tests
{
    public class SandboxTests
    {
        [Test]
        public void Sandbox_ChangesCashSeedRegulationAndLeverage()
        {
            SimConfig config = Load();
            var sandbox = new SandboxSettings
            {
                StartingCash = Money.FromYuan(5000000),
                Seed = 777,
                Regulation = SandboxSettings.RegulationOff,
                Leverage = 50,
                WarmupDays = 30
            };
            sandbox.Apply(config);
            GameSimulation sim = GameSimulation.Start(config, true);
            Assert.AreEqual(Money.FromYuan(5000000).Units, sim.Account.Cash.Units);
            Assert.AreEqual(777UL, sim.Seed);
            Assert.IsNull(sim.Regulation, "关闭监管就没有关注度");
            Assert.AreEqual(50, sim.FindBook("CC001").Rules.Leverage);
            Assert.AreEqual(1, sim.FindBook("LJ001").Rules.Leverage, "股票不受杠杆设置影响");
            Assert.AreEqual(30, sim.DailyHistory.Count);
        }

        [Test]
        public void Sandbox_ShiftsStorylinesWithWarmup()
        {
            SimConfig normal = Load();
            SimConfig shortWarmup = Load();
            new SandboxSettings { WarmupDays = 30 }.Apply(shortWarmup);
            int normalDay = FirstStoryDay(normal) - normal.WarmupDays;
            int shortDay = FirstStoryDay(shortWarmup) - shortWarmup.WarmupDays;
            Assert.AreEqual(normalDay, shortDay, "主线要从开局那天起算");
        }

        [Test]
        public void Sandbox_SurvivesSaveAndRestore()
        {
            var sandbox = new SandboxSettings { StartingCash = Money.FromYuan(2000000), Seed = 99, VolatilityPercent = 200, NewsPercent = 50, Regulation = SandboxSettings.RegulationStrict, WarmupDays = 30 };
            SimConfig config = Load();
            sandbox.Apply(config);
            GameSimulation live = GameSimulation.Start(config, false);
            var queue = new CommandQueue();
            queue.Enqueue(new PlaceOrderCommand(Side.Buy, OrderType.Market, 1000, 0));
            queue.Drain(live);
            for (int i = 0; i < 30; i++)
                live.Tick();

            SaveData save = live.Capture(DifficultyPreset.Standard, false, "test");
            save.Sandbox = sandbox;
            SaveData parsed = SaveData.Parse(save.ToJson());
            Assert.IsNotNull(parsed.Sandbox);
            SimConfig again = Load();
            GameSimulation.PrepareConfig(again, parsed);
            GameSimulation back = GameSimulation.Restore(again, parsed);
            Assert.AreEqual(live.Equity().Units, back.Equity().Units);
            Assert.AreEqual(live.Market.Prices.Last.Units, back.Market.Prices.Last.Units);
            Assert.AreEqual(live.Clock.MinuteOfDay, back.Clock.MinuteOfDay);
        }

        [Test]
        public void Search_RanksTickerThenNamePrefixThenContains()
        {
            GameSimulation sim = GameSimulation.Start(Load(), false);
            List<Book> exact = StockSearch.Find(sim.Books, "lj001", 5);
            Assert.AreEqual("LJ001", exact[0].Ticker, "代码不分大小写，完全匹配排第一");
            List<Book> name = StockSearch.Find(sim.Books, "临江", 10);
            Assert.AreEqual("临江精密", name[0].Name);
            foreach (Book book in StockSearch.Find(sim.Books, "银行", 10))
                Assert.IsTrue(book.Name.Contains("银行") || book.Ticker.Contains("银行"));
            Assert.AreEqual(0, StockSearch.Find(sim.Books, "   ", 10).Count);
            Assert.AreEqual(0, StockSearch.Find(sim.Books, "不存在的公司", 10).Count);
            Assert.LessOrEqual(StockSearch.Find(sim.Books, "D", 10).Count, 10);
        }

        static int FirstStoryDay(SimConfig config)
        {
            int day = int.MaxValue;
            foreach (NewsEvent item in config.Events)
            {
                if (item.ArchetypeId != null && item.ArchetypeId.StartsWith("story:") && item.TradingDayIndex < day)
                    day = item.TradingDayIndex;
            }
            return day;
        }

        static SimConfig Load()
        {
            return SimConfig.Load(Path.Combine(Application.dataPath, "_Project", "Data"));
        }
    }
}
