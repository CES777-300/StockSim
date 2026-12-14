using System;

namespace StockSim.Core
{
    /// <summary>
    /// 金额。内部单位是 1/10000 元。价格最小变动 0.01 元，即 100 个单位。
    /// </summary>
    public readonly struct Money : IEquatable<Money>, IComparable<Money>
    {
        public const long UnitsPerYuan = 10000L;
        public const long UnitsPerFen = 100L;

        public readonly long Units;

        public Money(long units)
        {
            Units = units;
        }

        public static Money Zero => new Money(0);

        public static Money FromUnits(long units)
        {
            return new Money(units);
        }

        public static Money FromYuan(long yuan)
        {
            return new Money(checked(yuan * UnitsPerYuan));
        }

        public static Money FromFen(long fen)
        {
            return new Money(checked(fen * UnitsPerFen));
        }

        public static long DivRound(long numerator, long denominator)
        {
            if (denominator == 0)
                throw new DivideByZeroException();

            long sign = ((numerator < 0) ^ (denominator < 0)) ? -1L : 1L;
            long n = Math.Abs(numerator);
            long d = Math.Abs(denominator);
            long q = n / d;
            long r = n % d;
            if (r * 2 >= d)
                q++;
            return q * sign;
        }

        public static long Snap(long units, long tickUnits)
        {
            return DivRound(units, tickUnits) * tickUnits;
        }

        public Money RoundToFen()
        {
            return new Money(DivRound(Units, UnitsPerFen) * UnitsPerFen);
        }

        public int CompareTo(Money other)
        {
            return Units.CompareTo(other.Units);
        }

        public bool Equals(Money other)
        {
            return Units == other.Units;
        }

        public override bool Equals(object obj)
        {
            return obj is Money other && Equals(other);
        }

        public override int GetHashCode()
        {
            return Units.GetHashCode();
        }

        public static Money operator +(Money a, Money b) => new Money(a.Units + b.Units);
        public static Money operator -(Money a, Money b) => new Money(a.Units - b.Units);
        public static Money operator -(Money a) => new Money(-a.Units);
        public static Money operator *(Money price, int quantity) => new Money(price.Units * quantity);
        public static bool operator >(Money a, Money b) => a.Units > b.Units;
        public static bool operator <(Money a, Money b) => a.Units < b.Units;
        public static bool operator >=(Money a, Money b) => a.Units >= b.Units;
        public static bool operator <=(Money a, Money b) => a.Units <= b.Units;
        public static bool operator ==(Money a, Money b) => a.Units == b.Units;
        public static bool operator !=(Money a, Money b) => a.Units != b.Units;

        public string ToYuanString()
        {
            long fen = DivRound(Units, UnitsPerFen);
            bool negative = fen < 0;
            long abs = Math.Abs(fen);
            long yuan = abs / 100;
            long frac = abs % 100;
            string text = yuan.ToString() + "." + frac.ToString("00");
            return negative ? "-" + text : text;
        }

        public string ToSignedYuanString()
        {
            if (Units > 0)
                return "+" + ToYuanString();
            return ToYuanString();
        }

        public override string ToString()
        {
            return ToYuanString();
        }
    }
}
