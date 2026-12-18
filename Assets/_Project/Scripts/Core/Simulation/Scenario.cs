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
        public ChapterCase Inquiry;
        public bool Theme => Id.StartsWith("theme", StringComparison.Ordinal);
        public int Days => Theme ? 6 : 12;
        public string Requirements(bool campaignV3) => new ChapterRules(this, campaignV3, ChapterRules.InitialCash).Describe();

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
                    Inquiry = row.Has("inquiry") ? ChapterCase.Read(row.Require("inquiry")) : null,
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
            // 保留动态新闻引擎，让章节每天都有真实的板块/个股消息流，告别 12 天只有几句话的空转！
            config.NewsEveryDays = Theme ? 3 : 4;
            config.SectorNewsPercent = 65;
            config.MacroNewsEveryDays = 5;
            config.Regulation = null;
            config.Rules.Name = Theme ? Title + "专题" : Title;
            config.Rules.LotSize = 1;
            config.Rules.TPlusDays = 0;
            config.Rules.AllowShort = true;
            config.Rules.LimitBps = 2500;
            config.Rules.Leverage = 1;
            config.Company.Name = Names[0];
            config.Company.Ticker = "SC01";
            config.StartingCash = ChapterRules.InitialCash;
            config.DailyDriftBps = Theme ? 165 : 265;

            // 为五大年代剧本定制截然不同的市场结构与危机机制
            long[] customPrices = null;
            switch (Id)
            {
                case "1929":
                    // 黑色十月：流动性枯竭（卖盘冲击放大 4 倍，无涨跌停护栏）
                    config.Rules.LimitBps = 0;
                    config.SellImpactMultiplier = 4;
                    config.DailyDriftBps = 340;
                    customPrices = new long[] { 84, 52, 19 };
                    break;
                case "2000":
                    // 泡沫尽头：无涨跌停、剧烈脉冲、高换手科技泡沫
                    config.Rules.LimitBps = 0;
                    config.EventImpulseBps = 7500;
                    config.DailyDriftBps = 380;
                    customPrices = new long[] { 142, 96, 38 };
                    break;
                case "2009":
                    // 冰河解冻：2 倍融资融券、剧烈 V 型反转
                    config.Rules.LimitBps = 1500;
                    config.Rules.Leverage = 2;
                    config.DailyDriftBps = 300;
                    customPrices = new long[] { 16, 28, 12 };
                    break;
                case "2017":
                    // 比特币狂潮：5 倍合约杠杆 + 极高日内波动
                    config.Rules.LimitBps = 0;
                    config.Rules.Leverage = 5;
                    config.DailyDriftBps = 440;
                    customPrices = new long[] { 1300, 74, 41 };
                    break;
                case "2100":
                    // 火星交易所：2 倍杠杆 + 宽幅实验涨跌停
                    config.Rules.LimitBps = 2500;
                    config.Rules.Leverage = 2;
                    config.DailyDriftBps = 320;
                    customPrices = new long[] { 68, 115, 44 };
                    break;
            }

            // 旧存档保留原算法，新专题初价跨运行时也能从命令日志复现。
            int offset = config.CampaignV3 ? (int)(MarketBooks.MixSeed(0, Id) & 31) : Id.GetHashCode() & 31;
            for (int i = 0; i < 3; i++)
            {
                string code = "SC0" + (i + 1);
                long price = customPrices != null ? customPrices[i] : 24 + (offset + i * 29) % 90;
                config.Listings.Add(new StockListing
                {
                    Ticker = code, Name = Names[i], ExchangeId = config.Rules.Id, Sector = Sectors[i],
                    StartPrice = Money.FromYuan(price),
                    FloatShares = 100000000, Board = Id == "2017" && i == 0 ? "coin" : "main"
                });
                config.StoryTitles[code] = Title;
                if (config.CampaignV3 && Inquiry != null)
                {
                    ChapterCase.Schedule(config, this, i);
                    continue;
                }
                int legacyDelta = (Inquiry?.LegacyDeltas ?? Changes)[i];
                config.Events.Add(new NewsEvent {
                    TradingDayIndex = config.WarmupDays + i * (Days/3), MinuteOfDay = 582 + i * 45,
                    FairDeltaBps = legacyDelta, Headline = Events[i], Major = true, Ticker = code,
                    Metric = "市场情绪", DurationDays = 3, ArchetypeId = "story:" + Id + "-" + i
                });
                int followDay = Math.Min(Days - 1, i * (Days / 3) + (Theme ? 1 : 2));
                int followDelta = legacyDelta > 0 ? -(legacyDelta / 3) : (legacyDelta / 2);
                string followText = Id == "1929"
                    ? Names[i] + "票据贴现利率飙升，银行收紧抵押品折扣率，卖盘流动性骤降。"
                    : Id == "2000"
                        ? Names[i] + "做空研究报告质疑用户留存率，高估值筹码出现剧烈分歧。"
                        : Id == "2017"
                            ? Names[i] + "场内合约多空比极端失衡，短线插针引发连环爆仓。"
                            : legacyDelta > 0
                                ? Names[i] + "获利盘与追涨资金激烈换手，盘中振幅显著扩大。"
                                : Names[i] + "信用与订单压力继续向产业链下游扩散，市场重新定价风险。";
                config.Events.Add(new NewsEvent {
                    TradingDayIndex = config.WarmupDays + followDay, MinuteOfDay = 795 + i * 25,
                    FairDeltaBps = followDelta, Headline = followText, Major = false, Ticker = code,
                    Metric = "市场情绪", DurationDays = 2, ArchetypeId = "chapter:" + Id + "-" + i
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

    /// <summary>给已发布的主线消息写下当日批注：1 看多 / 0 观望 / -1 看空。
    /// 认真读过、判断证据不足而按兵不动，也是响应，不该被考勤机抹掉。</summary>
    public sealed class StoryStanceCommand : ICommand
    {
        public readonly string ArchetypeId;
        public readonly int Stance;
        public StoryStanceCommand(string archetypeId, int stance) { ArchetypeId = archetypeId; Stance = stance; }
        public CommandResult Apply(GameSimulation simulation) => simulation.MarkStoryStance(ArchetypeId, Stance);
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
        public bool Finished => Chapter != null && Phase == SessionPhase.Review && (FinishedEarly || RunDay >= Chapter.Days);
        public Money ChapterEquity => Equity() - (_comeback.Challenge?.Firm.Stake ?? Money.Zero) - _comeback.Earned;
        public long ChapterTurnoverUnits
        {
            get
            {
                long sum = 0;
                for (int i = 0; i < Trades.Count; i++)
                    sum += Trades[i].Price.Units * Trades[i].Quantity;
                return sum;
            }
        }
        public string CaseCompany { get; private set; }
        public string CaseTitle { get; private set; }
        public string CaseQuestion { get; private set; }
        int _firstDay;
        bool _trueBid;

        // 危机章节（1929 / 2000 / 2009 / 2017）开局自带初始危机持仓，杜绝“买1股立刻卖掉空仓挂机12天”的逃课打法。
        internal void SeedChapterExposure()
        {
            if (Chapter == null || Chapter.Theme || _books.Count < 3)
                return;
            // 将 40% 的启动资金按开盘价分配到前两只核心危机标的中（总净值仍严格等于 10 万）。
            for (int i = 0; i < 2; i++)
            {
                Book book = _books[i];
                long price = book.Engine.Prices.Last.Units;
                if (price <= 0)
                    continue;
                int lot = Math.Max(1, book.Rules.LotSize);
                long budget = StartingCash.Units * 20L / 100L;
                int qty = (int)(budget / price) / lot * lot;
                if (qty <= 0)
                    continue;
                long cost = price * qty;
                if (Account.Cash.Units < cost)
                    continue;
                Account.Cash -= Money.FromUnits(cost);
                if (book.Ticker == ActiveTicker)
                {
                    Account.Position.Quantity += qty;
                    Account.Position.CostUnits += cost;
                }
                else
                {
                    _positions[book.Ticker] = new PosSnap
                    {
                        Quantity = qty,
                        Cost = cost
                    };
                }
            }
        }

        void SetupStory(SimConfig config)
        {
            Chapter = config.Chapter;
            _firstDay = config.WarmupDays;
            Investigation = config.Investigation || (config.CampaignV3 && Chapter != null);
            if (!Investigation || _books.Count < 2) return;
            if (config.CampaignV3 && Chapter?.Inquiry != null)
            {
                SetupChapterCase();
                return;
            }
            Book subject = _books[1];
            CaseCompany = subject.Name;
            ulong h = MarketBooks.MixSeed(Seed, subject.Ticker);
            _trueBid = (h & 1) == 0;
            int variant = Chapter != null ? 0 : (int)((h >> 2) % 4);
            void Release(int day, int minute, int delta, string text)
            {
                _news.Events.Events.Add(new NewsEvent {
                    TradingDayIndex = _firstDay + day, MinuteOfDay = minute, FairDeltaBps = delta,
                    Ticker = subject.Ticker, Headline = text, Major = day == 4, Metric = "市场情绪",
                    ArchetypeId = "case:" + day
                });
            }
            switch (variant)
            {
                case 1:
                    CaseTitle = "大单真伪疑云";
                    CaseQuestion = CaseCompany + "的海外十亿长单是否真实存在？";
                    Release(0, 605, 310, "市声传闻：海外采购商向" + CaseCompany + "签下三年期十亿级框架供货协议。");
                    Release(1, 635, -110, CaseCompany + "澄清：正与多家海外客户接洽，具体金额尚未达披露标准，将在第五日说明。");
                    Release(2, 795, _trueBid ? 165 : -150, _trueBid
                        ? "侧翼信号：港口仓单显示" + CaseCompany + "近三日锁定两批高优先级专线舱位，券商席位盘中出现持续买盘（建议结合「调研」暗访核实）。"
                        : "侧翼信号：海运代理称传闻买方近月并未在港口备案货柜，且盘面冲高后大单反复撤单出货（建议结合「调研」暗访核实）。");
                    Release(4, 630, _trueBid ? 880 : -790, _trueBid
                        ? "正式公告：" + CaseCompany + "与海外客户签署正式供货合同，首期预付款已到账。"
                        : "监管问询回复：" + CaseCompany + "确认网传十亿长单系不实信息，双方仅处样品测试阶段。");
                    break;
                case 2:
                    CaseTitle = "核心技术突破核查";
                    CaseQuestion = CaseCompany + "的新一代产品是否通过关键验收？";
                    Release(0, 605, 290, "市声传闻：" + CaseCompany + "新一代核心产品良率突破行业瓶颈，已进入头部客户终审。");
                    Release(1, 635, -100, CaseCompany + "公告：技术测试仍在进行，最终第三方验收报告预计第五日揭晓。");
                    Release(2, 795, _trueBid ? 170 : -160, _trueBid
                        ? "侧翼信号：上游设备商反馈" + CaseCompany + "临时追加了加急备件单，但公司对外仍保持缄默（建议结合「调研」与量价核查）。"
                        : "侧翼信号：业内传言关键检测排期被延后，且多家卖方机构午后悄然下调预期（建议结合「调研」与量价核查）。");
                    Release(4, 630, _trueBid ? 860 : -810, _trueBid
                        ? "联合公告：" + CaseCompany + "新一代产品通过权威验收，四季度启动批量交付。"
                        : "公告说明：" + CaseCompany + "核心项目良率未达量产标准，商业化进度推迟至少两季。");
                    break;
                case 3:
                    CaseTitle = "账目与现金流核查";
                    CaseQuestion = config.CampaignV3
                        ? CaseCompany + "的主要回款是否真实有效？"
                        : CaseCompany + "是否面临应收账款真实性爆雷？";
                    Release(0, 605, -270, "市声传闻：匿名做空报告质疑" + CaseCompany + "近两季大额应收账款来自关联方空转。");
                    Release(1, 635, 105, CaseCompany + "回应：已聘请独立审计团队逐笔复核回款凭证，第五日公布核查结论。");
                    Release(2, 795, _trueBid ? 160 : -175, _trueBid
                        ? "侧翼信号：主要银行渠道未出现抽贷动作，大宗席位反而趁低吸纳筹码（建议结合「调研」核查现金流）。"
                        : "侧翼信号：渠道反馈两家大客户近期变更了注册联络人，盘中卖压屡次打穿买盘（建议结合「调研」核查现金流）。");
                    Release(4, 630, _trueBid ? 790 : -920, _trueBid
                        ? "核查公告：独立审计确认" + CaseCompany + "主要回款真实有效，做空报告核心指控不成立。"
                        : "风险提示：" + CaseCompany + "计提大额坏账减值并启动内部自查，股价承压。");
                    break;
                default:
                    CaseTitle = "收购疑云";
                    CaseQuestion = "远帆集团会签署" + CaseCompany + "的股权收购协议吗？";
                    Release(0, 605, 280, "市声传闻：一份没有签章的会议记录称，远帆集团打算收购" + CaseCompany + "的控股权。");
                    Release(1, 635, -95, CaseCompany + "公告：近期接待了远帆集团，尚未签署股权转让协议。董事会将在三个交易日后公布会谈结果。");
                    Release(2, 795, _trueBid ? 155 : -145, _trueBid
                        ? "侧翼信号：登记处外围出现集中申报异动，且尾盘有资金悄悄承接" + CaseCompany + "筹码，双方仍拒绝回应（建议结合「调研」暗访核实）。"
                        : "侧翼信号：律所渠道称双方会谈仅停留在设备采购条款，盘中逢高抛压明显，双方均未置评（建议结合「调研」暗访核实）。");
                    Release(4, 630, _trueBid ? 820 : -740, _trueBid
                        ? "联合公告：远帆集团已与" + CaseCompany + "控股股东签署股权收购协议。双方将分期交割。"
                        : "联合声明：远帆集团与" + CaseCompany + "只谈了设备采购，截图里的股权收购条款系拼接。");
                    break;
            }
        }

        public CommandResult FileVerdict(bool confirmed)
        {
            if (Finished || CaseWaived || Clues.Count < 1 || Clues.Count >= 4 || Verdict.HasValue)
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

        // 主线消息（story: 前缀的章节剧情事件）的响应记录：发布当日批注落在哪个交易日。
        readonly Dictionary<string, int> _storyStanceDays = new Dictionary<string, int>();
        readonly Dictionary<string, int> _storyStances = new Dictionary<string, int>();

        /// <summary>玩家对某条主线消息的批注：1 看多 / 0 观望 / -1 看空；未批注返回 null。</summary>
        public int? StoryStance(string archetypeId) =>
            _storyStances.TryGetValue(archetypeId ?? "", out int stance) ? stance : (int?)null;

        internal CommandResult MarkStoryStance(string archetypeId, int stance)
        {
            if (string.IsNullOrEmpty(archetypeId) || !archetypeId.StartsWith("story:", StringComparison.Ordinal) ||
                stance < -1 || stance > 1)
                return CommandResult.Fail("这条消息不支持批注");
            bool published = false;
            var tape = NewsTape;
            for (int i = 0; i < tape.Count; i++)
                if (tape[i].ArchetypeId == archetypeId) { published = true; break; }
            if (!published)
                return CommandResult.Fail("消息尚未发布，无法批注");
            Note(new StoryStanceCommand(archetypeId, stance));
            _storyStances[archetypeId] = stance;
            _storyStanceDays[archetypeId] = _day;
            return CommandResult.Success("已批注：" + (stance > 0 ? "看多" : stance < 0 ? "看空" : "观望"));
        }

        // 事件响应不再是一台考勤机。三种认真，任一即算响应：
        // ① 消息发布后才下单并在当日成交（提前挂好、碰巧成交的限价单不算）；
        // ② 当日对消息标的做付费调研；
        // ③ 当日在消息下留下批注——读过、判断过、决定按兵不动，同样有游戏价值。
        // 成交与调研记录可从命令日志重放，批注本身也是命令，无需额外存档。
        // 已发布的消息从磁带取：日程表里的条目过了持续期会被清掉，磁带会留到章节结束。
        int RespondedStoryEvents(List<string> pending)
        {
            int answered = 0;
            string prefix = "story:" + Chapter.Id;
            var tape = NewsTape;
            for (int i = 0; i < tape.Count; i++)
            {
                NewsEvent story = tape[i];
                if (story.ArchetypeId == null || !story.ArchetypeId.StartsWith(prefix, StringComparison.Ordinal))
                    continue;
                bool hit = _storyStanceDays.TryGetValue(story.ArchetypeId, out int stanceDay) &&
                           stanceDay == story.TradingDayIndex;
                Book issuer = FindBook(story.Ticker);
                if (!hit)
                    hit = issuer != null && issuer.ResearchDay == story.TradingDayIndex;
                for (int t = 0; !hit && t < Trades.Count; t++)
                {
                    Fill fill = Trades[t];
                    hit = fill.Ticker == story.Ticker && fill.TradingDayIndex == story.TradingDayIndex &&
                          fill.MinuteOfDay >= story.MinuteOfDay &&
                          (fill.PlacedDay > story.TradingDayIndex ||
                           fill.PlacedDay == story.TradingDayIndex && fill.PlacedMinute >= story.MinuteOfDay);
                }
                if (hit) answered++;
                else if (pending != null)
                {
                    string name = issuer?.Name ?? story.Ticker;
                    int day = story.TradingDayIndex - _firstDay + 1;
                    pending.Add(story.TradingDayIndex < _day
                        ? name + " 的消息（第 " + day + " 日）当日未响应，已错过"
                        : name + " 的消息今天已发布：收盘前在发布后交易它、付费调研，或写下你的批注");
                }
            }
            if (pending != null)
            {
                // 还没发布的主线从日程表预告，让玩家提前知道哪天要盯盘。
                var scheduled = _news.Events.Events;
                for (int i = 0; i < scheduled.Count; i++)
                {
                    NewsEvent story = scheduled[i];
                    if (story.ArchetypeId == null || !story.ArchetypeId.StartsWith(prefix, StringComparison.Ordinal) ||
                        story.TradingDayIndex <= _day)
                        continue;
                    string name = FindBook(story.Ticker)?.Name ?? story.Ticker;
                    pending.Add(name + " 第 " + (story.TradingDayIndex - _firstDay + 1) + " 日有主线消息，记得当日响应（交易/调研/批注）");
                }
            }
            return answered;
        }
    }
}
