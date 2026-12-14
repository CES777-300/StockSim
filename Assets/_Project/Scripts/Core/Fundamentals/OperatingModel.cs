using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    /// <summary>经营指标。冲击用基点（10000 = 100%）表示，到期后撤掉该项。</summary>
    public enum OperatingIndicator
    {
        /// <summary>销量。</summary>
        Volume = 0,

        /// <summary>单价。</summary>
        UnitPrice = 1,

        /// <summary>成本。</summary>
        Cost = 2,

        /// <summary>费用。</summary>
        Expense = 3,

        /// <summary>产能。实际销量不会超过产能。</summary>
        Capacity = 4
    }

    /// <summary>
    /// 当日经营。营收 = 实际销量 × 单价，利润 = 营收 − 成本 − 费用。
    /// 数量和金额都是整数；金额用 <see cref="Money"/>。
    /// </summary>
    public sealed class OperatingModel
    {
        struct Shock
        {
            public OperatingIndicator Indicator;
            public int DeltaBps;
            public int DaysLeft;
        }

        readonly List<Shock> _shocks = new List<Shock>();

        public readonly long BaseVolume;
        public readonly Money BaseUnitPrice;
        public readonly Money BaseCost;
        public readonly Money BaseExpense;
        public readonly long BaseCapacity;

        public OperatingModel(long volume, Money unitPrice, Money cost, Money expense, long capacity)
        {
            if (volume < 0)
                throw new ArgumentOutOfRangeException(nameof(volume), volume, "销量不能为负");
            if (capacity < 0)
                throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "产能不能为负");
            if (unitPrice.Units < 0)
                throw new ArgumentOutOfRangeException(nameof(unitPrice), unitPrice.Units, "单价不能为负");
            if (cost.Units < 0)
                throw new ArgumentOutOfRangeException(nameof(cost), cost.Units, "成本不能为负");
            if (expense.Units < 0)
                throw new ArgumentOutOfRangeException(nameof(expense), expense.Units, "费用不能为负");

            BaseVolume = volume;
            BaseUnitPrice = unitPrice;
            BaseCost = cost;
            BaseExpense = expense;
            BaseCapacity = capacity;
        }

        /// <summary>实际销量，不超过当前产能。</summary>
        public long Volume
        {
            get
            {
                long volume = Adjust(BaseVolume, OperatingIndicator.Volume);
                long capacity = Adjust(BaseCapacity, OperatingIndicator.Capacity);
                if (volume > capacity)
                    return capacity;
                return volume;
            }
        }

        public Money UnitPrice
        {
            get { return Money.FromUnits(Adjust(BaseUnitPrice.Units, OperatingIndicator.UnitPrice)); }
        }

        public Money Cost
        {
            get { return Money.FromUnits(Adjust(BaseCost.Units, OperatingIndicator.Cost)); }
        }

        public Money Expense
        {
            get { return Money.FromUnits(Adjust(BaseExpense.Units, OperatingIndicator.Expense)); }
        }

        public long Capacity
        {
            get { return Adjust(BaseCapacity, OperatingIndicator.Capacity); }
        }

        public Money Revenue
        {
            get { return Money.FromUnits(checked(Volume * UnitPrice.Units)); }
        }

        public Money Profit
        {
            get { return Money.FromUnits(Revenue.Units - Cost.Units - Expense.Units); }
        }

        /// <summary>
        /// 立刻按基点改指标，并记住剩余天数。10000 基点等于 100%。
        /// 多项冲击按基点相加，各自到期后只撤掉自己的 delta。
        /// </summary>
        public void Apply(OperatingIndicator indicator, int deltaBps, int days)
        {
            if (!Enum.IsDefined(typeof(OperatingIndicator), indicator))
                throw new ArgumentOutOfRangeException(nameof(indicator), indicator, "未知经营指标");
            if (days <= 0)
                throw new ArgumentOutOfRangeException(nameof(days), days, "持续天数必须大于 0");

            _shocks.Add(new Shock
            {
                Indicator = indicator,
                DeltaBps = deltaBps,
                DaysLeft = days
            });
        }

        /// <summary>过一天。剩余天数减 1，减到 0 的冲击撤掉，指标回到不含该项 delta 的水平。</summary>
        public void TickDay()
        {
            for (int i = _shocks.Count - 1; i >= 0; i--)
            {
                Shock shock = _shocks[i];
                shock.DaysLeft -= 1;
                if (shock.DaysLeft <= 0)
                    _shocks.RemoveAt(i);
                else
                    _shocks[i] = shock;
            }
        }

        long Adjust(long baseValue, OperatingIndicator indicator)
        {
            long sumBps = 0;
            for (int i = 0; i < _shocks.Count; i++)
            {
                if (_shocks[i].Indicator == indicator)
                    sumBps += _shocks[i].DeltaBps;
            }

            if (sumBps == 0)
                return baseValue;

            long scaled = Money.DivRound(checked(baseValue * (10000L + sumBps)), 10000L);
            if (scaled < 0)
                return 0;
            return scaled;
        }
    }
}
