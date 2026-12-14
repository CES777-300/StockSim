using System;
using System.IO;
using System.Runtime.Serialization;
using NUnit.Framework;
using StockSim.Core;
using UnityEngine;

namespace StockSim.Tests
{
    public class SaveTests
    {
        [Test]
        public void RunHistory_RoundTripsAndOldSavesStillLoad()
        {
            var save = new SaveData();
            Assert.IsNull(SaveData.Parse(save.ToJson()).Stats);
            save.Stats = new RunStats
            {
                StartDay = 30, PeakEquity = Money.FromYuan(500000),
                Fills = 13, Researches = 4, EverBankrupt = true, EverJailed = true
            };
            save.Stats.TradedExchanges.Add("dongfang");
            save.Endings.Add("comeback");
            SaveData restored = SaveData.Parse(save.ToJson());
            Assert.AreEqual(save.Stats.PeakEquity.Units, restored.Stats.PeakEquity.Units);
            Assert.AreEqual(13, restored.Stats.Fills);
            Assert.AreEqual(4, restored.Stats.Researches);
            Assert.IsTrue(restored.Stats.EverBankrupt && restored.Stats.EverJailed);
            CollectionAssert.AreEquivalent(save.Stats.TradedExchanges, restored.Stats.TradedExchanges);
            CollectionAssert.AreEquivalent(save.Endings, restored.Endings);
        }

        [Test]
        public void InvalidVersionOrClock_IsRejectedBeforeReplay()
        {
            string json = new SaveData().ToJson();
            Assert.Throws<FormatException>(() => SaveData.Parse(json.Replace("\"version\":1", "\"version\":99")));
            Assert.Throws<FormatException>(() => SaveData.Parse(json.Replace("\"minute\":0", "\"minute\":-1")));
        }

        [Test]
        public void ReplacingCorruptPrimary_PreservesLastGoodBackup()
        {
            string slot = "test-" + Guid.NewGuid().ToString("N");
            string path = StockSim.Unity.SaveGame.PathFor(slot);
            try
            {
                StockSim.Unity.SaveGame.Write(slot, new SaveData { Seed = 11 });
                StockSim.Unity.SaveGame.Write(slot, new SaveData { Seed = 22 });
                File.WriteAllText(path, "{");
                StockSim.Unity.SaveGame.Write(slot, new SaveData { Seed = 33 });
                Assert.AreEqual(33UL, StockSim.Unity.SaveGame.Read(slot).Seed);
                Assert.AreEqual(11UL, SaveData.Parse(File.ReadAllText(path + ".bak")).Seed);
            }
            finally
            {
                File.Delete(path);
                File.Delete(path + ".bak");
                File.Delete(path + ".tmp");
            }
        }

        [Test]
        public void SaveThenRestore_ReproducesTheSameGame()
        {
            GameSimulation live = Start();
            Run(live, new SwitchStockCommand("LJ001"));
            Run(live, new PlaceOrderCommand(Side.Buy, OrderType.Market, 500, 0));
            Run(live, new TakeJobCommand("assistant"));
            for (int i = 0; i < 40; i++)
                live.Tick();
            Run(live, new SwitchStockCommand("DF002"));
            Run(live, new PlaceOrderCommand(Side.Buy, OrderType.Limit, 300, live.Market.Prices.Last.Units));
            live.AdvanceToNextEvent();
            Run(live, new PlaceOrderCommand(Side.Buy, OrderType.Market, 100, 0));
            live.RunToReview();
            Run(live, new OpenBankCardCommand("jiangzuo", "credit"));
            Run(live, new BorrowCommand(Money.FromYuan(20000).Units));
            live.AdvanceToNextOpen();
            Run(live, new StartChallengeCommand("wuqiao_1"));
            for (int i = 0; i < 25; i++)
                live.Tick();

            string json = live.Capture(DifficultyPreset.Standard, true, "test").ToJson();
            SaveData parsed = SaveData.Parse(json);
            SimConfig config = SimConfig.Load(DataDir());
            GameSimulation.PrepareConfig(config, parsed);
            GameSimulation back = GameSimulation.Restore(config, parsed);

            Assert.AreEqual(live.Clock.TradingDayIndex, back.Clock.TradingDayIndex);
            Assert.AreEqual(live.Clock.MinuteOfDay, back.Clock.MinuteOfDay);
            Assert.AreEqual(live.Phase, back.Phase);
            Assert.AreEqual(live.ActiveTicker, back.ActiveTicker);
            Assert.AreEqual(live.Account.Cash.Units, back.Account.Cash.Units);
            Assert.AreEqual(live.Account.Position.Quantity, back.Account.Position.Quantity);
            Assert.AreEqual(live.Equity().Units, back.Equity().Units);
            Assert.AreEqual(live.Banking.Cards.Count, back.Banking.Cards.Count);
            Assert.AreEqual(live.Comeback.LoanDebt.Units, back.Comeback.LoanDebt.Units);
            Assert.AreEqual(live.Comeback.Job.Id, back.Comeback.Job.Id);
            Assert.IsNotNull(back.Comeback.Challenge);
            Assert.AreEqual(live.CommandLog.Count, back.CommandLog.Count, "读档后的日志要能继续往下存");
            for (int b = 0; b < live.Books.Count; b += 17)
                Assert.AreEqual(live.Books[b].Engine.Prices.Last.Units, back.Books[b].Engine.Prices.Last.Units, live.Books[b].Ticker);
        }

        [Test]
        public void Parse_RejectsGarbage()
        {
            Assert.Catch(() => SaveData.Parse("{\"seed\":\"1\""));
        }

        [Test]
        public void Codec_KnowsEveryCommand()
        {
            foreach (Type type in typeof(ICommand).Assembly.GetTypes())
            {
                if (!typeof(ICommand).IsAssignableFrom(type) || type.IsInterface || type.IsAbstract)
                    continue;
                var command = (ICommand)FormatterServices.GetUninitializedObject(type);
                var entry = new RecordedCommand { Day = 1, Minute = 600, Command = command };
                string json = CommandCodec.Encode(entry);
                RecordedCommand back = CommandCodec.Decode(JsonValue.Parse(json));
                Assert.AreEqual(type, back.Command.GetType(), type.Name + " 存不进存档");
            }
        }

        static GameSimulation Start()
        {
            return GameSimulation.Start(SimConfig.Load(DataDir()), true);
        }

        static string DataDir()
        {
            return Path.Combine(Application.dataPath, "_Project", "Data");
        }

        static CommandResult Run(GameSimulation sim, ICommand command)
        {
            var queue = new CommandQueue();
            queue.Enqueue(command);
            return queue.Drain(sim);
        }
    }
}
