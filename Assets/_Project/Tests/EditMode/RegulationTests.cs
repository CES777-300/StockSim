using NUnit.Framework;
using StockSim.Core;

namespace StockSim.Tests
{
    public class RegulationTests
    {
        [Test]
        public void Attention_Reaches30_50_70_And85()
        {
            RegulationState state = State();

            state.AdvanceDay(Day(29, 10000));
            Assert.AreEqual(29, state.Attention);
            Assert.AreEqual(RegulationStage.Clean, state.Stage);
            Assert.AreEqual("清白", state.StageLabel);
            Assert.IsTrue(state.CanOpenShort);
            Assert.IsFalse(state.ShortQuotaHalved);
            Assert.AreEqual(1000, state.ApplyShortQuota(1000));
            Assert.AreEqual(0, state.TransferDelayDays);
            Assert.IsFalse(state.CountdownActive);

            state.AdvanceDay(Day(1, 10000));
            Assert.AreEqual(30, state.Attention);
            Assert.AreEqual(RegulationStage.WindowGuidance, state.Stage);
            Assert.AreEqual("窗口指导", state.StageLabel);
            Assert.IsTrue(state.CanOpenShort);

            state.AdvanceDay(Day(19, 10000));
            Assert.AreEqual(49, state.Attention);
            Assert.AreEqual(RegulationStage.WindowGuidance, state.Stage);
            Assert.AreEqual(1000, state.ApplyShortQuota(1000));

            state.AdvanceDay(Day(1, 10000));
            Assert.AreEqual(50, state.Attention);
            Assert.AreEqual(RegulationStage.Inquiry, state.Stage);
            Assert.AreEqual("问询函", state.StageLabel);
            Assert.IsTrue(state.ShortQuotaHalved);
            Assert.AreEqual(500, state.ApplyShortQuota(1000));
            Assert.AreEqual(50, state.ApplyShortQuota(101));
            Assert.IsTrue(state.CanOpenShort);
            Assert.AreEqual(0, state.TransferDelayDays);

            state.AdvanceDay(Day(19, 10000));
            Assert.AreEqual(69, state.Attention);
            Assert.AreEqual(RegulationStage.Inquiry, state.Stage);
            Assert.IsTrue(state.CanOpenShort);
            Assert.AreEqual(0, state.TransferDelayDays);

            state.AdvanceDay(Day(1, 10000));
            Assert.AreEqual(70, state.Attention);
            Assert.AreEqual(RegulationStage.ShortRestricted, state.Stage);
            Assert.AreEqual("限制开新空", state.StageLabel);
            Assert.IsFalse(state.CanOpenShort);
            Assert.AreEqual(2, state.TransferDelayDays);
            Assert.AreEqual(0, state.ApplyShortQuota(1000));
            Assert.AreEqual(0, state.CountdownDaysRemaining);
            Assert.AreEqual(0L, state.FrozenFunds.Units);

            state.AdvanceDay(Day(14, 10000));
            Assert.AreEqual(84, state.Attention);
            Assert.AreEqual(RegulationStage.ShortRestricted, state.Stage);
            Assert.IsFalse(state.CountdownActive);
            Assert.AreEqual(0L, state.FreezeAmount(Money.FromYuan(80)).Units);

            state.AdvanceDay(Day(1, 10000, fundsYuan: 80));
            Assert.AreEqual(85, state.Attention);
            Assert.AreEqual(RegulationStage.Investigation, state.Stage);
            Assert.AreEqual("立案", state.StageLabel);
            Assert.IsFalse(state.CanOpenShort);
            Assert.AreEqual(5, state.CountdownDaysRemaining);
            Assert.IsTrue(state.CountdownActive);
            Assert.AreEqual(Money.FromYuan(40).Units, state.FrozenFunds.Units);
            Assert.AreEqual(Money.FromYuan(40).Units, state.FreezeAmount(Money.FromYuan(80)).Units);
            Assert.AreEqual(2L, state.FreezeAmount(Money.FromUnits(5)).Units);
            Assert.IsFalse(state.Imprisoned);
        }

        [Test]
        public void ShortRestricted_BlocksNewShorts()
        {
            RegulationState state = State();
            state.AdvanceDay(Day(70, 10000));
            Assert.AreEqual(RegulationStage.ShortRestricted, state.Stage);
            Assert.IsFalse(state.CanOpenShort);
            Assert.AreEqual(2, state.TransferDelayDays);
            Assert.AreEqual(0, state.ApplyShortQuota(800));
        }

