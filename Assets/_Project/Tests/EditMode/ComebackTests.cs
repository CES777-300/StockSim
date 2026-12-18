using System.IO;
using NUnit.Framework;
using StockSim.Core;
using UnityEngine;

namespace StockSim.Tests
{
    public class ComebackTests
    {
        [Test]
        public void Equity_CountsHoldingsInStocksOffScreen()
        {
            GameSimulation sim = Start();
            Run(sim, new SwitchStockCommand("LJ001"));
            Assert.IsTrue(Run(sim, new PlaceOrderCommand(Side.Buy, OrderType.Market, 1000, 0)).Ok);
            Money before = sim.Equity();
            Assert.IsTrue(Run(sim, new SwitchStockCommand("DF002")).Ok);
            Assert.AreEqual(before.Units, sim.Equity().Units, "切到别的股票后，临江精密的持仓不该从总资产里消失");
        }

        [Test]
        public void Prison_ServeSentenceReleasesAndTradingResumes()
        {
            GameSimulation sim = Start();
            while (!sim.Regulation.Imprisoned)
            {
                sim.Regulation.AdvanceDay(new RegulationDay
                {
                    ShortShares = 1000,
                    FloatShares = 1000,
                    ShortMarketValue = Money.FromYuan(50000),
                    NetEquity = Money.FromYuan(100000),
                    Funds = Money.FromYuan(100000),
                    SupportActive = true
                });
            }
            sim.RunToReview();
            Assert.IsTrue(sim.Career.Imprisoned);
            Assert.IsFalse(Run(sim, new PlaceOrderCommand(Side.Buy, OrderType.Market, 100, 0)).Ok);

            CommandResult served = Run(sim, new ServeSentenceCommand());
            Assert.IsTrue(served.Ok, served.Message);
            Assert.IsFalse(sim.Imprisoned, "刑满后监管和生涯两边都要放人");
            Assert.IsFalse(sim.Regulation.Imprisoned);
            Assert.AreEqual(CreditGrade.D, sim.Career.Credit);
            StringAssert.Contains("刑满释放", sim.CareerNotice);

            Assert.IsFalse(Run(sim, new TakeJobCommand("manager")).Ok, "信用 D 进不了客户经理");
            Assert.IsTrue(Run(sim, new TakeJobCommand("rider")).Ok);
            sim.AdvanceToNextOpen();
            sim.RunToReview();
            Assert.Greater(sim.Account.Cash.Units, 0L, "出狱后打工要能发工资");
        }

        [Test]
        public void Challenge_WagesDoNotCountAndFirmAbsorbsLoss()
        {
            GameSimulation sim = Start();
            Money own = sim.Equity();
            Assert.IsTrue(Run(sim, new TakeJobCommand("manager")).Ok);
            Assert.IsTrue(Run(sim, new StartChallengeCommand("wuqiao_1")).Ok);
            Assert.IsFalse(Run(sim, new StartChallengeCommand("wuqiao_2")).Ok, "二级要先过一级");
            for (int day = 0; day < 25 && sim.Comeback.Challenge != null; day++)
            {
                sim.RunToReview();
                sim.AdvanceToNextOpen();
            }
            Assert.IsNull(sim.Comeback.Challenge);
            CollectionAssert.DoesNotContain(sim.Comeback.PassedFirms, "wuqiao_1", "没交易只领工资，不该通过考核");
            long fee = sim.ComebackBook.FindFirm("wuqiao_1").Fee.Units;
            Assert.AreEqual(own.Units - fee + sim.Comeback.Earned.Units, sim.Equity().Units, "公司本金要全部退回，工资归自己，考核费不退");
        }

        [Test]
        public void Loan_OverdueTakesCashAndDropsCredit()
        {
            GameSimulation sim = Start();
            Money limit = sim.ComebackBook.Loan.LimitFor(sim.Career.Credit);
            Assert.IsTrue(Run(sim, new BorrowCommand(limit.Units)).Ok);
            Assert.IsFalse(Run(sim, new BorrowCommand(1)).Ok, "不能超过额度");
            int lots = (int)(sim.Account.Spendable.Units * 9L / 10L / sim.Market.Prices.Last.Units / 100L);
            Assert.IsTrue(Run(sim, new PlaceOrderCommand(Side.Buy, OrderType.Market, lots * 100, 0)).Ok, "要把现金压进股票里，催收才划不够");
            for (int day = 0; day < sim.ComebackBook.Loan.Days + 1; day++)
            {
                sim.RunToReview();
                sim.AdvanceToNextOpen();
            }
            Assert.IsTrue(sim.Comeback.LoanOverdue);
            Assert.AreEqual(CreditGrade.D, sim.Career.Credit);
            Assert.IsFalse(Run(sim, new BorrowCommand(1)).Ok, "逾期后借不到钱");
        }

