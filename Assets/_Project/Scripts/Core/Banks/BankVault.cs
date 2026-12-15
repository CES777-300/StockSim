using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed class BankEntry
    {
        public int Day { get; }
        public string Title { get; }
        public Money Delta { get; }
        public Money Balance { get; }

        internal BankEntry(int day, string title, Money delta, Money balance)
        {
            Day = day;
            Title = title;
            Delta = delta;
            Balance = balance;
        }
    }

    /// <summary>每家银行的独立存款户。卡片和市场准入仍由 PlayerBanking 管理。</summary>
    public sealed class BankVault
    {
        internal readonly BankBrand Brand;
        readonly VaultService _service;
        readonly List<BankEntry> _entries = new List<BankEntry>();
        internal string Id => Brand.Id;
        public IReadOnlyList<BankEntry> Entries { get; }
        public Money Balance { get; private set; }
        public Money DailyLimit { get; internal set; }
        public Money SpentToday { get; private set; }
        public Money Remaining => DailyLimit.Units == 0 ? Available
            : Money.FromUnits(Math.Max(0, DailyLimit.Units - SpentToday.Units));
        public Money Goal { get; internal set; }
        public bool Locked { get; internal set; }
        public bool ReviewRequired { get; internal set; }
        public bool Blocked => Locked || ReviewRequired;
        public string Status => Locked ? "已挂失" : ReviewRequired ? "待复核" : "正常";
        public int Revision { get; private set; }
        public string Staff => _service.Staff;
        public string Guidance
        {
            get
            {
                if (Locked) return "已暂停本行资金进出。确认安全后可解除挂失。";
                if (ReviewRequired) return Incident + "。请核对流水并提交柜员复核，原交易不会自动重试。";
                if (Active && Id == "dengta" && Balance < PlanAmount) return "余额低于预警线，请检查近期流水。";
                if (Active && Id == "wuyu") return "收款已暂停，恢复后才能存入和接收转账。";
                if (Active && Id == "shalou") return "本行已暂时止付，直到第 " + DueDay + " 天开盘。";
                if (Goal.Units > 0 && Balance >= Goal) return "储蓄目标已达成，可以设定新目标。";
                return "本行存款满 5,000 元按日结息（约 5% 年化），计入总资产；取出后可用于交易。";
            }
        }

        public string SpecialName => _service.Name;
        public string SpecialDescription => _service.Description;
        public string SpecialButton => Active ? (Id == "maitian" ? "查看到期日" : "停用服务") : _service.Button;
        public bool SpecialAmount => !Active && _service.Amount;
        public bool SpecialTarget => !Active && _service.Target;
        public string SpecialStatus
        {
            get
            {
                if (Id == "huisheng" && LastRecipient != null)
                    return "上次汇至" + LastRecipient.Brand.Name + "   " + LastTransfer.ToYuanString() + " 元";
                if (Active && Id == "dengta")
                    return (Balance < PlanAmount ? "余额偏低" : "余额正常") + "   预警线 " + PlanAmount.ToYuanString() + " 元";
                if (!Active) return Note.Length > 0 ? Note : "尚未使用";
                string amount = PlanAmount.Units > 0 ? "   " + PlanAmount.ToYuanString() + " 元" : "";
                string target = PlanTarget != null ? "   至 " + PlanTarget.Brand.Name : "";
                string due = DueDay > 0 ? "   第 " + DueDay + " 天开盘" : "";
                return "已启用" + amount + target + due + (Note.Length > 0 ? "   " + Note : "");
            }
        }

        public Money Available
        {
            get
            {
                if (Blocked || (Active && Id == "shalou")) return Money.Zero;
                if (Active && (Id == "qingpu" || Id == "maitian"))
                    return Money.FromUnits(Math.Max(0, Balance.Units - PlanAmount.Units));
                return Balance;
            }
        }

        internal bool Accepts => !Blocked && !(Active && Id == "wuyu");
        internal bool Active;
        internal int DueDay, Started;
        internal string Note = "", Incident = "";
        internal Money PlanAmount, PreviousNet, IncomingToday, MonthIn, MonthOut;
        internal BankVault PlanTarget, LastRecipient;
        internal Money LastTransfer;
        internal int FailedWithdrawals;
        int _month;
        uint _receipt;
        internal string Receipt => _receipt.ToString("X8");

        internal BankVault(BankBrand bank)
        {
            Brand = bank;
            _service = VaultService.For(bank.Id);
            Entries = _entries.AsReadOnly();
        }

        internal void BeginDay(int month)
        {
            PreviousNet = IncomingToday - SpentToday;
            SpentToday = IncomingToday = Money.Zero;
            FailedWithdrawals = 0;
            if (_month != month)
            {
                _month = month;
                MonthIn = MonthOut = Money.Zero;
            }
            Revision++;
        }

        internal void Record(int day, string title, Money delta = default)
        {
            Balance += delta;
            if (delta.Units > 0)
            {
                IncomingToday += delta;
                MonthIn += delta;
            }
            else if (delta.Units < 0)
            {
                SpentToday -= delta;
                MonthOut -= delta;
                FailedWithdrawals = 0;
            }
            if (_entries.Count >= 120) _entries.RemoveAt(0);
            _entries.Add(new BankEntry(day, title, delta, Balance));
            // Stable receipt number for the fictional ledger, independent of the machine or clock.
            if (delta.Units != 0 && Id == "lianshang")
            {
                unchecked
                {
                    _receipt = (_receipt ^ (uint)day) * 16777619u;
                    _receipt = (_receipt ^ (uint)delta.Units) * 16777619u;
                    _receipt = (_receipt ^ (uint)(delta.Units >> 32)) * 16777619u;
                    foreach (char ch in title) _receipt = (_receipt ^ ch) * 16777619u;
                }
            }
            Revision++;
        }

        internal void Stop(string note)
        {
            Active = false;
            PlanTarget = null;
            Started = DueDay = 0;
            PlanAmount = Money.Zero;
            Note = note;
        }
    }
}
