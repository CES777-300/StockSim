namespace StockSim.Core
{
    public sealed class NewsArchetype
    {
        public const string HaltPhase = "停产";
        public const string ResumePhase = "复产";

        public string Id;
        public string[] Sectors;
        public string Metric;
        // 正数幅度，至少三档，且必须递增。
        public int[] Intensities;
        // 1 表示指标上升，-1 表示指标下降。
        public int Sign;
        public int DurationDays;
        public string[] FollowUps;
        public string[] Templates;
        // 空字符串、停产或复产。
        public string Phase;
        // 对股价的方向：1 利好，-1 利空。没写时与 Sign 相同（成本上升这类要写 -1）。
        public int Effect;
        // company：单家公司；sector：整个板块；macro：整个交易所。
        public string Scope = CompanyScope;
        // macro 适用的交易所；空表示全部。
        public string[] Exchanges = new string[0];

        public const string CompanyScope = "company";
        public const string SectorScope = "sector";
        public const string MacroScope = "macro";
    }

    public sealed class NewsEntity
    {
        public string Id;
        public string Company;
        public string Sector;
        public string[] Products;
        public string[] Cities;
        public string[] Figures;
    }
}
