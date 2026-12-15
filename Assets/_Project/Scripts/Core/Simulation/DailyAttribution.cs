using System;
using System.Collections.Generic;
using System.Globalization;

namespace StockSim.Core
{
    public sealed partial class GameSimulation
    {
        Money _openingEquity, _openingEarned, _openingProjects;
        readonly Dictionary<string, Money> _openingQuotes = new Dictionary<string, Money>();
        readonly Dictionary<string, int> _openingLots = new Dictionary<string, int>();

        void SnapshotOpen()
        {
            // Before interest and start-of-day payments. On D1 the chapter endowment is already allocated.
            _openingEquity = Equity();
            _openingEarned = _comeback.Earned;
            _openingProjects = ProjectNet;
            _openingLots.Clear();
            foreach (var item in _positions)
                if (item.Key != ActiveTicker && item.Value.Quantity != 0) _openingLots[item.Key] = item.Value.Quantity;
            if (Account.Position.Quantity != 0) _openingLots[ActiveTicker] = Account.Position.Quantity;
            foreach (var book in Books) _openingQuotes[book.Ticker] = book.Engine.Prices.Last;
        }

        void Reconcile(DayReview review)
        {
            review.OpeningEquity = _openingEquity;
            review.ClosingEquity = Equity();
            review.ExternalIncome = (_comeback.Earned - _openingEarned) + (ProjectNet - _openingProjects);
            foreach (var pair in _openingLots)
                review.CarryChange += (FindBook(pair.Key).Engine.Prices.Last - _openingQuotes[pair.Key]) * pair.Value;
            foreach (var item in AutomaticClosesToday)
            {
                review.AutomaticComparison += (item.Price - FindBook(item.Ticker).Engine.Prices.Last) * item.Quantity - item.Fee;
                review.FillFees += item.Fee;
            }
            foreach (var fill in TodayFills) review.FillFees += fill.Fee;
            // Cards, asset purchases, interest, court rulings etc. must never count as trading profit.
            review.OtherChange = review.NetChange - review.MarketChange - review.ExternalIncome;
            if (Phase != SessionPhase.Review) return;
            var seen = new HashSet<string>();
            void Explain(string ticker)
            {
                if (!seen.Add(ticker) || !_openingQuotes.TryGetValue(ticker, out var open) || open.Units <= 0) return;
                var book = FindBook(ticker);
                if (book?.Drivers == null) return;
                double move = book.Engine.Prices.Last.Units - open.Units;
                var factors = book.Drivers.SessionEffects;
                double residue = move;
                int pos = -1, neg = -1;
                for (int i = 0; i < factors.Length; i++)
                {
                    residue -= factors[i];
                    if (factors[i] > 0 && (pos < 0 || factors[i] > factors[pos])) pos = i;
                    if (factors[i] < 0 && (neg < 0 || factors[i] < factors[neg])) neg = i;
                }
                string Pct(double units) => (units * 100 / open.Units).ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) + "%";
                string[] labels = { "大盘", "行业", "消息", "财报", "估值", "订单流" };
                string text = book.Name + "  " + Pct(move);
                if (pos >= 0) text += "    " + labels[pos] + " " + Pct(factors[pos]);
                if (neg >= 0) text += "    " + labels[neg] + " " + Pct(factors[neg]);
                double other = move - (pos >= 0 ? factors[pos] : 0) - (neg >= 0 ? factors[neg] : 0) - residue;
                text += "    其余因子 " + Pct(other) + "    波动与约束 " + Pct(residue);
                review.Attribution.Add(text);
            }
            Explain(ActiveTicker);
            foreach (var pair in _openingLots) Explain(pair.Key);
            foreach (var fill in TodayFills) Explain(fill.Ticker);
        }
    }
}
