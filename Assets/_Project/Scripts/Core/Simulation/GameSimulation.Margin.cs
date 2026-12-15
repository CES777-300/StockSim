using System.Collections.Generic;

namespace StockSim.Core
{
    /// <summary>
    /// 强平：带保证金的仓位（杠杆多头、空头），保证金加浮动盈亏跌到初始保证金的一半时，
    /// 按最新价强制平掉，照常收手续费。每分钟检查一次，包括没在看的股票。
    /// </summary>
    public sealed partial class GameSimulation
    {
        public const int MaintenanceBps = 5000;

        /// <summary>这一局被强平过几次。</summary>
        public int Liquidations { get; private set; }

        void CheckMargins()
        {
            if (!_live)
                return;
            ForceCloseIfThin(Account.Position, Market.Prices.Last, _rules, ActiveTicker);
            List<string> blown = null;
            var parked = new Position();
            foreach (KeyValuePair<string, PosSnap> pair in _positions)
            {
                if (pair.Key == ActiveTicker || pair.Value.Margin <= 0 || pair.Value.Quantity == 0)
                    continue;
                Book book = _books.Find(pair.Key);
                if (book == null)
                    continue;
                pair.Value.CopyTo(parked);
                if (ForceCloseIfThin(parked, book.Engine.Prices.Last, book.Rules, book.Ticker))
                {
                    if (blown == null)
                        blown = new List<string>();
                    blown.Add(pair.Key);
                }
            }
            if (blown == null)
                return;
            for (int i = 0; i < blown.Count; i++)
                _positions.Remove(blown[i]);
        }

        bool ForceCloseIfThin(Position position, Money last, ExchangeRules rules, string ticker)
        {
            if (position.MarginUnits <= 0 || position.Quantity == 0)
                return false;
            long buffer = position.MarginUnits + position.UnrealizedPnl(last).Units;
            if (buffer * 10000L > position.MarginUnits * (long)MaintenanceBps)
                return false;

            int size = position.Quantity < 0 ? -position.Quantity : position.Quantity;
            Money notional = last * size;
            Money fee = FeeCalculator.Commission(notional, rules);
            if (position.Quantity > 0)
            {
                Account.Cash += Money.FromUnits(notional.Units - position.CostUnits + position.MarginUnits) - fee;
            }
            else
            {
                Account.Cash -= notional + fee;
                Account.ReservedCash -= Money.FromUnits(position.CostUnits + position.MarginUnits);
                if (Account.ReservedCash.Units < 0)
                    Account.ReservedCash = Money.Zero;
            }
            Money loss = Money.FromUnits(-position.UnrealizedPnl(last).Units);
            RecordAutomaticClose(ticker, position, last, fee, "保证金强平");
            string side = position.Quantity > 0 ? "多头" : "空头";
            PosSnap.Clear(position);
            Liquidations++;
            CareerNotice = "强平：" + ticker + " 的" + side + "保证金只剩不到一半，按 " + last.ToYuanString()
                + " 强制平掉 " + size + " 股，亏损 " + loss.ToYuanString() + " 元。";
            return true;
        }
    }
}