        [Test]
        public void Leverage_LongIsForceClosedWhenMarginRunsThin()
        {
            GameSimulation sim = GameSimulation.Start(SimConfig.Load(Path.Combine(Application.dataPath, "_Project", "Data")), false);
            Assert.IsTrue(Run(sim, new SwitchStockCommand("CC001")).Ok);
            Assert.AreEqual(10, sim.Rules.Leverage);
            Money start = sim.Equity();
            int size = (int)(Money.FromYuan(50000).Units * 10L / sim.Market.Prices.Last.Units);
            CommandResult buy = Run(sim, new PlaceOrderCommand(Side.Buy, OrderType.Market, size, 0));
            Assert.IsTrue(buy.Ok, buy.Message);
            Assert.Greater(sim.Account.Position.MarginUnits, 0L);

            sim.Market.Prices.ApplyFairDelta(-3000);
            for (int i = 0; i < 400 && sim.Account.Position.Quantity > 0; i++)
                sim.Tick();

            Assert.AreEqual(0, sim.Account.Position.Quantity, "保证金跌破一半必须强平");
            StringAssert.Contains("强平", sim.CareerNotice);
            Money lost = start - sim.Equity();
            Assert.Less(lost.Units, Money.FromYuan(50000).Units, "强平要在亏光保证金之前发生");
            Assert.Greater(lost.Units, Money.FromYuan(20000).Units);
        }

        [Test]
        public void Hardcore_HasNoComebackDesk()
        {
            SimConfig config = SimConfig.Load(Path.Combine(Application.dataPath, "_Project", "Data"));
            DifficultyPreset.Apply(config, DifficultyPreset.Hardcore);
            GameSimulation sim = GameSimulation.Start(config, true);
            Assert.IsTrue(sim.Hardcore);
            Assert.IsFalse(Run(sim, new TakeJobCommand("rider")).Ok);
            Assert.IsFalse(Run(sim, new BorrowCommand(Money.FromYuan(1000).Units)).Ok);
            Assert.IsFalse(Run(sim, new JoinContestCommand()).Ok);
            Assert.IsFalse(Run(sim, new StartChallengeCommand("wuqiao_1")).Ok);
            Assert.IsTrue(Run(sim, new PlaceOrderCommand(Side.Buy, OrderType.Market, 100, 0)).Ok, "交易本身照常");
        }

        [Test]
        public void Contest_RankIsSeededAndMonotonic()
        {
            int low = ComebackState.ContestRank(-2000, 50, 42UL);
            int mid = ComebackState.ContestRank(0, 50, 42UL);
            int high = ComebackState.ContestRank(3000, 50, 42UL);
            Assert.AreEqual(mid, ComebackState.ContestRank(0, 50, 42UL));
            Assert.GreaterOrEqual(low, mid);
            Assert.GreaterOrEqual(mid, high);
            Assert.AreEqual(1, high);
        }

        [Test]
        public void Shift_RiderIncomeLandsInAccount()
        {
            GameSimulation sim = Start();
            Assert.IsTrue(Run(sim, new TakeJobCommand("rider")).Ok);
            long income = Money.FromYuan(10).Units + 5000L; // 10.5 元跑单实收
            Money cashBefore = sim.Account.Cash;
            CommandResult shift = Run(sim, new ShiftCommand("rider", 70, income));
            Assert.IsTrue(shift.Ok, shift.Message);
            StringAssert.Contains("跑单实收", sim.Comeback.ShiftReport);
            long bonus = sim.Comeback.ShiftBonus.Units;
            Assert.GreaterOrEqual(bonus, income, "绩效之外还要把跑单实收记进班次收入");
            sim.RunToReview();
            Assert.AreEqual(cashBefore.Units + sim.Comeback.Job.Wage.Units + bonus, sim.Account.Cash.Units,
                "收盘后底薪+绩效+跑单实收要一起到账");
        }

        [Test]
        public void Shift_IncomeIsCappedAgainstForgedCommands()
        {
            GameSimulation sim = Start();
            Assert.IsTrue(Run(sim, new TakeJobCommand("rider")).Ok);
            // 伪造命令报一亿，封顶在底薪两倍以内。
            CommandResult shift = Run(sim, new ShiftCommand("rider", 70, 100_000_000_000L));
            Assert.IsTrue(shift.Ok, shift.Message);
            Assert.LessOrEqual(sim.Comeback.ShiftBonus.Units, sim.Comeback.Job.Wage.Units * 3L);
        }

        [Test]
        public void ShiftCodec_RoundTripsIncomeAndReadsOldSaves()
        {
            var entry = new RecordedCommand { Day = 0, Minute = 600, Command = new ShiftCommand("rider", 88, 1234567L, 3, 2, 1) };
            string encoded = CommandCodec.Encode(entry);
            StringAssert.Contains("i1234567", encoded);
            var shift = (ShiftCommand)CommandCodec.Decode(JsonValue.Parse(encoded)).Command;
            Assert.AreEqual(1234567L, shift.IncomeUnits);
            Assert.AreEqual(3, shift.Misprints.Count);
            Assert.AreEqual(3, shift.Misprints[0]);

            // 旧存档：没有收入段，校样直接从第三个参数开始。
            const string oldJson = "{\"d\":0,\"m\":600,\"c\":true,\"t\":\"shift\",\"a\":[\"rider\",\"88\",\"3\",\"2\",\"1\"]}";
            var oldShift = (ShiftCommand)CommandCodec.Decode(JsonValue.Parse(oldJson)).Command;
            Assert.AreEqual(0L, oldShift.IncomeUnits);
            Assert.AreEqual(3, oldShift.Misprints.Count);
        }

        static GameSimulation Start()
        {
            return GameSimulation.Start(SimConfig.Load(Path.Combine(Application.dataPath, "_Project", "Data")), true);
        }

        static CommandResult Run(GameSimulation sim, ICommand command)
        {
            var queue = new CommandQueue();
            queue.Enqueue(command);
            return queue.Drain(sim);
        }
    }
}
