using System;
using System.Collections.Generic;
using System.IO;

namespace StockSim.Core
{
    public sealed class Scenario
    {
        public string Id, Title, Intro, Win, Loss;
        public CivilDate Start;
        public int Target;
        public string[] Names, Sectors, Events;
        public int[] Changes;
        public bool Theme => Id.StartsWith("theme", StringComparison.Ordinal);
        public int Days => Theme ? 6 : 12;

        public static List<Scenario> Load(string directory)
        {
            var list = new List<Scenario>();
            string path = Path.Combine(directory, "scenarios.json");
            if (!File.Exists(path)) return list;
            foreach (var row in JsonValue.ReadFile(path).Array)
            {
                string Text(string key) => row.Require(key).AsString();
                int Number(string key) => row.Require(key).AsInt();
                string[] Strings(string key) => row.Require(key).Array.ConvertAll(v => v.AsString()).ToArray();
                var item = new Scenario
                {
                    Id = Text("id"), Title = Text("title"), Intro = Text("intro"), Win = Text("win"), Loss = Text("loss"),
                    Start = new CivilDate(Number("year"), Number("month"), Number("day")), Target = Number("target"),
                    Names = Strings("names"), Sectors = Strings("sectors"), Events = Strings("events"),
                    Changes = row.Require("deltas").Array.ConvertAll(v => v.AsInt()).ToArray()
                };
                if (item.Names.Length != 3 || item.Sectors.Length != 3 || item.Events.Length != 3 || item.Changes.Length != 3)
                    throw new InvalidDataException(item.Title + " 缺少剧情数据");
                list.Add(item);
            }
            return list;
        }

        public void Apply(SimConfig config)
        {
            config.Chapter = this;
            config.WarmupDays = 20;
            config.StartDate = Start.AddDays(-28);
            config.Listings.Clear();
            config.Events.Clear();
            config.StoryTitles.Clear();
            config.News = null;
            config.Regulation = null;
            config.Rules.Name = Theme ? Title + "专题" : Title;
            config.Rules.LotSize = 1;
            config.Rules.TPlusDays = 0;
            config.Rules.LimitBps = 2500;
            config.Company.Name = Names[0];
            config.Company.Ticker = "SC01";
            config.StartingCash = Money.FromYuan(100000);
            config.DailyDriftBps = Theme ? 125 : 235;
            for (int i = 0; i < 3; i++)
            {
                string code = "SC0" + (i+1);
                config.Listings.Add(new StockListing
                {
                    Ticker = code, Name = Names[i], ExchangeId = config.Rules.Id, Sector = Sectors[i],
                    StartPrice = Money.FromYuan(i == 0 && Id == "2017" ? 1300 : 26 + 18*i),
                    FloatShares = 100000000, Board = Id == "2017" && i == 0 ? "coin" : "main"
                });
                config.StoryTitles[code] = Title;
                config.Events.Add(new NewsEvent {
                    TradingDayIndex = config.WarmupDays + i * (Days/3), MinuteOfDay = 582 + i * 45,
                    FairDeltaBps = Changes[i], Headline = Events[i], Major = true, Ticker = code,
                    Metric = "市场情绪", DurationDays = 3, ArchetypeId = "story:" + Id + "-" + i
                });
            }
        }
    }

    public sealed class VerdictCommand : ICommand
    {
        public readonly bool Confirmed;
        public VerdictCommand(bool confirmed) { Confirmed = confirmed; }
        public CommandResult Apply(GameSimulation simulation) => simulation.FileVerdict(Confirmed);
    }

    public sealed partial class GameSimulation
    {
        public Scenario Chapter { get; private set; }
        public int RunDay => _day - _firstDay + 1;
        public bool Investigation { get; private set; }
        public bool? Verdict { get; private set; }
        public string VerdictAt { get; private set; }
        public readonly List<NewsEvent> Clues = new List<NewsEvent>();
        public readonly List<Fill> Trades = new List<Fill>();
        public readonly List<Money> ClosingEquity = new List<Money>();
        public bool Solved => Clues.Count >= 4 && Verdict.HasValue && Verdict.Value == _trueBid;
        public bool Finished => Chapter != null && Phase == SessionPhase.Review && RunDay >= Chapter.Days;
        public Money ChapterEquity => Equity() - (_comeback.Challenge?.Firm.Stake ?? Money.Zero) - _comeback.Earned;
        public bool ReachedTarget => Chapter != null && Trades.Count > 0 && (Chapter.Id != "2017" || Verdict.HasValue)
            && ChapterEquity.Units * 100 >= StartingCash.Units * Chapter.Target;
        public string CaseCompany { get; private set; }
        int _firstDay;
        bool _trueBid;

        void SetupStory(SimConfig config)
        {
            Chapter = config.Chapter;
            _firstDay = config.WarmupDays;
            Investigation = config.Investigation;
            if (!Investigation || _books.Count < 2) return;
            Book subject = _books[1];
            CaseCompany = subject.Name;
            _trueBid = (MarketBooks.MixSeed(Seed, subject.Ticker) & 1) == 0;
            void Release(int day, int minute, int delta, string text)
            {
                _news.Events.Events.Add(new NewsEvent {
                    TradingDayIndex = _firstDay + day, MinuteOfDay = minute, FairDeltaBps = delta,
                    Ticker = subject.Ticker, Headline = text, Major = day == 4, Metric = "市场情绪",
                    ArchetypeId = "case:" + day
                });
            }
            Release(0, 605, 280, "市声传闻：一份没有签章的会议记录称，远帆集团打算收购" + CaseCompany + "的控股权。");
            Release(1, 635, -95, CaseCompany + "公告：近期接待了远帆集团，尚未签署股权转让协议。董事会将在三个交易日后公布会谈结果。");
            Release(2, 795, _trueBid ? 155 : -145, _trueBid
                ? "独立核验：登记处收到远帆提交的集中申报，标的代码和" + CaseCompany + "一致，附有董事会授权书。"
                : "独立核验：会议记录的附件写着设备采购，页脚编号属于另一家公司。登记处未收到股权变更申请。");
            Release(4, 630, _trueBid ? 820 : -740, _trueBid
                ? "联合公告：远帆集团已与" + CaseCompany + "控股股东签署股权收购协议。双方将分期交割。"
                : "联合声明：远帆集团与" + CaseCompany + "只谈了设备采购，截图里的股权收购条款系拼接。");
        }

        public CommandResult FileVerdict(bool confirmed)
        {
            if (Clues.Count < 1 || Clues.Count >= 4 || Verdict.HasValue)
                return CommandResult.Fail("不在可提交判断的时间内");
            Note(new VerdictCommand(confirmed));
            Verdict = confirmed;
            VerdictAt = _date + "  " + Clock.TimeText;
            return CommandResult.Success("判断已记录，等待第五日公告");
        }

        internal void LogTrade(Fill fill)
        {
            if (!_live) return;
            fill.DateText = _date.ToString();
            var book = FindBook(fill.Ticker);
            for (int i = NewsTape.Count - 1; i >= 0; i--)
            {
                var news = NewsTape[i];
                if (news.TradingDayIndex != _day) break;
                if (!NewsDispatcher.Targets(news, book)) continue;
                fill.Context = news.Headline;
                break;
            }
            Trades.Add(fill);
        }
    }
}
