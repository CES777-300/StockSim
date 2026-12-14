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
        /// <summary>效率：解锁更多快进方式（跳到下一个收盘、跳过整周）。</summary>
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
                case Network: return "调研费 -" + (25 * level) + "%，估计误差 -" + (30 * level) + "%，看出账目疑点的概率 +" + (13 * level) + "%";
                case Feel: return level >= 2 ? "新闻标出利好利空和力度，盘口显示距涨跌停" : level == 1 ? "新闻标出利好利空" : "无";
                case Efficiency: return level >= 2 ? "可以跳到下一个收盘、跳过整周" : level == 1 ? "可以跳到下一个收盘" : "无";
                case Compliance: return level >= 1 ? "显示明日监管关注度预估" : "无";
                case ShortCraft: return level >= 1 ? "显示空头拥挤度" : "无";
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
