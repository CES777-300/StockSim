using System.Collections.Generic;
using System.IO;

namespace StockSim.Core
{
    public sealed class SimConfig
    {
        public ExchangeRules Rules;
        public Company Company;
        public Money StartPrice;
        public Money StartingCash;
        public ulong Seed;
        public List<Scenario> Chapters = new List<Scenario>();
        public Scenario Chapter;
        public bool Investigation;
        public bool UpdatedModel = true;
        public int MarketModel;
        public bool CampaignV3 = true;
        public int WarmupDays;
        public TemplateEngine News;
        public Money ResearchFee = Money.FromYuan(5000);
        public int ResearchErrorBps = 800;
        /// <summary>永久成长的技能等级（只给信息和效率）。键见 Skills 类。</summary>
        public readonly System.Collections.Generic.Dictionary<string, int> Skills = new System.Collections.Generic.Dictionary<string, int>();
        public int NewsEveryDays = 6;
        public int SectorNewsPercent = 60;
        public int MacroNewsEveryDays = 8;
        public CivilDate StartDate;
        public int PullNumerator;
        public int PullDenominator;
        public int NoiseTicks;
        public int WickTicks;
        public int DailyDriftBps;
        public int EventImpulseBps;
        public long BaseVolume;
        public long FloatShares;
        public int ImpactNumerator;
        public int SellImpactMultiplier = 1;
        public Money GoalProfit;
        public readonly List<NewsEvent> Events = new List<NewsEvent>();
        public readonly List<StockListing> Listings = new List<StockListing>();
        public readonly Dictionary<string, ExchangeRules> Exchanges = new Dictionary<string, ExchangeRules>();
        public BankCatalog Banks;
        public ComebackRules Comeback;
        public RegulationState Regulation;
        public bool Hardcore;
        public string Difficulty = DifficultyPreset.Standard;
        public StoryCatalog Stories;

