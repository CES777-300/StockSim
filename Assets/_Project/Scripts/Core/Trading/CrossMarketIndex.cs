using System.Collections.Generic;

namespace StockSim.Core
{
    /// <summary>
    /// 五个交易所涨跌的整数平均，空列表为 0。除法向零截断。
    /// </summary>
    public static class CrossMarketIndex
    {
        public static int AverageBps(IReadOnlyList<int> changeBps)
        {
            if (changeBps == null || changeBps.Count == 0)
                return 0;

            long sum = 0;
            for (int i = 0; i < changeBps.Count; i++)
                sum += changeBps[i];
            return (int)(sum / changeBps.Count);
        }
    }
}
