using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed partial class GameSimulation
    {
        readonly Dictionary<string, BankVault> _vaults = new Dictionary<string, BankVault>();

        public BankVault Vault(string bankId) =>
            bankId != null && _vaults.TryGetValue(bankId, out var vault) ? vault : null;

        public Money BankTotal { get; private set; }

        void InitVaults()
        {
            foreach (BankBrand bank in _bankCatalog.Banks)
                _vaults.Add(bank.Id, new BankVault(bank));
        }

        void WipeVaults()
        {
            _vaults.Clear();
            BankTotal = Money.Zero;
            InitVaults();
        }

        public const long InterestMinYuan = 5000;
        public const int DailyInterestBps = 2; // 约 5% 年化日息，满 5,000 元起息

        // Reset all accounts first so scheduled transfers cannot straddle two different days.
        // Process plans in catalogue order, independent of which pages a player has visited.
        void OpenVaultDay()
        {
            int month = _date.Year * 12 + _date.Month;
            foreach (var vault in _vaults.Values)
                vault.BeginDay(month);
            if (Imprisoned || _career.GameOver) return;
            if (_live)
            {
                long threshold = Money.FromYuan(InterestMinYuan).Units;
                foreach (BankBrand bank in _bankCatalog.Banks)
                {
                    var vault = _vaults[bank.Id];
                    if (vault.Blocked || vault.Balance.Units < threshold)
                        continue;
                    long interestUnits = vault.Balance.Units * DailyInterestBps / 10000L;
                    interestUnits = interestUnits / Money.UnitsPerFen * Money.UnitsPerFen;
                    if (interestUnits < Money.UnitsPerFen)
                        continue;
                    Money interest = Money.FromUnits(interestUnits);
                    BankTotal += interest;
                    vault.Record(RunDay, "活期结息", interest);
                }
            }
            foreach (BankBrand bank in _bankCatalog.Banks)
            {
                var vault = _vaults[bank.Id];
                if (vault.Active) RunVaultPlan(vault);
            }
        }

        // Funds pledged to an order or provided for a prop challenge cannot be deposited.
        public Money BankCashAvailable
        {
            get
            {
                long spendable = Account.Spendable.Units;
                if (_comeback.Challenge != null) spendable -= _comeback.Challenge.Firm.Stake.Units;
                if (_regulation != null) spendable -= _regulation.FrozenFunds.Units;
                return FenFloor(spendable);
            }
        }

        static Money FenFloor(long units) => Money.FromUnits(Math.Max(0, units) / Money.UnitsPerFen * Money.UnitsPerFen);

        internal CommandResult RunVault(VaultCommand command)
        {
            var vault = Vault(command.BankId);
            if (vault == null) return CommandResult.Fail("没有这家银行");
            if (Imprisoned || _career.GameOver || Finished)
                return CommandResult.Fail("当前状态不能办理银行业务");
            if (command.AmountUnits < 0 || command.AmountUnits % Money.UnitsPerFen != 0)
                return CommandResult.Fail("请输入非负金额，最多两位小数");

            // Replaying a rejected withdrawal must also restore any resulting account hold.
            Note(command);
            Money amount = Money.FromUnits(command.AmountUnits);
            if (command.Action == VaultAction.Review)
            {
                if (!vault.ReviewRequired) return CommandResult.Fail("没有待复核业务");
                vault.ReviewRequired = false;
                vault.Incident = "";
                vault.FailedWithdrawals = 0;
                return Receipt(vault, vault.Staff + " 已复核并恢复账户。原交易未扣款");
            }
            if (command.Action == VaultAction.Unlock)
            {
                if (!vault.Locked) return CommandResult.Fail("本行账户未挂失");
                vault.Locked = false;
                return Receipt(vault, "已解除挂失");
            }
            if (vault.Blocked) return CommandResult.Fail(vault.Guidance);

            switch (command.Action)
            {
                case VaultAction.Lock:
                    vault.Locked = true;
                    return Receipt(vault, "本行账户已挂失，暂停资金进出");
                case VaultAction.Limit:
                    vault.DailyLimit = amount;
                    return Receipt(vault, amount == Money.Zero ? "已取消日限额" : "日限额调整为 " + Yuan(amount));
                case VaultAction.Goal:
                    vault.Goal = amount;
                    if (amount == Money.Zero && vault.Id == "zhichuan" && vault.Active)
                        vault.Stop("已随储蓄目标取消");
                    return Receipt(vault, amount == Money.Zero ? "已取消储蓄目标" : "储蓄目标设为 " + Yuan(amount));
                case VaultAction.Deposit:
                    return Deposit(vault, amount, "存入");
                case VaultAction.Withdraw:
                    return Withdraw(vault, amount, "取款");
                case VaultAction.Transfer:
                    return Transfer(vault, Vault(command.TargetId), amount, "跨行转账");
                case VaultAction.Special:
                    return RunService(vault, amount, Vault(command.TargetId));
                default:
                    return CommandResult.Fail("未知的银行操作");
            }
        }

        static string Yuan(Money amount) => amount.ToYuanString() + " 元";

        CommandResult Receipt(BankVault vault, string message)
        {
            vault.Record(RunDay, message);
            return CommandResult.Success(message);
        }

        string CheckDeposit(BankVault vault, Money amount)
        {
            if (!vault.Accepts) return vault.Brand.Name + "目前不能收款";
            if (amount.Units < Money.UnitsPerFen) return "存入金额至少为 0.01 元";
            if (amount > BankCashAvailable) return "可存现金不足。委托冻结和考核拨款不能存入";
            return null;
        }

        CommandResult Deposit(BankVault vault, Money amount, string label)
        {
            string error = CheckDeposit(vault, amount);
            if (error != null) return CommandResult.Fail(error);
            Account.Cash -= amount;
            BankTotal += amount;
            vault.Record(RunDay, label, amount);
            return CommandResult.Success(label + " " + Yuan(amount));
        }

        string Hold(BankVault vault, string reason)
        {
            vault.Incident = reason;
            vault.ReviewRequired = true;
            vault.Record(RunDay, reason + "，暂停收付");
            return vault.Guidance;
        }

        string CheckOut(BankVault vault, Money amount)
        {
            if (vault.Blocked) return vault.Guidance;
            if (amount.Units < Money.UnitsPerFen) return "转出金额至少为 0.01 元";
            if (vault.Active && vault.Id == "shalou") return vault.Guidance;
            if (amount > vault.Balance)
            {
                if (++vault.FailedWithdrawals >= 3) return Hold(vault, "当日连续三次余额不足");
                return "余额不足，本次未扣款";
            }
            if (amount > vault.Available) return "这笔款项会动用受保护的存款";
            if (vault.Active && vault.Id == "xinggang" && amount > vault.PlanAmount)
                return "超过单笔限额，本次未扣款";
            if (vault.DailyLimit.Units > 0 && amount > vault.Remaining)
                return Hold(vault, "累计金额超过本行日限额");
            return null;
        }

        CommandResult Withdraw(BankVault vault, Money amount, string label)
        {
            string error = CheckOut(vault, amount);
            if (error != null) return CommandResult.Fail(error);
            Account.Cash += amount;
            BankTotal -= amount;
            vault.Record(RunDay, label, -amount);
            return CommandResult.Success(label + " " + Yuan(amount));
        }

        CommandResult Transfer(BankVault from, BankVault to, Money amount, string label)
        {
            if (to == null || from == to) return CommandResult.Fail("请选择另一家收款银行");
            if (!to.Accepts) return CommandResult.Fail(to.Brand.Name + "目前不能收款");
            if (from.Active && from.Id == "qigang" && to != from.PlanTarget)
                return CommandResult.Fail("只能转给指定收款行");
            string error = CheckOut(from, amount);
            if (error != null) return CommandResult.Fail(error);
            PostTransfer(from, to, amount, label);
            return CommandResult.Success("已转入" + to.Brand.Name + " " + Yuan(amount));
        }

        void PostTransfer(BankVault from, BankVault to, Money amount, string label)
        {
            from.Record(RunDay, label + "至" + to.Brand.Name, -amount);
            to.Record(RunDay, "收到" + from.Brand.Name + "转账", amount);
            from.LastRecipient = to;
            from.LastTransfer = amount;
        }
    }
}
