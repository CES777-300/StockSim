using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed class PriceModel
    {
        internal MarketDynamics Drivers;
        public Money Fair;
        public Money Last;
        public Money PreviousClose;
        public Money LimitUpPrice;
        public Money LimitDownPrice;
        public int PullNumerator;
        public int PullDenominator;
        public int NoiseTicks;
        public int WickTicks;
        public long TickUnits;
        public long BaseVolume;
        public int EventImpulseBps;
        public bool EmphasizeNews;
        public int EffectiveLimitBps;
        public int DailyDriftBps;

        public void BeginDay(Money previousClose, ExchangeRules rules)
        {
            BeginDay(previousClose, rules, rules.LimitBps);
        }

        public void BeginDay(Money previousClose, ExchangeRules rules, int limitBps)
        {
            EffectiveLimitBps = limitBps;
            PreviousClose = previousClose;
            Last = previousClose;
            LimitUpPrice = rules.LimitUp(previousClose, limitBps);
            LimitDownPrice = rules.LimitDown(previousClose, limitBps);
            TickUnits = rules.TickUnits;
        }

        public void ApplyFairDelta(int fairDeltaBps)
        {
            long updated = Fair.Units * (10000L + fairDeltaBps) / 10000L;
            Fair = Money.FromUnits(Money.Snap(updated, TickUnits));
        }

        public void Nudge(int deltaTicks)
        {
            if (TickUnits <= 0)
                return;
            long ticks = Last.Units / TickUnits + deltaTicks;
            long up = LimitUpPrice.Units / TickUnits;
            long down = LimitDownPrice.Units / TickUnits;
            if (ticks > up)
                ticks = up;
            if (ticks < down)
                ticks = down;
            Last = Money.FromUnits(ticks * TickUnits);
        }

        public int ImpulseTicks()
        {
            long gapTicks = Fair.Units / TickUnits - Last.Units / TickUnits;
            return (int)(gapTicks * EventImpulseBps / 10000L);
        }

        public Candle Step(ref PcgRandom rng, int tradingDay, int minute, int impulseTicks, bool elevatedVolume)
        {
            if (Drivers != null)
                return Drivers.Step(ref rng, tradingDay, minute);
            // Original sequence for command-log playback of saves made before market model 2.
            int noise = rng.Range(-NoiseTicks, NoiseTicks + 1);
            int wickUp = rng.Range(0, WickTicks + 1);
            int wickDown = rng.Range(0, WickTicks + 1);
            int volumeCap = BaseVolume > int.MaxValue ? int.MaxValue : (int)BaseVolume;
            int volJitter = rng.Range(0, Math.Max(1, volumeCap));

            long lastTicks = Last.Units / TickUnits;
            long fairTicks = Fair.Units / TickUnits;
            long pull = (fairTicks - lastTicks) * PullNumerator / PullDenominator;
            // Keep the same RNG sequence. A release briefly reduces background noise
            // and increases turnover, but limits, halts and an opposing trend still apply.
            if (EmphasizeNews && elevatedVolume)
                noise /= 3;
            long next = lastTicks + pull + impulseTicks + noise;
            long up = LimitUpPrice.Units / TickUnits;
            long down = LimitDownPrice.Units / TickUnits;
            if (next > up)
                next = up;
            if (next < down)
                next = down;

            long highTicks = Math.Max(lastTicks, next) + wickUp;
            long lowTicks = Math.Min(lastTicks, next) - wickDown;
            if (highTicks > up)
                highTicks = up;
            if (lowTicks < down)
                lowTicks = down;
            if (highTicks < Math.Max(lastTicks, next))
                highTicks = Math.Max(lastTicks, next);
            if (lowTicks > Math.Min(lastTicks, next))
                lowTicks = Math.Min(lastTicks, next);

            Last = Money.FromUnits(next * TickUnits);
            long volume = BaseVolume + volJitter;
            if (elevatedVolume)
                volume *= 3;

            return new Candle
            {
                TradingDayIndex = tradingDay,
                MinuteOfDay = minute,
                Open = Money.FromUnits(lastTicks * TickUnits),
                High = Money.FromUnits(highTicks * TickUnits),
                Low = Money.FromUnits(lowTicks * TickUnits),
                Close = Last,
                Volume = volume
            };
        }
    }

    public sealed class MarketEngine
    {
        public readonly PriceModel Prices = new PriceModel();
        public readonly List<Candle> Today = new List<Candle>();
        public readonly List<Candle> Daily = new List<Candle>();

        public void BeginDay(Money previousClose, ExchangeRules rules)
        {
            BeginDay(previousClose, rules, rules.LimitBps);
        }

        public void BeginDay(Money previousClose, ExchangeRules rules, int limitBps)
        {
            Prices.BeginDay(previousClose, rules, limitBps);
            Today.Clear();
        }

        public Candle Step(ref PcgRandom rng, int tradingDay, int minute, int impulseTicks, bool elevatedVolume)
        {
            Candle candle = Prices.Step(ref rng, tradingDay, minute, impulseTicks, elevatedVolume);
            Today.Add(candle);
            return candle;
        }

        public Candle CloseDay(int tradingDay)
        {
            Candle daily = CandleSeries.Aggregate(Today, tradingDay);
            Daily.Add(daily);
            return daily;
        }
    }
}
