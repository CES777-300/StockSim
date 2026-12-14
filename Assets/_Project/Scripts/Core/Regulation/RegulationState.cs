using System;

namespace StockSim.Core
{
    public enum RegulationStage
    {
        Clean,
        WindowGuidance,
        Inquiry,
        ShortRestricted,
        Investigation
    }

    /// <summary>
    /// 一个交易日送进监管的持仓。空头股数 / 流通盘决定加分，空头市值 / 净值决定是否大额空单。
    /// </summary>
    public struct RegulationDay
    {
        public long ShortShares;
        public long FloatShares;
        public Money ShortMarketValue;
        public Money NetEquity;
        public Money Funds;
        public bool SupportActive;
        public bool Calm;
    }

    /// <summary>
    /// 东方交易所监管关注度。每个交易日调用一次 AdvanceDay。
    /// 立案当天倒计时记满，之后每个交易日减一；减到 0 时若仍持有大额空单则入狱。
    /// 关注度触顶且仍持有大额空单，当天入狱。
    /// </summary>
    public sealed class RegulationState
    {
        readonly RegulationRules _rules;
        int _attention;
        bool _imprisoned;
        bool _countdownRunning;
        int _countdownRemaining;
        bool _awaitingRelapse;
        Money _funds;

        public RegulationState(RegulationRules rules)
        {
            if (rules == null)
                throw new ArgumentNullException("rules");
            rules.Validate();
            _rules = rules;
        }

        public static RegulationState Load(string jsonText)
        {
            return new RegulationState(RegulationRules.FromJson(JsonValue.Parse(jsonText)));
        }

        public static RegulationState LoadFile(string path)
        {
            if (string.IsNullOrEmpty(path))
                throw new ArgumentException("缺少监管配置路径");
            return new RegulationState(RegulationRules.FromJson(JsonValue.ReadFile(path)));
        }

        public RegulationRules Rules => _rules;

        public int Attention => _attention;

        public bool Imprisoned => _imprisoned;

        public RegulationStage Stage
        {
            get
            {
                if (_attention >= _rules.InvestigationAttention)
                    return RegulationStage.Investigation;
                if (_attention >= _rules.ShortRestrictedAttention)
                    return RegulationStage.ShortRestricted;
                if (_attention >= _rules.InquiryAttention)
                    return RegulationStage.Inquiry;
                if (_attention >= _rules.WindowGuidanceAttention)
                    return RegulationStage.WindowGuidance;
                return RegulationStage.Clean;
            }
        }

        public string StageLabel
        {
            get
            {
                if (_imprisoned)
                    return "入狱";
                switch (Stage)
                {
                    case RegulationStage.WindowGuidance:
                        return "窗口指导";
                    case RegulationStage.Inquiry:
                        return "问询函";
                    case RegulationStage.ShortRestricted:
                        return "限制开新空";
                    case RegulationStage.Investigation:
                        return "立案";
                    default:
                        return "清白";
                }
            }
        }

        /// <summary>刑满释放：案子结了，关注度归零。东方禁入由 CareerState 记着，不在这里解。</summary>
        public void Release()
        {
            _imprisoned = false;
            _attention = _rules.MinAttention;
            _countdownRunning = false;
            _countdownRemaining = 0;
            _awaitingRelapse = false;
            _funds = Money.Zero;
        }

        public bool CanOpenShort => !_imprisoned && _attention < _rules.ShortRestrictedAttention;

        public bool ShortQuotaHalved => _attention >= _rules.InquiryAttention;

        public int TransferDelayDays =>
            _attention >= _rules.ShortRestrictedAttention ? _rules.TransferDelayDays : 0;

        public bool CaseFiled => _countdownRunning || _awaitingRelapse;

        public bool CountdownActive => _countdownRunning;

        public int CountdownDaysRemaining => _countdownRunning ? _countdownRemaining : 0;

        public Money FrozenFunds => FreezeAmount(_funds);

