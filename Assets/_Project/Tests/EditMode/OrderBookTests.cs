using System.Collections.Generic;
using NUnit.Framework;
using StockSim.Core;

namespace StockSim.Tests
{
    public class OrderBookTests
    {
        [Test]
        public void Submit_RestsOnItsSide()
        {
            var book = new OrderBook();
            book.Submit(Side.Buy, Money.FromYuan(10), 100);
            book.Submit(Side.Sell, Money.FromYuan(11), 40);

            Assert.AreEqual(0, book.Submit(Side.Buy, Money.FromYuan(10), 0).Count);
            Assert.AreEqual(1, book.Bids.Count);
            Assert.AreEqual(Money.FromYuan(10).Units, book.Bids[0].Price.Units);
            Assert.AreEqual(100, book.Bids[0].Quantity);
            Assert.AreEqual(1, book.Asks.Count);
            Assert.AreEqual(Money.FromYuan(11).Units, book.Asks[0].Price.Units);
            Assert.AreEqual(40, book.Asks[0].Quantity);
        }

        [Test]
        public void Submit_TakesLiquidity_AtRestingPrice()
        {
            var book = new OrderBook();
            book.Submit(Side.Sell, Money.FromYuan(10), 80);
            IReadOnlyList<BookTrade> bought = book.Submit(Side.Buy, Money.FromYuan(12), 80);

            Assert.AreEqual(0, book.Bids.Count);
            Assert.AreEqual(0, book.Asks.Count);
            Assert.AreEqual(1, bought.Count);
            Assert.AreEqual(Money.FromYuan(10).Units, bought[0].Price.Units);
            Assert.AreEqual(80, bought[0].Quantity);

            book.Submit(Side.Buy, Money.FromYuan(15), 30);
            IReadOnlyList<BookTrade> sold = book.Submit(Side.Sell, Money.FromYuan(11), 30);
            Assert.AreEqual(0, book.Bids.Count);
            Assert.AreEqual(0, book.Asks.Count);
            Assert.AreEqual(1, sold.Count);
            Assert.AreEqual(Money.FromYuan(15).Units, sold[0].Price.Units);
            Assert.AreEqual(30, sold[0].Quantity);
        }

        [Test]
        public void Submit_WalksLevels_EachFillUsesThatRestingPrice()
        {
            var book = new OrderBook();
            book.Submit(Side.Sell, Money.FromYuan(11), 50);
            book.Submit(Side.Sell, Money.FromYuan(10), 30);
            IReadOnlyList<BookTrade> trades = book.Submit(Side.Buy, Money.FromYuan(11), 40);

            Assert.AreEqual(2, trades.Count);
            Assert.AreEqual(Money.FromYuan(10).Units, trades[0].Price.Units);
            Assert.AreEqual(30, trades[0].Quantity);
            Assert.AreEqual(Money.FromYuan(11).Units, trades[1].Price.Units);
            Assert.AreEqual(10, trades[1].Quantity);
            Assert.AreEqual(0, book.Bids.Count);
            Assert.AreEqual(1, book.Asks.Count);
            Assert.AreEqual(Money.FromYuan(11).Units, book.Asks[0].Price.Units);
            Assert.AreEqual(40, book.Asks[0].Quantity);
        }

        [Test]
        public void Submit_PartialFill_LeavesIncomingRemainder()
        {
            var book = new OrderBook();
            book.Submit(Side.Sell, Money.FromYuan(10), 40);
            IReadOnlyList<BookTrade> trades = book.Submit(Side.Buy, Money.FromYuan(13), 100);

            Assert.AreEqual(1, trades.Count);
            Assert.AreEqual(Money.FromYuan(10).Units, trades[0].Price.Units);
            Assert.AreEqual(40, trades[0].Quantity);
            Assert.AreEqual(0, book.Asks.Count);
            Assert.AreEqual(1, book.Bids.Count);
            Assert.AreEqual(Money.FromYuan(13).Units, book.Bids[0].Price.Units);
            Assert.AreEqual(60, book.Bids[0].Quantity);
        }

        [Test]
        public void Submit_PartialFill_LeavesRestingRemainder()
        {
            var book = new OrderBook();
            book.Submit(Side.Buy, Money.FromYuan(20), 100);
            IReadOnlyList<BookTrade> trades = book.Submit(Side.Sell, Money.FromYuan(18), 25);

            Assert.AreEqual(1, trades.Count);
            Assert.AreEqual(Money.FromYuan(20).Units, trades[0].Price.Units);
            Assert.AreEqual(25, trades[0].Quantity);
            Assert.AreEqual(0, book.Asks.Count);
            Assert.AreEqual(1, book.Bids.Count);
            Assert.AreEqual(Money.FromYuan(20).Units, book.Bids[0].Price.Units);
            Assert.AreEqual(75, book.Bids[0].Quantity);
        }

