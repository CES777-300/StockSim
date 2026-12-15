using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using StockSim.Core;
using UnityEngine;

namespace StockSim.Tests
{
    public class BankVaultTests
    {
        static SimConfig Config()
        {
            var config = SimConfig.Load(Path.Combine(Application.dataPath, "_Project", "Data"));
            config.WarmupDays = 0;
            return config;
        }

        static CommandResult Act(GameSimulation sim, string id, VaultAction action, long yuan = 0, string target = "")
        {
            return new VaultCommand(id, action, Money.FromYuan(yuan).Units, target).Apply(sim);
        }

        static void Ok(GameSimulation sim, string id, VaultAction action, long yuan = 0, string target = "")
        {
            var result = Act(sim, id, action, yuan, target);
            Assert.IsTrue(result.Ok, id + " " + action + " " + result.Message);
        }

        static void Conserved(GameSimulation sim, Money expected)
        {
            Money sum = Money.Zero;
            foreach (var b in sim.BankBook.Banks) sum += sim.Vault(b.Id).Balance;
            Assert.AreEqual(sum, sim.BankTotal);
            Assert.AreEqual(expected, sim.Equity());
            Assert.AreEqual(expected, sim.Account.Cash + sum);
        }

        [Test]
        public void EveryBank_HasItsOwnBalanceLedgerAndReversibleAccountControls()
        {
            var sim = GameSimulation.Start(Config(), true);
            Money start = sim.Equity();
            var names = new HashSet<string>();
            foreach (var b in sim.BankBook.Banks)
            {
                var v = sim.Vault(b.Id);
                Assert.IsTrue(names.Add(v.SpecialName));
                Assert.IsNotEmpty(v.Staff);
                string other = b.Id == "jiangzuo" ? "linchuan" : "jiangzuo";
                Ok(sim, b.Id, VaultAction.Goal, 1000);
                Ok(sim, b.Id, VaultAction.Limit, 80);
                Ok(sim, b.Id, VaultAction.Deposit, 100);
                Ok(sim, b.Id, VaultAction.Withdraw, 20);
                Ok(sim, b.Id, VaultAction.Transfer, 60, other);
                Assert.AreEqual(Money.Zero, v.Remaining);
                Assert.IsFalse(Act(sim, b.Id, VaultAction.Withdraw, 1).Ok);
                Assert.IsTrue(v.ReviewRequired);
                Assert.IsFalse(Act(sim, b.Id, VaultAction.Unlock).Ok);
                Ok(sim, b.Id, VaultAction.Review);
                Ok(sim, b.Id, VaultAction.Lock);
                Assert.IsFalse(Act(sim, b.Id, VaultAction.Withdraw, 1).Ok);
                Assert.IsFalse(Act(sim, b.Id, VaultAction.Transfer, 1, other).Ok);
                Assert.IsFalse(Act(sim, other, VaultAction.Transfer, 1, b.Id).Ok);
                Ok(sim, b.Id, VaultAction.Unlock);
                Assert.AreEqual(Money.FromYuan(1000), v.Goal);
                Assert.AreEqual(Money.FromYuan(80), v.SpentToday);
                Assert.AreEqual(v.Balance, v.Entries[v.Entries.Count - 1].Balance);
                Conserved(sim, start);
            }
            Assert.AreEqual(30, names.Count);
            Assert.AreEqual(1, sim.Banking.Cards.Count);
            Assert.AreEqual("jiangzuo", sim.Banking.ActiveBankId);
            Assert.IsFalse(sim.SwitchStock("US001").Ok);
        }

        [Test]
        public void Transfers_RejectInvalidAmountsFrozenCashAndBlockedRecipientsAtomically()
        {
            var sim = GameSimulation.Start(Config());
            var start = sim.Equity();
            var a = sim.Vault("bailu");
            Ok(sim, "bailu", VaultAction.Deposit, 100);
            Ok(sim, "gaodi", VaultAction.Lock);
            Assert.IsFalse(Act(sim, "bailu", VaultAction.Transfer, 25, "gaodi").Ok);
            Assert.IsFalse(Act(sim, "bailu", VaultAction.Transfer, 25, "bailu").Ok);
            Assert.IsFalse(Act(sim, "bailu", VaultAction.Transfer, 25, "bad").Ok);
            foreach (long amount in new long[] { 0, -100, 1, long.MaxValue })
                Assert.IsFalse(new VaultCommand("bailu", VaultAction.Deposit, amount).Apply(sim).Ok);
            Assert.AreEqual(1, a.Entries.Count);
            Assert.AreEqual(Money.FromYuan(100), a.Balance);
            Assert.IsTrue(sim.PlaceOrder(Side.Buy, OrderType.Limit, sim.Rules.LotSize, sim.Market.Prices.LimitDownPrice.Units).Ok);
            Assert.Greater(sim.Account.ReservedCash.Units, 0);
            Assert.IsFalse(new VaultCommand("bailu", VaultAction.Deposit, sim.Account.Cash.Units).Apply(sim).Ok);
            Assert.IsFalse(Act(sim, "fengwan", VaultAction.Special, 10, "gaodi").Ok);
            Conserved(sim, start);
        }