        public void AdvanceDay(RegulationDay day)
        {
            if (_imprisoned)
                return;

            long delta = DailyShortPoints(day);
            if (day.Calm)
                delta -= _rules.CalmDecay;
            _attention = Clamp(_attention, delta);

            bool countdownEnded = false;
            if (_countdownRunning)
            {
                _countdownRemaining--;
                if (_countdownRemaining <= 0)
                {
                    _countdownRemaining = 0;
                    _countdownRunning = false;
                    countdownEnded = true;
                    _awaitingRelapse = true;
                }
            }
            else if (_attention >= _rules.InvestigationAttention && !_awaitingRelapse)
            {
                _countdownRunning = true;
                _countdownRemaining = _rules.CountdownDays;
            }

            if (_awaitingRelapse && _attention < _rules.InvestigationAttention)
                _awaitingRelapse = false;

            _funds = day.Funds;

            bool largeShort = IsLargeShort(day.ShortMarketValue, day.NetEquity);
            if (_attention >= _rules.MaxAttention && largeShort)
                _imprisoned = true;
            if (countdownEnded && largeShort)
                _imprisoned = true;
        }

        public int ApplyShortQuota(int quota)
        {
            if (quota < 0)
                throw new ArgumentOutOfRangeException("quota");
            if (_imprisoned || _attention >= _rules.ShortRestrictedAttention)
                return 0;
            if (_attention >= _rules.InquiryAttention)
                return Scale(quota, _rules.ShortQuotaNumerator, _rules.ShortQuotaDenominator);
            return quota;
        }

        public Money FreezeAmount(Money funds)
        {
            if (Stage != RegulationStage.Investigation || funds.Units <= 0)
                return Money.Zero;
            long frozen = RegulationRules.MulDivFloor(funds.Units, _rules.FreezeNumerator, _rules.FreezeDenominator);
            if (frozen > funds.Units)
                frozen = funds.Units;
            return Money.FromUnits(frozen);
        }

        public bool IsLargeShort(Money shortMarketValue, Money netEquity)
        {
            long part = Abs(shortMarketValue.Units);
            long whole = netEquity.Units;
            if (part <= 0)
                return false;
            if (_rules.LargeShortBps <= 0 || whole <= 0)
                return true;
            return RegulationRules.MulDivFloor(part, 10000L, whole) >= _rules.LargeShortBps;
        }

        long DailyShortPoints(RegulationDay day)
        {
            if (day.ShortShares <= 0 || day.FloatShares <= 0)
                return 0;

            long bps = RegulationRules.MulDivFloor(day.ShortShares, 10000L, day.FloatShares);
            if (bps <= _rules.ScoreExemptBps)
                return 0;

            long numer = _rules.ScoreNumerator;
            long denom = _rules.ScoreDenominator;
            if (day.SupportActive)
            {
                numer *= _rules.SupportMultiplier;
                denom *= _rules.SupportDivisor;
            }
            return RegulationRules.MulDivFloor(bps - _rules.ScoreExemptBps, numer, denom);
        }

        int Clamp(int attention, long delta)
        {
            long next = attention;
            if (delta > 0)
            {
                if (next > long.MaxValue - delta)
                    next = long.MaxValue;
                else
                    next += delta;
            }
            else if (delta < 0)
            {
                if (next < long.MinValue - delta)
                    next = long.MinValue;
                else
                    next += delta;
            }
            if (next > _rules.MaxAttention)
                next = _rules.MaxAttention;
            if (next < _rules.MinAttention)
                next = _rules.MinAttention;
            return (int)next;
        }

        static int Scale(int value, int numerator, int denominator)
        {
            long scaled = RegulationRules.MulDivFloor(value, numerator, denominator);
            if (scaled > int.MaxValue)
                return int.MaxValue;
            return (int)scaled;
        }

        static long Abs(long value)
        {
            if (value >= 0)
                return value;
            if (value == long.MinValue)
                return long.MaxValue;
            return -value;
        }
    }
}
