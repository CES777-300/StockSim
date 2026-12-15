using NUnit.Framework;
using StockSim.Core;
using System;
using System.IO;
using UnityEngine;
using System.Collections.Generic;

namespace StockSim.Tests
{
    public class TerminalDataTests
    {
        static SimConfig Config() => SimConfig.Load(Path.Combine(Application.dataPath,"_Project","Data"));

        [Test]
        public void QuoteChange_RoundsTheSameWayForSymbolsAndQuoteHeader()
        {
            Assert.AreEqual(169, Book.QuoteChangeBps(27, 1602));
            Assert.AreEqual(-169, Book.QuoteChangeBps(-27, 1602));
            Assert.AreEqual(0, Book.QuoteChangeBps(10, 0));
        }

        [Test]
        public void Intervals_GroupFromSessionOpenWithoutCrossingBreaks()
        {
            SimConfig config = Config();
            var ticks = new List<Candle>();
            foreach (var period in config.Rules.Sessions)
            {
                for (int i=0;i<7;i++)
                    ticks.Add(new Candle {
                        MinuteOfDay = period.OpenMinute+i, Open = Money.FromYuan(21+i),
                        Close = Money.FromYuan(22+i), High = Money.FromYuan(24+i),
                        Low = Money.FromYuan(19+i), Volume = 7+i
                    });
            }
            var bars = ChartIntervals.Fold(ticks,5,config.Rules);
            Assert.AreEqual(2*config.Rules.Sessions.Length,bars.Count);
            Assert.AreEqual(45,bars[0].Volume);
            Assert.AreEqual(Money.FromYuan(21),bars[0].Open);
            Assert.AreEqual(Money.FromYuan(26),bars[0].Close);
            Assert.AreEqual(Money.FromYuan(28),bars[0].High);
            Assert.AreEqual(Money.FromYuan(19),bars[0].Low);
            Assert.AreEqual(25,bars[1].Volume);
            Assert.AreEqual(config.Rules.Sessions[1].OpenMinute,bars[2].MinuteOfDay);
            Assert.AreEqual(ticks.Count, ChartIntervals.Fold(ticks,0,config.Rules).Count);
        }

        [Test]
        public void LegacyDepth_UsesOriginalExecutionRulesAndDoesNotPlaceOrders()
        {
            var config = Config();
            config.MarketModel = 0;
            var sim = GameSimulation.Start(config);
            foreach (Side side in new[] {Side.Buy, Side.Sell})
            {
                int previous = 0;
                for (int level=1;level<=5;level++)
                {
                    var band = sim.EstimateBand(side,level);
                    if (!band.HasValue) break;
                    Assert.Greater(band.Value.Shares,previous);
                    var p = sim.Market.Prices;
                    long price = OrderExecutor.MarketFillPrice(p.Last,side,band.Value.Shares,sim.Rules,p.LimitUpPrice,p.LimitDownPrice).Units;
                    Assert.AreEqual(price,band.Value.Price.Units);
                    Assert.AreEqual(price,sim.QuoteFill(side, band.Value.Shares).Units);
                    previous = band.Value.Shares;
                }
                Assert.Greater(previous,0);
            }
            Assert.IsEmpty(sim.OpenOrders);
            Assert.IsEmpty(sim.TodayFills);
            Assert.Throws<ArgumentOutOfRangeException>(() => sim.EstimateBand(Side.Buy,6));
            sim.Rules.SlippageLotsPerExtraTick = 0;
            Assert.IsTrue(sim.EstimateBand(Side.Buy,1).Value.Capped);
            Assert.IsNull(sim.EstimateBand(Side.Buy,2));
        }

        static GameSimulation NewBook()
        {
            var config = Config();
            config.MarketModel = 2;
            config.WarmupDays = 0;
            config.StartingCash = Money.FromYuan(1000000);
            return GameSimulation.Start(config);
        }

