using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    /// <summary>
    /// 每个交易日开盘前，按种子给全市场排好当天的新闻：个股新闻、板块新闻、交易所宏观新闻，
    /// 以及之前新闻的后续报道（传闻之后的证实或辟谣）。只依赖种子和日期，和玩家在看哪只股票无关。
    /// </summary>
    public sealed class NewsFeed
    {
        readonly TemplateEngine _engine;
        readonly ulong _seed;
        readonly int _companyEveryDays;
        readonly int _sectorChancePercent;
        readonly int _macroEveryDays;
        readonly List<Pending> _pending = new List<Pending>();
        readonly Dictionary<string, List<NewsArchetype>> _bySector = new Dictionary<string, List<NewsArchetype>>();
        readonly Dictionary<string, NewsEntity> _vocabulary = new Dictionary<string, NewsEntity>();

        struct Pending
        {
            public int Day;
            public string Ticker;
            public string ArchetypeId;
        }

        public NewsFeed(TemplateEngine engine, ulong seed, int companyEveryDays, int sectorChancePercent, int macroEveryDays)
        {
            _engine = engine;
            _seed = seed;
            _companyEveryDays = Math.Max(1, companyEveryDays);
            _sectorChancePercent = Math.Max(0, Math.Min(100, sectorChancePercent));
            _macroEveryDays = Math.Max(1, macroEveryDays);
        }

        public void PlanDay(int day, IReadOnlyList<Book> books, List<NewsEvent> into)
        {
            var exchanges = new List<ExchangeRules>();
            var sectors = new Dictionary<string, List<string>>();
            for (int i = 0; i < books.Count; i++)
            {
                Book book = books[i];
                if (!sectors.TryGetValue(book.Rules.Id, out List<string> list))
                {
                    list = new List<string>();
                    sectors[book.Rules.Id] = list;
                    exchanges.Add(book.Rules);
                }
                if (!list.Contains(book.Sector))
                    list.Add(book.Sector);
                PlanCompany(day, book, into);
            }

            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                if (_pending[i].Day != day)
                    continue;
                Pending due = _pending[i];
                _pending.RemoveAt(i);
                Book book = Find(books, due.Ticker);
                NewsArchetype archetype = _engine.Archetype(due.ArchetypeId);
                if (book == null || archetype == null)
                    continue;
                var random = new PcgRandom(Mix(Mix(_seed, due.Ticker), "follow") ^ (ulong)day * 0x9E3779B97F4A7C15UL);
                Schedule(day, book.Rules, archetype, Bind(book), ref random, into, book.Ticker, "", "");
            }

            for (int e = 0; e < exchanges.Count; e++)
            {
                ExchangeRules rules = exchanges[e];
                var random = new PcgRandom(Mix(Mix(_seed, rules.Id), "sector") ^ (ulong)day * 0xD1B54A32D192ED03UL);
                if (random.Range(0, 100) < _sectorChancePercent)
                {
                    List<string> list = sectors[rules.Id];
                    string sector = list[random.Range(0, list.Count)];
                    NewsArchetype archetype = Pick(sector, NewsArchetype.SectorScope, rules.Id, ref random);
                    if (archetype != null)
                    {
                        NewsEntity board = Board(sector);
                        Schedule(day, rules, archetype, board, ref random, into, "", sector, rules.Id);
                    }
                }

                var macro = new PcgRandom(Mix(Mix(_seed, rules.Id), "macro") ^ (ulong)day * 0x94D049BB133111EBUL);
                if (macro.Range(0, _macroEveryDays) == 0)
                {
                    NewsArchetype archetype = Pick(null, NewsArchetype.MacroScope, rules.Id, ref macro);
                    NewsEntity voice = _engine.Entity("macro:" + rules.Id);
                    if (archetype != null && voice != null)
                        Schedule(day, rules, archetype, voice, ref macro, into, "", "", rules.Id, true);
                }
            }
        }

        void PlanCompany(int day, Book book, List<NewsEvent> into)
        {
            var random = new PcgRandom(Mix(_seed, book.Ticker) ^ (ulong)(day + 1) * 0x9E3779B97F4A7C15UL);
            if (book.ExposureDue)
            {
                Expose(day, book, ref random, into);
                return;
            }
            if (random.Range(0, _companyEveryDays) != 0)
                return;
            NewsArchetype archetype = Pick(book.Sector, NewsArchetype.CompanyScope, book.Rules.Id, ref random);
            if (archetype == null)
                return;
            if (archetype.Phase.Length > 0 && !_engine.TryAdvance(book.Ticker, archetype.Id))
                return;
            Schedule(day, book.Rules, archetype, Bind(book), ref random, into, book.Ticker, "", "");
            if (archetype.FollowUps.Length > 0 && random.Range(0, 2) == 0)
            {
                _pending.Add(new Pending
                {
                    Day = day + 2 + random.Range(0, 9),
                    Ticker = book.Ticker,
                    ArchetypeId = archetype.FollowUps[random.Range(0, archetype.FollowUps.Length)]
                });
            }
        }

        /// <summary>财务造假被曝光：大跌，总经理被带走，换上新人。</summary>
        void Expose(int day, Book book, ref PcgRandom random, List<NewsEvent> into)
        {
            Executive chief = Management.Chief0(book.People);
            string who = chief == null ? "总经理" : "总经理" + chief.Name;
            into.Add(new NewsEvent
            {
                TradingDayIndex = day,
                MinuteOfDay = TradingMinute(book.Rules, ref random),
                FairDeltaBps = -2500,
                Headline = book.Name + "财务造假被曝光：连续几个季度虚增利润，" + who + "已被带走调查。",
                Major = true,
                Ticker = book.Ticker,
                Metric = "市场情绪",
                DurationDays = 60
            });
            if (chief != null)
                book.People[book.People.IndexOf(chief)] = Management.Replacement(book.Name, book.Seed ^ (ulong)day);
            book.ExposureDue = false;
            book.FraudInflated = false;
            book.ConsensusProfit = book.Operations == null ? Money.Zero : book.Operations.Profit;
        }

        void Schedule(int day, ExchangeRules rules, NewsArchetype archetype, NewsEntity entity, ref PcgRandom random,
            List<NewsEvent> into, string ticker, string sector, string exchange, bool forceMajor = false)
        {
            string headline = _engine.Compose(ref random, archetype, entity, out int intensity);
            int size = archetype.Intensities[intensity];
            into.Add(new NewsEvent
            {
                TradingDayIndex = day,
                MinuteOfDay = TradingMinute(rules, ref random),
                FairDeltaBps = archetype.Effect * size,
                Headline = headline,
                Major = forceMajor || intensity >= archetype.Intensities.Length - 1,
                Ticker = ticker,
                Sector = sector,
                Exchange = exchange,
                Metric = archetype.Metric,
                MetricSign = archetype.Sign,
                DurationDays = archetype.DurationDays,
                ArchetypeId = archetype.Id
            });
        }

        NewsArchetype Pick(string sector, string scope, string exchangeId, ref PcgRandom random)
        {
            string key = scope + "|" + (sector ?? "") + "|" + exchangeId;
            if (!_bySector.TryGetValue(key, out List<NewsArchetype> list))
            {
                list = new List<NewsArchetype>();
                for (int i = 0; i < _engine.Archetypes.Count; i++)
                {
                    NewsArchetype item = _engine.Archetypes[i];
                    if (item.Scope != scope)
                        continue;
                    if (sector != null && !_engine.AppliesTo(item, sector))
                        continue;
                    if (item.Exchanges.Length > 0 && Array.IndexOf(item.Exchanges, exchangeId) < 0)
                        continue;
                    list.Add(item);
                }
                _bySector[key] = list;
            }
            return list.Count == 0 ? null : list[random.Range(0, list.Count)];
        }

        NewsEntity Bind(Book book)
        {
            if (_vocabulary.TryGetValue(book.Ticker, out NewsEntity bound))
                return bound;
            NewsEntity source = _engine.SectorVocabulary(book.Sector);
            bound = new NewsEntity
            {
                Id = book.Ticker,
                Company = book.Name,
                Sector = book.Sector,
                Products = source.Products,
                Cities = source.Cities,
                Figures = source.Figures
            };
            _vocabulary[book.Ticker] = bound;
            return bound;
        }

        NewsEntity Board(string sector)
        {
            string key = "board:" + sector;
            if (_vocabulary.TryGetValue(key, out NewsEntity board))
                return board;
            NewsEntity source = _engine.SectorVocabulary(sector);
            board = new NewsEntity
            {
                Id = key,
                Company = sector + "板块",
                Sector = sector,
                Products = source.Products,
                Cities = source.Cities,
                Figures = source.Figures
            };
            _vocabulary[key] = board;
            return board;
        }

        static int TradingMinute(ExchangeRules rules, ref PcgRandom random)
        {
            SessionWindow session = rules.Sessions[random.Range(0, rules.Sessions.Length)];
            int length = Math.Max(1, session.CloseMinute - session.OpenMinute - 1);
            return session.OpenMinute + 1 + random.Range(0, length);
        }

        static Book Find(IReadOnlyList<Book> books, string ticker)
        {
            for (int i = 0; i < books.Count; i++)
            {
                if (books[i].Ticker == ticker)
                    return books[i];
            }
            return null;
        }

        static ulong Mix(ulong seed, string text)
        {
            ulong value = seed + 14695981039346656037UL;
            for (int i = 0; i < text.Length; i++)
                value = (value ^ text[i]) * 1099511628211UL;
            return value;
        }
    }
}
