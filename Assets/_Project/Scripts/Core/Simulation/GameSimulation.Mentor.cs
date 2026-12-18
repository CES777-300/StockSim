using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    public readonly struct AutomaticClose
    {
        public readonly string Ticker, Reason;
        // 被清算的原仓数量。空仓为负，方便从日初持仓逐笔还原敞口。
        public readonly int Quantity;
        public readonly Money Price, Fee, NetPnl;

        public AutomaticClose(string ticker, string reason, int quantity, Money price, Money fee, Money netPnl)
        {
            Ticker = ticker;
            Reason = reason;
            Quantity = quantity;
            Price = price;
            Fee = fee;
            NetPnl = netPnl;
        }
    }

    public enum ReceiptResult { Profit, PriceLoss, Fees, Flat }

    public sealed partial class GameSimulation
    {
        // 只在真实成交或清仓时结转。与账户净值、现金流水和收盘价对照三个口径独立。
        readonly Dictionary<string, long> _unmatchedFees = new Dictionary<string, long>();
        readonly List<AutomaticClose> _automaticCloses = new List<AutomaticClose>();
        int _automaticDay = -1, _firstAuditDay = -1;
        readonly List<string> _careerLog = new List<string>();
        // 林澈记得你被退回过几次回单。反馈随次数升级，不再每次都是同一句模板。
        int _receiptMisses;
        public IReadOnlyList<string> CareerLog => _careerLog;
        public Money MentorProfit { get; private set; }
        public Fill MentorReceipt { get; private set; }
        public int MentorReviews { get; private set; }
        public bool MentorGraduated { get; private set; }
        public bool CareerProjects => CampaignV3 && !Hardcore && Chapter == null;
        public IReadOnlyList<AutomaticClose> AutomaticClosesToday => _automaticDay == _day
            ? (IReadOnlyList<AutomaticClose>)_automaticCloses : Array.Empty<AutomaticClose>();

        public Money AutomaticPnlToday
        {
            get
            {
                var total = Money.Zero;
                foreach (var item in AutomaticClosesToday) total += item.NetPnl;
                return total;
            }
        }

        void LogCareer(string message)
        {
            _careerLog.Add(_date + "  " + Clock.TimeText + "    " + message);
        }

        internal void RecordClosedPnl(Fill fill, int before, long previousCost)
        {
            if (!_live) return;
            _unmatchedFees.TryGetValue(fill.Ticker, out long fees);
            if (before == 0 || (before > 0) == (fill.Side == Side.Buy))
            {
                // 司法清零后重开同一品种，从零开始累计费用。
                _unmatchedFees[fill.Ticker] = (before == 0 ? 0 : fees) + fill.Fee.Units;
                return;
            }

            // 与持仓簿按相同数量结转。先取整商可避免大仓位相乘溢出，最后一笔拿走余数。
            int size = Math.Abs(before);
            long part = (fees / size) * fill.Quantity + (fees % size) * fill.Quantity / size;
            if (size == fill.Quantity) _unmatchedFees.Remove(fill.Ticker);
            else _unmatchedFees[fill.Ticker] = fees - part;
            Money value = fill.Price * fill.Quantity;
            Money cost = Money.FromUnits(previousCost - Account.Position.CostUnits);
            Money gross = before > 0 ? value - cost : cost - value;
            fill.OpeningFee = Money.FromUnits(part);
            fill.ClosedPnl = gross - fill.OpeningFee - fill.Fee;
            MentorProfit += fill.ClosedPnl.Value;
            if (CareerProjects && MentorReceipt == null && MentorReviews < 2 && _day > _firstAuditDay)
                MentorReceipt = fill;
        }

        void RecordAutomaticClose(string ticker, Position position, Money price, Money fee, string reason)
        {
            if (!_live || position.Quantity == 0) return;
            if (_automaticDay != _day)
            {
                _automaticCloses.Clear();
                _automaticDay = _day;
            }
            _unmatchedFees.TryGetValue(ticker, out long fees);
            _unmatchedFees.Remove(ticker);
            Money net = position.UnrealizedPnl(price) - Money.FromUnits(fees) - fee;
            _automaticCloses.Add(new AutomaticClose(ticker, reason, position.Quantity, price, fee, net));
            MentorProfit += net;
            LogCareer(reason + "    " + ticker + "    已实现 " + net.ToSignedYuanString() + " 元，不占导师复核名额。");
        }

        public static ReceiptResult ClassifyReceipt(Fill fill)
        {
            Money net = fill.ClosedPnl.Value;
            if (net > Money.Zero) return ReceiptResult.Profit;
            if (net == Money.Zero) return ReceiptResult.Flat;
            return net + fill.OpeningFee + fill.Fee < Money.Zero ? ReceiptResult.PriceLoss : ReceiptResult.Fees;
        }

        public static string ReceiptLabel(ReceiptResult result)
        {
            switch (result)
            {
                case ReceiptResult.Profit: return "扣费后盈利";
                case ReceiptResult.Flat: return "扣费后持平";
                case ReceiptResult.PriceLoss: return "价差已亏损";
                default: return "费用让盈亏转负";
            }
        }

        public bool CanGraduate => CareerProjects && !MentorGraduated && MentorReviews >= 2
            && MentorProfit >= GoalProfit && MentorProfit > Money.Zero;

        public string MentorHint
        {
            get
            {
                if (!CareerProjects || MentorGraduated)
                    return (MentorGraduated ? "导师 · 已转正  " : "") + "已实现 " + MentorProfit.ToSignedYuanString();
                if (MentorReceipt != null) return "导师 · 生涯复核 " + MentorReceipt.Ticker;
                if (CanGraduate) return "导师 · 去生涯签收转正函";
                if (MentorReviews == 2) return "导师 · 净利还差 " + (GoalProfit - MentorProfit).ToYuanString();
                if (MentorReviews == 1) return "导师 · 跨日复核第二笔平仓";
                return Trades.Count == 0 ? "导师 · 等待首笔成交" : "导师 · 等待首笔自主平仓";
            }
        }

        public string MentorNext
        {
            get
            {
                if (!CareerProjects) return "只计已平仓损益，并扣除开仓和平仓费用。";
                if (MentorGraduated) return "林澈已把你列入带教名单。去「人物委托」接手新人的第一本错单簿。";
                if (MentorReceipt != null) return "去「生涯」复核 " + MentorReceipt.DateText + " 的 " + MentorReceipt.Ticker
                    + " 回单。先看价差，再把开仓和平仓费用加在一起。";
                if (CanGraduate) return "两份回单已复核，累计平仓净利达到要求。去「生涯」签收转正函，解锁导师委托。";
                if (MentorReviews == 2) return "两份回单都已核对。累计平仓净利达到 " + GoalProfit.ToYuanString() + " 元后可转正。";
                if (MentorReviews == 1) return "首份回单已核对。从下一个交易日开始，第二份自主平仓回单将交给你复核。";
                return Trades.Count == 0 ? "完成一笔成交。只有成交后再平仓，导师才会收到可复核的回单。"
                    : "首笔成交已登记。等你自主平掉一部分仓位，再去「生涯」复核这笔成交的费用。";
            }
        }

        public string MentorReview
        {
            get
            {
                int count = 0;
                Money total = Money.Zero;
                Fill last = null;
                foreach (var fill in TodayFills)
                {
                    if (!fill.ClosedPnl.HasValue) continue;
                    count++;
                    total += fill.ClosedPnl.Value;
                    last = fill;
                }
                string text = last == null
                    ? (TodayFills.Count == 0 ? "今日无成交，工资和存取款不计入导师进度。" : "今日只有开仓，浮动盈亏还未实现。")
                    : "自主平仓 " + count + " 笔，净额 " + total.ToSignedYuanString() + " 元。最后一笔 "
                        + last.Ticker + " " + ReceiptLabel(ClassifyReceipt(last)) + "，开平费用合计 "
                        + (last.Fee + last.OpeningFee).ToYuanString() + " 元。";
                if (AutomaticClosesToday.Count > 0) text += " 另有自动清仓 " + AutomaticPnlToday.ToSignedYuanString() + " 元。";
                return text + " 累计已实现 " + MentorProfit.ToSignedYuanString() + " 元。";
            }
        }

        CommandResult ReviewReceipt(int ticket, int answer)
        {
            var fill = MentorReceipt;
            if (fill == null || fill.Id != ticket || answer < 0 || answer > (int)ReceiptResult.Flat)
                return CommandResult.Fail("回单已变更，请重新核对。");
            var result = ClassifyReceipt(fill);
            string entry = "复核 " + fill.Ticker + " #" + fill.Id + "    选择「" + ReceiptLabel((ReceiptResult)answer)
                + "」，开平费用 " + (fill.Fee + fill.OpeningFee).ToYuanString() + " 元，净损益 "
                + fill.ClosedPnl.Value.ToSignedYuanString() + " 元。";
            if ((ReceiptResult)answer != result)
            {
                _receiptMisses++;
                string feedback = entry + (_receiptMisses == 1
                    ? "林澈退回了回单，请对照价差和费用重新判断。"
                    : _receiptMisses == 2
                        ? "林澈在回单边上写：第二次退回了。先算价差，再依次减去开仓费和平仓费，顺序别反。"
                        : "林澈把你前 " + (_receiptMisses - 1) + " 次退回的回单一起放在桌上：还是同一个错。价差减两笔费用，算完再交。");
                LogCareer(feedback);
                return CommandResult.Success(feedback);
            }
            if (MentorReviews == 0) _firstAuditDay = _day;
            MentorReviews++;
            MentorReceipt = null;
            LogCareer(entry + "已通过第 " + MentorReviews + " 次复核" +
                (_receiptMisses > 0 ? "，退回 " + _receiptMisses + " 次后改正" : "") + "。");
            return CommandResult.Success(MentorNext);
        }

        CommandResult Graduate()
        {
            if (!CanGraduate) return CommandResult.Fail("尚未完成转正条件，或已领取转正函。");
            MentorGraduated = true;
            string text = "林澈签发转正函，已实现净利 " + MentorProfit.ToYuanString() + " 元。声望 +10，解锁「新人的错单簿」。";
            LogCareer(text);
            return CommandResult.Success(text);
        }
    }
}
