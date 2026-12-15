using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed class LifestyleItem
    {
        public readonly string Id;
        public readonly string Name;
        public readonly string Category; // "desk" 或 "asset"
        public readonly Money Price;
        public readonly int ResaleBps;   // 紧急变卖折价（如 8000 = 80%）
        public readonly int DeskLevel;   // >0 代表交易室升级阶梯
        public readonly int Prestige;
        public readonly string Perk;

        public LifestyleItem(string id, string name, string category, long yuan, int resaleBps, int deskLevel, int prestige, string perk)
        {
            Id = id;
            Name = name;
            Category = category;
            Price = Money.FromYuan(yuan);
            ResaleBps = resaleBps;
            DeskLevel = deskLevel;
            Prestige = prestige;
            Perk = perk;
        }

        public Money ResaleValue => Money.FromUnits(Price.Units * ResaleBps / 10000L);
    }

    /// <summary>
    /// 财富消费出口、交易室阶层跃迁与破产应急变卖目录。
    /// </summary>
    public static class LifestyleCatalog
    {
        public static readonly LifestyleItem[] Items =
        {
            new LifestyleItem("desk_triple", "三屏专业交易台", "desk", 80000, 7000, 1, 15, "解锁全市场异动扫描面板"),
            new LifestyleItem("desk_studio", "陆家嘴独立工作室", "desk", 500000, 7500, 2, 40, "尽调冷却由 5 天缩短至 2 天，配备独立分析师席位"),
            new LifestyleItem("desk_quant", "私募量化投研中心", "desk", 3000000, 7800, 3, 90, "声望跃升至机构级别，信用评级自动修复至 A"),
            new LifestyleItem("desk_penthouse", "金融大厦顶层操盘室", "desk", 20000000, 8200, 4, 220, "交易室升级到顶层，信用修复至 A"),

            new LifestyleItem("asset_watch", "限量机械腕表", "asset", 35000, 8000, 0, 10, "收藏品 · 无专属委托，紧急变卖可收回 80%"),
            new LifestyleItem("asset_coupe", "高性能 GT 轿跑", "asset", 320000, 7500, 0, 30, "信用提升一档，紧急变卖可收回 75%"),
            new LifestyleItem("asset_flat", "滨江景观大平层", "asset", 2800000, 8500, 0, 85, "信用提升一档，紧急变卖可收回 85%"),
            new LifestyleItem("asset_yacht", "远洋私人游艇", "asset", 12000000, 7200, 0, 180, "信用提升一档，紧急变卖可收回 72%"),
            new LifestyleItem("asset_winery", "海外百年山庄", "asset", 35000000, 8200, 0, 360, "信用提升一档，紧急变卖可收回 82%"),
            new LifestyleItem("asset_jet", "远程公务机", "asset", 88000000, 7800, 0, 680, "信用提升一档，紧急变卖可收回 78%")
        };

        public static LifestyleItem Find(string id)
        {
            for (int i = 0; i < Items.Length; i++)
            {
                if (Items[i].Id == id)
                    return Items[i];
            }
            return null;
        }

        public static string DeskTitle(int level)
        {
            switch (level)
            {
                case 1: return "三屏交易台";
                case 2: return "独立工作室";
                case 3: return "私募投研中心";
                case 4: return "顶层操盘室";
                default: return "出租屋单屏";
            }
        }
    }
}
