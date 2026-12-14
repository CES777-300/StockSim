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
            _dialog.style.width = 980;
            _dialog.AddToClassList("shift-desk");
            for (int i = _deck.Length - 1; i > 0; i--)
            {
                int j = _random.Range(0, i+1);
                int temp = _deck[i];
                _deck[i] = _deck[j];
                _deck[j] = temp;
            }
            _dialog.Add(_step);
            _dialog.Add(Desk.Text(exam != null ? exam.Name + "    /    笔试" : sim.Comeback.Job.Name, "headline"));
            ProgressLine();
            var scroll = new ScrollView { name = "shift-scroll" };
            scroll.style.maxHeight = 592;
            scroll.Add(_stage);
            _dialog.Add(scroll);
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
            ShowProgress();
            _dialog.Q<ScrollView>("shift-scroll").scrollOffset = Vector2.zero;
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

        readonly bool[] _record = new bool[Rounds];
        readonly Label[] _progress = new Label[Rounds];
        int _streak, _best;
        bool _finished;
        readonly int[] _deck = { 0, 1, 2, 3, 4 };

        void ProgressLine()
        {
            var rail = Desk.Box("shift-track");
            for (int i = 0; i < Rounds; i++)
            {
                _progress[i] = Desk.Text("0" + (i+1), "shift-stop");
                rail.Add(_progress[i]);
            }
            _dialog.Add(rail);
        }

        void ShowProgress()
        {
            for (int i = 0; i < Rounds; i++)
            {
                var mark = _progress[i];
                mark.EnableInClassList("live", i == _round);
                mark.EnableInClassList("cleared", i < _round && _record[i]);
                mark.text = "0" + (i+1) + (i < _round ? _record[i] ? "   通过" : "   失误" : "");
            }
        }

        void Score(bool ok, string feedback, VisualElement slot)
        {
            if (_finished || _round >= Rounds) return;
            _record[_round++] = ok;
            _streak = ok ? _streak+1 : 0;
            _best = Math.Max(_best, _streak);
            if (ok) _right++;
            slot.Clear();
            ShowProgress();
            _step.text = "已处理 " + _round + " / 5    ·    正确 " + _right + "    ·    连续正确 " + _streak;
            if (_round == Rounds)
            {
                _finished = true;
                Finish(_right * 20);
                _stage.Add(Desk.Text("本班最高连续正确 " + _best + " 项    /    最后一项 " + (ok ? "通过" : "需复核"), "eyebrow"));
                _stage.Add(Desk.Text(feedback));
                return;
            }
            slot.Add(Desk.Text((ok ? "通过    " : "复核    ") + feedback, "shift-result"));
            slot.Add(Desk.Action("下一项", Question, "primary"));
        }

        void Ask(string question, string[] answers, int correct, string reason)
        {
            _stage.Add(Desk.Text(question, "section"));
            var choices = Desk.Box("choices");
            _stage.Add(choices);
            for (int i = 0; i < answers.Length; i++)
            {
                int chosen = i;
                choices.Add(Desk.Action(answers[i], () => Score(chosen == correct, reason, choices)));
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
            int count = Math.Min(Rounds, history.Count - 1);
            int end = history.Count - count + _round % count;
            int start = Math.Max(0, end - 16);
            var section = new System.Collections.Generic.List<Candle>();
            for (int i = start; i < end; i++) section.Add(history[i]);
            var a = history[end-1].Close;
            var b = history[end].Close;
            var strip = Desk.Box("shift-split");
            strip.Add(Desk.Text(_sim.Company.Name + "    /    日 K 回放", "section"));
            strip.Add(Desk.Text("最近收盘   " + a.ToYuanString(), "section"));
            _stage.Add(strip);
            var plot = new PriceChart { MovingAverages = true };
            plot.style.height = 288;
            plot.SetWindow(section.Count+1,false);
            plot.SetSeries(section,null,false,section[0].Open.Units,a.Units);
            _stage.Add(plot);
            var readout = Desk.Text("查看成交量与均线，在值班记录中标记下一日的变动。", "hint");
            plot.HoverChanged += text => readout.text = text;
            _stage.Add(readout);
            var slot = Desk.Box("choices");
            var action = Desk.Box("shift-split");
            bool marked = false;
            void Mark(bool up)
            {
                if (marked) return;
                marked = true;
                section.Add(history[end]);
                plot.SetSeries(section, null, false, a.Units, b.Units);
                string report = a.ToYuanString() + " → " + b.ToYuanString() +
                    "     变化 " + (b - a).ToSignedYuanString() + " 元    ·    成交量 " + history[end].Volume.ToString("N0");
                // Keep the last bar visible through the end of round five.
                if (_round == Rounds-1)
                {
                    slot.Clear();
                    slot.Add(Desk.Text(report, "shift-result"));
                    slot.Add(Desk.Action("提交值班记录", () => Score(up == (b.Units > a.Units), report, slot), "primary"));
                }
                else Score(up == (b.Units > a.Units), report, slot);
            }
            action.Add(Desk.Action("标记上涨    ↑", () => Mark(true), "shift-choice"));
            action.Add(Desk.Action("持平或下跌    ↓", () => Mark(false), "shift-choice"));
            slot.Add(action);
            _stage.Add(slot);
        }

        void Audit()
        {
            int error = _random.Range(0, 4);
            int offset = _random.Range(1, 5) * (_random.Range(0, 2) == 0 ? 10 : -10);
            int answer = 0;
            _stage.Add(Desk.Text("对照原始凭证，选中错账并改正支出。每页恰有一处错误。", "hint"));
            var grid = Desk.Box("audit-grid");
            var labels = new[] { "凭证号", "股数", "单价", "手续费", "入账支出" };
            VisualElement Row(string[] values, int index)
            {
                var row = Desk.Box(index < 0 ? "audit-head" : "audit-line");
                for (int j = 0; j < values.Length; j++) row.Add(Desk.Text(values[j], "audit-figure"));
                return row;
            }
            grid.Add(Row(labels,-1));
            var edit = new TextField { maxLength = 9, name = "correct-value" };
            edit.AddToClassList("bare-field");
            edit.textEdition.placeholder = "更正后的金额";
            var chosen = Desk.Text("请选择凭证", "section");
            int selected = -1;
            int number = 100 + _round*4;
            for (int i=0; i<4; i++)
            {
                int qty = 100*_random.Range(1, 9);
                int price = _random.Range(8,65);
                int fee = _random.Range(3,25);
                int total = qty*price + fee;
                if (i == error) answer = total;
                int printed = total + (i == error ? offset : 0);
                int pos = i;
                var row = Row(new[]{"A"+(number+i), qty.ToString(), price.ToString(), fee.ToString(), printed.ToString()},i);
                row.name = "voucher-"+i;
                row.RegisterCallback<ClickEvent>(_ =>
                {
                    selected = pos;
                    chosen.text = "凭证 A" + (number + pos);
                    for (int j=1; j<grid.childCount; j++) grid[j].EnableInClassList("selected", grid[j]==row);
                    edit.value = "";
                    edit.Focus();
                });
                grid.Add(row);
            }
            var entry = Desk.Box("shift-split");
            entry.Add(chosen);
            entry.Add(edit);
            var work = new VisualElement();
            work.Add(grid);
            work.Add(entry);
            var confirm = Desk.Action("核销本页", () =>
            {
                if (selected < 0 || !int.TryParse(edit.value, out int value) || value <= 0)
                {
                    chosen.text = selected < 0 ? "先点选错账" : "请填写正整数";
                    return;
                }
                Score(selected == error && value == answer, "凭证 A" + (number+error) + " 的正确支出为 " + answer +
                    " 元，原账" + (offset>0 ? "多记" : "少记") + Math.Abs(offset) + " 元。", work);
            },"primary");
            work.Add(confirm);
            _stage.Add(work);
        }

        void Quiz(string[][] bank)
        {
            string[] item = bank[_deck[_round]];
            int correct = _random.Range(0, 3);
            var choices = new string[3];
            for (int i = 0; i < 3; i++) choices[(correct+i)%3] = item[i+1];
            Ask(item[0], choices, correct, item[1] + "。" + item[4]);
        }

        void Edit()
        {
            string[][] stories = {
                new[] {"并购传闻", "双方只签了保密协议，仍在接洽。", "无署名聊天截图称交割完毕。", "两家公司就合作洽谈", "收购已签约", "谈判正式破裂"},
                new[] {"季度财报", "财报原表显示收入增 8%，利润降 3%。", "宣传海报把收入增幅写成利润增幅。", "营收增长，利润承压", "利润创新高", "收入与利润双双下降"},
                new[] {"车间停工", "厂办公告写明二号车间检修，其他车间照常排班。", "匿名图片显示厂门前空无一人。", "单个车间例行检修", "全厂无限期停工", "生产完全不受影响"},
                new[] {"门店扩张", "开店清单中 9 家营业，3 家筹备。", "转发帖只写了 12 个地址。", "9 家开业，另有 3 家筹备", "12 家全部开业", "3 家永久关店"},
                new[] {"年度采购", "原始框架合同不附最低采购量。", "自媒体用满产数量估算订单收入。", "框架协议落笔，数量未定", "全年收入锁定", "采购订单已全部交付"}
            };
            var story = stories[_deck[_round]];
            _stage.Add(Desk.Text("临江财经报     /     " + story[0] + "     /     选一条可核查的信源，再为快讯拟标题。", "hint"));
            Compose(story, "选择信源", "版面标题", "签发稿件");
        }

        void Serve()
        {
            string[][] cases = {
                new[] {"我的卡号贴到公共留言区了，快帮我处理！", "隐私保护组", "产品咨询组", "先撤下公开内容，再通过私密渠道跟进。", "我来转发原帖请大家帮你找。", "留着原帖等客服来回复。"},
                new[] {"两张收据上金额相同，流水却好像只有一笔。", "账单核对组", "账户资料组", "先比对流水号和入账时间，再确认是否重复。", "先重复支付一次看看。", "金额相同就一定重复扣了。"},
                new[] {"我报表里的浮盈和已实现盈亏怎么不一样？", "报表答疑组", "账号申诉组", "浮盈随报价变化，已实现盈亏对应已结算的记录。", "它们应该一样，我帮你改掉。", "您直接看总资产就行。"},
                new[] {"同一个工单我已经提交三次了，有人看吗？", "工单跟进组", "新业务受理组", "我会合并重复记录并告知下一次反馈时间。", "请从头再填一遍。", "我先关闭全部记录。"},
                new[] {"我退出后找不到昨天手动保存的进度了。", "存档支持组", "交易核对组", "先核对存档槽、日期和备份状态。", "新建一局覆盖原存档。", "先清空本地记录。"}
            };
            var item = cases[_deck[_round]];
            _stage.Add(Desk.Text("客服中心    /    会话 " + (4201 + _round) + "    /    先分派工单，再选择回复。", "hint"));
            Compose(item, "分派小组", "回复草稿", "发送模拟回复");
        }

        void Compose(string[] item, string first, string second, string submit)
        {
            var panel = new VisualElement();
            var brief = Desk.Box("shift-file");
            brief.Add(Desk.Text(_job == "editor" ? "值班稿件    /    " + item[0] : "客户来信    /    " + item[0], "section"));
            panel.Add(brief);
            var draft = Desk.Text("尚未选择", "draft");
            var choices = new int[]{-1,-1};
            void Group(string name, int index, int start, int count)
            {
                panel.Add(Desk.Text(name, "hint"));
                var row = Desk.Box(index == 0 ? "shift-split" : "draft-options");
                int correct = _random.Range(0,count);
                for(int i=0; i<count; i++)
                {
                    int selection = start + (i + count - correct) % count;
                    Button option = null;
                    option = Desk.Action(item[selection], () =>
                    {
                        choices[index] = selection;
                        foreach (var other in row.Children()) other.EnableInClassList("selected", option == other);
                        draft.text = (choices[0] < 0 ? first : item[choices[0]]) + "    /    " +
                            (choices[1] < 0 ? second : item[choices[1]]);
                    }, "shift-choice");
                    row.Add(option);
                }
                panel.Add(row);
            }
            Group(first,0,1,2);
            Group(second,1,3,3);
            panel.Add(draft);
            panel.Add(Desk.Action(submit, () =>
            {
                if (choices[0]<0 || choices[1]<0) { draft.text = "请先完成两项选择。"; return; }
                Score(choices[0] == 1 && choices[1] == 3, item[1] + "    /    " + item[3],panel);
            }, "primary"));
            _stage.Add(panel);
        }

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
