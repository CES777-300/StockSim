using System.Text;
using StockSim.Core;

namespace StockSim.Unity
{
    public sealed partial class MarketSession
    {
        string DailyReport()
        {
            var review = _sim.BuildReview();
            var body = new StringBuilder();
            string Change(Money sum) => sum.ToSignedYuanString();
            void Line(string value)
            {
                if (!string.IsNullOrWhiteSpace(value)) body.AppendLine(value);
            }
            if (_sim.Chapter != null)
            {
                var ch = _sim.Chapter;
                Line(ch.Title + "    /    第 " + _sim.RunDay + " / " + ch.Days + " 日    " + _sim.ChapterOutcome);
                if (_sim.Finished)
                {
                    Line(_sim.ReachedTarget ? ch.Win : _sim.ChapterOutcome.Contains("保底") ? "保住了财务底线，完整结局还缺下列条件。" : ch.Loss);
                    Line(_sim.EraEpilogue);
                }
                foreach (var item in _sim.ChapterGoals)
                {
                    string detail = (item.Met ? "已达成" : _sim.Finished ? "未达成" : "待完成") + "    " + item.Title +
                        "    " + item.Current + "    " + item.Required + (item.Met ? "" : "    " + item.Reason);
                    Line(item.Met ? "<color=#A0D6C0>" + detail + "</color>" : "<color=#FFD48B><b>" + detail + "</b></color>");
                }
                Line(_sim.StorySummary);
                body.AppendLine();
            }
            Line((_sim.FinishedEarly ? "提前结算    " + _sim.Clock.TimeText : "今日净值") + "    " +
                review.OpeningEquity.ToYuanString() + "  →  " + review.ClosingEquity.ToYuanString() +
                " 元    变化 " + Change(review.NetChange) + " 元");
            Line("市场损益 " + Change(review.MarketChange) + "    职业、委托与奖金 " + Change(review.ExternalIncome) +
                 "    利息及其他变动 " + Change(review.OtherChange));
            Line("市场损益含原仓变动 " + Change(review.CarryChange) + "、成交对照 " + Change(review.TotalHoldToClosePnl)
                + "、自动清仓对照 " + Change(review.AutomaticComparison) + "。已扣当日成交费用 " + review.FillFees.ToYuanString() + " 元。");
            if (_sim.Chapter == null || review.Outcomes.Count > 0 || _sim.AutomaticClosesToday.Count > 0) Line(_sim.MentorReview);
            if (_sim.Chapter == null) Line(_sim.MentorNext);
            Line(_sim.ProjectReminder);
            if (review.Attribution.Count > 0 && _sim.TodayMinutes.Count > 0)
            {
                Line("\n涨跌来源    /    主要推力与阻力");
                foreach (var note in review.Attribution) Line(note);
                Line("按每分钟的实际模型输入折算。波动与约束包括随机波动、价格限制、取整和盘外变动。");
            }
            if (_sim.Investigation && _sim.Clues.Count > 0)
            {
                Line("\n调查    /    " + _sim.CaseTitle);
                if (_sim.Clues.Count >= 4) Line(_sim.CaseReview);
                else Line(_sim.CaseWaived ? "已放弃判断。" : _sim.Verdict.HasValue ? "已提交，等待公告。" :
                    "已收到 " + _sim.Clues.Count + " 份材料，第 " + _sim.CaseVerdictDay + " 日 " + _sim.CaseDeadlineText + " 截稿。");
            }
            foreach (var issue in _sim.ReadOutlook())
            {
                if (!issue.Published || issue.DueDay != _sim.Clock.TradingDayIndex) continue;
                var note = _sim.OutlookMark(issue.Key);
                if (!note.Follow && note.Text.Length == 0) continue;
                Line("\n前瞻回看    /    " + issue.Title);
                if (note.Text.Length > 0) Line("当时记录    " + note.Text.Replace("<", "＜").Replace(">", "＞"));
                Line("对照结果    " + issue.Result);
                for (int i = 0; i < issue.Clippings.Count && i < 3; i++) Line("材料    " + issue.Clippings[i]);
                if (issue.Clippings.Count > 3) Line("其余 " + (issue.Clippings.Count - 3) + " 份材料收在「手记 / 前瞻回看」。");
                Line(MentorComment(issue, note));
            }
            Line("\n逐笔对照    /    " + (_sim.FinishedEarly ? "以结算时刻的报价为准" : "以各自收盘价为准"));
            if (review.Outcomes.Count == 0) Line("今天没有主动成交。");
            else Line("买入对比持有至收盘，卖出对比继续持有。平仓净利按历史成本计算，不能再加到净值变化中。");
            foreach (var trade in review.Outcomes)
                Line(_sim.FinishedEarly ? trade.Text.Replace("拿到收盘", "持有至结算") : trade.Text);
            foreach (var item in _sim.AutomaticClosesToday)
                Line(item.Reason + "    " + item.Ticker + "    已实现 " + Change(item.NetPnl) + " 元");
            return body.ToString().TrimEnd();
        }

        // 导师记得你写过什么：留下过判断的，批注引用你自己的话追问；没留判断的才给通用建议。
        static string MentorComment(OutlookIssue issue, OutlookNote note)
        {
            string recall = note.Text.Length > 0
                ? "你在 " + note.WrittenAt + " 写下「" + Abbrev(note.Text.Replace("<", "＜").Replace(">", "＞")) + "」。"
                : "这一次你没有留下判断。";
            string follow;
            switch (issue.Category)
            {
                case "政策":
                    follow = note.Text.Length > 0
                        ? "对照结果：是报道数量改变了你的判断，还是口径？把答案记到下期。"
                        : "统计只反映报道数量。下期选一家公司，对照政策实施日期与它的成本变化。";
                    break;
                case "财报":
                    follow = note.Text.Length > 0
                        ? "结果与你的判断一致吗？不一致时，回看是哪份材料被高估了。"
                        : "报告解释了利润变化，仍需核实是否来自一次性收入。下一次对比同一公司的两期利润。";
                    break;
                case "行业":
                    follow = note.Text.Length > 0
                        ? "你的判断命中了吗？给每条材料补上交付时间和金额，下期再比较。"
                        : "订单条数无法说明规模。下期给每条材料补上交付时间和金额，再比较需求。";
                    break;
                default:
                    follow = "回看哪份材料改变了你的判断。公告只核实了这一件事，不能解释当日所有波动。";
                    break;
            }
            return "导师批注    " + recall + follow;
        }

        static string Abbrev(string text) => text.Length <= 36 ? text : text.Substring(0, 36) + "…";
    }
}
