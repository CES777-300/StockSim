using System;
using System.Collections.Generic;
using StockSim.Core;
using UnityEngine.UIElements;

namespace StockSim.Unity
{
    public sealed partial class DutyDesk
    {
        enum Measure { Peak, Low, Close, Volume, Spread, Body, UpperShadow, LowerShadow }

        static string TaskName(Measure m) => m switch
        {
            Measure.Peak => "最高价最高",
            Measure.Low => "最低价最低",
            Measure.Close => "收盘价最高",
            Measure.Volume => "成交量最大",
            Measure.Spread => "高低价差最大",
            Measure.Body => "实体最长",
            Measure.UpperShadow => "上影线最长",
            _ => "下影线最长"
        };

        // Grade on the values the player can actually read, including rounded ties.
        static long Reading(Measure m, Candle c)
        {
            long high = c.High.RoundToFen().Units, low = c.Low.RoundToFen().Units;
            long open = c.Open.RoundToFen().Units, close = c.Close.RoundToFen().Units;
            return m switch
            {
                Measure.Peak => high,
                Measure.Low => low,
                Measure.Close => close,
                Measure.Volume => c.Volume,
                Measure.Spread => high - low,
                Measure.Body => Math.Abs(close - open),
                Measure.UpperShadow => high - Math.Max(open, close),
                _ => Math.Min(open, close) - low
            };
        }

        static string AsText(Measure m, long value) =>
            m == Measure.Volume ? value.ToString("N0") + " 股" : Money.FromUnits(value).ToYuanString() + " 元";

        List<Candle> NightWindow(out string source)
        {
            int count = 9 + _round;
            var bars = new List<Candle>();
            var history = _sim.DailyHistory;
            if (history.Count >= count)
            {
                source = _sim.Company.Name + "    /    日 K 回放";
                int start = (history.Count - count) * _round / (Rounds - 1);
                for (int i = start; i < start + count; i++) bars.Add(history[i]);
                return bars;
            }
            // New listings may have no completed bars. Use an explicitly labeled training reel.
            source = "练习数据    /    日 K 回放";
            int close = 1500;
            for (int i = 0; i < count; i++)
            {
                int open = close;
                close += _random.Range(-65, 66);
                bars.Add(new Candle {
                    IsDaily = true, TradingDayIndex = i, Open = Money.FromFen(open), Close = Money.FromFen(close),
                    High = Money.FromFen(Math.Max(open,close) + _random.Range(0,50)),
                    Low = Money.FromFen(Math.Min(open,close) - _random.Range(0,50)),
                    Volume = _random.Range(2000,9000)
                });
            }
            return bars;
        }

        void Night()
        {
            var bars = NightWindow(out string source);
            var tasks = _round < 2 ? new[] { _round == 0 ? Measure.Peak : Measure.Volume } :
                new[] { (Measure)_random.Range(0,4), _round == 2 ? Measure.Spread :
                    _round == 3 ? Measure.Body : (Measure)_random.Range(6,8) };
            var picks = new int[tasks.Length];
            var tabs = new Button[tasks.Length];
            var columns = new Button[bars.Count];
            int active = 0;
            Prompt(source, "点击图中整列标记。并列时任选一根，可点任务重新标记。");

            var targets = Desk.Box("duty-row");
            _stage.Add(targets);
            var board = Desk.Box("night-frame");
            var plot = new PriceChart { name = "shift-chart" };
            // [任务 09c] [任务 06a] 正式历史使用行情日历，练习数据沿用编号。
            if (_sim.DailyHistory.Count >= bars.Count)
                plot.SetReferenceClock(_sim.Clock.TradingDayIndex, _sim.Clock.Date);
            plot.SetWindow(bars.Count, false);
            plot.SetSeries(bars, null, false, bars[0].Open.Units, bars[bars.Count-1].Close.Units);
            plot.AddToClassList("night-plot");
            board.Add(plot);
            // Aligned to PriceChart's plot, excluding the axis labels on the right and below.
            var overlay = Desk.Box("night-columns");
            board.Add(overlay);
            _stage.Add(board);

            var probe = Desk.Text("", "night-facts");
            _stage.Add(probe);
            _stage.Add(Desk.Text("实体是开收盘之间的距离。上影线与下影线分别从实体两端延伸到最高价和最低价。", "duty-kicker"));

            bool Ready() => Array.TrueForAll(picks, i => i >= 0);
            var submit = Submit("提交巡查记录", Ready, () =>
            {
                bool pass = true;
                var notes = new List<string>();
                for (int t = 0; t < tasks.Length; t++)
                {
                    Measure m = tasks[t];
                    int best = picks[t];
                    for (int i = 0; i < bars.Count; i++)
                    {
                        long v = Reading(m,bars[i]), prev = Reading(m,bars[best]);
                        if (m == Measure.Low ? v < prev : v > prev) best = i;
                    }
                    string msg = TaskName(m) + "为 " + (best+1) + " 号，" + AsText(m,Reading(m,bars[best]));
                    if (best != picks[t])
                    {
                        pass = false;
                        msg += "（标记了 " + (picks[t]+1) + " 号）";
                    }
                    notes.Add(msg);
                }
                return (pass, string.Join("。", notes) + "。");
            });

            void Read(int i)
            {
                Candle c = bars[i];
                probe.text = (i+1).ToString("00") + " 号    开 " + c.Open.ToYuanString() + "    高 " + c.High.ToYuanString() +
                    "    低 " + c.Low.ToYuanString() + "    收 " + c.Close.ToYuanString() + "    量 " + c.Volume.ToString("N0") +
                    "       /       " + TaskName(tasks[active]).Substring(0, TaskName(tasks[active]).Length - 2) +
                    " " + AsText(tasks[active], Reading(tasks[active], c));
            }
            void Refresh(int index)
            {
                for (int t = 0; t < tabs.Length; t++)
                {
                    tabs[t].text = (t == 0 ? "A" : "B") + "    " + TaskName(tasks[t]) + "     /     " +
                        (picks[t] < 0 ? "等待标记" : (picks[t]+1) + " 号");
                    tabs[t].EnableInClassList("is-on", active == t);
                }
                for (int i = 0; i < columns.Length; i++)
                {
                    string flag = (picks[0] == i ? "A" : "") + (picks.Length > 1 && picks[1] == i ? "B" : "");
                    columns[i].EnableInClassList("marked", flag != "");
                    columns[i].text = flag;
                }
                Read(index);
                submit.SetEnabled(Ready());
            }
            for (int t = 0; t < tasks.Length; t++)
            {
                int n = t;
                picks[n] = -1;
                tabs[n] = Desk.Action("", () => { active = n; Refresh(Math.Max(0, picks[n])); }, "night-target");
                tabs[n].name = "night-target-" + n;
                targets.Add(tabs[n]);
            }
            for (int i = 0; i < columns.Length; i++)
            {
                int n = i;
                var button = Desk.Action("", () =>
                {
                    picks[active] = n;
                    int empty = Array.IndexOf(picks,-1);
                    if (empty >= 0) active = empty;
                    Refresh(n);
                }, "night-bar");
                button.name = "night-bar-" + n;
                button.RegisterCallback<PointerEnterEvent>(_ => Read(n));
                button.RegisterCallback<FocusInEvent>(_ => Read(n));
                // [任务 09c] 编号与图柱是同一点击区域。
                var number = Desk.Text((n+1).ToString("00"), "night-number");
                number.pickingMode = PickingMode.Ignore;
                button.Add(number);
                columns[n] = button;
                overlay.Add(button);
            }
            Refresh(0);
        }
    }
}
