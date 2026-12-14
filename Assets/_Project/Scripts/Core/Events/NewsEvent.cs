using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed class NewsEvent
    {
        public int TradingDayIndex;
        public int MinuteOfDay;
        public int FairDeltaBps;
        public string Headline;
        public bool Major;
        public bool Applied;
        public int AffectedCount;
        public int ReactionBps;
        public Money Before, After;
        public string DateText = "";
        public bool IsSocial => !Major && (Headline?.Contains("传闻") == true ||
            Headline?.Contains("网传") == true || (MinuteOfDay + TradingDayIndex) % 3 == 0);
        public string Ticker = "";
        public string Exchange = "";
        public string Metric = "";
        public int DurationDays;
        // 板块新闻：只作用于这个交易所里这个板块的股票。
        public string Sector = "";
        // 经营指标的方向（1 上升，-1 下降）；0 表示跟股价方向一致。
        public int MetricSign;
        // 生成它的新闻原型，图鉴用；手写新闻为空。
        public string ArchetypeId = "";
    }

    public sealed class EventScheduler
    {
        public readonly List<NewsEvent> Events = new List<NewsEvent>();

        public NewsEvent FindNext(GameClock clock)
        {
            return FindNext(clock, null);
        }

        public NewsEvent FindNext(GameClock clock, System.Predicate<NewsEvent> wanted)
        {
            NewsEvent best = null;
            for (int i = 0; i < Events.Count; i++)
            {
                NewsEvent item = Events[i];
                if (item == null || item.Applied || IsBefore(item, clock))
                    continue;
                if (wanted != null && !wanted(item))
                    continue;
                if (best == null || IsBefore(item, best))
                    best = item;
            }
            return best;
        }

        public NewsEvent NextMajor(GameClock clock)
        {
            NewsEvent best = null;
            for (int i = 0; i < Events.Count; i++)
            {
                NewsEvent item = Events[i];
                if (item == null || item.Applied || !item.Major || IsBefore(item, clock))
                    continue;
                if (best == null || IsBefore(item, best))
                    best = item;
            }
            return best;
        }

        public static bool IsBefore(NewsEvent item, GameClock clock)
        {
            if (item.TradingDayIndex < clock.TradingDayIndex)
                return true;
            return item.TradingDayIndex == clock.TradingDayIndex && item.MinuteOfDay < clock.MinuteOfDay;
        }

        public static bool IsBefore(NewsEvent item, NewsEvent other)
        {
            if (item.TradingDayIndex != other.TradingDayIndex)
                return item.TradingDayIndex < other.TradingDayIndex;
            return item.MinuteOfDay < other.MinuteOfDay;
        }
    }
}
