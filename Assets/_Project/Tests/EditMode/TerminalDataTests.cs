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
        public void Depth_UsesExecutionRulesAndDoesNotPlaceOrders()
        {
            var sim = GameSimulation.Start(Config());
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
