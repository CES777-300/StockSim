using System;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    public sealed partial class DutyDesk
    {
        readonly GameSimulation _sim;
        readonly Action<ICommand> _run;
        readonly Action _close;
        readonly VisualElement _dialog = Desk.Box("dialog");
        readonly VisualElement _stage = new VisualElement();
        // [任务 09c] 提交和返回常驻滚动区之外，始终只有当前步骤的主操作。
        readonly VisualElement _actions = Desk.Box("duty-actions");
        readonly Label _hint = Desk.Text("", "duty-actions-hint");
        Button _primary;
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
            // [任务 09c] 值班、笔试和简版配送共用弹窗，按内容设定宽度。
            _dialog.style.width = IsDeskShift ? 1200 : 840;
            _dialog.style.maxWidth = Length.Percent(96);
            _dialog.AddToClassList("shift-desk");
            var style = Resources.Load<StyleSheet>("Shifts");
            if (style != null) _dialog.styleSheets.Add(style);
            for (int i = _deck.Length - 1; i > 0; i--)
            {
                int j = _random.Range(0, i+1);
                int temp = _deck[i];
                _deck[i] = _deck[j];
                _deck[j] = temp;
            }
            if (IsDeskShift)
            {
                BuildStation();
            }
            else
            {
                _dialog.Add(_step);
                _dialog.Add(Desk.Text(exam != null ? exam.Name + "    /    笔试" : sim.Comeback.Job.Name, "headline"));
            }
            // [任务 09c] 骑行练习按步数计，不显示五轮答题进度。
            if (_job != "rider") ProgressLine();
            var scroll = new ScrollView { name = "shift-scroll" };
            scroll.style.maxHeight = IsDeskShift ? 672 : 592;
            scroll.Add(_stage);
            _dialog.Add(scroll);
            var back = Desk.Action("返回生涯", close);
            back.name = "leave-shift";
            back.tooltip = "Esc 返回生涯";
            _hint.text = _exam != null ? "每题 20 分，答对 4 题通过" :
                _job == "rider" ? "取餐后依次完成两次送达" : "完成全部 5 项后结算本班";
            _actions.Add(_hint);
            _actions.Add(back);
            _dialog.Add(_actions);
            if (_job == "rider") Rider();
            else Question();
        }

        // [任务 09c] 每次换题先移除上一轮操作，避免重复提交。
        void SetAction(Button action)
        {
            _primary?.RemoveFromHierarchy();
            _primary = action;
            if (action != null) _actions.Add(action);
        }

        void Finish(int score)
        {
            _stage.Clear();
            SetAction(null);
            _step.text = "本次得分     " + score + " / 100";
            _hint.text = _exam != null ? "笔试结束" : "本班已结算";
            if (_exam != null)
            {
                if (score < 80)
                {
                    _stage.Add(Desk.Text("未达到 80 分。可重考，本次没有扣费。"));
                    return;
                }
                _stage.Add(Desk.Text("笔试通过。进入实操时扣除 " + _exam.Fee.ToYuanString() + " 元考核费。"));
                // [任务 09c] 费用保留在题面，确认进入实操放在底栏。
                SetAction(Desk.Action("确认进入实操", () => { _close(); _run(new StartChallengeCommand(_exam.Id)); }, "primary"));
                return;
            }
            _run(new ShiftCommand(_job, score, _misprints.ToArray()));
            _stage.Add(Desk.Text(_sim.Comeback.ShiftReport, "section"));
        }

        void Question()
        {
            if (_round == Rounds) { Finish(_right * 20); return; }
            _stage.Clear();
            // [任务 09c] 交卷前清空上个题目的继续按钮。
            SetAction(null);
            ShowProgress();
            _dialog.Q<ScrollView>("shift-scroll").scrollOffset = Vector2.zero;
            _step.text = (_exam != null ? "答对 4 题通过" : "执勤中") + "       " + (_round + 1) + " / 5        正确 " + _right;
            if (IsDeskShift) BeginTask();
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
                // [任务 09c] 状态不仅靠颜色区分，保留通过和复核文字。
                mark.EnableInClassList("missed", i < _round && !_record[i]);
                mark.text = "0" + (i+1) + (i < _round ? _record[i] ? "   通过" : "   失误" : "");
            }
        }

        void Score(bool ok, string feedback, VisualElement slot)
        {
            if (_finished || _round >= Rounds || _reviewing) return;
            if (IsDeskShift)
            {
                _reviewing = true;
                _notes[_round] = feedback;
                EndTask(ok);
            }
            _record[_round++] = ok;
            _streak = ok ? _streak+1 : 0;
            _best = Math.Max(_best, _streak);
            if (ok) _right++;
            if (IsDeskShift) _stage.Clear();
            else slot.Clear();
            ShowProgress();
            _step.text = "已处理 " + _round + " / 5    ·    正确 " + _right + "    ·    连续正确 " + _streak;
            if (IsDeskShift)
            {
                Review(ok, feedback);
                return;
            }
            if (_round == Rounds)
            {
                _finished = true;
                Finish(_right * 20);
                _stage.Add(Desk.Text("本班最高连续正确 " + _best + " 项    /    最后一项 " + (ok ? "通过" : "需复核"), "eyebrow"));
                _stage.Add(Desk.Text(feedback));
                return;
            }
            slot.Add(Desk.Text((ok ? "通过    " : "复核    ") + feedback, "shift-result"));
            // [任务 09c] 答案反馈不可滚出底部主操作。
            SetAction(Desk.Action("下一题", Question, "primary"));
        }

        void Ask(string question, string[] answers, int correct, string reason)
        {
            // [任务 09c] 笔试题干和横排的短答卡分层，支持键盘聚焦。
            _stage.Add(Desk.Text(question, "exam-question"));
            var choices = Desk.Box("choices");
            choices.AddToClassList("exam-choices");
            _stage.Add(choices);
            for (int i = 0; i < answers.Length; i++)
            {
                int chosen = i;
                var answer = Desk.Action((char)('A'+i) + "    " + answers[i],
                    () => Score(chosen == correct, reason, choices), "exam-answer");
                answer.name = "exam-answer-" + i;
                choices.Add(answer);
            }
        }

        void Quiz(string[][] bank)
        {
            string[] item = bank[_deck[_round]];
            int correct = _random.Range(0, 3);
            var choices = new string[3];
            for (int i = 0; i < 3; i++) choices[(correct+i)%3] = item[i+1];
            Ask(item[0], choices, correct, item[1] + "。" + item[4]);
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
