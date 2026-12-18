using System;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    public sealed class JournalPage
    {
        public readonly ScrollView Root = new ScrollView();

        int _tab, _selected = -1, _priorClues;
        GameSimulation _session;
        readonly string[] _tabs = { "调查档案", "成交日记", "净值轨迹", "前瞻回看", "人物与委托" };

        public JournalPage()
        {
            Root.name = "journal";
            // [任务 12] 扩展手记宽度至 1420，减少两侧大面积无效黑边
            Desk.Center(Root, 1420);
        }

        public void Show(GameSimulation sim, Action<ICommand> run)
        {
            if (sim != _session)
            {
                _session = sim;
                _priorClues = 0;
                _tab = sim.Investigation ? 0 : 1;
                _selected = -1;
            }
            if (sim.Clues.Count > _priorClues)
            {
                _priorClues = sim.Clues.Count;
                _selected = Math.Min(2, _priorClues - 1);
                if (sim.CaseDue) _tab = 0;
            }
            Root.Clear();
            var tabs = Desk.Box("journal-tabs");
            tabs.Add(Desk.Text("手记", "mission-section"));
            for (int i = 0; i < _tabs.Length; i++)
            {
                if (i == 0 && !sim.Investigation) continue;
                int index = i;
                var key = Desk.Action(_tabs[i], () =>
                {
                    _tab = index;
                    Show(sim, run);
                    Root.scrollOffset = Vector2.zero;
                }, "btn");
                key.name = "journal-tab-" + i;
                key.EnableInClassList("is-on", i == _tab);
                tabs.Add(key);
            }
            Root.Add(tabs);
            switch (_tab)
            {
                case 0: Investigation(sim, run); return;
                case 1: Trades(sim); return;
                case 2: Equity(sim); return;
                case 3: Notes(sim); return;
                case 4:
                    if (sim.Chapter != null) Root.Add(Desk.Text(sim.StorySummary, "mission-copy"));
                    else Root.Add(Desk.Text(sim.MentorNext, "mission-copy"));
                    if (sim.CareerLog.Count == 0) Root.Add(Desk.Text("完成委托、复核回单或更正稿件后，相关人物的回复会留在这里。", "hint"));
                    for (int i = sim.CareerLog.Count - 1; i >= 0; i--) Root.Add(Desk.Text(sim.CareerLog[i], "mission-goal"));
                    return;
            }
        }

        void Investigation(GameSimulation sim, Action<ICommand> run)
        {
            Root.Add(Desk.Text(sim.CaseTitle + "    /    " + sim.CaseCompany, "mission-section"));
            Root.Add(Desk.Text(sim.CaseQuestion, "mission-question"));
            var board = Desk.Box("case-board");
            var rail = Desk.Box("case-rail");
            board.Add(rail);
            var detail = Desk.Box("case-document");
            board.Add(detail);
            Root.Add(board);
            string[] types = { "首份线索", "核验规则", "独立材料" };
            string[] release = { sim.CasePlanText(0), sim.CasePlanText(1), sim.CasePlanText(2) };
            string[] tags = { "未标记", "支持", "存疑" };
            int count = Math.Min(3, sim.Clues.Count);
            // [任务 09a/12] 只汇总已经公开的线索，显示个人标注和下一次核验时间。
            var summary = Desk.Box("case-timeline");
            board.Add(summary);
            int support = 0, doubt = 0;
            for (int i = 0; i < count; i++)
            {
                if (sim.EvidenceAt(i) == EvidenceStance.Supports) support++;
                if (sim.EvidenceAt(i) == EvidenceStance.Disputes) doubt++;
            }
            summary.Add(Desk.Text("取证进度     " + count + " / 3", "case-head"));
            for (int i = 0; i < types.Length; i++)
            {
                var stage = Desk.Text(release[i] + "    " + types[i] + (i < count ? "  ·  已公开" : "  ·  待公开"), "case-step");
                stage.EnableInClassList("released", i < count);
                summary.Add(stage);
            }
            summary.Add(Desk.Text("个人标注", "section"));
            summary.Add(Desk.Text("支持 " + support + "     存疑 " + doubt + "     未标记 " + (count - support - doubt), "copy"));
            summary.Add(Desk.Text("标注仅供整理材料，结论需要单独提交。", "case-compare"));
            for (int i = 0; i < types.Length; i++)
            {
                int index = i;
                string state = i < count ? tags[(int)sim.EvidenceAt(i)] : "待公开";
                var file = Desk.Action("0" + (i + 1) + "    " + types[i] + "     " + state + "\n" + release[i],
                    () => { _selected = index; Show(sim, run); }, "case-folder");
                file.name = "evidence-" + i;
                file.SetEnabled(i < count);
                file.EnableInClassList("is-on", _selected == i);
                rail.Add(file);
            }
            if (count == 0)
            {
                detail.Add(Desk.Text("等待首份材料", "case-head"));
                detail.Add(Desk.Text(sim.CasePlanText(0) + " 收到线索。后续可以把不同来源标为「支持」或「存疑」，标记不影响正式结论。", "case-body"));
            }
            else
            {
                _selected = Mathf.Clamp(_selected, 0, count-1);
                var item = sim.Clues[_selected];
                detail.Add(Desk.Text(types[_selected] + "    /    " + NewsPage.Stamp(item), "case-head"));
                detail.Add(Desk.Text(item.Headline, "case-body"));
                if (count >= 2 && _selected != 1)
                    detail.Add(Desk.Text("核对依据    " + sim.Clues[1].Headline, "case-compare"));
                if (count >= 2) detail.Add(Desk.Text(sim.CaseGuide, "case-compare"));
                if (sim.CaseOpen)
                {
                    var tools = Desk.Box("journal-tabs");
                    for (int i = 0; i < tags.Length; i++)
                    {
                        var stance = (EvidenceStance)i;
                        var mark = Desk.Action(i == 0 ? "清除标记" : tags[i], () =>
                        {
                            sim.MarkEvidence(_selected, stance);
                            Show(sim, run);
                        }, "case-mark");
                        mark.name = "evidence-mark-" + i;
                        mark.EnableInClassList("is-on", sim.EvidenceAt(_selected) == stance);
                        tools.Add(mark);
                    }
                    detail.Add(tools);
                }
            }
            string verdict = sim.CaseWaived ? "已放弃本期调查" : sim.Verdict.HasValue
                ? sim.VerdictAt + (sim.Verdict.Value ? "    你判断为真" : "    你判断为假")
                : sim.Clues.Count >= 4 ? "未提交" : "第 " + sim.CaseVerdictDay + " 日 " + sim.CaseDeadlineText + " 截稿    /    结论只能提交一次";
            Root.Add(Desk.Text(verdict, "mission-section"));
            if (sim.Clues.Count >= 4)
            {
                Root.Add(Desk.Text(sim.Clues[3].Headline, "mission-copy"));
                Root.Add(Desk.Text(sim.CaseReview, "mission-goal"));
            }
            else if (sim.CaseOpen)
            {
                var choices = Desk.Box("mission-actions");
                foreach (bool yes in new[] { true, false })
                {
                    var button = Desk.Action(yes ? "判断为真" : "判断为假", () =>
                    {
                        Desk.Modal(Root, close =>
                        {
                            var pane = Desk.Box("dialog");
                            pane.Add(Desk.Text(sim.CaseQuestion, "mission-section"));
                            pane.Add(Desk.Text("你选择了「" + (yes ? "真" : "假") + "」。提交后将锁定所有材料和判断。", "mission-copy"));
                            // [任务 09c] 提交弹窗按钮右对齐紧凑排列
                            var footer = Desk.Box("dialog-actions");
                            footer.Add(Desk.Action("继续核对", close, "more-link"));
                            var send = Desk.Action("确认提交", () => { close(); run(new VerdictCommand(yes)); }, "primary");
                            send.name = "verdict-submit";
                            footer.Add(send);
                            pane.Add(footer);
                            return pane;
                        });
                    }, "btn");
                    button.name = yes ? "verdict-yes" : "verdict-no";
                    choices.Add(button);
                }
                Root.Add(choices);
            }
        }

        void Notes(GameSimulation sim)
        {
            int count = 0;
            foreach (var issue in sim.ReadOutlook())
            {
                var note = sim.OutlookMark(issue.Key);
                if (!note.Follow && note.Text.Length == 0) continue;
                count++;
                var card = Desk.Box("card");
                card.Add(Desk.Text(issue.Title + "    /    " + issue.Due, "mission-section"));
                if (note.Text.Length > 0)
                {
                    var userText = Desk.Text(note.WrittenAt + "    " + note.Text, "mission-copy");
                    userText.enableRichText = false;
                    card.Add(userText);
                }
                foreach (var clip in issue.Clippings) card.Add(Desk.Text(clip, "mission-copy"));
                card.Add(Desk.Text(issue.Published ? issue.Result : "等待披露", "mission-goal"));
                Root.Add(card);
            }
            if (count == 0) Root.Add(Desk.Text("在「前瞻」关注事件或写下判断，公开材料和结果会在这里汇总。", "mission-copy"));
        }

        void Equity(GameSimulation sim)
        {
            Root.Add(Desk.Text("每日收盘    /    账户净值", "section"));
            if (sim.ClosingEquity.Count == 0) Root.Add(Desk.Text("首次收盘后生成记录。", "hint"));
            else Root.Add(EquityHistory(sim));
            for (int i = sim.ClosingEquity.Count - 1; i >= Math.Max(0, sim.ClosingEquity.Count - 5); i--)
            {
                Money previous = i > 0 ? sim.ClosingEquity[i-1] : sim.StartingCash;
                Root.Add(Desk.Text("第 " + (i+1) + " 日     " + sim.ClosingEquity[i].ToYuanString()
                    + " 元      资产变化  " + (sim.ClosingEquity[i] - previous).ToSignedYuanString()));
            }
        }

        void Trades(GameSimulation sim)
        {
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
                    if (fill.ClosedPnl.HasValue) entry.Add(Desk.Text("已实现损益    " + fill.ClosedPnl.Value.ToSignedYuanString() +
                        " 元    已扣开仓分摊费用 " + fill.OpeningFee.ToYuanString() + " 元和本次平仓费用。", "mission-copy"));
                    var memo = new TextField { name = "trade-note-" + fill.Id, maxLength = OutlookNote.MaxLength };
                    memo.AddToClassList("bare-field");
                    memo.textEdition.placeholder = "当时为什么下单？写下理由，下次读档时回看。";
                    memo.SetValueWithoutNotify(sim.TradeNote(fill.Id));
                    memo.RegisterValueChangedCallback(e => sim.WriteTradeNote(fill.Id, e.newValue));
                    entry.Add(memo);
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
