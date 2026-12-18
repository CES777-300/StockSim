using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed class MarketBooks
    {
        readonly List<Book> _items = new List<Book>();
        readonly HashSet<string> _halted = new HashSet<string>();
        MarketClimate _climate;
        bool _nationalTeamAnnounced;
        public int ModelVersion { get; private set; }
        public bool NationalTeamActive { get; private set; }
        public int DongfangIndexBps { get; private set; }

        public IReadOnlyList<Book> Items => _items;
        public int Count => _items.Count;
        public Book this[int index] => _items[index];
        public bool ExchangeHalted(string exchangeId) => _halted.Contains(exchangeId);

        public void Build(SimConfig config)
        {
            _items.Clear();
            ModelVersion = config.MarketModel;
            _climate = ModelVersion == 2 ? new MarketClimate(config.Seed) : null;
            if (config.Listings.Count == 0)
            {
                _items.Add(Make(config, config.Rules, config.Company.Name, config.Company.Ticker, config.StartPrice, config.FloatShares, "其他", "main", -1, MixSeed(config.Seed, config.Company.Ticker)));
                _climate?.Connect(_items);
                return;
            }

            for (int i = 0; i < config.Listings.Count; i++)
            {
                StockListing listing = config.Listings[i];
                ExchangeRules rules;
                if (!config.Exchanges.TryGetValue(listing.ExchangeId, out rules))
                    rules = config.Rules;
                _items.Add(Make(config, rules, listing.Name, listing.Ticker, listing.StartPrice, listing.FloatShares, listing.Sector, listing.Board, listing.LimitBps, MixSeed(config.Seed, listing.Ticker)));
            }
            _climate?.Connect(_items);
        }

        public Book Find(string ticker)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Ticker == ticker)
                    return _items[i];
            }
            return null;
        }

        public Book FirstOrTicker(string ticker)
        {
            Book first = _items.Count == 0 ? null : _items[0];
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Ticker == ticker)
                    return _items[i];
            }
            return first;
        }

        public void ClearHalts()
        {
            _halted.Clear();
            NationalTeamActive = false;
            _nationalTeamAnnounced = false;
            DongfangIndexBps = 0;
        }

        public Candle StepMinute(int day, int minute, bool[] hit, MarketEngine active, int sessionIndex = -1)
        {
            _climate?.Advance(sessionIndex >= 0 ? sessionIndex : minute);
            Candle candle = default(Candle);
            for (int i = 0; i < _items.Count; i++)
            {
                Book book = _items[i];
                int localMinute = sessionIndex >= 0 ? book.Rules.MinuteAtSessionIndex(sessionIndex) : minute;
                Candle stepped = StepOne(book, day, localMinute, hit != null && i < hit.Length && hit[i]);
                if (book.Engine == active)
                    candle = stepped;
            }
            return candle;
        }

        public Candle StepOne(Book book, int day, int minute, bool hit)
        {
            if (_halted.Contains(book.Rules.Id))
            {
                Money last = book.Engine.Prices.Last;
                var frozen = new Candle
                {
                    TradingDayIndex = day,
                    MinuteOfDay = minute,
                    Open = last,
                    High = last,
                    Low = last,
                    Close = last,
                    Volume = 0
                };
                book.Engine.Today.Add(frozen);
                return frozen;
            }

            int impulse = hit && book.Drivers == null ? book.Engine.Prices.ImpulseTicks() : 0;
            return book.Engine.Step(ref book.Rng, day, minute, impulse, hit);
        }

        public void BeginDay()
        {
            _climate?.Open();
            for (int i = 0; i < _items.Count; i++)
            {
                Book book = _items[i];
                int limitBps = book.LimitBps >= 0 ? book.LimitBps : book.Rules.LimitBps;
                book.Engine.BeginDay(book.PreviousClose, book.Rules, limitBps);
                int drift = book.Engine.Prices.DailyDriftBps;
                if (book.Drivers != null)
                    book.Drivers.Open();
                else if (drift > 0)
                    book.Engine.Prices.ApplyFairDelta(book.Rng.Range(-drift, drift + 1));
            }
        }

        public void CloseDay(int day, CivilDate date)
        {
            bool quarter = EarningsCalendar.IsQuarterEnd(date);
            for (int i = 0; i < _items.Count; i++)
            {
                Book book = _items[i];
                if (book.Engine.Today.Count == 0)
                    StepOne(book, day, 0, false);
                if (book.Engine.Today.Count > 0)
                    book.PreviousClose = book.Engine.CloseDay(day).Close;
                if (quarter)
                    Publish(book, day);
                if (book.Operations != null)
                    book.Operations.TickDay();
            }
        }

        static void Publish(Book book, int day)
        {
            if (book.Operations == null)
                return;
            ShadowReport report = ShadowReport.Freeze(book.Operations);
            // 已经做过手脚的公司，每个季度都有四成概率瞒不住。
            var random = new PcgRandom(book.Seed ^ (ulong)(day + 7) * 0xBF58476D1CE4E5B9UL);
            if (book.FraudInflated && random.Range(0, 100) < 40)
                book.ExposureDue = true;
            Executive chief = Management.Chief0(book.People);
            if (chief != null && !book.ExposureDue)
            {
                ShadowReport dressed = chief.Distort(report, ref random);
                book.FraudInflated = book.FraudInflated || dressed.Profit.Units != report.Profit.Units;
                report = dressed;
            }
            int surprise = EarningsCalendar.SurpriseBps(report.Profit, book.ConsensusProfit);
            book.LastReport = report;
            book.LastSurpriseBps = surprise;
            book.LastEarningsHeadline = EarningsCalendar.Headline(book.Name, report, surprise);
            if (book.Drivers != null)
                book.Drivers.Report(report, surprise);
            else if (surprise != 0)
                book.Engine.Prices.ApplyFairDelta(surprise);
            book.ConsensusProfit = report.Profit;
        }

        public void UpdateHalts(bool live)
        {
            if (!live)
                return;
            var sum = new Dictionary<string, long>();
            var count = new Dictionary<string, int>();
            var breaker = new Dictionary<string, int>();
            for (int i = 0; i < _items.Count; i++)
            {
                Book book = _items[i];
                int threshold = book.Rules.CircuitBreakerBps;
                if (threshold <= 0)
                    continue;
                long previous = book.PreviousClose.Units;
                if (previous <= 0)
                    continue;
                string id = book.Rules.Id;
                long change = (book.Engine.Prices.Last.Units - previous) * 10000L / previous;
                long total;
                sum.TryGetValue(id, out total);
                sum[id] = total + change;
                int n;
                count.TryGetValue(id, out n);
                count[id] = n + 1;
                breaker[id] = threshold;
            }
            foreach (KeyValuePair<string, int> pair in count)
            {
                if (sum[pair.Key] / pair.Value <= -breaker[pair.Key])
                    _halted.Add(pair.Key);
            }
        }

        public void UpdateNationalTeam(bool live, int day, int minute, List<NewsEvent> inbox)
        {
            long sum = 0;
            int n = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                Book book = _items[i];
                if (book.Rules.Id != "dongfang" || book.PreviousClose.Units <= 0)
                    continue;
                sum += book.ChangeBps();
                n++;
            }
            if (n == 0)
                return;
            DongfangIndexBps = (int)(sum / n);
            if (!live)
                return;
            // 当东方指数盘中跌幅超过 1.8% 时，平准基金实质入场托举核心权重股。
            if (DongfangIndexBps <= -180)
            {
                NationalTeamActive = true;
                for (int i = 0; i < _items.Count; i++)
                {
                    Book book = _items[i];
                    if (!book.IsNationalTeamCore)
                        continue;
                    if (book.Drivers != null)
                        book.Drivers.OnFill(18);
                    else
                        book.Engine.Prices.Nudge(1);
                }
                if (!_nationalTeamAnnounced && inbox != null)
                {
                    _nationalTeamAnnounced = true;
                    inbox.Insert(0, new NewsEvent
                    {
                        TradingDayIndex = day,
                        MinuteOfDay = minute,
                        Headline = "盘中异动：东方平准基金疑似入场承接银行与权重股，逆势大额砸盘将触发严密监管。",
                        Major = true,
                        Exchange = "dongfang",
                        Applied = true
                    });
                }
            }
        }

        public void CollectSectors(List<SectorQuote> into)
        {
            into.Clear();
            for (int i = 0; i < _items.Count; i++)
            {
                Book book = _items[i];
                int index = -1;
                for (int j = 0; j < into.Count; j++)
                {
                    if (into[j].ExchangeId == book.Rules.Id && into[j].Sector == book.Sector)
                    {
                        index = j;
                        break;
                    }
                }
                if (index < 0)
                {
                    into.Add(new SectorQuote
                    {
                        ExchangeId = book.Rules.Id,
                        Sector = book.Sector
                    });
                    index = into.Count - 1;
                }
                SectorQuote quote = into[index];
                int bps = book.ChangeBps();
                quote.Count += 1;
                quote.ChangeBps += bps;
                if (bps > 0)
                    quote.Up += 1;
                else if (bps < 0)
                    quote.Down += 1;
                into[index] = quote;
            }
            for (int i = 0; i < into.Count; i++)
            {
                SectorQuote quote = into[i];
                if (quote.Count > 0)
                    quote.ChangeBps /= quote.Count;
                into[i] = quote;
            }
        }

        public static ulong MixSeed(ulong seed, string ticker)
        {
            ulong hash = 14695981039346656037UL;
            if (ticker == null)
                ticker = "";
            for (int i = 0; i < ticker.Length; i++)
                hash = (hash ^ ticker[i]) * 1099511628211UL;
            return seed ^ hash;
        }

        static Book Make(SimConfig config, ExchangeRules rules, string name, string ticker, Money start, long floatShares, string sector, string board, int limitBps, ulong seed)
        {
            var book = new Book();
            book.Rules = rules;
            book.Name = name;
            book.Ticker = ticker;
            book.Sector = string.IsNullOrEmpty(sector) ? "其他" : sector;
            book.Board = string.IsNullOrEmpty(board) ? "main" : board;
            book.LimitBps = limitBps;
            book.FloatShares = floatShares;
            book.StartPrice = start;
            book.PreviousClose = start;
            book.Rng = new PcgRandom(seed);
            book.Engine = new MarketEngine();
            book.Engine.Prices.Fair = start;
            book.Engine.Prices.EmphasizeNews = config.UpdatedModel;
            book.Engine.Prices.PullNumerator = config.PullNumerator;
            book.Engine.Prices.PullDenominator = config.PullDenominator;
            book.Engine.Prices.NoiseTicks = config.NoiseTicks;
            book.Engine.Prices.WickTicks = config.WickTicks;
            book.Engine.Prices.DailyDriftBps = (int)(config.DailyDriftBps * (50L + (long)(seed % 101UL)) / 100L);
            book.Engine.Prices.EventImpulseBps = config.EventImpulseBps;
            book.Engine.Prices.BaseVolume = config.BaseVolume;
            book.Engine.Prices.TickUnits = rules.TickUnits;
            // 加密看链上数据、大宗看供需报告，都不出季报。
            bool listedCompany = book.Board != "coin" && book.Board != "future";
            book.Operations = listedCompany ? EarningsCalendar.Plant(start, floatShares, seed,
                config.MarketModel == 2 ? Exposure.For(book).Multiple : 20) : null;
            book.Seed = seed;
            if (listedCompany)
                book.People = Management.Seat(name, seed);
            book.ConsensusProfit = listedCompany ? book.Operations.Profit : Money.Zero;
            book.LastEarningsHeadline = "";
            book.IsNationalTeamCore = rules.Id == "dongfang" && (ticker == "DF002" || ticker == "LJ001" || ticker == "DF003"
                || book.Sector == "银行" || book.Sector == "电力公用" || book.Sector == "油气");
            return book;
        }
    }

    public sealed class Book
    {
        public ExchangeRules Rules;
        public string Name;
        public string Ticker;
        public long FloatShares;
        public Money StartPrice;
        public Money PreviousClose;
        public PcgRandom Rng;
        public MarketEngine Engine;
        public MarketDynamics Drivers;
        public string Sector = "其他";
        public string Board = "main";
        public int LimitBps = -1;
        public int Month = 1;
        public OperatingModel Operations;
        public Money ConsensusProfit;
        public ShadowReport LastReport;
        public int LastSurpriseBps;
        public string LastEarningsHeadline = "";
        public ulong Seed;
        public List<Executive> People = new List<Executive>();
        /// <summary>上一份季报被总经理做高过。</summary>
        public bool FraudInflated;
        /// <summary>造假已经瞒不住，下个交易日会被曝光。</summary>
        public bool ExposureDue;
        public ResearchNote Research;
        public int ResearchDay = -1000;
        /// <summary>两地上市：另一边的代码；没有为空。</summary>
        public string DualOf = "";
        public int LastRollDay = -100;
        public bool IsNationalTeamCore;
        /// <summary>真实持久化撮合盘口：由每分钟市场做市流动性和玩家限价单共同维护。</summary>
        public readonly OrderBook LiveBook = new OrderBook();
        public int BookClockKey = -1;
        public int LimitUpSealShares;
        public int LimitDownSealShares;
        /// <summary>盘口健康度（0-1）：市价大单真实打掉的深度不会下一分钟满血复活，每分钟只回填约四分之一。</summary>
        public float BidDepthHealth = 1f, AskDepthHealth = 1f;
        /// <summary>上一分钟重建时记载的合成流动性总量（不含玩家挂单），用于按吃掉比例扣健康度。</summary>
        public int SyntheticBidShares, SyntheticAskShares;
        /// <summary>深度回填的水位戳（绝对分钟 = 交易日 × 1440 + 分钟）：回填按真实经过的分钟数算，不看盘口被刷新几次。</summary>
        public int DepthRecoverStamp = -1;

        public static int QuoteChangeBps(long diffUnits, long previousUnits) =>
            previousUnits <= 0 ? 0 : (int)Money.DivRound(diffUnits * 10000L, previousUnits);

        public int ChangeBps()
        {
            long previous = PreviousClose.Units;
            return QuoteChangeBps(Engine.Prices.Last.Units - previous, previous);
        }
    }
}
