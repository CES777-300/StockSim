namespace StockSim.Core
{
    /// <summary>
    /// 独立组合下限 = 原型 × 对象 × 强度档 × 方向 × 每原型最少句式。
    /// 方向为利多与利空两档，句式按每种原型至少 4 条计入，不生成正文。
    /// </summary>
    public static class CoverageReport
    {
        public const int DirectionCount = 2;
        public const int MinTemplatesPerArchetype = 4;

        public static long Count(int archetypeCount, int objectCount, int intensityCount)
        {
            if (archetypeCount <= 0 || objectCount <= 0 || intensityCount <= 0)
                return 0L;
            return (long)archetypeCount * objectCount * intensityCount
                * DirectionCount * MinTemplatesPerArchetype;
        }
    }
}