        [Test]
        public void Sides_AreSortedBestFirst()
        {
            var book = new OrderBook();
            book.Submit(Side.Buy, Money.FromYuan(10), 1);
            book.Submit(Side.Buy, Money.FromYuan(12), 2);
            book.Submit(Side.Buy, Money.FromYuan(11), 3);
            book.Submit(Side.Sell, Money.FromYuan(15), 4);
            book.Submit(Side.Sell, Money.FromYuan(13), 5);
            book.Submit(Side.Sell, Money.FromYuan(14), 6);

            Assert.AreEqual(Money.FromYuan(12).Units, book.Bids[0].Price.Units);
            Assert.AreEqual(Money.FromYuan(11).Units, book.Bids[1].Price.Units);
            Assert.AreEqual(Money.FromYuan(10).Units, book.Bids[2].Price.Units);
            Assert.AreEqual(Money.FromYuan(13).Units, book.Asks[0].Price.Units);
            Assert.AreEqual(Money.FromYuan(14).Units, book.Asks[1].Price.Units);
            Assert.AreEqual(Money.FromYuan(15).Units, book.Asks[2].Price.Units);
        }

        [Test]
        public void SamePrice_MergesQuantity()
        {
            var book = new OrderBook();
            book.Submit(Side.Buy, Money.FromYuan(12), 10);
            book.Submit(Side.Buy, Money.FromYuan(9), 3);
            book.Submit(Side.Buy, Money.FromYuan(12), 7);
            book.Submit(Side.Sell, Money.FromYuan(14), 4);
            book.Submit(Side.Sell, Money.FromYuan(16), 8);
            book.Submit(Side.Sell, Money.FromYuan(14), 6);

            Assert.AreEqual(2, book.Bids.Count);
            Assert.AreEqual(Money.FromYuan(12).Units, book.Bids[0].Price.Units);
            Assert.AreEqual(17, book.Bids[0].Quantity);
            Assert.AreEqual(3, book.Bids[1].Quantity);
            Assert.AreEqual(2, book.Asks.Count);
            Assert.AreEqual(Money.FromYuan(14).Units, book.Asks[0].Price.Units);
            Assert.AreEqual(10, book.Asks[0].Quantity);
            Assert.AreEqual(8, book.Asks[1].Quantity);
        }

        [Test]
        public void Depth_StopsAtTenLevels()
        {
            var book = new OrderBook();
            for (int yuan = 1; yuan <= 11; yuan++)
                book.Submit(Side.Buy, Money.FromYuan(yuan), yuan);

            Assert.AreEqual(OrderBook.Depth, book.Bids.Count);
            Assert.AreEqual(Money.FromYuan(11).Units, book.Bids[0].Price.Units);
            Assert.AreEqual(Money.FromYuan(2).Units, book.Bids[9].Price.Units);

            for (int yuan = 20; yuan <= 30; yuan++)
                book.Submit(Side.Sell, Money.FromYuan(yuan), 1);

            Assert.AreEqual(OrderBook.Depth, book.Asks.Count);
            Assert.AreEqual(Money.FromYuan(20).Units, book.Asks[0].Price.Units);
            Assert.AreEqual(Money.FromYuan(29).Units, book.Asks[9].Price.Units);
            Assert.AreEqual(OrderBook.Depth, book.Bids.Count);
        }
    }

    public class CrossMarketIndexTests
    {
        [Test]
        public void AverageBps_Empty_IsZero()
        {
            Assert.AreEqual(0, CrossMarketIndex.AverageBps(null));
            Assert.AreEqual(0, CrossMarketIndex.AverageBps(new int[0]));
            Assert.AreEqual(0, CrossMarketIndex.AverageBps(new List<int>()));
        }

        [Test]
        public void AverageBps_MixedSigns_IsTruncatedMean()
        {
            Assert.AreEqual(14, CrossMarketIndex.AverageBps(new[] { 80, -20, 15, -5, 3 }));
            Assert.AreEqual(-1, CrossMarketIndex.AverageBps(new[] { -4, 1 }));
        }

        [Test]
        public void AverageBps_SingleValue_IsThatValue()
        {
            Assert.AreEqual(42, CrossMarketIndex.AverageBps(new[] { 42 }));
            Assert.AreEqual(-7, CrossMarketIndex.AverageBps(new[] { -7 }));
        }
    }
}
