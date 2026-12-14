using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using StockSim.Core;
using UnityEngine;

namespace StockSim.Tests
{
    public class BankCatalogTests
    {
        [Test]
        public void ThirtyBanks_TwoKinds_FourRanks()
        {
            BankCatalog catalog = Load();
            Assert.AreEqual(7, catalog.Levels.Count);
            Assert.AreEqual(4, catalog.KindNames.Count);
            Assert.AreEqual(30, catalog.Banks.Count);
            var names = new HashSet<string>();
            var ids = new HashSet<string>();
            int stateless = 0;
            var countries = new Dictionary<string, int>();
            for (int i = 0; i < catalog.Banks.Count; i++)
            {
                BankBrand bank = catalog.Banks[i];
                Assert.AreEqual(2, bank.KindList.Count, bank.Name);
                Assert.AreEqual(4, bank.Ranks.Count, bank.Name);
                Assert.IsTrue(names.Add(bank.Name), bank.Name);
                Assert.IsTrue(ids.Add(bank.Id), bank.Id);
                if (bank.CountryId.Length == 0)
                    stateless++;
                else
                {
                    int count;
                    countries.TryGetValue(bank.CountryId, out count);
                    countries[bank.CountryId] = count + 1;
                }
            }
            Assert.AreEqual(10, stateless);
            Assert.AreEqual(5, countries["dongfang"]);
            Assert.AreEqual(5, countries["xindalu"]);
            Assert.AreEqual(5, countries["xiangjiang"]);
            Assert.AreEqual(5, countries["xizhou"]);
        }

        [Test]
        public void Resident_StartsOnDongfang_UntilUCard()
        {
            SimConfig config = SimConfig.Load(DataDir());
            config.WarmupDays = 0;
            GameSimulation sim = GameSimulation.Start(config, true);
            Assert.IsFalse(sim.SwitchStock("US001").Ok);
            sim.Account.Cash = Money.FromYuan(2000000);
            CommandResult opened = sim.OpenBankCard("maodian", "stable");
            Assert.IsTrue(opened.Ok, opened.Message);
            Assert.AreEqual(3, sim.Banking.ActiveRank());
            Assert.IsTrue(sim.SwitchStock("US001").Ok, sim.Banking.Label(sim.BankBook));
            Money fee = sim.Banking.ForeignFee(sim.BankBook, "xindalu", Money.FromYuan(10000));
            Assert.Greater(fee.Units, 0);
        }

        [Test]
        public void EachBank_RejectsAKindItDoesNotIssue()
        {
            BankCatalog catalog = Load();
            var player = PlayerBanking.Unrestricted();
            player.Resident = false;
            for (int i = 0; i < catalog.Banks.Count; i++)
            {
                BankBrand bank = catalog.Banks[i];
                string missing = MissingKind(bank);
                string deny = catalog.Deny(bank, missing, Money.FromYuan(100000000), player);
                Assert.IsNotNull(deny, bank.Name);
            }
        }

        static string MissingKind(BankBrand bank)
        {
            string[] all = { "savings", "credit", "stable", "custody" };
            for (int i = 0; i < all.Length; i++)
            {
                if (!bank.Issues(all[i]))
                    return all[i];
            }
            return "savings";
        }

        static BankCatalog Load()
        {
            string path = Path.Combine(DataDir(), "banks.json");
            return BankCatalog.Read(JsonValue.ReadFile(path));
        }

        static string DataDir()
        {
            return Path.Combine(Application.dataPath, "_Project", "Data");
        }
    }
}