        [Test]
        public void Replay_RestoresSchedulesTransfersAndReviewHoldFromFailedWithdrawals()
        {
            var live = GameSimulation.Start(Config());
            Money start = live.Equity();
            Ok(live, "changdao", VaultAction.Deposit, 500);
            Ok(live, "changdao", VaultAction.Special, 300, "bailu");
            Ok(live, "linchuan", VaultAction.Special, 123);
            Ok(live, "maitian", VaultAction.Deposit, 2000);
            Ok(live, "maitian", VaultAction.Special, 1500);
            Assert.IsFalse(Act(live, "maitian", VaultAction.Withdraw, 501).Ok);
            Assert.IsTrue(live.AdvanceToNextOpen());
            for (int i=0; i<3; i++)
                Assert.IsFalse(Act(live, "bailu", VaultAction.Withdraw, 301).Ok);
            Assert.IsTrue(live.Vault("bailu").ReviewRequired);
            var save = SaveData.Parse(live.Capture(DifficultyPreset.Standard,false,"").ToJson());
            var config = Config();
            GameSimulation.PrepareConfig(config,save);
            var sim = GameSimulation.Restore(config,save);
            Assert.IsTrue(sim.Vault("bailu").ReviewRequired);
            Assert.AreEqual(Money.FromYuan(300),sim.Vault("bailu").Balance);
            Assert.AreEqual(Money.FromYuan(500),sim.Vault("maitian").Available);
            Assert.AreEqual(live.CommandLog.Count,sim.CommandLog.Count);
            Ok(sim,"bailu",VaultAction.Review);
            Ok(sim,"bailu",VaultAction.Withdraw,20);
            for (int i=0; i<2; i++) Assert.IsTrue(sim.AdvanceToNextOpen());
            Assert.AreEqual(Money.FromYuan(369),sim.Vault("linchuan").Balance);
            Assert.AreEqual(Money.FromYuan(280),sim.Vault("bailu").Balance);
            Assert.AreEqual(Money.Zero,sim.Vault("bailu").SpentToday);
            Assert.AreEqual(Money.FromYuan(2000),sim.Vault("maitian").Available);
            Conserved(sim, start);
        }

        [Test]
        public void SpecialServices_AllThirtyPerformAnOperationAndConserveMoney()
        {
            var sim = GameSimulation.Start(Config());
            Money start = sim.Equity();
            foreach (var b in sim.BankBook.Banks)
                Ok(sim,b.Id,VaultAction.Deposit,100);
            foreach (var b in sim.BankBook.Banks)
            {
                var v = sim.Vault(b.Id);
                int revision = v.Revision;
                if (b.Id == "jiangzuo") Ok(sim,b.Id,VaultAction.Special,96001);
                else if (b.Id == "yinwan") Ok(sim,b.Id,VaultAction.Special);
                else if (b.Id == "huisheng")
                {
                    Ok(sim,b.Id,VaultAction.Transfer,2,"bailu");
                    Ok(sim,b.Id,VaultAction.Special);
                    Assert.AreEqual(Money.FromYuan(96),v.Balance);
                }
                else
                {
                    if (b.Id == "lanwan" || b.Id == "zhichuan") Ok(sim,b.Id,VaultAction.Goal,150);
                    if (b.Id == "chenggang") Ok(sim,b.Id,VaultAction.Deposit,70);
                    if (b.Id == "xizhou") Ok(sim,"bailu",VaultAction.Goal,160);
                    if (b.Id == "guanhai") Ok(sim,"bailu",VaultAction.Goal,300);
                    long specialYuan = b.Id == "qianceng"
                        ? (sim.Account.Spendable.Units / Money.UnitsPerYuan) + 15
                        : (v.SpecialAmount ? 15 : 0);
                    Ok(sim,b.Id,VaultAction.Special,specialYuan,v.SpecialTarget ? "bailu" : "");
                }
                Assert.Greater(v.Revision,revision,b.Id);
                Conserved(sim,start);
            }
            Assert.IsFalse(Act(sim,"qigang",VaultAction.Transfer,1,"xizhou").Ok);
            Assert.IsFalse(Act(sim,"xinggang",VaultAction.Withdraw,16).Ok);
            Assert.IsFalse(Act(sim,"qingpu",VaultAction.Withdraw,86).Ok);
            Assert.IsFalse(Act(sim,"wuyu",VaultAction.Deposit,15).Ok);
            Assert.IsFalse(Act(sim,"shalou",VaultAction.Withdraw,1).Ok);
            for (int i=0; i<3; i++)
            {
                Assert.IsTrue(sim.AdvanceToNextOpen());
                Conserved(sim,start);
            }
            Assert.AreEqual(Money.FromYuan(190),sim.Vault("xuesong").Balance);
            Assert.AreEqual(Money.FromYuan(55),sim.Vault("weigang").Balance);
            Assert.AreEqual(Money.FromYuan(85),sim.Vault("beian").Balance);
            Ok(sim,"shalou",VaultAction.Withdraw,1);
        }
    }
}
