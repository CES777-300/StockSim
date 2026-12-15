using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace StockSim.Unity
{
    public sealed partial class DutyDesk
    {
        bool IsDeskShift => _job == "night_desk" || _job == "assistant" || _job == "editor" || _job == "manager";
        readonly string[] _notes = new string[Rounds];
        readonly int[] _times = new int[Rounds];
        readonly Label _timer = Desk.Text("", "duty-clock");
        bool _reviewing;
        double _started;
        int _targetSeconds, _fast;

        static string Duration(int seconds) => (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");

        void BuildStation()
        {
            _dialog.AddToClassList("duty-station");
            string department = _job == "night_desk" ? "行情监控室" : _job == "assistant" ? "营业部清算室" :
                _job == "editor" ? "临江财经报" : "客户服务中心";
            var heading = Desk.Box("duty-row");
            var left = Desk.Box("duty-fill");
            left.Add(Desk.Text(department + "     /     " + _sim.Clock.Date.ToString(), "duty-kicker"));
            left.Add(Desk.Text(_sim.Comeback.Job.Name, "headline"));
            heading.Add(left);
            var right = Desk.Box("duty-clock-panel");
            right.Add(_timer);
            _step.AddToClassList("duty-counter");
            right.Add(_step);
            heading.Add(right);
            _dialog.Add(heading);
            _targetSeconds = _job == "assistant" ? 55 : _job == "editor" ? 40 : 30;
            _timer.tooltip = "在目标用时内完成会记一次速办。超时可以继续，工资只看正确率。";
            _dialog.schedule.Execute(UpdateClock).Every(250);
        }

        int Seconds => Math.Max(0, (int)(Time.unscaledTimeAsDouble - _started));

        void UpdateClock()
        {
            if (_finished || _reviewing) return;
            _timer.text = "用时   " + Duration(Seconds) + "      /      速办目标   " + Duration(_targetSeconds);
        }

        void BeginTask()
        {
            _reviewing = false;
            _started = Time.unscaledTimeAsDouble;
            UpdateClock();
        }

        void EndTask(bool passed)
        {
            _times[_round] = Seconds;
            bool fast = passed && Seconds <= _targetSeconds;
            if (fast) _fast++;
            _timer.text = (fast ? "速办达成" : "本项用时") + "      " + Duration(_times[_round]);
            _dialog.Q<ScrollView>("shift-scroll").scrollOffset = Vector2.zero;
        }

        void Review(bool ok, string feedback)
        {
            if (_round == Rounds)
            {
                _finished = true;
                Finish(_right * 20);
                int total = 0;
                foreach (int seconds in _times) total += seconds;
                _timer.text = "累计用时   " + Duration(total);
                _stage.Add(Desk.Text("交班记录      /      最高连对 " + _best + " 项      /      速办 " + _fast + " 项", "duty-kicker"));
                for (int i = 0; i < Rounds; i++)
                {
                    var line = Desk.Box("duty-log");
                    line.Add(Desk.Text("0" + (i+1) + "    " + (_record[i] ? "通过" : "复核") + "    " + Duration(_times[i]), "duty-log-id"));
                    line.Add(Desk.Text(_notes[i], "duty-log-detail"));
                    _stage.Add(line);
                }
                return;
            }
            var note = Desk.Box("duty-review");
            note.Add(Desk.Text("工作记录     /     0" + _round, "duty-kicker"));
            note.Add(Desk.Text(ok ? "处理正确" : "这项需要复核", "headline"));
            note.Add(Desk.Text(feedback, "duty-note"));
            _stage.Add(note);
            var next = Desk.Action("继续处理    /    0" + (_round+1), () =>
            {
                if (_reviewing && !_finished) Question();
            }, "primary");
            next.name = "next-task";
            _stage.Add(next);
        }

        void Prompt(string title, string hint)
        {
            var line = Desk.Box("duty-row");
            line.Add(Desk.Text(title, "duty-objective"));
            line.Add(Desk.Text(hint, "duty-rule"));
            _stage.Add(line);
        }

        Button Submit(string text, Func<bool> ready, Func<(bool pass, string feedback)> grade)
        {
            int current = _round;
            var button = Desk.Action(text, () =>
            {
                if (_finished || _reviewing || _round != current || !ready()) return;
                var result = grade();
                Score(result.pass, result.feedback, _stage);
            }, "primary");
            button.name = "submit-task";
            _stage.Add(button);
            return button;
        }

        int[] Shuffle(int count)
        {
            var result = new int[count];
            for (int i = 0; i < count; i++)
            {
                int j = _random.Range(0, i + 1);
                result[i] = result[j];
                result[j] = i;
            }
            return result;
        }
    }
}
