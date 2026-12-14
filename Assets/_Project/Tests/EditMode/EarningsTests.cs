using System.Collections.Generic;
using NUnit.Framework;
using StockSim.Core;

namespace StockSim.Tests
{
    public class EarningsTests
    {
        [Test]
        public void QuarterEnd_IsLastWeekdayOfMarchJuneSeptemberDecember()
        {
            Assert.IsTrue(EarningsCalendar.IsQuarterEnd(new CivilDate(2026, 3, 31)));
            Assert.IsTrue(EarningsCalendar.IsQuarterEnd(new CivilDate(2026, 6, 30)));
            Assert.IsFalse(EarningsCalendar.IsQuarterEnd(new CivilDate(2026, 3, 27)));
            Assert.IsFalse(EarningsCalendar.IsQuarterEnd(new CivilDate(2026, 4, 1)));
            Assert.IsFalse(EarningsCalendar.IsQuarterEnd(new CivilDate(2026, 1, 5)));
        }

        [Test]
        public void News_AccumulatesIntoShadowReport_AndMovesOnlyThatTicker()
        {
            GameSimulation shocked = RunToQuarter(true);
            GameSimulation calm = RunToQuarter(false);

            Book aaa = shocked.FindBook("AAA");
            Book bbb = shocked.FindBook("BBB");
            Book calmAaa = calm.FindBook("AAA");
            Book calmBbb = calm.FindBook("BBB");
            Assert.IsNotNull(aaa.LastReport);
            Assert.IsNotNull(bbb.LastReport);
            Assert.Greater(aaa.LastReport.Profit.Units, calmAaa.LastReport.Profit.Units);
            Assert.Greater(aaa.LastSurpriseBps, 50);
            Assert.AreEqual(0, bbb.LastSurpriseBps);
            Assert.AreEqual(calmBbb.LastReport.Profit.Units, bbb.LastReport.Profit.Units);
            AssertCandles(calmBbb.Engine.Daily, bbb.Engine.Daily);
            StringAssert.Contains("季报", aaa.LastEarningsHeadline);
            StringAssert.Contains("营收", aaa.LastEarningsHeadline);
        }

        [Test]
        public void SameSeed_SameQuarterReport()
        {
            GameSimulation left = RunToQuarter(true);
            GameSimulation right = RunToQuarter(true);
            Book a = left.FindBook("AAA");
            Book b = right.FindBook("AAA");
            Assert.AreEqual(a.LastReport.Profit.Units, b.LastReport.Profit.Units);
            Assert.AreEqual(a.LastSurpriseBps, b.LastSurpriseBps);
            Assert.AreEqual(a.LastEarningsHeadline, b.LastEarningsHeadline);
            AssertCandles(a.Engine.Daily, b.Engine.Daily);
        }

        static GameSimulation RunToQuarter(bool shockAaa)
        {
            SimConfig config = Tiny();
            if (shockAaa)
            {
                config.Events.Add(new NewsEvent
                {
                    TradingDayIndex = 0,
                    MinuteOfDay = 600,
                    FairDeltaBps = 3000,
                    Headline = "甲销量上修",
                    Ticker = "AAA",
                    Metric = "客单价",
                    DurationDays = 90
                });
            }

            GameSimulation sim = GameSimulation.Start(config);
            int guard = 120;
            while (guard-- > 0)
            {
                if (EarningsCalendar.IsQuarterEnd(sim.Clock.Date))
                {
                    sim.RunToReview();
                    return sim;
                }
                Assert.IsTrue(sim.AdvanceToNextOpen());
            }

            Assert.Fail("没有走到季末");
            return sim;
        }

        static void AssertCandles(IReadOnlyList<Candle> left, IReadOnlyList<Candle> right)
        {
            Assert.AreEqual(left.Count, right.Count);
            for (int i = 0; i < left.Count; i++)
            {
                Assert.AreEqual(left[i].Close.Units, right[i].Close.Units, "close " + i);
                Assert.AreEqual(left[i].Open.Units, right[i].Open.Units, "open " + i);
            }
        }

        static SimConfig Tiny()
        {
            var config = new SimConfig();
            config.Rules = new ExchangeRules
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
            config.Exchanges[config.Rules.Id] = config.Rules;
            config.Company = new Company { Name = "甲", Ticker = "AAA" };
            config.StartPrice = Money.FromYuan(10);
            config.StartingCash = Money.FromYuan(100000);
            config.Seed = 11;
            config.WarmupDays = 0;
            config.StartDate = new CivilDate(2026, 1, 5);
            config.PullNumerator = 0;
            config.PullDenominator = 10000;
            config.NoiseTicks = 0;
            config.WickTicks = 0;
            config.EventImpulseBps = 10000;
            config.BaseVolume = 1000;
            config.Listings.Add(Item("AAA", "甲"));
            config.Listings.Add(Item("BBB", "乙"));
            config.Listings.Add(Item("CCC", "丙"));
            return config;
        }

        static StockListing Item(string ticker, string name)
        {
            return new StockListing
            {
                Ticker = ticker,
                Name = name,
                ExchangeId = "dongfang",
                StartPrice = Money.FromYuan(10),
                FloatShares = 100000,
                Sector = "工业"
            };
        }
    }
}
