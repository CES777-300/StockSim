using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace StockSim.Unity
{
    public sealed partial class DutyDesk
    {
        static readonly string[] Requests = {
            "核对回单编号", "回访投诉客户", "补发月度对账单", "整理错账凭证", "确认回访时间",
            "登记遗失物品", "解释报表口径", "归并重复工单", "开通大字显示", "核实隐私申请",
            "安排柜面预约", "确认投递地址", "协助找回存档", "更新收件方式", "跟进补卡进度"
        };
        static readonly string[] Clients = { "谭女士","周先生","罗女士","钱先生","李先生","严女士","肖女士","闻先生","程女士","姚先生" };

        void Serve()
        {
            int count = Math.Min(3 + _round / 2 + _round % 2,5);
            int baseTime = 9*60 + _round*60;
            string At(int minute) => ((baseTime+minute)/60).ToString("00") + ":" + ((baseTime+minute)%60).ToString("00");
            string Id(int n) => ((char)('A' + n)).ToString();
            var jobs = Shuffle(Requests.Length);
            var people = Shuffle(Clients.Length);
            var order = Shuffle(count);
            if (order[0] == 0) (order[0],order[1]) = (order[1],order[0]);
            int[] earliest = new int[count], length = new int[count], deadline = new int[count];
            // Set constraints from a feasible schedule. The player can submit any valid permutation.
            int end = 0;
            for (int i=0;i<count;i++)
            {
                int id = order[i];
                length[id] = _random.Range(2,7) * 2;
                if (_round >= 2 && i > 0 && (i % 2 == 1 || _round == 4))
                    earliest[id] = Math.Max(0, end - _random.Range(0,3)*2);
                end += length[id];
                deadline[id] = end + (_round == 0 ? 2 : _random.Range(1,6) * 2);
            }
            int horizon = Math.Max(38, end + Max(earliest));
            var queued = new List<int>();
            var rows = new Button[count];
            var states = new Label[count];
            var plan = Desk.Box("service-plan");
            // [任务 09c] 排班的起止标尺与实际时间块共用一个时间范围。
            var axis = Desk.Box("service-axis");
            for (int i = 0; i <= 4; i++)
                axis.Add(Desk.Text(At((horizon * i + 2) / 4), "service-time"));
            var summary = Desk.Text("", "duty-note");
            Button back = null, reset = null, submit = null;
            back = Desk.Action("撤回上一步", () =>
            {
                if (queued.Count == 0) return;
                queued.RemoveAt(queued.Count-1);
                Render();
            });
            back.name = "queue-back";
            reset = Desk.Action("重新排班", () => { queued.Clear(); Render(); });
            reset.name = "queue-reset";
            Prompt("排班台    /    " + At(0) + " 开始", "只能逐单处理。点工单排队，再点可撤回。未到预约时间会等候。");
            _stage.Add(axis);
            _stage.Add(plan);
            var board = Desk.Box("service-board");
            _stage.Add(board);
            var head = Desk.Box("duty-row");
            head.AddToClassList("service-header");
            head.Add(Desk.Text("来电人    /    诉求", "duty-fill"));
            foreach (string text in new[] { "最早可办","办理时长","最晚完成","预计进度" })
                head.Add(Desk.Text(text, "service-col"));
            board.Add(head);
            var footer = Desk.Box("duty-row");
            summary.AddToClassList("duty-fill");
            footer.Add(summary);
            footer.Add(back);
            footer.Add(reset);
            _stage.Add(footer);
            int late = 0;
            bool Ready() => queued.Count == count;
            string Sequence(IEnumerable<int> items)
            {
                var parts = new List<string>();
                foreach (var n in items) parts.Add(Id(n));
                return string.Join(" → ", parts);
            }
            submit = Submit("确认排班", Ready, () => (late == 0, late == 0
                ? Sequence(queued) + "。全部 " + count + " 位客户都能按时办结。"
                : "有 " + late + " 单超时。可按 " + Sequence(order) + " 办理，注意最早可办时间。"));
            void Segment(float minutes, string label, string extra)
            {
                var block = Desk.Text(label, "service-block");
                block.AddToClassList(extra);
                block.style.width = Length.Percent(100f * minutes / horizon);
                plan.Add(block);
            }
            void Render()
            {
                late = 0;
                int clock = 0, idle = 0;
                plan.Clear();
                for (int i=0; i<count; i++)
                {
                    rows[i].RemoveFromClassList("queued");
                    rows[i].RemoveFromClassList("late");
                    states[i].text = "待安排";
                }
                for (int i=0;i<queued.Count;i++)
                {
                    int id = queued[i];
                    int wait = Math.Max(0,earliest[id]-clock);
                    if (wait > 0)
                    {
                        Segment(wait,wait < 6 ? "" : "等候","idle");
                        idle += wait;
                        clock += wait;
                    }
                    clock += length[id];
                    bool overdue = clock > deadline[id];
                    if (overdue) late++;
                    Segment(length[id],Id(id),"segment-" + (overdue ? "late" : i%2==0 ? "one" : "two"));
                    rows[id].AddToClassList("queued");
                    rows[id].EnableInClassList("late",overdue);
                    states[id].text = At(clock) + (overdue ? "  超时" : "  完成");
                }
                if (queued.Count == 0)
                    plan.Add(Desk.Text("从下方选取第一张工单，排班时间轴会在这里展开。", "service-empty"));
                summary.text = "已排 " + queued.Count + " / " + count + "      等候 " + idle + " 分钟      超时 " + late +
                    " 单      下一单从 " + At(clock) + " 开始";
                submit.SetEnabled(Ready());
                back.SetEnabled(queued.Count>0);
                reset.SetEnabled(queued.Count>0);
            }
            for (int i=0;i<count;i++)
            {
                int n=i;
                var row = Desk.Action("", () =>
                {
                    if (!queued.Remove(n)) queued.Add(n);
                    Render();
                }, "service-ticket");
                row.name = "ticket-" + i;
                row.Add(Desk.Text(Id(i) + "      " + Clients[people[i]] + "    /    " + Requests[jobs[i]], "duty-fill"));
                // [任务 09c] [任务 03] 客户与时点分列，最早和最晚时刻统一用等宽数字。
                Label TimeColumn(int time)
                {
                    var label = Desk.Text(At(time), "service-col");
                    label.AddToClassList("service-time");
                    return label;
                }
                row.Add(TimeColumn(earliest[i]));
                row.Add(Desk.Text(length[i] + " 分钟","service-col"));
                row.Add(TimeColumn(deadline[i]));
                states[i] = Desk.Text("", "service-col");
                row.Add(states[i]);
                foreach (var child in row.Children()) child.pickingMode = PickingMode.Ignore;
                rows[i] = row;
                board.Add(row);
            }
            Render();
        }

        static int Max(int[] values)
        {
            int max = 0;
            foreach (int v in values) max = Math.Max(max,v);
            return max;
        }
    }
}