        [Test]
        public void CountdownEnd_WithLargeShort_Imprisons()
        {
            RegulationState state = Filed();
            Assert.AreEqual(5, state.CountdownDaysRemaining);
            Assert.IsFalse(state.Imprisoned);

            for (int i = 0; i < 4; i++)
            {
                state.AdvanceDay(Held(2000));
                Assert.IsFalse(state.Imprisoned);
                Assert.AreEqual(4 - i, state.CountdownDaysRemaining);
                Assert.AreEqual(85, state.Attention);
            }

            state.AdvanceDay(Held(2000));
            Assert.AreEqual(0, state.CountdownDaysRemaining);
            Assert.IsFalse(state.CountdownActive);
            Assert.IsTrue(state.Imprisoned);
            Assert.AreEqual("入狱", state.StageLabel);
            Assert.AreEqual(85, state.Attention);
            Assert.IsFalse(state.CanOpenShort);

            state.AdvanceDay(Day(0, 10000, calm: true));
            Assert.IsTrue(state.Imprisoned);
            Assert.AreEqual(85, state.Attention);
        }

        [Test]
        public void CountdownEnd_AfterClosingShort_DoesNotImprison()
        {
            RegulationState state = Filed();
            for (int i = 0; i < 4; i++)
                state.AdvanceDay(Held(2000));

            Assert.AreEqual(1, state.CountdownDaysRemaining);
            Assert.IsFalse(state.Imprisoned);

            state.AdvanceDay(Day(0, 10000, fundsYuan: 80));
            Assert.AreEqual(0, state.CountdownDaysRemaining);
            Assert.IsFalse(state.Imprisoned);
            Assert.AreEqual(85, state.Attention);
            Assert.AreEqual(RegulationStage.Investigation, state.Stage);

            state.AdvanceDay(Day(0, 10000));
            Assert.IsFalse(state.Imprisoned);
            Assert.IsFalse(state.CountdownActive);
            Assert.AreEqual(85, state.Attention);
        }

        [Test]
        public void CountdownEnd_JustBelowLargeShort_DoesNotImprison()
        {
            RegulationState state = Filed();
            Assert.IsFalse(state.IsLargeShort(Money.FromYuan(1999), Money.FromYuan(10000)));
            Assert.IsTrue(state.IsLargeShort(Money.FromYuan(2000), Money.FromYuan(10000)));

            for (int i = 0; i < 5; i++)
                state.AdvanceDay(Held(1999));

            Assert.AreEqual(0, state.CountdownDaysRemaining);
            Assert.IsFalse(state.Imprisoned);
            Assert.AreEqual(85, state.Attention);
        }

        [Test]
        public void Attention100_WithLargeShort_Imprisons()
        {
            RegulationState state = State();
            state.AdvanceDay(Day(200, 10000, shortValueYuan: 2000));
            Assert.AreEqual(100, state.Attention);
            Assert.IsTrue(state.Imprisoned);
            Assert.AreEqual(5, state.CountdownDaysRemaining);
            Assert.IsFalse(state.CanOpenShort);
        }

        [Test]
        public void Attention_DoesNotExceed100()
        {
            RegulationState state = State();
            state.AdvanceDay(Day(500, 10000, shortValueYuan: 1999));
            Assert.AreEqual(100, state.Attention);
            Assert.IsFalse(state.Imprisoned);

            state.AdvanceDay(Day(500, 10000, shortValueYuan: 1999));
            Assert.AreEqual(100, state.Attention);
            Assert.IsFalse(state.Imprisoned);
        }

        [Test]
        public void Attention_DoesNotFallBelow0()
        {
            RegulationState state = State();
            state.AdvanceDay(Day(0, 10000, calm: true));
            Assert.AreEqual(0, state.Attention);
            Assert.AreEqual(RegulationStage.Clean, state.Stage);

            state.AdvanceDay(Day(25, 10000));
            Assert.AreEqual(25, state.Attention);
            for (int i = 0; i < 3; i++)
                state.AdvanceDay(Day(0, 10000, calm: true));
            Assert.AreEqual(0, state.Attention);

            state.AdvanceDay(Day(0, 10000, calm: true));
            Assert.AreEqual(0, state.Attention);
            Assert.IsFalse(state.Imprisoned);
        }

