using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace StockSim.Core
{
    /// <summary>
    /// 沙盒模式：开局前自己定身份、本金、种子、波动、新闻多少、监管松紧、杠杆和破产规则。
    /// 在难度之后叠加。沙盒局不计成长经验和成就。
    /// </summary>
    public sealed class SandboxSettings
    {
        public const string RegulationOff = "off";
        public const string RegulationLoose = "loose";
        public const string RegulationStandard = "standard";
        public const string RegulationStrict = "strict";

        public bool Resident;
        public Money StartingCash = Money.FromYuan(100000);
        public ulong Seed;
        /// <summary>价格波动，100 为正常。</summary>
        public int VolatilityPercent = 100;
        /// <summary>新闻多少，100 为正常，200 为两倍。</summary>
        public int NewsPercent = 100;
        public string Regulation = RegulationStandard;
        /// <summary>加密和大宗的杠杆倍数；0 表示按交易所默认。</summary>
        public int Leverage;
        /// <summary>开局前预热多少个交易日的历史行情。</summary>
        public int WarmupDays = 90;

        // Stable IDs let older saves omit new options without changing their simulation.
        public sealed class Option
        {
            public readonly string Id, Name;
            public readonly string[] Choices;
            public readonly Action<SimConfig, int> Configure;
            public Option(string id, string name, string labels, Action<SimConfig, int> configure)
            {
                Id = id;
                Name = name;
                Choices = labels.Split('|');
                Configure = configure;
            }
        }

        public readonly Dictionary<string, int> Overrides = new Dictionary<string, int>();
        static int Scale(int value, int choice) => choice == 1 ? Math.Max(1, value / 2) : value * 2;
        static void Exchanges(SimConfig config, Action<ExchangeRules> apply)
        {
            foreach (ExchangeRules exchange in config.Exchanges.Values)
                apply(exchange);
        }

        public static readonly Option[] Options =
        {
            new Option("drift", "隔夜波动", "默认|小|大", (c,v) => c.DailyDriftBps = Scale(c.DailyDriftBps,v)),
            new Option("noise", "分钟噪声", "默认|关闭|强", (c,v) => c.NoiseTicks = v == 1 ? 0 : c.NoiseTicks * 2),
            new Option("wick", "影线幅度", "默认|关闭|加倍", (c,v) => c.WickTicks = v == 1 ? 0 : c.WickTicks * 2),
            new Option("pull", "价格回归速度", "默认|慢|快", (c,v) => c.PullNumerator = Scale(c.PullNumerator,v)),
            new Option("volume", "基础成交量", "默认|减半|双倍", (c,v) => c.BaseVolume = v == 1 ? c.BaseVolume/2 : c.BaseVolume*2),
            new Option("impact", "大单价格冲击", "默认|关闭|加倍", (c,v) => c.ImpactNumerator = v == 1 ? 0 : c.ImpactNumerator * 2),
            new Option("impulse", "消息即时反应", "默认|缓慢|迅速", (c,v) => c.EventImpulseBps = v == 1 ? 1500 : 9000),
            new Option("company", "公司消息间隔", "默认|约 2 天|约 12 天", (c,v) => c.NewsEveryDays = v == 1 ? 2 : 12),
            new Option("sector", "板块新闻概率", "默认|20%|每天", (c,v) => c.SectorNewsPercent = v == 1 ? 20 : 100),
            new Option("macro", "宏观消息间隔", "默认|约 3 天|约 20 天", (c,v) => c.MacroNewsEveryDays = v == 1 ? 3 : 20),
            new Option("research", "调研费用", "默认|免费|双倍", (c,v) => c.ResearchFee = v == 1 ? Money.Zero : Money.FromUnits(c.ResearchFee.Units * 2)),
            new Option("error", "调研基础误差", "默认|2%|15%", (c,v) => c.ResearchErrorBps = v == 1 ? 200 : 1500),
            new Option("commission", "佣金比例", "默认|减半|双倍", (c,v) => Exchanges(c, r => r.CommissionNumerator = Scale(r.CommissionNumerator,v))),
            new Option("minimum", "最低佣金", "默认|免最低|10 元", (c,v) => Exchanges(c, r => r.MinCommission = Money.FromYuan(v == 1 ? 0 : 10))),
            new Option("stamp", "印花税", "默认|免税|双倍", (c,v) => Exchanges(c, r => r.StampNumerator = v == 1 ? 0 : r.StampNumerator * 2)),
            new Option("depth", "市场深度", "默认|浅|深", (c,v) => Exchanges(c, r => r.SlippageLotsPerExtraTick = Scale(r.SlippageLotsPerExtraTick,v))),
            new Option("settlement", "股票交收", "默认|当天|次日", (c,v) => Exchanges(c, r => { if (r.Leverage == 1) r.TPlusDays = v - 1; })),
            new Option("short", "卖空权限", "默认|禁用|仅大宗", (c,v) => Exchanges(c, r => r.AllowShort = v == 2 && r.Id == "dazong")),
            new Option("wages", "岗位底薪", "默认|减半|双倍", (c,v) =>
            {
                if (c.Comeback != null)
                    foreach (JobOffer job in c.Comeback.Jobs)
                        job.Wage = Money.FromUnits(v == 1 ? job.Wage.Units / 2 : job.Wage.Units * 2);
            }),
            new Option("deadline", "考核期限", "默认|减半|双倍", (c,v) =>
            {
                if (c.Comeback != null)
                    foreach (PropFirm firm in c.Comeback.Firms)
                        firm.Days = Scale(firm.Days,v);
            }),
            new Option("contest", "赛程长度", "默认|5 天|20 天", (c,v) => { if (c.Comeback != null) c.Comeback.Contest.Days = v == 1 ? 5 : 20; }),
            new Option("field", "参赛人数", "默认|20 人|100 人", (c,v) => { if (c.Comeback != null) c.Comeback.Contest.Field = v == 1 ? 20 : 100; }),
            new Option("term", "模拟借款期限", "默认|15 天|60 天", (c,v) => { if (c.Comeback != null) c.Comeback.Loan.Days = v == 1 ? 15 : 60; }),
            new Option("calm", "关注度回落", "默认|慢|快", (c,v) =>
            {
                if (c.Regulation != null)
                    c.Regulation.Rules.CalmDecay = Scale(c.Regulation.Rules.CalmDecay,v);
            })
        };

        public void Apply(SimConfig config)
        {
            if (config == null)
                return;
            config.StartingCash = StartingCash;
            if (Seed != 0)
                config.Seed = Seed;
            int warmup = Math.Max(5, Math.Min(250, WarmupDays));
            int shift = warmup - config.WarmupDays;
            config.WarmupDays = warmup;
            // 手写主线按开局那天起算，预热天数变了要跟着挪。
            for (int i = 0; i < config.Events.Count; i++)
            {
                NewsEvent item = config.Events[i];
                if (item.ArchetypeId != null && item.ArchetypeId.StartsWith("story:", StringComparison.Ordinal))
                    item.TradingDayIndex += shift;
            }

            int vol = Math.Max(10, Math.Min(500, VolatilityPercent));
            config.NoiseTicks = Math.Max(1, config.NoiseTicks * vol / 100);
            config.DailyDriftBps = config.DailyDriftBps * vol / 100;
            config.WickTicks = Math.Max(1, config.WickTicks * vol / 100);

            int news = Math.Max(10, Math.Min(500, NewsPercent));
            config.NewsEveryDays = Math.Max(1, config.NewsEveryDays * 100 / news);
            config.MacroNewsEveryDays = Math.Max(1, config.MacroNewsEveryDays * 100 / news);
            config.SectorNewsPercent = Math.Min(100, config.SectorNewsPercent * news / 100);

            switch (Regulation)
            {
                case RegulationOff:
                    config.Regulation = null;
                    break;
                case RegulationLoose:
                    DifficultyPreset.ScaleRegulation(config, 3, 1);
                    break;
                case RegulationStrict:
                    DifficultyPreset.ScaleRegulation(config, 1, 3);
                    break;
            }

            foreach (Option option in Options)
                if (Overrides.TryGetValue(option.Id, out int choice) && choice > 0 && choice < option.Choices.Length)
                    option.Configure(config, choice);

            if (Leverage > 0)
            {
                foreach (KeyValuePair<string, ExchangeRules> pair in config.Exchanges)
                {
                    if (pair.Value.Leverage > 1)
                        pair.Value.Leverage = Math.Max(2, Math.Min(100, Leverage));
                }
            }
        }

        public string ToJson()
        {
            var json = new StringBuilder();
            json.Append("{\"resident\":").Append(Resident ? "true" : "false");
            json.Append(",\"cash\":").Append(StartingCash.Units.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"seed\":");
            CommandCodec.Str(json, Seed.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"vol\":").Append(VolatilityPercent.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"news\":").Append(NewsPercent.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"regulation\":");
            CommandCodec.Str(json, Regulation);
            json.Append(",\"leverage\":").Append(Leverage.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"warmup\":").Append(WarmupDays.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"options\":{");
            bool first = true;
            foreach (Option option in Options)
            {
                if (!Overrides.TryGetValue(option.Id, out int choice) || choice == 0)
                    continue;
                if (!first) json.Append(',');
                CommandCodec.Str(json, option.Id);
                json.Append(':').Append(choice);
                first = false;
            }
            json.Append("}}");
            return json.ToString();
        }

        public static SandboxSettings Read(JsonValue node)
        {
            var result = new SandboxSettings
            {
                Resident = node.Require("resident").AsBool(),
                StartingCash = Money.FromUnits(node.Require("cash").AsLong()),
                Seed = ulong.Parse(node.Require("seed").AsString(), CultureInfo.InvariantCulture),
                VolatilityPercent = node.Require("vol").AsInt(),
                NewsPercent = node.Require("news").AsInt(),
                Regulation = node.Require("regulation").AsString(),
                Leverage = node.Require("leverage").AsInt(),
                WarmupDays = node.Require("warmup").AsInt()
            };
            if (node.Has("options"))
                foreach (Option option in Options)
                {
                    JsonValue options = node.Require("options");
                    if (!options.Has(option.Id)) continue;
                    int value = options.Require(option.Id).AsInt();
                    if (value > 0 && value < option.Choices.Length)
                        result.Overrides[option.Id] = value;
                }
            return result;
        }
    }
}