        public static SimConfig Load(string directory)
        {
            JsonValue exchange = JsonValue.ReadFile(Path.Combine(directory, "exchanges", "dongfang.json"));
            JsonValue company = JsonValue.ReadFile(Path.Combine(directory, "companies", "linjiang.json"));
            JsonValue market = JsonValue.ReadFile(Path.Combine(directory, "market.json"));
            JsonValue events = JsonValue.ReadFile(Path.Combine(directory, "events", "m1.json"));

            var config = new SimConfig();
            config.MarketModel = market.Has("marketModel") ? market.Require("marketModel").AsInt() : 0;
            config.Rules = ReadRules(exchange);
            config.Company = new Company
            {
                Name = company.Require("name").AsString(),
                Ticker = company.Require("ticker").AsString()
            };
            config.StartPrice = Money.FromUnits(company.Require("startPriceUnits").AsLong());
            config.StartingCash = Money.FromUnits(market.Require("startingCashUnits").AsLong());
            config.Seed = (ulong)market.Require("seed").AsLong();
            config.WarmupDays = market.Require("warmupDays").AsInt();
            if (market.Has("researchFeeUnits"))
                config.ResearchFee = Money.FromUnits(market.Require("researchFeeUnits").AsLong());
            if (market.Has("newsEveryDays"))
                config.NewsEveryDays = market.Require("newsEveryDays").AsInt();
            if (market.Has("sectorNewsPercent"))
                config.SectorNewsPercent = market.Require("sectorNewsPercent").AsInt();
            if (market.Has("macroNewsEveryDays"))
                config.MacroNewsEveryDays = market.Require("macroNewsEveryDays").AsInt();
            config.StartDate = new CivilDate(
                market.Require("startYear").AsInt(),
                market.Require("startMonth").AsInt(),
                market.Require("startDay").AsInt());
            config.PullNumerator = market.Require("pullNumerator").AsInt();
            config.PullDenominator = market.Require("pullDenominator").AsInt();
            config.NoiseTicks = market.Require("noiseTicks").AsInt();
            config.WickTicks = market.Require("wickTicks").AsInt();
            config.DailyDriftBps = market.Has("dailyDriftBps") ? market.Require("dailyDriftBps").AsInt() : 0;
            config.EventImpulseBps = market.Require("eventImpulseBps").AsInt();
            config.BaseVolume = market.Require("baseVolume").AsLong();
            config.FloatShares = company.Has("floatShares") ? company.Require("floatShares").AsLong() : 0;
            config.ImpactNumerator = market.Has("impactNumerator") ? market.Require("impactNumerator").AsInt() : 0;
            config.SellImpactMultiplier = market.Has("sellImpactMultiplier") ? market.Require("sellImpactMultiplier").AsInt() : 1;
            config.GoalProfit = market.Has("goalProfitUnits")
                ? Money.FromUnits(market.Require("goalProfitUnits").AsLong())
                : Money.Zero;
            config.Exchanges[config.Rules.Id] = config.Rules;
            ReadBanks(config, directory);
            ReadComeback(config, directory);
            ReadRegulation(config, directory);
            ReadStories(config, directory);

            string exchangesDir = Path.Combine(directory, "exchanges");
            if (Directory.Exists(exchangesDir))
            {
                string[] files = Directory.GetFiles(exchangesDir, "*.json");
                for (int i = 0; i < files.Length; i++)
                {
                    ExchangeRules extra = ReadRules(JsonValue.ReadFile(files[i]));
                    // The default exchange must share its rules with every listed instrument.
                    if (extra.Id != config.Rules.Id)
                        config.Exchanges[extra.Id] = extra;
                }
            }

            string stocksPath = Path.Combine(directory, "stocks.json");
            if (File.Exists(stocksPath))
            {
                JsonValue stocks = JsonValue.ReadFile(stocksPath);
                for (int i = 0; i < stocks.Array.Count; i++)
                {
                    JsonValue item = stocks.Array[i];
                    config.Listings.Add(new StockListing
                    {
                        Ticker = item.Require("ticker").AsString(),
                        Name = item.Require("name").AsString(),
                        ExchangeId = ExchangeIds.Canonical(item.Require("exchange").AsString()),
                        StartPrice = Money.FromUnits(item.Require("startPriceUnits").AsLong()),
                        FloatShares = item.Require("floatShares").AsLong(),
                        Sector = item.Has("sector") ? item.Require("sector").AsString() : "其他",
                        Board = item.Has("board") ? item.Require("board").AsString() : "main",
                        LimitBps = item.Has("limitBps") ? item.Require("limitBps").AsInt() : -1
                    });
                }
            }

            for (int i = 0; i < events.Array.Count; i++)
            {
                JsonValue item = events.Array[i];
                config.Events.Add(new NewsEvent
                {
                    TradingDayIndex = item.Require("day").AsInt(),
                    MinuteOfDay = item.Require("minute").AsInt(),
                    FairDeltaBps = item.Require("fairDeltaBps").AsInt(),
                    Headline = item.Require("headline").AsString(),
                    Major = item.Require("major").AsBool(),
                    Ticker = item.Has("ticker") ? item.Require("ticker").AsString() : "",
                    Exchange = item.Has("exchange") ? ExchangeIds.Canonical(item.Require("exchange").AsString()) : ""
                });
            }

            config.Chapters = Scenario.Load(directory);
            ReadGeneratedNews(config, directory);
            ReadStorylines(config, directory);
            return config;
        }

        /// <summary>重点公司的标题，界面上显示「主线」。</summary>
        public readonly Dictionary<string, string> StoryTitles = new Dictionary<string, string>();

        /// <summary>
        /// 手写主线：每条主线是一串有前因后果的新闻，日子从开局那天起算。
        /// 不在交易时段里的分钟会顺延到下一个交易分钟。
        /// </summary>
        static void ReadStorylines(SimConfig config, string directory)
        {
            string path = Path.Combine(directory, "stories", "companies.json");
            if (!File.Exists(path))
                return;
            List<JsonValue> lines = JsonValue.ReadFile(path).Require("storylines").Array;
            for (int i = 0; i < lines.Count; i++)
            {
                string ticker = lines[i].Require("ticker").AsString();
                config.StoryTitles[ticker] = lines[i].Require("title").AsString();
                List<JsonValue> beats = lines[i].Require("beats").Array;
                for (int b = 0; b < beats.Count; b++)
                {
                    JsonValue beat = beats[b];
                    config.Events.Add(new NewsEvent
                    {
                        TradingDayIndex = config.WarmupDays + beat.Require("day").AsInt(),
                        MinuteOfDay = TradingMinute(config.Rules, beat.Require("minute").AsInt()),
                        FairDeltaBps = beat.Require("delta").AsInt(),
                        Headline = beat.Require("headline").AsString(),
                        Major = beat.Require("major").AsBool(),
                        Ticker = ticker,
                        Metric = beat.Require("metric").AsString(),
                        MetricSign = beat.Require("metricSign").AsInt(),
                        DurationDays = beat.Require("duration").AsInt(),
                        ArchetypeId = "story:" + ticker
                    });
                }
            }
        }

