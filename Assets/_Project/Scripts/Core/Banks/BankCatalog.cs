using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed class CardLevel
    {
        public int Rank;
        public string Name;
        public Money Equity;
    }

    public sealed class BankBrand
    {
        public string Id;
        public string Name;
        public string CountryId;
        public string CountryName;
        public readonly List<string> KindList = new List<string>();
        public readonly List<int> Ranks = new List<int>();
        public Money IssueFee;
        public int CommissionExtraBps;
        public int FxBps;
        public string Note;

        public bool Issues(string kind)
        {
            for (int i = 0; i < KindList.Count; i++)
            {
                if (KindList[i] == kind)
                    return true;
            }
            return false;
        }
    }

    public sealed class BankCatalog
    {
        public string HomeExchange = "dongfang";
        public Money EmigrateFee;
        public readonly List<CardLevel> Levels = new List<CardLevel>();
        public readonly List<BankBrand> Banks = new List<BankBrand>();
        public readonly Dictionary<string, string> KindNames = new Dictionary<string, string>();

        public static BankCatalog Empty()
        {
            var catalog = new BankCatalog();
            catalog.KindNames["savings"] = "储蓄卡";
            catalog.KindNames["credit"] = "信用卡";
            catalog.KindNames["stable"] = "U卡";
            catalog.KindNames["custody"] = "托管卡";
            return catalog;
        }

        public static BankCatalog Read(JsonValue root)
        {
            var catalog = new BankCatalog();
            if (root.Has("homeExchange"))
                catalog.HomeExchange = root.Require("homeExchange").AsString();
            if (root.Has("emigrateFeeUnits"))
                catalog.EmigrateFee = Money.FromUnits(root.Require("emigrateFeeUnits").AsLong());
            JsonValue levels = root.Require("levels");
            for (int i = 0; i < levels.Array.Count; i++)
            {
                JsonValue item = levels.Array[i];
                catalog.Levels.Add(new CardLevel
                {
                    Rank = item.Require("rank").AsInt(),
                    Name = item.Require("name").AsString(),
                    Equity = Money.FromUnits(item.Require("equityUnits").AsLong())
                });
            }
            JsonValue kinds = root.Require("kinds");
            for (int i = 0; i < kinds.Array.Count; i++)
            {
                JsonValue item = kinds.Array[i];
                catalog.KindNames[item.Require("id").AsString()] = item.Require("name").AsString();
            }
            JsonValue banks = root.Require("banks");
            for (int i = 0; i < banks.Array.Count; i++)
                catalog.Banks.Add(ReadBank(banks.Array[i]));
            return catalog;
        }

        static BankBrand ReadBank(JsonValue item)
        {
            var bank = new BankBrand
            {
                Id = item.Require("id").AsString(),
                Name = item.Require("name").AsString(),
                CountryId = item.Require("country").AsString(),
                CountryName = item.Has("countryName") ? item.Require("countryName").AsString() : "",
                IssueFee = Money.FromUnits(item.Require("issueFeeUnits").AsLong()),
                CommissionExtraBps = item.Require("commissionExtraBps").AsInt(),
                FxBps = item.Require("fxBps").AsInt(),
                Note = item.Has("note") ? item.Require("note").AsString() : ""
            };
            JsonValue kinds = item.Require("kinds");
            for (int i = 0; i < kinds.Array.Count; i++)
                bank.KindList.Add(kinds.Array[i].AsString());
            JsonValue ranks = item.Require("ranks");
            for (int i = 0; i < ranks.Array.Count; i++)
                bank.Ranks.Add(ranks.Array[i].AsInt());
            return bank;
        }

        public BankBrand Find(string id)
        {
            for (int i = 0; i < Banks.Count; i++)
            {
                if (Banks[i].Id == id)
                    return Banks[i];
            }
            return null;
        }

        public CardLevel Level(int rank)
        {
            for (int i = 0; i < Levels.Count; i++)
            {
                if (Levels[i].Rank == rank)
                    return Levels[i];
            }
            return null;
        }

        public string KindName(string kind)
        {
            string name;
            if (KindNames.TryGetValue(kind, out name))
                return name;
            return kind;
        }

        public string RankLabel(int rank)
        {
            CardLevel level = Level(rank);
            return level == null ? rank.ToString() : level.Name;
        }

        public int BestRank(BankBrand bank, string kind, Money equity)
        {
            if (bank == null || !bank.Issues(kind))
                return 0;
            int best = 0;
            for (int i = 0; i < bank.Ranks.Count; i++)
            {
                int rank = bank.Ranks[i];
                CardLevel level = Level(rank);
                if (level == null || equity.Units < level.Equity.Units)
                    continue;
                if (rank > best)
                    best = rank;
            }
            return best;
        }

        public string Deny(BankBrand bank, string kind, Money equity, PlayerBanking player)
        {
            if (bank == null)
                return "没有这家银行";
            if (!bank.Issues(kind))
                return bank.Name + "不发" + KindName(kind);
            if (BestRank(bank, kind, equity) <= 0)
                return "资产还没到" + bank.Name + "的卡等级";
            if (!player.Resident || player.Emigrated)
                return null;
            if (kind == "custody")
            {
                CardLevel black = Level(6);
                if (black != null && equity.Units < black.Equity.Units)
                    return "托管卡要到黑卡资产才能办";
                return null;
            }
            if (kind == "stable" || bank.CountryId.Length == 0 || bank.CountryId == "dongfang")
                return null;
            CardLevel gate = Level(6);
            if (gate != null && equity.Units < gate.Equity.Units)
                return "本国居民要到黑卡资产，才能在" + bank.CountryName + "的银行开户";
            return null;
        }
    }
}
