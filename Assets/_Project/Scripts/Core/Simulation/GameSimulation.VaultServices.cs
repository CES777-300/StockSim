using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed partial class GameSimulation
    {
        CommandResult RunService(BankVault v, Money amount, BankVault target)
        {
            if (v.Active)
            {
                if (v.Id == "maitian") return CommandResult.Success("第 " + v.DueDay + " 天开盘解除封存");
                v.Stop("已停用");
                return Receipt(v, "已停用" + v.SpecialName);
            }
            if (v.SpecialAmount && amount.Units <= 0) return CommandResult.Fail("请输入正金额");
            if (v.SpecialTarget && (target == null || target == v))
                return CommandResult.Fail("请选择另一家收款银行");
            if (!v.SpecialAmount) amount = Money.Zero;
            if (!v.SpecialTarget) target = null;
            int duration = 0;
            switch (v.Id)
            {
                case "jiangzuo":
                    if (BankCashAvailable <= amount) return CommandResult.Fail("没有超过保留金额的可存现金");
                    return Deposit(v, BankCashAvailable - amount, v.SpecialName);
                case "linchuan":
                case "qingpu":
                case "yunxiu":
                case "dengta":
                case "weigang":
                case "xinggang":
                case "qigang":
                case "wuyu":
                case "yehang":
                    break;
                case "beian":
                case "changdao":
                    if (amount > v.Balance) return CommandResult.Fail("当前余额不足以预约");
                    duration = 1;
                    break;
                case "fengwan":
                    if (amount.Units < 2 * Money.UnitsPerFen) return CommandResult.Fail("两行分存至少需要 0.02 元");
                    string error = CheckDeposit(v, amount);
                    if (error != null) return CommandResult.Fail(error);
                    if (!target.Accepts) return CommandResult.Fail(target.Brand.Name + "当前不能收款");
                    Money share = FenFloor(amount.Units / 2);
                    // Validate the entire debit before recording either credit.
                    Account.Cash -= amount;
                    BankTotal += amount;
                    v.Record(RunDay, v.SpecialName, amount - share);
                    target.Record(RunDay, v.SpecialName, share);
                    return CommandResult.Success("本行存入 " + Yuan(amount - share) + "，" + target.Brand.Name + "存入 " + Yuan(share));
                case "yinwan":
                    return Deposit(v, Money.FromUnits(BankCashAvailable.Units % Money.FromYuan(100).Units), v.SpecialName);
                case "lanwan":
                    if (v.Goal <= v.Balance) return CommandResult.Fail("请先设置高于当前余额的目标");
                    return Deposit(v, v.Goal - v.Balance, v.SpecialName);
                case "chenggang":
                    if (v.Balance.Units - target.Balance.Units < 2 * Money.UnitsPerFen)
                        return CommandResult.Fail("本行需要比对方至少多 0.02 元");
                    return Transfer(v, target, FenFloor((v.Balance.Units - target.Balance.Units) / 2), v.SpecialName);
                case "xizhou":
                    if (target.Goal <= target.Balance) return CommandResult.Fail("收款行暂时没有待补齐的储蓄目标");
                    return Transfer(v, target, target.Goal - target.Balance, v.SpecialName);
                case "xianglin":
                    return Report(v, _date.Month + " 月入账 " + Yuan(v.MonthIn) + "，支出 " + Yuan(v.MonthOut)
                        + "，净流入 " + Yuan(v.MonthIn - v.MonthOut));
                case "xuesong":
                    if (amount.Units > long.MaxValue / 3) return CommandResult.Fail("金额超出范围");
                    duration = 3;
                    break;
                case "gaodi":
                    BankVault largest = null;
                    int count = 0;
                    foreach (BankBrand bank in _bankCatalog.Banks)
                    {
                        var other = Vault(bank.Id);
                        if (other.Balance.Units == 0) continue;
                        count++;
                        if (largest == null || other.Balance > largest.Balance) largest = other;
                    }
                    return Report(v, count + " 户有存款，合计 " + Yuan(BankTotal) +
                        (largest == null ? "" : "，最多为" + largest.Brand.Name + " " + Yuan(largest.Balance)));
                case "maitian":
                    if (amount > v.Balance) return CommandResult.Fail("只能封存已有的存款");
                    duration = 3;
                    break;
                case "maodian":
                    if (v.Balance <= amount) return CommandResult.Fail("没有超过保留金额的存款");
                    return Transfer(v, target, v.Balance - amount, v.SpecialName);
                case "yanli":
                    return Deposit(v, FenFloor(BankCashAvailable.Units / 100), v.SpecialName);
                case "zhichuan":
                    if (v.Goal == Money.Zero) return CommandResult.Fail("请先设置本行储蓄目标");
                    break;
                case "huisheng":
                    if (v.LastRecipient == null) return CommandResult.Fail("请先完成一次跨行转账");
                    return Transfer(v, v.LastRecipient, v.LastTransfer, v.SpecialName);
                case "qianceng":
                    return Replenish(v, amount);
                case "shalou":
                    duration = 2;
                    break;
                case "lianshang":
                    for (int i = 1; i < v.Entries.Count; i++)
                    {
                        var row = v.Entries[i];
                        if (v.Entries[i - 1].Balance + row.Delta != row.Balance)
                            return CommandResult.Fail("流水衔接异常，请联系柜员");
                    }
                    return Report(v, "已核对 " + v.Entries.Count + " 条流水，回执 " + v.Receipt);
                case "guanhai":
                    return Distribute(v, amount);
                default:
                    return Report(v, "日初 " + Yuan(v.Balance - v.IncomingToday + v.SpentToday) +
                        "，今日存入 " + Yuan(v.IncomingToday) + "，支出 " + Yuan(v.SpentToday));
            }
            v.Active = true;
            v.PlanAmount = amount;
            v.PlanTarget = target;
            v.Started = RunDay;
            v.DueDay = duration > 0 ? RunDay + duration : 0;
            v.Note = "";
            return Receipt(v, v.SpecialName + " " + v.SpecialStatus);
        }

        CommandResult Report(BankVault v, string message)
        {
            v.Note = "第 " + RunDay + " 天   " + message;
            return Receipt(v, v.SpecialName + "   " + message);
        }

        CommandResult Replenish(BankVault v, Money amount)
        {
            Money cash = FenFloor(Account.Spendable.Units);
            if (amount <= cash) return CommandResult.Fail("可用现金已充足");
            return Withdraw(v, amount - cash, v.SpecialName);
        }

        CommandResult Distribute(BankVault v, Money budget)
        {
            Money total = Money.Zero;
            var payees = new List<KeyValuePair<BankVault, Money>>();
            foreach (BankBrand bank in _bankCatalog.Banks)
            {
                var other = Vault(bank.Id);
                if (other == v || !other.Accepts || other.Balance >= other.Goal) continue;
                Money part = Money.FromUnits(Math.Min((budget - total).Units, (other.Goal - other.Balance).Units));
                payees.Add(new KeyValuePair<BankVault, Money>(other, part));
                total += part;
                if (total == budget) break;
            }
            if (payees.Count == 0) return CommandResult.Fail("没有能收款且尚未达标的银行");
            string error = CheckOut(v, total);
            if (error != null) return CommandResult.Fail(error);
            foreach (var pair in payees)
                PostTransfer(v, pair.Key, pair.Value, v.SpecialName);
            return CommandResult.Success("向 " + payees.Count + " 家银行分配 " + Yuan(total));
        }

        void RunVaultPlan(BankVault v)
        {
            // Time-locked balances still mature while the account is under review.
            if (v.Id == "maitian" || v.Id == "shalou")
            {
                if (RunDay >= v.DueDay)
                {
                    v.Stop("已到期");
                    v.Record(RunDay, v.SpecialName + "到期");
                }
                return;
            }
            if (v.DueDay == 0 && v.Blocked) return;
            CommandResult result;
            switch (v.Id)
            {
                case "linchuan": result = Deposit(v, v.PlanAmount, v.SpecialName); break;
                case "yunxiu":
                    if (Account.Spendable >= v.PlanAmount) return;
                    result = Replenish(v, v.PlanAmount);
                    break;
                case "beian": result = Withdraw(v, v.PlanAmount, v.SpecialName); break;
                case "changdao":
                case "weigang":
                    result = Transfer(v, v.PlanTarget, v.PlanAmount, v.SpecialName);
                    break;
                case "xuesong": result = Deposit(v, v.PlanAmount * (RunDay - v.Started), v.SpecialName); break;
                case "yehang":
                    if (v.PreviousNet.Units <= 0) return;
                    result = Withdraw(v, v.PreviousNet, v.SpecialName);
                    break;
                case "zhichuan":
                    if (v.Balance < v.Goal) return;
                    result = Transfer(v, v.PlanTarget, v.Goal, v.SpecialName);
                    break;
                default: return;
            }
            string status = "第 " + RunDay + " 天   " + (result.Ok ? "已执行" : "跳过，" + result.Message);
            if (!result.Ok) v.Record(RunDay, v.SpecialName + "   " + status);
            if ((v.DueDay > 0 && v.DueDay <= RunDay) || (v.Id == "zhichuan" && result.Ok))
                v.Stop(status);
            else
                v.Note = status;
        }
    }
}
