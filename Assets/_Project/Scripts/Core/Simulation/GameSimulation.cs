using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed partial class GameSimulation
    {
        ExchangeRules _rules;
        readonly bool _updatedModel;
        readonly NewsDispatcher _news = new NewsDispatcher();
        readonly OrderFlow _orders = new OrderFlow();
        readonly MarketBooks _books = new MarketBooks();
        readonly List<NewsEvent> _inbox = new List<NewsEvent>();
        readonly Dictionary<string, PosSnap> _positions = new Dictionary<string, PosSnap>();
        BankCatalog _bankCatalog;
        PlayerBanking _banking;
        RegulationState _regulation;
        CareerState _career;
        StoryCatalog _stories;
        ComebackRules _comebackRules = ComebackRules.Empty();
        NewsFeed _feed;
        Dictionary<string, string> _storyTitles = new Dictionary<string, string>();
        Money _researchFee;
        int _researchErrorBps;
        int _researchLevel;
        // 本章累计调研费与案件奖励发放标记。两者都能从命令日志重放重建，不进存档。
        long _researchPaidUnits;
        bool _caseRewardPaid;
        readonly Dictionary<string, int> _skills = new Dictionary<string, int>();
        public IReadOnlyDictionary<string, int> SkillLevels => _skills;
        readonly ComebackState _comeback = new ComebackState();
        bool _smashToday;
        int _impactNumerator;
        int _sellImpactMultiplier = 1;
        Money _goalProfit;
        Money _startingCash;
        int _userLeverage;

        bool _replaying;
        readonly List<RecordedCommand> _commandLog = new List<RecordedCommand>();
        int _day;
        CivilDate _date;
        int _minute;
        bool _minuteCompleted;
        bool _live;
        Money _previousClose;

        public MarketEngine Market = new MarketEngine();
        public readonly Account Account = new Account();
        public readonly Company Company;
        public readonly Stock Stock;
        public readonly ulong Seed;
        public bool CampaignV3 { get; }

        public ExchangeRules Rules => _rules;
        public bool IsHalted => _books.ExchangeHalted(_rules.Id);
        public SessionPhase Phase { get; private set; }
        public GameClock Clock => new GameClock(_day, _date, _minute);
        public IReadOnlyList<Order> OpenOrders => _orders.OpenOrders;
        public IReadOnlyList<Fill> TodayFills => _orders.TodayFills;
        public IReadOnlyList<NewsEvent> Inbox => _inbox;
        public IReadOnlyList<Candle> TodayMinutes => Market.Today;
        public IReadOnlyList<Candle> DailyHistory => Market.Daily;
        public string ActiveTicker { get; private set; }
        public Money GoalProfit => _goalProfit;
        public Money StartingCash => _startingCash;
        public IReadOnlyList<Book> Books => _books.Items;
        public IReadOnlyList<RecordedCommand> CommandLog => _commandLog;
        public BankCatalog BankBook => _bankCatalog;
        public PlayerBanking Banking => _banking;
        public RegulationState Regulation => _regulation;
        public string RegulationNotice { get; private set; }
        public string CareerNotice { get; private set; }
        public CareerState Career => _career;
        public bool Imprisoned => (_regulation != null && _regulation.Imprisoned) || (_career != null && _career.Imprisoned);
        public int ImpactNumerator => _impactNumerator;
        public int SellImpactMultiplier => _sellImpactMultiplier;
        public int UserLeverage => _userLeverage;
        public bool NationalTeamActive => _books.NationalTeamActive;
        public int DongfangIndexBps => _books.DongfangIndexBps;

        public Money TradableSpendable
        {
            get
            {
                long units = Account.Spendable.Units;
                if (_regulation != null)
                    units -= _regulation.FrozenFunds.Units;
                return Money.FromUnits(units < 0 ? 0 : units);
            }
        }

        public int MaxLeverageFor(ExchangeRules rules)
        {
            if (rules == null)
                return 1;
            if (rules.MaxLeverage > 0)
                return rules.MaxLeverage;
            if (rules.Leverage > 1)
                return rules.Leverage;
            return rules.AllowShort ? 2 : 1;
        }

        public int EffectiveLeverage(ExchangeRules rules)
        {
            if (rules == null)
                return 1;
            int max = MaxLeverageFor(rules);
            if (_userLeverage <= 0)
                return rules.Leverage < 1 ? 1 : rules.Leverage;
            return _userLeverage > max ? max : _userLeverage;
        }

        public CommandResult SetLeverage(int leverage)
        {
            Note(new SetLeverageCommand(leverage));
            int max = MaxLeverageFor(_rules);
            if (leverage < 1 || leverage > max)
                return CommandResult.Fail("当前市场可用杠杆范围为 1x–" + max + "x");
            _userLeverage = leverage;
            return CommandResult.Success("杠杆已设为 " + leverage + "x");
        }

        GameSimulation(SimConfig config)
        {
            _rules = config.Rules;
            Company = config.Company;
            Seed = config.Seed;
            CampaignV3 = config.CampaignV3;
            _updatedModel = config.UpdatedModel;
            Stock = new Stock
            {
                Company = config.Company,
                ExchangeId = config.Rules.Id,
                StartPrice = config.StartPrice
            };
            Account.Cash = config.StartingCash;
            Market.Prices.Fair = config.StartPrice;
            Market.Prices.PullNumerator = config.PullNumerator;
            Market.Prices.PullDenominator = config.PullDenominator;
            Market.Prices.NoiseTicks = config.NoiseTicks;
            Market.Prices.WickTicks = config.WickTicks;
            Market.Prices.EventImpulseBps = config.EventImpulseBps;
            Market.Prices.BaseVolume = config.BaseVolume;
            Market.Prices.TickUnits = config.Rules.TickUnits;
            _previousClose = config.StartPrice;
            for (int i = 0; i < config.Events.Count; i++)
            {
                NewsEvent source = config.Events[i];
                _news.Events.Events.Add(new NewsEvent
                {
                    TradingDayIndex = source.TradingDayIndex,
                    MinuteOfDay = source.MinuteOfDay,
                    FairDeltaBps = source.FairDeltaBps,
                    Headline = source.Headline,
                    Major = source.Major,
                    Ticker = source.Ticker ?? "",
                    Exchange = source.Exchange ?? "",
                    Metric = source.Metric ?? "",
                    DurationDays = source.DurationDays,
                    Sector = source.Sector ?? "",
                    MetricSign = source.MetricSign,
                    ArchetypeId = source.ArchetypeId ?? ""
                });
            }
            _impactNumerator = config.ImpactNumerator;
            _sellImpactMultiplier = config.SellImpactMultiplier < 1 ? 1 : config.SellImpactMultiplier;
            _goalProfit = config.GoalProfit;
            _startingCash = config.StartingCash;
            _bankCatalog = config.Banks ?? BankCatalog.Empty();
            InitVaults();
            _banking = PlayerBanking.Unrestricted();
            _regulation = config.Regulation;
            _career = CareerState.Start(config.StartingCash, config.Hardcore);
            _stories = config.Stories;
            _comebackRules = config.Comeback ?? ComebackRules.Empty();
            BuildBooks(config);
            SetupStory(config);
            _researchFee = config.ResearchFee;
            _storyTitles = config.StoryTitles;
            _researchErrorBps = config.ResearchErrorBps;
            _researchLevel = Skills.Level(config, Skills.Network);
            foreach (KeyValuePair<string, int> pair in config.Skills)
                _skills[pair.Key] = pair.Value;
            if (config.News != null)
                _feed = new NewsFeed(config.News, config.Seed, config.NewsEveryDays, config.SectorNewsPercent, config.MacroNewsEveryDays);
        }

        void BuildBooks(SimConfig config)
        {
            _books.Build(config);
            Adopt(_books.FirstOrTicker(config.Company.Ticker));
        }

        void Adopt(Book book)
        {
            ActiveTicker = book.Ticker;
            Market = book.Engine;
            _rules = book.Rules;
            _previousClose = book.PreviousClose;
            Company.Name = book.Name;
            Company.Ticker = book.Ticker;
            Stock.Company = Company;
            Stock.ExchangeId = book.Rules.Id;
            Stock.StartPrice = book.StartPrice;
            PosSnap snap;
            if (_positions.TryGetValue(book.Ticker, out snap))
                snap.CopyTo(Account.Position);
            else
                PosSnap.Clear(Account.Position);
        }

        public static GameSimulation Start(SimConfig config)
        {
            return Start(config, false);
        }

        public static GameSimulation Start(SimConfig config, bool resident)
        {
            var sim = new GameSimulation(config);
            if (resident)
                sim._banking = PlayerBanking.ResidentHome();
            sim.OpenDay(0, config.StartDate);
            sim._live = false;
            for (int i = 0; i < config.WarmupDays; i++)
                sim.AdvanceToNextOpen();
            sim._live = true;
            sim._inbox.Clear();
            sim.SeedChapterExposure();
            sim.SnapshotOpen();
            return sim;
        }

        public void Tick()
        {
            if (Phase != SessionPhase.Trading)
                return;

            if (_minuteCompleted)
            {
                if (!AdvanceClock())
                    EnterReview();
                return;
            }

            CompleteMinute();
            if (!AdvanceClock())
                EnterReview();
        }

        public const int NextEventSearchDays = 20;

        /// <summary>
        /// 快进到下一条和你有关的新闻（正在看的、持有的、本交易所的板块和宏观新闻）。
        /// 今天没有就往后找，最多找 20 个交易日。
        /// </summary>
        public bool AdvanceToNextEvent()
        {
            int lastDay = _day + NextEventSearchDays;
            int guard = 2000000;
            while (guard-- > 0)
            {
                if (Phase == SessionPhase.Review)
                {
                    if (_day >= lastDay || !RollToNextOpen())
                        return false;
                    continue;
                }

                NewsEvent next = _news.Events.FindNext(Clock, IsRelevantNews);
                if (next == null)
                {
                    RunToReview();
                    continue;
                }

                if (_day == next.TradingDayIndex && _minute == next.MinuteOfDay && !next.Applied)
                {
                    if (!_minuteCompleted)
                        CompleteMinute();
                    return true;
                }

                Tick();
            }

            return false;
        }

        public bool AdvanceToNextOpen()
        {
            int guard = 20000;
            while (Phase == SessionPhase.Trading && guard-- > 0)
                Tick();
            if (Phase != SessionPhase.Review)
                return false;
            return RollToNextOpen();
        }

        public void RunToReview()
        {
            int guard = 20000;
            while (Phase == SessionPhase.Trading && guard-- > 0)
                Tick();
        }

        public void AcknowledgeInbox()
        {
            if (_inbox.Count > 0)
                _inbox.RemoveAt(0);
        }

        /// <summary>快讯一次全部读完。</summary>
        public void AcknowledgeAllInbox()
        {
            _inbox.Clear();
        }

        public int? TradingMinutesUntilNextMajor()
        {
            if (Phase != SessionPhase.Trading)
                return null;
            NewsEvent next = _news.Events.NextMajor(Clock);
            if (next == null || next.TradingDayIndex != _day)
                return null;
            int now = _rules.SessionIndex(_minute);
            int then = _rules.SessionIndex(next.MinuteOfDay);
            if (now < 0 || then < 0)
                return null;
            return then - now;
        }

        public bool ShouldForceNormalSpeed
        {
            get
            {
                // 没读的快讯攒到第二天开盘一起看，不再把速度压在 1 倍。
                int? minutes = TradingMinutesUntilNextMajor();
                return minutes.HasValue && minutes.Value >= 0 && minutes.Value <= 5;
            }
        }

        public DayReview BuildReview()
        {
            Candle day;
            if (Phase == SessionPhase.Review && Market.Daily.Count > 0 &&
                (!FinishedEarly || Market.Daily[Market.Daily.Count - 1].TradingDayIndex == _day))
                day = Market.Daily[Market.Daily.Count - 1];
            else if (Market.Today.Count > 0)
                day = CandleSeries.Aggregate(Market.Today, _day);
            else
            {
                day = new Candle
                {
                    TradingDayIndex = _day,
                    Open = Market.Prices.Last,
                    High = Market.Prices.Last,
                    Low = Market.Prices.Last,
                    Close = Market.Prices.Last,
                    IsDaily = true
                };
            }
            var review = DayReview.FromFills(day, _orders.TodayFills, ticker => FindBook(ticker)?.Engine.Prices.Last ?? day.Close);
            Reconcile(review);
            return review;
        }

        public CommandResult PlaceOrder(Side side, OrderType type, int quantity, long limitPriceUnits)
        {
            Note(new PlaceOrderCommand(side, type, quantity, limitPriceUnits));
            return _orders.Place(this, side, type, quantity, limitPriceUnits);
        }

        public CommandResult CancelOrder(int orderId)
        {
            Note(new CancelOrderCommand(orderId));
            return _orders.Cancel(this, orderId);
        }

        public Money TradeFee(Money notional, Side side)
        {
            return FeeCalculator.Total(notional, side, _rules) + _banking.ForeignFee(_bankCatalog, _rules.Id, notional);
        }

        void CompleteMinute()
        {
            if (_minuteCompleted)
                return;

            int sessionIdx = _rules.SessionIndex(_minute);
            bool[] hit = _news.ApplyMinute(_day, _minute, _books.Items, _live, _inbox, IsRelevantNews, sessionIdx);
            Candle candle = _books.StepMinute(_day, _minute, hit, Market, sessionIdx);
            if (_live)
            {
                _news.RecordReactions(_day, _minute, _date, _books.Items);
                CollectOutlookNews();
                if (Investigation)
                    foreach (var item in _news.LastPublished)
                        if (item.ArchetypeId.StartsWith("case:")) Clues.Add(item);
            }
            _orders.MatchResting(this, candle);
            CheckMargins();
            _books.UpdateNationalTeam(_live, _day, _minute, _inbox);
            bool wasHalted = _books.ExchangeHalted(_rules.Id);
            _books.UpdateHalts(_live);
            if (!wasHalted && _books.ExchangeHalted(_rules.Id))
                _orders.CancelExchange(this, _rules.Id);
            _minuteCompleted = true;
        }

        bool AdvanceClock()
        {
            if (_rules.TryNextTradingMinute(_minute, out int next))
            {
                _minute = next;
                _minuteCompleted = false;
                return true;
            }
            return false;
        }

        void EnterReview()
        {
            if (Market.Today.Count == 0)
                CompleteMinute();

            _books.CloseDay(_day, _date);
            Book active = _books.Find(ActiveTicker);
            _previousClose = active != null ? active.PreviousClose : Market.Prices.Last;
            PushEarnings(active);
            if (_live) PublishOutlook();
            TickRegulation();
            TickCareer();
            if (_live)
                TickComeback();
            _orders.CancelAll(this);
            if (_live)
            {
                ClosingEquity.Add(Equity());
                foreach (var fill in _orders.TodayFills)
                    fill.DayClose = FindBook(fill.Ticker)?.Engine.Prices.Last;
            }
            Phase = SessionPhase.Review;
            _minute = _rules.ReviewMinute;
            _minuteCompleted = true;
            if (Chapter != null && RunDay >= Chapter.Days)
                ApplyCaseRewardIfDue();
        }

        bool RollToNextOpen()
        {
            if (Finished) return false;
            OpenDay(_day + 1, TradingSession.NextWeekday(_date));
            return true;
        }

        void OpenDay(int tradingDay, CivilDate date)
        {
            if (_live) SnapshotOpen();
            _books.ClearHalts();
            _day = tradingDay;
            _date = date;
            _minute = _rules.FirstOpenMinute;
            _minuteCompleted = false;
            Phase = SessionPhase.Trading;
            _orders.ClearFills();
            foreach (KeyValuePair<string, PosSnap> pair in _positions)
                pair.Value.Locked = 0;
            Account.Position.SettleNewDay();
            if (_live || RunDay == 1)
                OpenVaultDay();
            if (_live)
                _banking.AccrueInterest();
            if (_live && _career != null && _career.Imprisoned)
            {
                _career.ServeDay();
                if (!_career.Imprisoned)
                    Release();
            }
            _books.BeginDay();
            if (_feed != null)
            {
                _news.Prune(tradingDay);
                _feed.PlanDay(tradingDay, _books.Items, _news.Events.Events);
            }
            _previousClose = Market.Prices.PreviousClose;
            _smashToday = false;
        }

        public IReadOnlyList<NewsEvent> NewsTape => _news.Tape;

        /// <summary>这家公司的手写主线标题；没有为空。</summary>
        public string StoryTitle(string ticker)
        {
            return ticker != null && _storyTitles.TryGetValue(ticker, out string title) ? title : "";
        }

        /// <summary>
        /// 这条新闻值不值得弹出来：正在看的或持有的股票、它们所在交易所的板块和宏观新闻。
        /// 别的股票的新闻只进新闻页。
        /// </summary>
        public bool IsRelevantNews(NewsEvent item)
        {
            if (CampaignV3 && item.ArchetypeId?.StartsWith("era:") == true) return true;
            // 重点公司主线里的大事，谁都该知道。
            if (item.ArchetypeId != null && item.ArchetypeId.StartsWith("case:")) return true;
            if (item.Major && item.ArchetypeId != null && item.ArchetypeId.StartsWith("story:"))
                return true;
            if (!string.IsNullOrEmpty(item.Ticker))
                return item.Ticker == ActiveTicker || Holds(item.Ticker);
            if (string.IsNullOrEmpty(item.Exchange) || item.Exchange == "global" || item.Exchange == _rules.Id)
                return true;
            foreach (KeyValuePair<string, PosSnap> pair in _positions)
            {
                if (pair.Value.Quantity == 0 || pair.Key == ActiveTicker)
                    continue;
                Book book = _books.Find(pair.Key);
                if (book != null && book.Rules.Id == item.Exchange)
                    return true;
            }
            return false;
        }

        bool Holds(string ticker)
        {
            if (ticker == ActiveTicker)
                return Account.Position.Quantity != 0;
            return _positions.TryGetValue(ticker, out PosSnap snap) && snap.Quantity != 0;
        }

        public CommandResult RollContract()
        {
            Note(new RollContractCommand());
            if (!_rules.CanRoll)
                return CommandResult.Fail("这个市场不用换月");
            if (Phase != SessionPhase.Trading)
                return CommandResult.Fail("收盘后不能换月");
            Book book = ActiveBook();
            if (book == null)
                return CommandResult.Fail("没有持仓合约");
            const int rollCooldown = 15;
            if (_day - book.LastRollDay < rollCooldown)
                return CommandResult.Fail("距离上次换月不足 " + rollCooldown + " 个交易日，暂不可再次移仓");
            if (Account.Position.Quantity != 0)
            {
                int absQty = Math.Abs(Account.Position.Quantity);
                Money notional = Market.Prices.Last * absQty;
                Money fee = TradeFee(notional, Side.Sell);
                if (TradableSpendable.Units < fee.Units)
                    return CommandResult.Fail("移仓手续费不足（" + fee.ToYuanString() + " 元）");
                Account.Cash -= fee;
            }
            book.LastRollDay = _day;
            book.Month += 1;
            if (book.Month > 12)
                book.Month = 1;
            long tick = book.Rules.TickUnits < 1 ? 1 : book.Rules.TickUnits;
            long before = book.Engine.Prices.Last.Units;
            book.Engine.Prices.ApplyFairDelta(-15);
            long gapTicks = book.Engine.Prices.Fair.Units / tick - before / tick;
            book.Engine.Prices.Nudge((int)(gapTicks / 2));
            return CommandResult.Success("已移仓换月到第 " + book.Month + " 月主力合约");
        }

        public void CollectSectors(List<SectorQuote> into)
        {
            _books.CollectSectors(into);
        }

        public CommandResult SwitchStock(string ticker)
        {
            Note(new SwitchStockCommand(ticker));
            if (ticker == ActiveTicker)
                return CommandResult.Success(Company.Name);
            Book next = _books.Find(ticker);
            if (next == null)
                return CommandResult.Fail("没有这只股票");
            string blocked;
            if (!_banking.CanTrade(_bankCatalog, next.Rules.Id, out blocked))
                return CommandResult.Fail(blocked);
            // 跨所换标的按时段序号接钟：全市场按同步的时段序号齐步推进，序号连续才能保证各所分钟流不错位。
            // 前提是所有交易所的时段总长一致；所以 24 小时制交易所与这套时钟架构不兼容。
            int prevIndex = Phase == SessionPhase.Trading ? _rules.SessionIndex(_minute) : -1;
            SavePosition();
            Adopt(next);
            if (Phase == SessionPhase.Trading && prevIndex >= 0)
                _minute = next.Rules.MinuteAtSessionIndex(prevIndex);
            return CommandResult.Success("已切换到 " + next.Name);
        }

        internal void RunInBookContext(string ticker, Action action)
        {
            if (string.IsNullOrEmpty(ticker) || ticker == ActiveTicker)
            {
                action();
                return;
            }
            Book target = _books.Find(ticker);
            if (target == null)
            {
                action();
                return;
            }
            string prevTicker = ActiveTicker;
            Book prevBook = _books.Find(prevTicker);
            SavePosition();
            Adopt(target);
            try
            {
                action();
            }
            finally
            {
                SavePosition();
                if (prevBook != null)
                    Adopt(prevBook);
            }
        }

        public Money Equity()
        {
            Money equity = Account.Cash + BankTotal - _banking.Debt - _comeback.LoanDebt + PositionValue(Account.Position, Market.Prices.Last);
            // Holdings in stocks other than the one on screen count too.
            var parked = new Position();
            foreach (KeyValuePair<string, PosSnap> pair in _positions)
            {
                if (pair.Key == ActiveTicker || pair.Value.Quantity == 0)
                    continue;
                Book book = _books.Find(pair.Key);
                if (book == null)
                    continue;
                pair.Value.CopyTo(parked);
                equity += PositionValue(parked, book.Engine.Prices.Last);
            }
            return equity;
        }

        static Money PositionValue(Position position, Money last)
        {
            if (position.MarginUnits > 0 && position.Quantity > 0)
                return Money.FromUnits(position.MarginUnits) + position.UnrealizedPnl(last);
            if (position.Quantity != 0)
                return last * position.Quantity;
            return Money.Zero;
        }

        public CommandResult OpenBankCard(string bankId, string kind)
        {
            Note(new OpenBankCardCommand(bankId, kind));
            BankBrand bank = _bankCatalog.Find(bankId);
            Money equity = Equity();
            string deny = _bankCatalog.Deny(bank, kind, equity, _banking);
            if (deny != null)
                return CommandResult.Fail(deny);
            int rank = _bankCatalog.BestRank(bank, kind, equity);
            HeldCard held = _banking.Find(bankId, kind);
            if (held != null && held.Rank >= rank)
                return CommandResult.Fail(bank.Name + "的" + _bankCatalog.KindName(kind) + "已经是" + _bankCatalog.RankLabel(held.Rank));
            if (Account.Spendable.Units < bank.IssueFee.Units)
                return CommandResult.Fail("开户费不够");
            Account.Cash -= bank.IssueFee;
            if (held == null)
            {
                held = new HeldCard { BankId = bankId, Kind = kind, Rank = rank };
                _banking.Cards.Add(held);
            }
            else
            {
                held.Rank = rank;
            }
            _banking.ActiveBankId = bankId;
            _banking.ActiveKind = kind;
            return CommandResult.Success("已开办" + bank.Name + " " + _bankCatalog.KindName(kind) + " " + _bankCatalog.RankLabel(rank));
        }

        public CommandResult UseBankCard(string bankId, string kind)
        {
            Note(new UseBankCardCommand(bankId, kind));
            HeldCard held = _banking.Find(bankId, kind);
            if (held == null)
                return CommandResult.Fail("还没有这张卡");
            _banking.ActiveBankId = bankId;
            _banking.ActiveKind = kind;
            BankBrand bank = _bankCatalog.Find(bankId);
            string name = bank == null ? bankId : bank.Name;
            return CommandResult.Success("改用" + name + " " + _bankCatalog.KindName(kind));
        }

        public CommandResult Emigrate()
        {
            Note(new EmigrateCommand());
            if (!_banking.Resident)
                return CommandResult.Fail("没有身份限制，不用移民");
            if (_banking.Emigrated)
                return CommandResult.Fail("已经移民");
            CardLevel black = _bankCatalog.Level(6);
            if (black != null && Equity().Units < black.Equity.Units)
                return CommandResult.Fail("移民要先到黑卡资产");
            if (Account.Spendable.Units < _bankCatalog.EmigrateFee.Units)
                return CommandResult.Fail("移民费用不够");
            Account.Cash -= _bankCatalog.EmigrateFee;
            _banking.Emigrated = true;
            return CommandResult.Success("已移民，外盘不再加汇差");
        }

        public void ObserveFill(Side side, int quantity, Money price)
        {
            if (_regulation == null || _rules.Id != "dongfang" || quantity <= 0)
                return;
            Book active = ActiveBook();
            bool againstSupport = _books.NationalTeamActive && (active == null || active.IsNationalTeamCore);
            if (side == Side.Sell && againstSupport && price.Units < Market.Prices.PreviousClose.Units)
                _smashToday = true;
        }

        public void AcknowledgeRegulation()
        {
            RegulationNotice = null;
        }

        public void AcknowledgeCareer()
        {
            CareerNotice = null;
        }

        public string ActiveEarnings
        {
            get
            {
                Book book = ActiveBook();
                if (book == null || string.IsNullOrEmpty(book.LastEarningsHeadline))
                    return "尚未公布季报";
                return book.LastEarningsHeadline;
            }
        }

        void PushEarnings(Book active)
        {
            if (!_live || active == null || !EarningsCalendar.IsQuarterEnd(_date))
                return;
            if (string.IsNullOrEmpty(active.LastEarningsHeadline))
                return;
            _inbox.Insert(0, new NewsEvent
            {
                TradingDayIndex = _day,
                MinuteOfDay = _minute,
                Headline = active.LastEarningsHeadline,
                Major = true,
                Ticker = active.Ticker,
                Applied = true
            });
        }

        void TickCareer()
        {
            if (_career == null || _career.GameOver)
                return;

            if (_career.ApplyNetWorth(Equity()))
                CareerNotice = CareerPopup("破产", "bankruptcy") + (_career.Hardcore ? "" : " 到「生涯」页找份工作、借一笔钱，或参加自营考核。");

            if (_regulation != null && _regulation.Imprisoned && !_career.Imprisoned)
            {
                WipeForPrison();
                _career.Imprison(CareerState.MinSentenceDays);
                CareerNotice = CareerPopup("入狱", "imprisonment") + (_career.Hardcore ? "" : " 到「生涯」页可以一口气服完刑期。");
            }
        }

        string CareerPopup(string title, string trigger)
        {
            string credit = "信用 " + _career.Credit;
            string lesson = _career.CurrentLesson == null ? "" : "教训：" + _career.CurrentLesson.Text;
            string story = "";
            if (_stories != null && !_career.Hardcore)
            {
                StorySegment segment = _stories.FindByTrigger(trigger);
                if (segment != null && segment.Lines.Count > 0)
                    story = segment.Title + "。" + segment.Lines[0].Speaker + "：" + segment.Lines[0].Text;
            }
            string body = title + "。" + credit + "。";
            if (lesson.Length > 0)
                body += lesson;
            if (story.Length > 0)
                body += " " + story;
            return body;
        }

        void TickRegulation()
        {
            if (_regulation == null || _regulation.Imprisoned)
                return;

            RegulationStage before = _regulation.Stage;
            int attentionBefore = _regulation.Attention;
            long shortShares = 0;
            long floatShares = 0;
            long shortValue = 0;
            CollectDongfangShort(ActiveTicker, Account.Position.Quantity, ref shortShares, ref floatShares, ref shortValue);
            foreach (KeyValuePair<string, PosSnap> pair in _positions)
            {
                if (pair.Key == ActiveTicker)
                    continue;
                CollectDongfangShort(pair.Key, pair.Value.Quantity, ref shortShares, ref floatShares, ref shortValue);
            }

            bool support = _smashToday || (_books.NationalTeamActive && shortShares > 0);
            _regulation.AdvanceDay(new RegulationDay
            {
                ShortShares = shortShares,
                FloatShares = floatShares < 1 ? 1 : floatShares,
                ShortMarketValue = Money.FromUnits(shortValue),
                NetEquity = Equity(),
                Funds = Account.Cash,
                SupportActive = support,
                Calm = !support && shortShares == 0
            });

            if (_regulation.Imprisoned)
            {
                WipeForPrison();
                RegulationNotice = "关注度到 100，或立案倒计时结束。你入狱了，五个交易所的资产清零。";
                return;
            }

            if (_regulation.Stage != before || _regulation.Attention == _regulation.Rules.MaxAttention)
                RegulationNotice = RegulationPopup(_regulation);
            else if (_regulation.Attention != attentionBefore && _regulation.Attention == 0)
                RegulationNotice = null;
        }

        void CollectDongfangShort(string ticker, int quantity, ref long shortShares, ref long floatShares, ref long shortValue)
        {
            if (quantity >= 0)
                return;
            Book book = _books.Find(ticker);
            if (book == null || book.Rules.Id != "dongfang")
                return;
            int size = -quantity;
            shortShares += size;
            floatShares += book.FloatShares;
            shortValue += book.Engine.Prices.Last.Units * size;
        }

        void WipeForPrison()
        {
            _orders.CancelAll(this);
            WipeVaults();
            Account.Cash = Money.Zero;
            Account.ReservedCash = Money.Zero;
            PosSnap.Clear(Account.Position);
            _positions.Clear();
        }

        static string RegulationPopup(RegulationState state)
        {
            switch (state.Stage)
            {
                case RegulationStage.WindowGuidance:
                    return "关注度 30：窗口指导。继续大额做空会被盯得更紧。";
                case RegulationStage.Inquiry:
                    return "关注度 50：问询函。新开空仓额度减半。";
                case RegulationStage.ShortRestricted:
                    return "关注度 70：限制开新空。出金也会被拖两天。";
                case RegulationStage.Investigation:
                    return "关注度 85：立案。资金冻结一半，倒计时开始。";
                default:
                    return "监管关注度 " + state.Attention + " · " + state.StageLabel;
            }
        }

        void Note(ICommand command)
        {
            if (_replaying || command == null)
                return;
            _commandLog.Add(new RecordedCommand
            {
                Day = _day,
                Minute = _minute,
                Completed = _minuteCompleted,
                Command = command
            });
        }

        public bool AdvanceToClock(int day, int minute)
        {
            int guard = 2000000;
            while (guard-- > 0)
            {
                if (_day == day && _minute == minute)
                    return true;
                if (_day > day)
                    return false;
                if (_day == day && _minute > minute && Phase == SessionPhase.Trading)
                    return false;
                if (Phase == SessionPhase.Review)
                {
                    if (_day == day)
                        return false;
                    if (!RollToNextOpen())
                        return false;
                    continue;
                }
                Tick();
            }
            return false;
        }

        public bool CatchUp(GameClock clock)
        {
            int guard = 2000000;
            while (guard-- > 0)
            {
                if (_day > clock.TradingDayIndex)
                    return true;
                if (_day == clock.TradingDayIndex && _minute >= clock.MinuteOfDay)
                    return true;
                if (Phase == SessionPhase.Review)
                {
                    if (!RollToNextOpen())
                        return false;
                    continue;
                }
                Tick();
            }
            return false;
        }

        public void PlayLog(IReadOnlyList<RecordedCommand> log)
        {
            _replaying = true;
            if (log != null)
            {
                for (int i = 0; i < log.Count; i++)
                {
                    RecordedCommand entry = log[i];
                    if (entry == null || entry.Command == null)
                        continue;
                    if (!AdvanceToClock(entry.Day, entry.Minute))
                        break;
                    if (entry.Completed && Phase == SessionPhase.Trading && !_minuteCompleted)
                        CompleteMinute();
                    entry.Command.Apply(this);
                }
            }
            _replaying = false;
        }

        public Book FindBook(string ticker)
        {
            return _books.Find(ticker);
        }

        Book ActiveBook()
        {
            return _books.Find(ActiveTicker);
        }

        void SavePosition()
        {
            _positions[ActiveTicker] = PosSnap.From(Account.Position);
        }
    }

    sealed class PosSnap
    {
        public int Quantity;
        public int Locked;
        public int Reserved;
        public long Cost;
        public long Margin;

        public static PosSnap From(Position position)
        {
            return new PosSnap
            {
                Quantity = position.Quantity,
                Locked = position.LockedToday,
                Reserved = position.ReservedSell,
                Cost = position.CostUnits,
                Margin = position.MarginUnits
            };
        }

        public void CopyTo(Position position)
        {
            position.Quantity = Quantity;
            position.LockedToday = Locked;
            position.ReservedSell = Reserved;
            position.CostUnits = Cost;
            position.MarginUnits = Margin;
        }

        public static void Clear(Position position)
        {
            position.Quantity = 0;
            position.LockedToday = 0;
            position.ReservedSell = 0;
            position.CostUnits = 0;
            position.MarginUnits = 0;
        }
    }
}
