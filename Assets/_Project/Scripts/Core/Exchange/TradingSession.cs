using System;

namespace StockSim.Core
{
    public sealed class TradingSession
    {
        public readonly ExchangeRules Rules;

        public TradingSession(ExchangeRules rules)
        {
            Rules = rules;
        }

        public static CivilDate NextWeekday(CivilDate date)
        {
            CivilDate next = date.AddDays(1);
            while (next.DayOfWeek == DayOfWeek.Saturday || next.DayOfWeek == DayOfWeek.Sunday)
                next = next.AddDays(1);
            return next;
        }
    }
}
