using System;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    public sealed class DutyDesk
    {
        readonly GameSimulation _sim;
        readonly Action<ICommand> _run;
        readonly Action _close;
        readonly VisualElement _dialog = Desk.Box("dialog");
        readonly VisualElement _stage = new VisualElement();
        readonly Label _step = Desk.Text("", "eyebrow");
        readonly string _job;
        readonly PropFirm _exam;
        int _round, _right;
        PcgRandom _random;
        const int Rounds = 5;

        public static void Open(VisualElement origin, GameSimulation sim, Action<ICommand> run, PropFirm exam = null)
        {
            Desk.Modal(origin, close => new DutyDesk(sim, run, close, exam)._dialog);
        }

        DutyDesk(GameSimulation sim, Action<ICommand> run, Action close, PropFirm exam)
        {
            _sim = sim;
            _run = run;
            _close = close;
            _exam = exam;
            _job = exam == null ? sim.Comeback.Job.Id : "exam";
            _random = new PcgRandom(MarketBooks.MixSeed(sim.Seed, _job) ^ (ulong)sim.Clock.TradingDayIndex);
            _dialog.style.width = 850;
            _dialog.Add(_step);
            _dialog.Add(Desk.Text(exam != null ? exam.Name + "    /    笔试" : sim.Comeback.Job.Name, "headline"));
            _dialog.Add(_stage);
            _dialog.Add(Desk.Action("返回生涯", close));
            if (_job == "rider") Rider();
            else Question();
        }

        void Finish(int score)
        {
            _stage.Clear();
            _step.text = "本次得分     " + score + " / 100";
            if (_exam != null)
            {
                if (score < 80)
                {
                    _stage.Add(Desk.Text("未达到 80 分。可重考，本次没有扣费。"));
                    return;
                }
                _stage.Add(Desk.Text("笔试通过。进入实操时扣除 " + _exam.Fee.ToYuanString() + " 元考核费。"));
                _stage.Add(Desk.Action("确认进入实操", () => { _close(); _run(new StartChallengeCommand(_exam.Id)); }, "primary"));
                return;
            }
            _run(new ShiftCommand(_job, score));
            _stage.Add(Desk.Text(_sim.Comeback.ShiftReport, "section"));
        }

        void Question()
        {
            if (_round == Rounds) { Finish(_right * 20); return; }
            _stage.Clear();
            _step.text = (_exam != null ? "答对 4 题通过" : "执勤中") + "       " + (_round + 1) + " / 5        正确 " + _right;
            switch (_job)
            {
                case "night_desk": Night(); break;
                case "assistant": Audit(); break;
                case "editor": Edit(); break;
                case "manager": Serve(); break;
                default: Exam(); break;
            }
        }

        void Ask(string question, string[] answers, int correct, string reason, Action reveal = null)
        {
            _stage.Add(Desk.Text(question, "section"));
            var choices = Desk.Box("choices");
            _stage.Add(choices);
            for (int i = 0; i < answers.Length; i++)
            {
                int chosen = i;
                choices.Add(Desk.Action(answers[i], () =>
                {
                    bool ok = chosen == correct;
                    if (ok) _right++;
                    _round++;
                    choices.Clear();
                    reveal?.Invoke();
                    choices.Add(Desk.Text((ok ? "正确    " : "需要复核    ") + reason, "copy"));
                    if (_round == Rounds)
                    {
                        Finish(_right * 20);
                        _stage.Add(Desk.Text("最后一题    " + reason, "hint"));
                    }
                    else choices.Add(Desk.Action("下一项", Question, "primary"));
                }));
            }
        }

        void Night()
        {
            var history = _sim.DailyHistory;
            if (history.Count < 2)
            {
                _stage.Add(Desk.Text("该标的暂时没有足够的历史记录。"));
                return;
            }
            // Advance chronologically. A previous answer never contains a later round's close.
            int count = Math.Min(Rounds, history.Count - 1);
            int end = history.Count - count + _round % count;
            int start = Math.Max(0, end - 10);
            var section = new System.Collections.Generic.List<Candle>();
            for (int i = start; i < end; i++) section.Add(history[i]);
            var plot = new PriceChart();
            plot.style.height = 238;
            plot.SetWindow(section.Count + 1, false);
            plot.SetSeries(section, null, false, section[0].Open.Units, history[end-1].Close.Units);
            _stage.Add(Desk.Text(_sim.Company.Name + "   /   模拟行情回放   ·   标记后揭晓下一根日 K。", "hint"));
            _stage.Add(plot);
            var a = history[end-1].Close;
            var b = history[end].Close;
            bool up = b.Units > a.Units;
            Ask("下一天收盘时，价格会高于 " + a.ToYuanString() + " 吗？", new[] { "标记上涨", "持平或下跌" }, up ? 0 : 1,
                a.ToYuanString() + " → " + b.ToYuanString() + (up ? "，收盘上升。" : "，没有上升。"), () =>
                {
                    section.Add(history[end]);
                    plot.SetSeries(section, null, false, a.Units, b.Units);
                });
        }

        void Audit()
        {
            int qty = 100 * _random.Range(1, 10);
            int price = _random.Range(8, 95);
            int fee = _random.Range(3, 25);
            int total = qty * price + fee;
            int printed = total + _random.Range(-1, 2) * 10;
            _stage.Add(Desk.Text("买入凭证    " + qty + " 股 × " + price + " 元     手续费 " + fee + " 元", "section"));
            Ask("账本支出 " + printed + " 元，是否一致？", new[] { "一致，归档", "金额有误，退回" },
                printed == total ? 0 : 1, "成交金额加手续费共 " + total + " 元。");
        }

        void Quiz(string[][] bank)
        {
            string[] item = bank[_round];
            int correct = _random.Range(0, 3);
            var choices = new string[3];
            for (int i = 0; i < 3; i++) choices[(correct+i)%3] = item[i+1];
            Ask(item[0], choices, correct, item[1] + "。" + item[4]);
        }

        void Edit() => Quiz(new[] {
            new[] {"公告只说双方正在接触。哪条标题准确？","两家公司正就合作洽谈","收购已签约","合作破裂","没有签字文件时应保留不确定性。"},
            new[] {"收入增加，利润下降。选出完整标题。","营收增长，利润承压","利润创新高","业绩全面下滑","两个指标的方向不同。"},
            new[] {"匿名截图声称工厂停产，第一步做什么？","联系工厂并查原始文件","写成独家快讯","删除来源标记","匿名材料需要交叉核实。"},
            new[] {"原文单位是万元，稿件写成元。发布后怎么办？","公开更正并注明单位","静默删除","保持原样","应让读者知道哪里发生了变化。"},
            new[] {"签的是不含最低采购量的框架合同。怎样写？","签署框架协议，采购量未定","全年收入锁定","订单全部交付","合同金额和已确认收入需分开。"}
        });

        void Serve() => Quiz(new[] {
            new[] {"客户在公共聊天里贴了完整卡号。","提醒撤回并转到私密客服","转发给其他客户","让客户补发密码","先保护隐私。"},
            new[] {"客户看不到账单中的一笔扣费。","核对时间和费用明细","让客户重复支付","承诺一定退款","先确认扣款依据。"},
            new[] {"客户表示看不懂报表术语。","用通俗语言解释并确认理解","发十页行话","直接结束对话","沟通要可理解。"},
            new[] {"客户反映同一问题已经提交三次。","合并工单并告知进度","要求重填全部材料","把问题转给陌生人","避免重复收集信息。"},
            new[] {"客户要求保证盈利。","说明模拟结果有不确定性","承诺稳赚","只展示获利记录","风险不能隐瞒。"}
        });

        void Exam() => Quiz(new[] {
            new[] {"按本场规则，工资是否计入考核收益？","不计入","全部计入","计入一半","工资是外部资金。"},
            new[] {"考核的目标收益以什么为分母？","公司拨付本金","个人存款","当日成交额","各级考核使用自己的拨款金额。"},
            new[] {"回撤超过上限时会怎样？","本次考核失败","增加考核天数","只扣一分","系统在收盘检查回撤。"},
            new[] {"一笔限价委托挂出后是否必然成交？","可能一直未成交","立即成交","收盘自动成交","需要满足成交条件。"},
            new[] {"到期仍未达到目标，考核结果是什么？","未通过","自动延长","按原价补足","期限和收益要求必须同时满足。"}
        });

        void Rider()
        {
            // A small courier route. Blocks, roads, pickup and two drops all use grid coordinates.
            const int cols = 9, rows = 5;
            var map = Desk.Box("delivery");
            var board = new Button[cols * rows];
            int pos = 18, deliveries = 0, moves = 0;
            int[] stops = { 2 + 2 * _random.Range(0,3), 26, 38 + 2 * _random.Range(0,3) };
            int target = stops[0];
            bool Wall(int i) => (i / cols) % 2 == 1 && (i % cols) % 2 == 1;
            void Draw()
            {
                _step.text = "取餐后送往两个地址    /    已走 " + moves + " 步    /    预算 24 步";
                for (int i = 0; i < board.Length; i++)
                {
                    var cell = board[i];
                    cell.text = i == pos ? "骑手" : i == target ? (deliveries == 0 ? "取餐" : "送达") : Wall(i) ? "楼" : "·";
                    cell.EnableInClassList("rider", i == pos);
                    cell.EnableInClassList("stop", i == target);
                    cell.EnableInClassList("block", Wall(i));
                }
            }
            void Move(int to)
            {
                if (deliveries == 3 || moves >= 24 || to < 0 || to >= board.Length || Wall(to)) return;
                if (Math.Abs(to % cols - pos % cols) + Math.Abs(to / cols - pos / cols) != 1) return;
                moves++;
                pos = to;
                if (pos == target && ++deliveries < stops.Length) target = stops[deliveries];
                if (deliveries == 3 || moves == 24)
                {
                    Finish(deliveries == 3 ? Math.Max(60,100 - 5*Math.Max(0,moves-18)) : deliveries * 20);
                    return;
                }
                Draw();
            }
            VisualElement street = null;
            for (int i = 0; i < board.Length; i++)
            {
                if (i % cols == 0)
                {
                    street = Desk.Box("row");
                    map.Add(street);
                }
                int n = i;
                board[i] = Desk.Action("", () => Move(n), "road");
                street.Add(board[i]);
            }
            _stage.Add(Desk.Text("点击相邻街格移动，绕开楼房。先到取餐点，再依次送到两处地址。", "hint"));
            _stage.Add(map);
            var pad = Desk.Box("row");
            pad.Add(Desk.Action("左", () => Move(pos-1)));
            pad.Add(Desk.Action("上", () => Move(pos-cols)));
            pad.Add(Desk.Action("下", () => Move(pos+cols)));
            pad.Add(Desk.Action("右", () => Move(pos+1)));
            _stage.Add(pad);
            Draw();
        }
    }
}