        [Test]
        public void SupportDay_DoublesShortScore()
        {
            RegulationState plain = State();
            plain.AdvanceDay(Day(10, 10000));
            Assert.AreEqual(10, plain.Attention);

            RegulationState supported = State();
            supported.AdvanceDay(Day(10, 10000, support: true));
            Assert.AreEqual(20, supported.Attention);

            RegulationState calmSupport = State();
            calmSupport.AdvanceDay(Day(30, 10000));
            calmSupport.AdvanceDay(Day(0, 10000, support: true, calm: true));
            Assert.AreEqual(20, calmSupport.Attention);
        }

        [Test]
        public void CalmDay_ReducesAttention()
        {
            RegulationState state = State();
            state.AdvanceDay(Day(30, 10000));
            state.AdvanceDay(Day(0, 10000, calm: true));
            Assert.AreEqual(20, state.Attention);
            Assert.AreEqual(RegulationStage.Clean, state.Stage);
        }

        [Test]
        public void ShortFloatRatio_ScoresOnlyTheExcess()
        {
            RegulationState state = RegulationState.Load(Rules(scoreExemptBps: 200));
            state.AdvanceDay(Day(200, 10000));
            Assert.AreEqual(0, state.Attention);

            state.AdvanceDay(Day(230, 10000));
            Assert.AreEqual(30, state.Attention);

            RegulationState supported = RegulationState.Load(Rules(scoreExemptBps: 200));
            supported.AdvanceDay(Day(230, 10000, support: true));
            Assert.AreEqual(60, supported.Attention);

            RegulationState emptyFloat = State();
            emptyFloat.AdvanceDay(Day(10, 0));
            Assert.AreEqual(0, emptyFloat.Attention);
        }

        [Test]
        public void Load_ReadsNumbersFromInlineJson()
        {
            RegulationState tuned = RegulationState.Load(Rules(
                minAttention: 0,
                maxAttention: 40,
                window: 10,
                inquiry: 20,
                restricted: 30,
                investigation: 35,
                transferDelayDays: 4,
                calmDecay: 7,
                supportMultiplier: 3));
            tuned.AdvanceDay(Day(10, 10000, support: true));
            Assert.AreEqual(30, tuned.Attention);
            Assert.AreEqual(4, tuned.TransferDelayDays);
            tuned.AdvanceDay(Day(0, 10000, calm: true));
            Assert.AreEqual(23, tuned.Attention);
            Assert.AreEqual(0, tuned.TransferDelayDays);
            tuned.AdvanceDay(Day(100, 10000));
            Assert.AreEqual(40, tuned.Attention);

            RegulationState countdown = RegulationState.Load(Rules(countdownDays: 1, largeShortBps: 5000));
            countdown.AdvanceDay(Day(85, 10000));
            Assert.AreEqual(1, countdown.CountdownDaysRemaining);
            countdown.AdvanceDay(Held(2000));
            Assert.AreEqual(0, countdown.CountdownDaysRemaining);
            Assert.IsFalse(countdown.Imprisoned);

            RegulationState prison = RegulationState.Load(Rules(countdownDays: 1, largeShortBps: 5000));
            prison.AdvanceDay(Day(85, 10000));
            prison.AdvanceDay(Held(5000));
            Assert.IsTrue(prison.Imprisoned);
        }

        [Test]
        public void Constructor_DoesNotReadAFile()
        {
            var rules = new RegulationRules();
            rules.Id = "dongfang";
            rules.Name = "东方交易所";
            rules.MinAttention = 0;
            rules.MaxAttention = 100;
            rules.WindowGuidanceAttention = 30;
            rules.InquiryAttention = 50;
            rules.ShortRestrictedAttention = 70;
            rules.InvestigationAttention = 85;
            rules.TransferDelayDays = 2;
            rules.CountdownDays = 5;
            rules.LargeShortBps = 2000;
            rules.ShortQuotaNumerator = 1;
            rules.ShortQuotaDenominator = 2;
            rules.FreezeNumerator = 1;
            rules.FreezeDenominator = 2;
            rules.ScoreExemptBps = 0;
            rules.ScoreNumerator = 1;
            rules.ScoreDenominator = 1;
            rules.SupportMultiplier = 2;
            rules.SupportDivisor = 1;
            rules.CalmDecay = 10;

            var state = new RegulationState(rules);
            Assert.AreEqual(0, state.Attention);
            Assert.AreEqual(RegulationStage.Clean, state.Stage);
            Assert.IsTrue(state.CanOpenShort);
            Assert.IsFalse(state.Imprisoned);
            state.AdvanceDay(Day(30, 10000));
            Assert.AreEqual(30, state.Attention);
            Assert.AreEqual(RegulationStage.WindowGuidance, state.Stage);
            Assert.AreEqual("dongfang", state.Rules.Id);
        }

