using System.Collections.Generic;

namespace StockSim.Core
{
    /// <summary>
    /// 永久技能。按设计原则只给信息和效率，不改手续费、强平、涨跌停或监管规则。
    /// </summary>
    public static class Skills
    {
        public const int MaxLevel = 3;

        /// <summary>信息网：调研更便宜、更准，更容易看出账目疑点。</summary>
        public const string Network = "network";
        /// <summary>盘感：新闻页和弹窗标出利好利空和力度，盘口显示距离涨跌停还有多远。</summary>
        public const string Feel = "feel";
        /// <summary>效率：增加可选的暂停条件和一键清仓。</summary>
        public const string Efficiency = "efficiency";
        /// <summary>合规：提前看到监管关注度的明日预估。</summary>
        public const string Compliance = "compliance";
        /// <summary>做空进阶：显示空头拥挤度和可融券余量。</summary>
        public const string ShortCraft = "shortcraft";

        public static readonly string[] All = { Network, Feel, Efficiency, Compliance, ShortCraft };

        public static string Name(string key)
        {
            switch (key)
            {
                case Network: return "信息网";
                case Feel: return "盘感";
                case Efficiency: return "效率";
                case Compliance: return "合规";
                case ShortCraft: return "做空进阶";
                default: return key;
            }
        }

        public static string Effect(string key, int level)
        {
            switch (key)
            {
                case Network: return "调研费 -" + (25 * level) + "%，估计误差 -" + (30 * level) + "%，看出账目疑点概率 +" + (13 * level) + "%";
                case Feel: return level >= 3 ? "新闻利好/力度 + 涨跌停距离 + 盘中主升浪/逼空/国家队异动雷达"
                    : level == 2 ? "新闻标出利好利空和力度，盘口显示距涨跌停"
                    : level == 1 ? "新闻标出利好利空" : "无";
                case Efficiency: return level >= 3 ? "成交与持仓新闻暂停，可一键清仓"
                    : level == 2 ? "可设置挂单成交及持仓重大新闻时暂停"
                    : level == 1 ? "可设置挂单成交时暂停" : "已开放全部时间控制";
                case Compliance: return level >= 3 ? "明日关注度预估 + 降档冷静天数 + 立案红线实时预警"
                    : level == 2 ? "显示明日关注度预估与平静降档所需天数"
                    : level == 1 ? "显示明日监管关注度预估" : "无";
                case ShortCraft: return level >= 3 ? "空仓占比 + 实时强平预警价 + 逼空踩踏风险雷达"
                    : level == 2 ? "显示空仓占流通盘/净值比例与实时强平预警价"
                    : level == 1 ? "显示空仓占流通盘与净值比例" : "无";
                default: return "";
            }
        }

        public static int Level(SimConfig config, string key)
        {
            return Level(config == null ? null : config.Skills, key);
        }

        public static int Level(IReadOnlyDictionary<string, int> skills, string key)
        {
            if (skills == null || !skills.TryGetValue(key, out int level))
                return 0;
            return level < 0 ? 0 : level > MaxLevel ? MaxLevel : level;
        }
    }
}
