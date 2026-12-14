using System.Collections.Generic;

namespace StockSim.Core
{
    public struct Candle
    {
        public int TradingDayIndex;
        public int MinuteOfDay;
        public Money Open;
        public Money High;
        public Money Low;
        public Money Close;
        public long Volume;
        public bool IsDaily;
    }

    public static class CandleSeries
    {
        public static Candle Aggregate(IReadOnlyList<Candle> minutes, int tradingDayIndex)
        {
            Candle first = minutes[0];
            Money high = first.High;
            Money low = first.Low;
            long volume = 0;
            for (int i = 0; i < minutes.Count; i++)
            {
                Candle bar = minutes[i];
                if (bar.High.Units > high.Units)
                    high = bar.High;
                if (bar.Low.Units < low.Units)
                    low = bar.Low;
                volume += bar.Volume;
            }

            Candle last = minutes[minutes.Count - 1];
            return new Candle
            {
                TradingDayIndex = tradingDayIndex,
                MinuteOfDay = -1,
                Open = first.Open,
                High = high,
                Low = low,
                Close = last.Close,
                Volume = volume,
                IsDaily = true
            };
        }
    }
}
