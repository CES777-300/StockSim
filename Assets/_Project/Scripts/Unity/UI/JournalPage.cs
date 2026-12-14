using System;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    public sealed class JournalPage
    {
        public readonly ScrollView Root = new ScrollView();

        public JournalPage() { Desk.Center(Root); }

        public void Show(GameSimulation sim, Action<ICommand> run)
        {
            Root.Clear();
            Root.Add(Desk.Text("调查与交易手记", "headline"));
            if (sim.Chapter != null)
                Root.Add(Desk.Text(sim.Chapter.Title + "    /    第 " + sim.RunDay + " 天    " + sim.Chapter.Intro, "hint"));
            if (sim.Investigation)
            {
                var card = Desk.Box("card");
                card.Add(Desk.Text("收购疑云    /    " + sim.CaseCompany, "section"));
                card.Add(Desk.Text("远帆集团会签署收购协议吗？第一天 10:05 出现传闻，第三天有独立核验。第五天 10:30 揭晓，之前可提交一次判断。", "hint"));
                foreach (NewsEvent item in sim.Clues)
                {
                    card.Add(Desk.Text(NewsPage.Stamp(item), "eyebrow"));
                    card.Add(Desk.Text(item.Headline));
                }
                if (sim.Clues.Count > 0 && sim.Clues.Count < 4 && !sim.Verdict.HasValue)
                {
                    var choices = Desk.Box("row");
                    choices.Add(Desk.Action("判断为真", () => run(new VerdictCommand(true))));
                    choices.Add(Desk.Action("判断为假", () => run(new VerdictCommand(false))));
                    card.Add(choices);
                }
                string verdict = sim.Verdict.HasValue ? sim.VerdictAt + (sim.Verdict.Value ? "    你认为会签约" : "    你认为不会签约") : "尚未提交";
                if (sim.Clues.Count >= 4)
                    verdict += !sim.Verdict.HasValue ? "    已结案" : sim.Solved ? "    核验正确" : "    与最终公告不符";
                card.Add(Desk.Text(verdict, "section"));
                Root.Add(card);
            }
            Root.Add(Desk.Text("每日收盘    /    账户净值", "section"));
            if (sim.ClosingEquity.Count == 0) Root.Add(Desk.Text("首次收盘后生成记录。", "hint"));
            else Root.Add(EquityHistory(sim));
            for (int i = sim.ClosingEquity.Count - 1; i >= Math.Max(0, sim.ClosingEquity.Count - 5); i--)
            {
                Money previous = i > 0 ? sim.ClosingEquity[i-1] : sim.StartingCash;
                Root.Add(Desk.Text("第 " + (i+1) + " 日     " + sim.ClosingEquity[i].ToYuanString()
                    + " 元      资产变化  " + (sim.ClosingEquity[i] - previous).ToSignedYuanString()));
            }
            Root.Add(Desk.Text("成交记录    /    " + sim.Trades.Count + " 笔", "section"));
            if (sim.Trades.Count == 0) Root.Add(Desk.Text("成交后将记录当时的价格、费用和此前最近一条相关消息。", "hint"));
            int next = sim.Trades.Count - 1;
            Button more = null;
            more = Desk.Action("显示更早的记录", LoadMore);
            void LoadMore()
            {
                int stop = Math.Max(-1, next - 30);
                for (; next > stop; next--)
                {
                    Fill fill = sim.Trades[next];
                    var entry = Desk.Box("card");
                    entry.Add(Desk.Text(fill.DateText + "   " + (fill.MinuteOfDay / 60).ToString("00") + ":" +
                        (fill.MinuteOfDay % 60).ToString("00") + "     " + sim.FindBook(fill.Ticker).Name +
                        (fill.Side == Side.Buy ? "   买入 " : "   卖出 ") + fill.Quantity + " × " + fill.Price.ToYuanString() +
                        "    费用 " + fill.Fee.ToYuanString()));
                    if (fill.DayClose.HasValue)
                    {
                        var close = fill.DayClose.Value;
                        var delta = DayReview.HoldToClose(fill, close);
                        entry.Add(Desk.Text("当日收盘 " + close.ToYuanString() + (fill.Side == Side.Buy
                            ? "    持有到收盘的价差扣费后 " : "    相对持有到收盘的差额扣费后 ") + delta.ToSignedYuanString() + " 元"));
                    }
                    entry.Add(Desk.Text(fill.Context ?? "成交前当日暂无相关消息。", "hint"));
                    Root.Add(entry);
                }
                more.RemoveFromHierarchy();
                if (next >= 0) Root.Add(more);
            }
            LoadMore();
        }

        static VisualElement EquityHistory(GameSimulation sim)
        {
            var card = Desk.Box("card");
            var line = new VisualElement();
            line.style.height = 110;
            line.style.flexShrink = 0;
            var caption = Desk.Text("", "hint");
            var history = sim.ClosingEquity;
            int end = history.Count;
            int start = Math.Max(0, end - 60);
            int cursor = end;
            Money Value(int i) => i == 0 ? sim.StartingCash : history[i-1];
            long min = Value(start).Units, max = min;
            for (int i = start + 1; i <= end; i++)
            {
                min = Math.Min(min, Value(i).Units);
                max = Math.Max(max, Value(i).Units);
            }
            string Day(int i) => i == 0 ? "开局" : "第 " + i + " 日";
            void Select(int day)
            {
                cursor = day;
                caption.text = Day(start) + " 至 " + Day(end) + "     /     " + Day(day) + "   " + Value(day).ToYuanString()
                    + " 元    较开局 " + (Value(day) - sim.StartingCash).ToSignedYuanString() + " 元    ·    移动鼠标查看";
                line.MarkDirtyRepaint();
            }
            line.generateVisualContent += context =>
            {
                var p = context.painter2D;
                float w = line.contentRect.width, h = line.contentRect.height;
                if (w <= 12 || h <= 12) return;
                float X(int i) => 6 + (w - 12) * (i - start) / (end - start);
                float Y(int i) => min == max ? h / 2 : 6 + (h - 12) * (max - Value(i).Units) / (max - min);
                p.lineWidth = 1;
                p.strokeColor = new Color32(59, 59, 59, 255);
                p.BeginPath();
                for (int i = 0; i < 3; i++)
                {
                    float y = 6 + i * (h - 12) / 2;
                    p.MoveTo(new Vector2(0, y));
                    p.LineTo(new Vector2(w, y));
                }
                p.MoveTo(new Vector2(X(cursor), 0));
                p.LineTo(new Vector2(X(cursor), h));
                p.Stroke();
                p.lineWidth = 2;
                p.strokeColor = Desk.Accent;
                p.BeginPath();
                p.MoveTo(new Vector2(X(start), Y(start)));
                for (int i = start + 1; i <= end; i++) p.LineTo(new Vector2(X(i), Y(i)));
                p.Stroke();
                p.fillColor = Desk.Ink;
                p.BeginPath();
                p.Arc(new Vector2(X(cursor), Y(cursor)), 4, 0, 360);
                p.Fill();
            };
            line.RegisterCallback<PointerMoveEvent>(evt =>
            {
                float ratio = Mathf.Clamp01((evt.localPosition.x - 6) / Mathf.Max(1, line.contentRect.width - 12));
                Select(start + Mathf.RoundToInt((end - start) * ratio));
            });
            line.RegisterCallback<PointerLeaveEvent>(_ => Select(end));
            Select(end);
            card.Add(line);
            card.Add(caption);
            return card;
        }
    }
}
