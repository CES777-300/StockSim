using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    public enum MarketRegime
    {
        Calm,
        Accumulation,
        Breakout,
        Euphoria,
        Distribution,
        Capitulation,
        ShortSqueeze
    }

    // Only simulated instruments. Valuation differences are in basis points, minute
    // pressure in millionths of price. Sub-tick changes carry over to the next minute.
    public sealed class MarketDynamics
    {
        readonly Book _book;
        readonly PriceModel _p;
        readonly MarketClimate _world;
        readonly MarketPulse _venue, _sector;
        MarketPulse _supplier;
        readonly Exposure _exposure;
        readonly long _baseProfit, _baseRevenue, _initialCap;
        readonly int _margin, _turnover, _persistence;
        readonly bool _peg;
        int _beta, _weight, _spread, _activity, _slowNews, _newsFlow, _reportFlow;
        int _tradeFlow, _trend, _noise, _shock, _intraday, _cycle, _revision;
        int _valuation, _macro, _operations, _published, _headline, _flowMemory;
        int _streakDays, _instFlow, _regimeTimer;
        long _fairAnchorUnits;
        long _residual;
        long _volume;
        public int Volatility { get; private set; }
        public int Pressure { get; private set; }
        public int SizeIndex { get; private set; }
        public int LastNewsBps { get; private set; }
        public MarketRegime Regime { get; private set; }
        public int StreakDays => _streakDays;
        public int ShortCrowdingBps { get; private set; }
        public int InstFlowScore => Limit(_instFlow, -100, 100);
        public int NewsPressure => _newsFlow + _slowNews;
        public int ReportPressure => _reportFlow;
        public int OperatingBps => _operations;
        public int ReportBps => _published;
        public int EconomyBps => _macro;
        public int SectorBps => _cycle;
        public int NewsBps => _headline;
        public int IndustryMultiple => _exposure.Multiple;
        public string ExposureText => _exposure.Driver;
        public string LatestStory { get; private set; } = "";
        public string RegimeTag { get; private set; } = "";
        public int SqueezeScore { get; private set; }
        public long FloatValueYuan => _p.Last.Units * _book.FloatShares / Money.UnitsPerYuan;
        public int LastMarketPpm, LastIndustryPpm, LastNewsPpm, LastReportPpm, LastValuePpm, LastFlowPpm, LastResidualPpm;

        internal static int Limit(int n,int min,int max) => n < min ? min : n > max ? max : n;
        static int Ratio(long a,long b) => b<=0 ? 0 : Limit((int)(a * 10000L / b),-20000,20000);

        internal MarketDynamics(Book b, MarketClimate climate, MarketPulse venue, MarketPulse group)
        {
            _book = b;
            _p = b.Engine.Prices;
            _world = climate;
            _venue = venue;
            _sector = group;
            _exposure = Exposure.For(b);
            _peg = b.Sector == "稳定币";
            _initialCap = Math.Max(1, b.StartPrice.Units * Math.Max(1,b.FloatShares));
            _fairAnchorUnits = Math.Max(1, b.StartPrice.Units);
            // Stable company characteristics, independent of market random seed and listing order.
            var profile = new PcgRandom(MarketBooks.MixSeed(1709,b.Name+"/"+b.Ticker));
            _turnover = profile.Range(68,146);
            _persistence = profile.Range(51,81);
            if (b.Operations != null)
            {
                _baseProfit = b.Operations.Profit.Units;
                _baseRevenue = b.Operations.Revenue.Units;
                _margin = ShadowReport.Freeze(b.Operations).MarginBps;
            }
        }

        internal void Link(Dictionary<string,MarketPulse> sectors)
        {
            if (_exposure.Link != _book.Sector)
                sectors.TryGetValue(_exposure.Link, out _supplier);
        }

        // Add contributions in quote units rather than summing percentage returns.
        // DailyAttribution reconciles rounding, price limits and off-bar changes to the actual quote.
        internal readonly double[] SessionEffects = new double[6];

        internal void Open()
        {
            Array.Clear(SessionEffects, 0, SessionEffects.Length);
            long cap = Math.Max(1,FloatValueYuan);
            // Continuous size score, calibrated to the fiction's relatively small free floats.
            SizeIndex = (int)(cap * 100 / (cap + 15000000L));
            _weight = 10 + SizeIndex;
            int marginRisk = _baseProfit > 0 ? Limit((1400-_margin)/40,-16,20) : 0;
            _beta = Limit(_exposure.Beta * (128-SizeIndex/2+marginRisk) / 100,4,240);
            _spread = Limit(90 + SizeIndex/2 - _turnover/5,57,135);
            _activity = Limit(_turnover + _beta/4 - 20,35,190);
            _volume = _p.BaseVolume * (18 + SizeIndex) * _activity / 6500;
            if (_book.FloatShares>0) _volume = Math.Min(_volume,Math.Max(_book.Rules.LotSize*3L,_book.FloatShares/160));
            _volume = Math.Max(_p.BaseVolume>0 ? 1 : 0,_volume);
            _trend /= 3;
            _noise = _residual == 0 ? 0 : _noise/4;
            _tradeFlow /= 5;
            _flowMemory /= 5;
            _slowNews = _slowNews * 2/3;
            _newsFlow /= 3;
            _shock /= 3;
            _revision = _revision * 87/100;
            _published = _published * 96/100;
            _headline = _headline * 79/100;
            _intraday = 0;
            int normal = Limit(_p.DailyDriftBps,0,1200);
            _macro = (_world.Rates*_exposure.Rates + _world.Demand*_exposure.Demand +
                _world.Inputs*_exposure.Inputs + _world.Risk*_exposure.Risk) / 100;
            _macro = _macro * normal / 250;
            _cycle = (_sector.Cycle * _beta + _venue.Cycle * _exposure.Risk +
                (_supplier?.Cycle ?? 0)*_exposure.LinkWeight) / 100 * normal / 250;
            // 复利漂移与多日筹码周期演化：解除 StartPrice 死锚定，允许真实十倍大牛股或深度退市暴跌。
            if (!_peg && _p.PreviousClose.Units > 0 && _fairAnchorUnits > 0)
            {
                long driftRatio = (_p.PreviousClose.Units - _fairAnchorUnits) * 10000L / _fairAnchorUnits;
                long shift = Limit((int)(driftRatio / 14), -600, 900);
                _fairAnchorUnits = Math.Max(_p.TickUnits * 2L, _fairAnchorUnits * (10000L + shift) / 10000L);
            }
            // 更新连涨/连跌天数与多日状态机
            int prevChange = _book.Engine.Daily.Count > 0
                ? Book.QuoteChangeBps(_book.Engine.Daily[_book.Engine.Daily.Count - 1].Close.Units - _book.Engine.Daily[_book.Engine.Daily.Count - 1].Open.Units,
                    Math.Max(1L, _book.Engine.Daily[_book.Engine.Daily.Count - 1].Open.Units))
                : 0;
            if (prevChange >= 180) _streakDays = _streakDays > 0 ? _streakDays + 1 : 1;
            else if (prevChange <= -180) _streakDays = _streakDays < 0 ? _streakDays - 1 : -1;
            else _streakDays = _streakDays > 0 ? _streakDays - 1 : _streakDays < 0 ? _streakDays + 1 : 0;

            _instFlow = Limit(_instFlow * 78 / 100 + (_operations + _published) / 80 + (_headline / 60), -100, 100);
            ShortCrowdingBps = _peg ? 0 : Limit(ShortCrowdingBps * 82 / 100 + (_streakDays < 0 ? (-_streakDays) * 180 : 0) + (_instFlow < -25 ? 240 : -90), 0, 3500);
            UpdateRegimeState(prevChange);
            Mark();
            Volatility = Limit(_beta/4+Math.Abs(_reportFlow)/3000 + (Regime == MarketRegime.Euphoria || Regime == MarketRegime.Capitulation ? 18 : 0),1,100);
            Pressure = Limit((_newsFlow+_reportFlow+_slowNews)/1800,-100,100);
        }

        void UpdateRegimeState(int prevDayChangeBps)
        {
            if (_peg)
            {
                Regime = MarketRegime.Calm;
                RegimeTag = "";
                return;
            }
            if (_regimeTimer > 0) _regimeTimer--;
            bool hasLimit = _p.EffectiveLimitBps > 0;
            if (ShortCrowdingBps >= 1200 && (_newsFlow > 2000 || prevDayChangeBps >= 320))
            {
                Regime = MarketRegime.ShortSqueeze;
                _regimeTimer = 3;
            }
            else if (_streakDays >= 3 && _instFlow >= 15)
            {
                Regime = MarketRegime.Euphoria;
                _regimeTimer = 2;
            }
            else if (_streakDays >= 2 && _instFlow >= 25)
            {
                Regime = MarketRegime.Breakout;
                _regimeTimer = 2;
            }
            else if (_streakDays <= -3 || (prevDayChangeBps <= -550 && _instFlow < -20))
            {
                Regime = MarketRegime.Capitulation;
                _regimeTimer = 2;
            }
            else if (Regime == MarketRegime.Euphoria && _regimeTimer == 0)
            {
                Regime = MarketRegime.Distribution;
                _regimeTimer = 2;
            }
            else if (_instFlow >= 35 && Math.Abs(prevDayChangeBps) < 250)
            {
                Regime = MarketRegime.Accumulation;
                _regimeTimer = 2;
            }
            else if (_regimeTimer == 0)
            {
                Regime = MarketRegime.Calm;
            }
            RegimeTag = LabelForRegime(Regime, hasLimit);
        }

        static string LabelForRegime(MarketRegime regime, bool hasLimit)
        {
            switch (regime)
            {
                case MarketRegime.Accumulation: return "主力吸筹";
                case MarketRegime.Breakout: return "突破主升";
                case MarketRegime.Euphoria: return hasLimit ? "连板妖股" : "抛物线狂热";
                case MarketRegime.Distribution: return "高位派发";
                case MarketRegime.Capitulation: return hasLimit ? "核按钮踩踏" : "恐慌暴跌";
                case MarketRegime.ShortSqueeze: return "逼空踩踏";
                default: return "";
            }
        }

        void Mark()
        {
            var op = _book.Operations;
            if (op != null)
            {
                // Quarterly operating earnings capitalised over a year. Cost, expenses,
                // utilisation, unit price and units sold all feed op.Profit.
                long profitValue = (op.Profit.Units - _baseProfit) * (4L * _exposure.Multiple);
                int earnings = Ratio(profitValue,_initialCap);
                int revenue = Ratio(op.Revenue.Units-_baseRevenue,_baseRevenue);
                _operations = Limit(earnings*19/100 + revenue/7,-4500,6500);
            }
            else if (_book.Board == "future")
                _operations = _world.Inputs * 2 + _world.Demand - (_book.Month-1)*25;
            else
                _operations = _peg ? 0 : _world.Risk + _sector.Cycle;

            _valuation = _operations + _published + _headline + _macro + _cycle + _revision;
            if (_peg) _valuation = Limit(_valuation/24,-85,85);
            // 基于复利锚点计算合理价，允许深度崩盘（-96%）与十倍以上大牛股（+1500%+）。
            long clampedVal = Limit(_valuation, -9600, 150000);
            long anchor = _peg ? _book.StartPrice.Units : _fairAnchorUnits;
            long fair = anchor * (10000L + clampedVal) / 10000L;
            _p.Fair = Money.FromUnits(Math.Max(_p.TickUnits,Money.Snap(fair,_p.TickUnits)));
        }

        public void News(NewsEvent n)
        {
            bool direct = !string.IsNullOrEmpty(n.Ticker);
            bool operating = n.DurationDays>0 && EarningsCalendar.IsOperating(n.Metric) && _book.Operations!=null;
            int trust = n.Major ? 115 : n.IsSocial ? 55 : 88;
            int sensitivity = 76 + (_beta-80)/3 + (100-SizeIndex)/3;
            if (!direct && string.IsNullOrEmpty(n.Sector)) sensitivity = 45 + _exposure.Risk/2;
            int effect = Limit((int)((long)n.FairDeltaBps * trust * sensitivity / 10000),-3800,3800);
            LastNewsBps = effect;
            LatestStory = n.Headline ?? "";
            if (direct) _sector.Broadcast(Limit(effect/2,-200,200));
            int first = n.Major ? 55 : n.IsSocial ? 16 : 32;
            first = Limit(first + (_activity-95)/6 - SizeIndex/9,10,68);
            int budget = (int)((long)effect * Limit(_p.EventImpulseBps,0,10000) / 100);
            _newsFlow = Limit(_newsFlow + budget*first/100,-420000,420000);
            _slowNews = Limit(_slowNews + budget*(100-first)/100,-420000,420000);
            _headline = Limit(_headline + effect*(operating ? 14 : n.IsSocial ? 29 : 78)/100,-3500,5200);
            _shock = Limit(_shock + Math.Abs(effect)/2,0,420);
            Mark();
        }

        internal void Report(ShadowReport report,int surprise)
        {
            var earningsGrowth = Ratio(report.Profit.Units-_baseProfit,_baseProfit);
            var salesGrowth = Ratio(report.Revenue.Units-_baseRevenue,_baseRevenue);
            int margin = report.MarginBps - _margin;
            _published = Limit(earningsGrowth/5 + salesGrowth/9 + margin/3,-2700,3500);
            int signal = Limit(surprise*(_exposure.Multiple+20)/57 + margin/5,-2300,2300);
            _revision = Limit(_revision+signal/3,-1900,1900);
            _reportFlow = signal * 51;
            _shock = Math.Max(_shock, Math.Abs(signal)/8);
            Mark();
        }

        public void OnFill(int signed)
        {
            int hit = signed * (120 - SizeIndex/2) / 100;
            _tradeFlow = Limit(_tradeFlow + hit*38,-82000,82000);
            _p.Nudge((int)(_p.Last.Units * hit / (20000L*_p.TickUnits)));
            Pressure = Limit(Pressure + hit/4,-100,100);
        }

        // Allocate remaining effect across the next minutes. Consume residual integer dust.
        static int Take(ref int reservoir,int divisor)
        {
            int value = reservoir / divisor;
            if (value == 0) value = reservoir;
            reservoir -= value;
            return value;
        }

        internal Candle Step(ref PcgRandom rng,int day,int minute)
        {
            long tick = _p.TickUnits;
            long open = _p.Last.Units;
            int elapsed = _intraday++;
            int phase = elapsed<16 ? 145-elapsed*3 : minute>=_book.Rules.ReviewMinute-18 ? 128 :
                minute>=780 && minute<790 ? 114 : 86;
            int current = _p.NoiseTicks;
            int market = _venue.Flow * _exposure.Risk / 100;
            int sector = _sector.Flow*_beta/100 + (_supplier?.Flow ?? 0)*_exposure.LinkWeight/100;
            LastMarketPpm = market * current/6;
            LastIndustryPpm = sector * current/6 + _sector.Echo + (_supplier?.Echo ?? 0)*_exposure.LinkWeight/100;
            int first = Take(ref _newsFlow,2);
            LastNewsPpm = first + Take(ref _slowNews,11 + SizeIndex/8);
            LastReportPpm = Take(ref _reportFlow,elapsed<3 ? 5 : 14);
            long gap = (_p.Fair.Units-open)*1000000L / Math.Max(tick,open);
            int pull = Limit(_p.PullNumerator*10000/Math.Max(1,_p.PullDenominator),0,5000);
            LastValuePpm = Limit((int)(gap * pull / (55000+_beta*125)),-3300,3300);
            _noise = (_noise*_persistence + rng.Range(-800,801)*(100-_persistence)) / 100;
            int norm = current * _beta * (phase+Volatility/3) / 600;
            int flow = _noise * norm / 132 + _trend/5;
            LastFlowPpm = flow + Take(ref _tradeFlow,5);
            int jitter = rng.Range(-420,421)*norm/100;
            // 基于多日筹码周期状态机（MarketRegime）与当前市场涨跌停机制驱动盘中结构化走势。
            int dayChangeBps = _book.ChangeBps();
            bool hasLimit = _p.EffectiveLimitBps > 0;
            int dramaPpm = 0;
            int dramaTrades = 0;
            SqueezeScore = 0;
            if (!_peg)
            {
                switch (Regime)
                {
                    case MarketRegime.Accumulation:
                        dramaPpm += 55 + Math.Max(0, _instFlow);
                        dramaTrades += 18;
                        break;
                    case MarketRegime.Breakout:
                        dramaPpm += 160 + Limit(_trend / 4, 0, 420);
                        dramaTrades += 45;
                        break;
                    case MarketRegime.Euphoria:
                        dramaPpm += 280 + Limit(_trend / 3, 0, 680);
                        dramaTrades += 80;
                        break;
                    case MarketRegime.Distribution:
                        dramaPpm -= 180 + Math.Max(0, dayChangeBps / 4);
                        dramaTrades += 55;
                        break;
                    case MarketRegime.Capitulation:
                        dramaPpm -= 260 + Limit(_shock * 3, 0, 650);
                        dramaTrades += 75;
                        break;
                    case MarketRegime.ShortSqueeze:
                        SqueezeScore = Limit(ShortCrowdingBps / 25 + 25, 30, 100);
                        dramaPpm += 360 + SqueezeScore * 8;
                        dramaTrades += 95;
                        break;
                }
                // 盘中临近涨跌停（仅限有涨跌停规则的市场）触发磁吸效应与封板标签
                if (hasLimit && dayChangeBps >= _p.EffectiveLimitBps - 140 && _trend > 120)
                {
                    dramaPpm += 260;
                    dramaTrades += 65;
                    RegimeTag = "打板封单";
                }
                else if (hasLimit && dayChangeBps <= -(_p.EffectiveLimitBps - 140) && _trend < -120)
                {
                    dramaPpm -= 260;
                    dramaTrades += 65;
                    RegimeTag = "核按钮封跌";
                }
                else
                {
                    RegimeTag = LabelForRegime(Regime, hasLimit);
                }
                if (SqueezeScore == 0 && ShortCrowdingBps >= 900)
                    SqueezeScore = Limit(ShortCrowdingBps / 35, 10, 75);
            }
            int move = LastMarketPpm+LastIndustryPpm+LastValuePpm+LastFlowPpm+LastNewsPpm+LastReportPpm+dramaPpm+jitter;
            move = Limit(move,-130000,130000);
            if (_peg) move = Limit(move,-140,140);
            long units = open*move + _residual;
            long delta = Money.DivRound(units, tick*1000000L)*tick;
            long close = Math.Max(_p.LimitDownPrice.Units,Math.Min(_p.LimitUpPrice.Units,open+delta));
            _residual = close == open+delta ? units-delta*1000000L : 0;
            int actual = (int)((close-open)*1000000L / Math.Max(tick,open));
            double unit = open / 1000000d;
            SessionEffects[0] += unit * LastMarketPpm;
            SessionEffects[1] += unit * LastIndustryPpm;
            SessionEffects[2] += unit * LastNewsPpm;
            SessionEffects[3] += unit * LastReportPpm;
            SessionEffects[4] += unit * LastValuePpm;
            SessionEffects[5] += unit * LastFlowPpm;
            LastResidualPpm = actual - LastMarketPpm-LastIndustryPpm-LastValuePpm-LastFlowPpm-LastNewsPpm-LastReportPpm;
            int impulse = Limit(move,-4000,4000);
            _trend = (_trend*77 + impulse*23)/100;
            _flowMemory = (_flowMemory*83+impulse*17)/100;
            Pressure = Limit((_flowMemory*2+impulse)/36,-100,100);
            Volatility = Limit((Volatility*93 + Math.Abs(impulse)/3 + _shock*2 + 6)/100,1,100);
            _shock = _shock*94/100;
            _venue.Add(impulse,_weight);
            _sector.Add(impulse,_weight);
            int wick = Limit((int)(open * (norm+Volatility) / (tick*250000L)),0,120);
            int span = (_p.WickTicks*wick+1)/2;
            int up = rng.Range(0,span+1);
            int down = rng.Range(0,span+1);
            int trades = phase + Math.Abs(Pressure) + Volatility + _shock + dramaTrades + rng.Range(-26,36);
            _p.Last = Money.FromUnits(close);
            return new Candle {
                TradingDayIndex=day, MinuteOfDay=minute, Open=Money.FromUnits(open), Close=_p.Last,
                High=Money.FromUnits(Math.Min(_p.LimitUpPrice.Units,Math.Max(open,close)+tick*up)),
                Low=Money.FromUnits(Math.Max(_p.LimitDownPrice.Units,Math.Min(open,close)-tick*down)),
                Volume=_volume*trades/125
            };
        }
    }
}