        [Test]
        public void IsLargeShort_UsesIntegerBps_WhenProductOverflows()
        {
            RegulationState state = State();
            long whole = 5000000000000000000L;
            long exact = whole / 5;
            Assert.IsTrue(exact > long.MaxValue / 10000L);
            Assert.IsTrue(state.IsLargeShort(Money.FromUnits(exact), Money.FromUnits(whole)));
            Assert.IsFalse(state.IsLargeShort(Money.FromUnits(exact - 1), Money.FromUnits(whole)));
        }

        [Test]
        public void Load_ReadsNameFromInlineJson()
        {
            RegulationState state = State();
            Assert.AreEqual("dongfang", state.Rules.Id);
            Assert.AreEqual("东方交易所", state.Rules.Name);
            Assert.AreEqual(0, state.Attention);
        }

        [Test]
        public void Release_ClearsPrisonAndAttention()
        {
            RegulationState state = Filed();
            for (int i = 0; i < 5; i++)
                state.AdvanceDay(Held(2000));
            Assert.IsTrue(state.Imprisoned);

            state.Release();
            Assert.IsFalse(state.Imprisoned);
            Assert.AreEqual(0, state.Attention);
            Assert.AreEqual(RegulationStage.Clean, state.Stage);
            Assert.IsTrue(state.CanOpenShort);
            Assert.IsFalse(state.CaseFiled);
        }

        static RegulationState Filed()
        {
            RegulationState state = State();
            state.AdvanceDay(Day(85, 10000, shortValueYuan: 2000, fundsYuan: 80));
            Assert.AreEqual(85, state.Attention);
            Assert.AreEqual(5, state.CountdownDaysRemaining);
            Assert.IsFalse(state.Imprisoned);
            return state;
        }

        static RegulationState State()
        {
            return RegulationState.Load(Rules());
        }

        static RegulationDay Held(long shortValueYuan)
        {
            return Day(1000, 1000000000L, shortValueYuan: shortValueYuan, equityYuan: 10000);
        }

        static RegulationDay Day(
            long shortShares,
            long floatShares,
            long shortValueYuan = 0,
            long equityYuan = 10000,
            long fundsYuan = -1,
            bool support = false,
            bool calm = false)
        {
            if (fundsYuan < 0)
                fundsYuan = equityYuan;
            return new RegulationDay
            {
                ShortShares = shortShares,
                FloatShares = floatShares,
                ShortMarketValue = Money.FromYuan(shortValueYuan),
                NetEquity = Money.FromYuan(equityYuan),
                Funds = Money.FromYuan(fundsYuan),
                SupportActive = support,
                Calm = calm
            };
        }

        static string Rules(
            int minAttention = 0,
            int maxAttention = 100,
            int window = 30,
            int inquiry = 50,
            int restricted = 70,
            int investigation = 85,
            int transferDelayDays = 2,
            int countdownDays = 5,
            int largeShortBps = 2000,
            int calmDecay = 10,
            int supportMultiplier = 2,
            int scoreExemptBps = 0,
            int scoreNumerator = 1,
            int scoreDenominator = 1)
        {
            return "{"
                + "\"id\":\"dongfang\","
                + "\"name\":\"东方交易所\","
                + "\"minAttention\":" + minAttention + ","
                + "\"maxAttention\":" + maxAttention + ","
                + "\"windowGuidanceAttention\":" + window + ","
                + "\"inquiryAttention\":" + inquiry + ","
                + "\"shortRestrictedAttention\":" + restricted + ","
                + "\"investigationAttention\":" + investigation + ","
                + "\"transferDelayDays\":" + transferDelayDays + ","
                + "\"countdownDays\":" + countdownDays + ","
                + "\"largeShortBps\":" + largeShortBps + ","
                + "\"shortQuotaNumerator\":1,"
                + "\"shortQuotaDenominator\":2,"
                + "\"freezeNumerator\":1,"
                + "\"freezeDenominator\":2,"
                + "\"scoreExemptBps\":" + scoreExemptBps + ","
                + "\"scoreNumerator\":" + scoreNumerator + ","
                + "\"scoreDenominator\":" + scoreDenominator + ","
                + "\"supportMultiplier\":" + supportMultiplier + ","
                + "\"supportDivisor\":1,"
                + "\"calmDecay\":" + calmDecay
                + "}";
        }
    }
}
