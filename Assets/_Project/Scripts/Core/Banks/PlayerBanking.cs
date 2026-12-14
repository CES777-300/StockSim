using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed class HeldCard
    {
        public string BankId;
        public string Kind;
        public int Rank;
    }

    public sealed class PlayerBanking
    {
        public bool Resident;
        public bool Emigrated;
        public string ActiveBankId = "";
        public string ActiveKind = "";
        public Money Debt;
        public readonly List<HeldCard> Cards = new List<HeldCard>();

        public static PlayerBanking Unrestricted()
        {
            return new PlayerBanking();
        }

        public static PlayerBanking ResidentHome()
        {
            var banking = new PlayerBanking();
            banking.Resident = true;
            banking.Cards.Add(new HeldCard { BankId = "jiangzuo", Kind = "savings", Rank = 1 });
            banking.ActiveBankId = "jiangzuo";
            banking.ActiveKind = "savings";
            return banking;
        }

        public HeldCard Find(string bankId, string kind)
        {
            for (int i = 0; i < Cards.Count; i++)
            {
                if (Cards[i].BankId == bankId && Cards[i].Kind == kind)
                    return Cards[i];
            }
            return null;
        }

        public bool CanTrade(BankCatalog catalog, string exchangeId, out string reason)
        {
            reason = null;
            if (!Resident || Emigrated)
                return true;
            if (catalog != null && exchangeId == catalog.HomeExchange)
                return true;
            if (ActiveKind == "stable" || ActiveKind == "custody")
                return true;
            BankBrand bank = catalog == null ? null : catalog.Find(ActiveBankId);
            if (bank != null && bank.CountryId == "xindalu" && exchangeId == "xindalu")
                return true;
            if (bank != null && bank.CountryId == "xiangjiang" && exchangeId == "xiangjiang")
                return true;
            reason = "本国居民这张卡只能做东方交易所。外盘要用 U 卡、托管卡，或那一国银行的户。";
            return false;
        }

        public Money ForeignFee(BankCatalog catalog, string exchangeId, Money notional)
        {
            if (!Resident || Emigrated || catalog == null)
                return Money.Zero;
            if (exchangeId == catalog.HomeExchange)
                return Money.Zero;
            BankBrand bank = catalog.Find(ActiveBankId);
            if (bank == null)
                return Money.Zero;
            int rank = ActiveRank();
            if (rank < 1)
                rank = 1;
            int bps = bank.FxBps + bank.CommissionExtraBps;
            bps = bps * (8 - rank) / 7;
            if (bps <= 0)
                return Money.Zero;
            return Money.FromUnits(Money.DivRound(notional.Units * bps, 10000L));
        }

        public int ActiveRank()
        {
            HeldCard card = Find(ActiveBankId, ActiveKind);
            return card == null ? 0 : card.Rank;
        }

        public Money CreditLimit(Money equity)
        {
            if (ActiveKind != "credit")
                return Money.Zero;
            if (equity.Units <= 0)
                return Money.Zero;
            return Money.FromUnits(equity.Units / 2);
        }

        public bool TryBorrow(Money gap, Money equity)
        {
            if (gap.Units <= 0)
                return true;
            Money room = CreditLimit(equity) - Debt;
            if (room.Units < gap.Units)
                return false;
            Debt += gap;
            return true;
        }

        public void AccrueInterest()
        {
            if (Debt.Units <= 0 || ActiveKind != "credit")
                return;
            long interest = Money.DivRound(Debt.Units * 4L, 10000L);
            if (interest < 1)
                interest = 1;
            Debt += Money.FromUnits(interest);
        }

        public string Label(BankCatalog catalog)
        {
            if (!Resident)
                return "不设身份";
            if (Emigrated)
                return "已移民";
            BankBrand bank = catalog == null ? null : catalog.Find(ActiveBankId);
            string bankName = bank == null ? "未开户" : bank.Name;
            string kind = catalog == null ? ActiveKind : catalog.KindName(ActiveKind);
            HeldCard card = Find(ActiveBankId, ActiveKind);
            string rank = "普卡";
            if (catalog != null && card != null)
            {
                CardLevel level = catalog.Level(card.Rank);
                if (level != null)
                    rank = level.Name;
            }
            return bankName + " · " + kind + " · " + rank;
        }
    }
}