        public static int TradingMinute(ExchangeRules rules, int minute)
        {
            for (int i = 0; i < rules.Sessions.Length; i++)
            {
                SessionWindow window = rules.Sessions[i];
                if (minute < window.OpenMinute)
                    return window.OpenMinute + 1;
                if (minute < window.CloseMinute)
                    return minute;
            }
            SessionWindow last = rules.Sessions[rules.Sessions.Length - 1];
            return last.CloseMinute - 1;
        }

        static void ReadGeneratedNews(SimConfig config, string directory)
        {
            string archetypes = Path.Combine(directory, "news", "archetypes.json");
            string entities = Path.Combine(directory, "news", "entities.json");
            if (!File.Exists(archetypes) || !File.Exists(entities))
                return;
            config.News = TemplateEngine.Load(archetypes, entities);
        }

        static void ReadStories(SimConfig config, string directory)
        {
            string path = Path.Combine(directory, "stories", "failure.json");
            if (!File.Exists(path))
                return;
            config.Stories = StoryCatalog.Load(File.ReadAllText(path, System.Text.Encoding.UTF8));
        }

        static void ReadRegulation(SimConfig config, string directory)
        {
            string path = Path.Combine(directory, "regulation.json");
            if (!File.Exists(path))
                return;
            config.Regulation = RegulationState.LoadFile(path);
        }

        static void ReadComeback(SimConfig config, string directory)
        {
            string path = Path.Combine(directory, "comeback.json");
            if (!File.Exists(path))
                return;
            config.Comeback = ComebackRules.Read(JsonValue.ReadFile(path));
        }

        static void ReadBanks(SimConfig config, string directory)
        {
            string path = Path.Combine(directory, "banks.json");
            if (!File.Exists(path))
                return;
            config.Banks = BankCatalog.Read(JsonValue.ReadFile(path));
        }

        public static ExchangeRules ReadRules(JsonValue exchange)
        {
            var rules = new ExchangeRules();
            rules.Id = ExchangeIds.Canonical(exchange.Require("id").AsString());
            rules.Name = exchange.Require("name").AsString();
            rules.LotSize = exchange.Require("lotSize").AsInt();
            rules.LimitBps = exchange.Require("limitBps").AsInt();
            rules.TickUnits = exchange.Require("tickUnits").AsLong();
            rules.CommissionNumerator = exchange.Require("commissionNumerator").AsInt();
            rules.CommissionDenominator = exchange.Require("commissionDenominator").AsInt();
            rules.MinCommission = Money.FromUnits(exchange.Require("minCommissionUnits").AsLong());
            rules.StampNumerator = exchange.Require("stampNumerator").AsInt();
            rules.StampDenominator = exchange.Require("stampDenominator").AsInt();
            rules.StampOnSellOnly = exchange.Require("stampOnSellOnly").AsBool();
            rules.SlippageLotsPerExtraTick = exchange.Require("slippageLotsPerExtraTick").AsInt();
            rules.TPlusDays = exchange.Has("tPlusDays") ? exchange.Require("tPlusDays").AsInt() : 1;
            rules.AllowShort = exchange.Has("allowShort") && exchange.Require("allowShort").AsBool();
            rules.Leverage = exchange.Has("leverage") ? exchange.Require("leverage").AsInt() : 1;
            if (rules.Leverage < 1)
                rules.Leverage = 1;
            rules.MaxLeverage = exchange.Has("maxLeverage") ? exchange.Require("maxLeverage").AsInt() : 0;
            if (rules.MaxLeverage > 0 && rules.MaxLeverage < rules.Leverage)
                rules.MaxLeverage = rules.Leverage;
            rules.CanRoll = exchange.Has("canRoll") && exchange.Require("canRoll").AsBool();
            rules.CircuitBreakerBps = exchange.Has("circuitBreakerBps") ? exchange.Require("circuitBreakerBps").AsInt() : 0;
            JsonValue sessions = exchange.Require("sessions");
            rules.Sessions = new SessionWindow[sessions.Array.Count];
            for (int i = 0; i < sessions.Array.Count; i++)
            {
                JsonValue window = sessions.Array[i];
                rules.Sessions[i] = new SessionWindow
                {
                    OpenMinute = window.Require("open").AsInt(),
                    CloseMinute = window.Require("close").AsInt()
                };
            }
            return rules;
        }
    }
}