        [Test]
        public void DynamicDepth_BothSidesCrossAtDisplayedSizeAndPrice()
        {
            foreach (Side side in new[] { Side.Buy, Side.Sell })
            {
                var sim = NewBook();
                int previous = 0;
                Money last = sim.Market.Prices.Last;
                for (int level = 1; level <= 5; level++)
                {
                    DepthBand band = sim.EstimateBand(side, level).Value;
                    Assert.Greater(band.Shares, previous);
                    Assert.AreEqual(0, band.Shares % sim.Rules.LotSize);
                    Assert.IsTrue(side == Side.Buy ? band.Price > last : band.Price < last);
                    Assert.AreEqual(band.Price, sim.QuoteFill(side, previous + sim.Rules.LotSize));
                    Assert.AreEqual(band.Price, sim.QuoteFill(side, band.Shares));
                    Assert.AreEqual(band.Price, sim.QuoteLimit(side, band.Shares, band.Price));
                    Assert.AreEqual(band.Price, sim.EstimateBand(side, level).Value.Price);
                    last = band.Price;
                    previous = band.Shares;
                }
                Assert.IsEmpty(sim.CommandLog);
                Assert.IsEmpty(sim.TodayFills);
                Assert.IsEmpty(sim.OpenOrders);
                var result = sim.PlaceOrder(side, OrderType.Market, previous, 0);
                Assert.IsTrue(result.Ok, result.Message);
                Assert.AreEqual(last, sim.TodayFills[0].Price);
            }
        }

        [Test]
        public void DynamicDepth_ReactsToVolumeFloatAndTimeWithoutChangingReplay()
        {
            var sim = NewBook();
            var twin = NewBook();
            var book = sim.FindBook(sim.ActiveTicker);
            var oldFloat = book.FloatShares;
            book.FloatShares = 10000;
            int small = sim.EstimateBand(Side.Buy, 5).Value.Shares;
            book.FloatShares = 100000000;
            int big = sim.EstimateBand(Side.Buy, 5).Value.Shares;
            Assert.Greater(big, small);
            book.Engine.Today.Add(new Candle { Volume = 1 });
            int quiet = sim.EstimateBand(Side.Sell, 5).Value.Shares;
            book.Engine.Today.Add(new Candle { Volume = 1000000 });
            Assert.Greater(sim.EstimateBand(Side.Sell, 5).Value.Shares, quiet);
            book.Engine.Today.Clear();
            book.FloatShares = oldFloat;
            var sizes = new HashSet<int>();
            bool asymmetric = false;
            for (int i = 0; i < 12; i++)
            {
                int ask = sim.EstimateBand(Side.Buy, 1).Value.Shares;
                sizes.Add(ask);
                asymmetric |= ask != sim.EstimateBand(Side.Sell, 1).Value.Shares;
                sim.Tick();
                twin.Tick();
                Assert.AreEqual(twin.Market.Prices.Last, sim.Market.Prices.Last);
            }
            Assert.IsTrue(asymmetric);
            Assert.Greater(sizes.Count, 1);
            sim.Rules.SlippageLotsPerExtraTick = 0;
            Assert.IsTrue(sim.EstimateBand(Side.Buy, 1).Value.Capped);
            Assert.IsNull(sim.EstimateBand(Side.Buy, 2));
            Assert.AreEqual(sim.QuoteFill(Side.Buy, 100), sim.QuoteFill(Side.Buy, 50000));
        }

