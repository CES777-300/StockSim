using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed class NewsDispatcher
    {
        public readonly EventScheduler Events = new EventScheduler();

        public readonly List<NewsEvent> LastPublished = new List<NewsEvent>();
        public const int TapeLength = 400;

        /// <summary>今天及最近发生的全部新闻，新的在后面。新闻页用它，不弹窗。</summary>
        public readonly List<NewsEvent> Tape = new List<NewsEvent>();

        public bool[] ApplyMinute(int day, int minute, IReadOnlyList<Book> books, bool live, List<NewsEvent> inbox)
        {
            return ApplyMinute(day, minute, books, live, inbox, null);
        }

        /// <summary>
        /// 把这一分钟的新闻作用到股票上。只有 relevant 认可的新闻进弹窗（持仓、正在看的、大事），
        /// 其余只进新闻页的滚动条。
        /// </summary>
        public bool[] ApplyMinute(int day, int minute, IReadOnlyList<Book> books, bool live, List<NewsEvent> inbox, System.Predicate<NewsEvent> relevant, int sessionIndex = -1)
        {
            LastPublished.Clear();
            var hit = new bool[books.Count];
            for (int i = 0; i < Events.Events.Count; i++)
            {
                NewsEvent item = Events.Events[i];
                if (item.Applied || item.TradingDayIndex != day)
                    continue;
                bool due = sessionIndex >= 0
                    ? MatchesSessionIndex(item, books, sessionIndex, minute)
                    : item.MinuteOfDay == minute;
                if (!due)
                    continue;
                Apply(item, books, hit);
                item.Applied = true;
                if (!live)
                    continue;
                NewsEvent copy = new NewsEvent
                {
                    TradingDayIndex = item.TradingDayIndex,
                    MinuteOfDay = item.MinuteOfDay,
                    FairDeltaBps = item.FairDeltaBps,
                    Headline = item.Headline,
                    Major = item.Major,
                    Ticker = item.Ticker ?? "",
                    Exchange = item.Exchange ?? "",
                    Metric = item.Metric ?? "",
                    DurationDays = item.DurationDays,
                    Sector = item.Sector ?? "",
                    MetricSign = item.MetricSign,
                    ArchetypeId = item.ArchetypeId ?? "",
                    Applied = true
                };
                LastPublished.Add(copy);
                Tape.Add(copy);
                if (Tape.Count > TapeLength)
                    Tape.RemoveRange(0, Tape.Count - TapeLength);
                if (relevant == null || relevant(copy))
                    inbox.Add(copy);
            }
            return hit;
        }

        /// <summary>丢掉两天前已经发生过的新闻，免得每分钟扫描的列表越来越长。</summary>
        public void Prune(int day)
        {
            Events.Events.RemoveAll(item => item.Applied && item.TradingDayIndex < day - 1);
        }

        static bool MatchesSessionIndex(NewsEvent item, IReadOnlyList<Book> books, int sessionIndex, int fallbackMinute)
        {
            for (int b = 0; b < books.Count; b++)
            {
                if (!Targets(item, books[b]))
                    continue;
                int idx = books[b].Rules.SessionIndex(item.MinuteOfDay);
                return idx >= 0 ? idx == sessionIndex : item.MinuteOfDay == fallbackMinute;
            }
            return item.MinuteOfDay == fallbackMinute;
        }

        // Use the completed bar, never a later quote. A sector reaction is equal-weighted.
        public void RecordReactions(int day, int minute, CivilDate date, IReadOnlyList<Book> books)
        {
            for (int i = Tape.Count - 1; i >= 0; i--)
            {
                NewsEvent item = Tape[i];
                if (item.TradingDayIndex != day) break;
                if (item.AffectedCount != 0) continue;
                item.DateText = date.ToString();
                long total = 0;
                foreach (Book book in books)
                {
                    if (!Targets(item, book) || book.Engine.Today.Count == 0) continue;
                    Candle bar = book.Engine.Today[book.Engine.Today.Count - 1];
                    if (bar.Open.Units <= 0) continue;
                    if (!string.IsNullOrEmpty(item.Ticker))
                    {
                        item.Before = bar.Open;
                        item.After = bar.Close;
                        item.Exchange = book.Rules.Id;
                    }
                    total += (bar.Close.Units - bar.Open.Units) * 10000L / bar.Open.Units;
                    item.AffectedCount++;
                }
                if (item.AffectedCount > 0)
                    item.ReactionBps = (int)(total / item.AffectedCount);
            }
        }

        public static void Apply(NewsEvent item, IReadOnlyList<Book> books, bool[] hit)
        {
            for (int i = 0; i < books.Count; i++)
            {
                if (!Targets(item, books[i]))
                    continue;
                if (books[i].Drivers == null) books[i].Engine.Prices.ApplyFairDelta(item.FairDeltaBps);
                if (item.DurationDays > 0 && books[i].Operations != null && EarningsCalendar.IsOperating(item.Metric))
                {
                    // 经营指标按指标自己的方向变：成本上升是利空，但成本这一项要往上走。
                    int size = item.FairDeltaBps < 0 ? -item.FairDeltaBps : item.FairDeltaBps;
                    int shock = item.MetricSign == 0 ? item.FairDeltaBps : item.MetricSign * size;
                    books[i].Operations.Apply(EarningsCalendar.IndicatorFor(item.Metric), shock, item.DurationDays);
                }
                books[i].Drivers?.News(item);
                hit[i] = true;
            }
        }

        public static bool Targets(NewsEvent item, Book book)
        {
            if (!string.IsNullOrEmpty(item.Ticker))
                return book.Ticker == item.Ticker;
            if (!string.IsNullOrEmpty(item.Sector))
                return book.Sector == item.Sector && (string.IsNullOrEmpty(item.Exchange) || book.Rules.Id == item.Exchange);
            if (string.IsNullOrEmpty(item.Exchange) || item.Exchange == "global")
                return true;
            return book.Rules.Id == item.Exchange;
        }
    }
}
