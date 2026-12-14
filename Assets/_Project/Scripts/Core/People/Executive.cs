using System;

namespace StockSim.Core
{
    /// <summary>
    /// 公司高管。诚信度默认对玩家隐藏，调研 <see cref="Reveal"/> 之后才能读到。
    /// </summary>
    public sealed class Executive
    {
        /// <summary>低于该值时，影子财报可以被调高利润。</summary>
        public const int FraudThreshold = 40;

        readonly int _integrity;
        bool _revealed;

        public Executive(string name, string position, int integrity)
            : this(name, position, integrity, "")
        {
        }

        public Executive(string name, string position, int integrity, string companyName)
        {
            if (string.IsNullOrEmpty(name))
                throw new ArgumentException("姓名不能为空", nameof(name));
            if (string.IsNullOrEmpty(position))
                throw new ArgumentException("职位不能为空", nameof(position));
            if (integrity < 0 || integrity > 100)
                throw new ArgumentOutOfRangeException(nameof(integrity), integrity, "诚信度必须在 0 到 100 之间");

            Name = name;
            Position = position;
            CompanyName = companyName ?? "";
            _integrity = integrity;
        }

        public readonly string Name;
        public readonly string Position;
        public readonly string CompanyName;

        public bool IsRevealed
        {
            get { return _revealed; }
        }

        /// <summary>调研完成，之后可以读诚信度。</summary>
        public void Reveal()
        {
            _revealed = true;
        }

        /// <summary>
        /// 尚未调研时返回 false，并且不会把真实诚信度写进 integrity。
        /// </summary>
        public bool TryGetIntegrity(out int integrity)
        {
            if (!_revealed)
            {
                integrity = 0;
                return false;
            }

            integrity = _integrity;
            return true;
        }

        /// <summary>
        /// 诚信度低于 <see cref="FraudThreshold"/> 时，用 random 决定把利润调高多少。
        /// 高于或等于阈值时原样返回，不调高，也不消耗随机数。
        /// random 是结构体，必须 ref 传入，结果由这次传入的状态决定。
        /// </summary>
        public ShadowReport Distort(ShadowReport report, ref PcgRandom random)
        {
            if (report == null)
                throw new ArgumentNullException(nameof(report));
            if (_integrity >= FraudThreshold)
                return report;

            int roomBps = (FraudThreshold - _integrity) * 100;
            int boostBps = random.Range(1, roomBps + 1);
            long basis = report.Revenue.Units;
            if (basis < 0)
                basis = -basis;
            if (basis == 0)
                basis = Money.UnitsPerYuan;

            long extra = Money.DivRound(basis * boostBps, 10000L);
            if (extra < 1)
                extra = 1;

            Money profit = Money.FromUnits(checked(report.Profit.Units + extra));
            return new ShadowReport(report.Revenue, profit);
        }

        public override string ToString()
        {
            return Name + " " + Position;
        }
    }
}