        [Test]
        public void DynamicDepth_LimitMustCoverTheWholeQuantityToExecute()
        {
            var sim = NewBook();
            var first = sim.EstimateBand(Side.Buy, 1).Value;
            int quantity = first.Shares + sim.Rules.LotSize;
            Assert.IsTrue(sim.PlaceOrder(Side.Buy, OrderType.Limit, quantity, first.Price.Units).Ok);
            Assert.AreEqual(1, sim.OpenOrders.Count);
            Assert.IsEmpty(sim.TodayFills);
            Assert.IsTrue(sim.CancelOrder(sim.OpenOrders[0].Id).Ok);
            Assert.AreEqual(Money.Zero, sim.Account.ReservedCash);
            var next = sim.EstimateBand(Side.Buy, 2).Value;
            Assert.IsTrue(sim.PlaceOrder(Side.Buy, OrderType.Limit, quantity, next.Price.Units).Ok);
            Assert.IsEmpty(sim.OpenOrders);
            Assert.AreEqual(next.Price, sim.TodayFills[0].Price);
        }

        [Test]
        public void Snapshot_ReportsHoldingsAcrossSymbolsWithoutChangingTheActiveAccount()
        {
            var sim = GameSimulation.Start(Config());
            Assert.IsTrue(sim.PlaceOrder(Side.Buy,OrderType.Market,100,0).Ok);
            sim.Tick();
            string ticker = sim.ActiveTicker;
            Assert.IsTrue(sim.SwitchStock("DF002").Ok);
            Assert.IsTrue(sim.HasPosition(ticker));
            var snap = sim.PositionSnapshot(ticker);
            Assert.AreEqual(100,snap.Quantity);
            snap.Quantity = 0;
            Assert.AreEqual(100,sim.PositionSnapshot(ticker).Quantity);
            Assert.AreEqual(0,sim.Account.Position.Quantity);
        }

        [Test]
        public void DeliveryRoute_StaysClearOfTheBuildingsAndReachesBothStops()
        {
            var path = new DeliveryRoute();
            for (ulong seed = 1; seed <= 100; seed++)
            {
                var game = new DeliveryGame(seed);
                foreach(var order in game.Orders)
                {
                    var start = game.Rider.Position;
                    foreach (var end in new[] {order.Pickup,order.Drop})
                    {
                        path.Update(game.Roads, start, end);
                        Assert.Greater(path.Nodes.Count,0);
                        Assert.AreEqual(end.X,path.Nodes[path.Nodes.Count-1].X,0.02);
                        Assert.AreEqual(end.Y,path.Nodes[path.Nodes.Count-1].Y,0.02);
                        for (int i=1;i<path.Nodes.Count;i++)
                        {
                            var a = path.Nodes[i-1];
                            var b = path.Nodes[i];
                            Assert.IsTrue(a.X == b.X || a.Y == b.Y);
                            foreach (var block in game.Blocks)
                                Assert.IsFalse(Math.Max(a.X,b.X) >= block.X-9 && Math.Min(a.X,b.X) <= block.X+block.W+9 &&
                                    Math.Max(a.Y,b.Y) >= block.Y-9 && Math.Min(a.Y,b.Y) <= block.Y+block.H+9,
                                    "Route ran through a building, city " + seed);
                        }
                        start = end;
                    }
                }
            }
        }

        [Test]
        public void Brake_ReleasesBoostAndSlowsTheRider()
        {
            var game = new DeliveryGame(55);
            game.Advance(0.15f,new DeliveryInput { X=1,Boost=true });
            Assert.IsTrue(game.Protected);
            Assert.Greater(game.Rider.Speed,0f);
            game.Advance(0.2f,new DeliveryInput { X=1,Brake=true,Boost=true });
            Assert.AreEqual(0f,game.Rider.Speed);
            // Keep traffic clear until launch protection expires, then verify a
            // collision activates a new interval without repeated stun on the next tick.
            foreach (var car in game.Cars)
            {
                car.Position = new DeliveryPoint(80,80);
                car.Speed = 0;
            }
            game.Advance(1.5f,default);
            Assert.IsFalse(game.Protected);
            Assert.AreEqual(0,game.Collisions);
            game.Cars[0].Position = game.Rider.Position;
            game.Advance(0.1f,default);
            Assert.AreEqual(1,game.Collisions);
            Assert.IsTrue(game.Protected);
        }
    }
}
