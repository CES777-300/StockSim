using System;

namespace StockSim.Core
{
    public readonly struct CivilDate : IEquatable<CivilDate>
    {
        public readonly int Year;
        public readonly int Month;
        public readonly int Day;

        public CivilDate(int year, int month, int day)
        {
            Year = year;
            Month = month;
            Day = day;
        }

        public DayOfWeek DayOfWeek => new DateTime(Year, Month, Day).DayOfWeek;

        public CivilDate AddDays(int days)
        {
            DateTime date = new DateTime(Year, Month, Day).AddDays(days);
            return new CivilDate(date.Year, date.Month, date.Day);
        }

        public bool Equals(CivilDate other)
        {
            return Year == other.Year && Month == other.Month && Day == other.Day;
        }

        public override bool Equals(object obj)
        {
            return obj is CivilDate other && Equals(other);
        }

        public override int GetHashCode()
        {
            return (Year * 397) ^ (Month * 31) ^ Day;
        }

        public override string ToString()
        {
            return Year.ToString("0000") + "-" + Month.ToString("00") + "-" + Day.ToString("00");
        }
    }

    public readonly struct GameClock : IEquatable<GameClock>
    {
        public readonly int TradingDayIndex;
        public readonly CivilDate Date;
        public readonly int MinuteOfDay;

        public GameClock(int tradingDayIndex, CivilDate date, int minuteOfDay)
        {
            TradingDayIndex = tradingDayIndex;
            Date = date;
            MinuteOfDay = minuteOfDay;
        }

        public string TimeText
        {
            get
            {
                int hour = MinuteOfDay / 60;
                int minute = MinuteOfDay % 60;
                return hour.ToString("00") + ":" + minute.ToString("00");
            }
        }

        public bool Equals(GameClock other)
        {
            return TradingDayIndex == other.TradingDayIndex
                && Date.Equals(other.Date)
                && MinuteOfDay == other.MinuteOfDay;
        }

        public override bool Equals(object obj)
        {
            return obj is GameClock other && Equals(other);
        }

        public override int GetHashCode()
        {
            return (TradingDayIndex * 397) ^ (MinuteOfDay * 31) ^ Date.GetHashCode();
        }
    }
}
