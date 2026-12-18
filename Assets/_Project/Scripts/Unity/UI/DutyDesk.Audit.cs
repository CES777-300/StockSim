using System;
using UnityEngine.UIElements;

namespace StockSim.Unity
{
    public sealed partial class DutyDesk
    {
        void Audit()
        {
            Prompt("回单核对    /    批次 " + (_round+1).ToString("00"), "每批只有一张错单。支出等于股数乘以单价，再加手续费。");
            int error = _random.Range(0,4);
            var quantities = new int[4];
            var prices = new int[4];
            var fees = new int[4];
            var items = new VisualElement[4];
            var checkedOff = new bool[4];
            int first = 100 + _round*4, selected = -1;
            int total = 0, offset = 0, answer = 0;
            var split = Desk.Box("duty-row");
            _stage.Add(split);
            var grid = Desk.Box("audit-grid");
            grid.AddToClassList("duty-fill");
            split.Add(grid);
            VisualElement Row(string[] values, bool header)
            {
                var row = Desk.Box(header ? "audit-head" : "audit-line");
                // [任务 09c] [任务 03] 纯数字凭证列等宽，表头保留中文字体。
                for (int i = 0; i < values.Length; i++)
                {
                    var label = Desk.Text(values[i], "audit-figure");
                    if (i == 0) label.AddToClassList("audit-id");
                    if (i == 4) label.AddToClassList("audit-sum");
                    label.pickingMode = PickingMode.Ignore;
                    row.Add(label);
                }
                grid.Add(row);
                return row;
            }
            Row(new[] { "凭证号", "股数", "单价", "手续费", "入账支出" },true);
            var machine = Desk.Box("audit-machine");
            split.Add(machine);
            var selectedId = Desk.Text("点选左侧凭证", "duty-kicker");
            machine.Add(selectedId);
            var tape = Desk.Text("草稿计算器", "audit-expression");
            machine.Add(tape);
            var edit = new TextField { maxLength = 9, name = "correct-value" };
            edit.AddToClassList("bare-field");
            edit.textEdition.placeholder = "输入更正金额";
            edit.style.fontSize = 22;
            machine.Add(edit);

            int accumulator = 0;
            string op = "";
            bool replace = true;
            var links = Desk.Box("duty-row");
            machine.Add(links);
            var qty = Desk.Action("股数", () => Insert(quantities[selected]), "audit-key");
            var unit = Desk.Action("单价", () => Insert(prices[selected]), "audit-key");
            var fee = Desk.Action("手续费", () => Insert(fees[selected]), "audit-key");
            var auto = Desk.Action("速算", () =>
            {
                if (selected < 0) return;
                int expected = quantities[selected] * prices[selected] + fees[selected];
                tape.text = quantities[selected] + " × " + prices[selected] + " + " + fees[selected] + " =";
                edit.value = expected.ToString();
                accumulator = expected;
                op = "";
                replace = true;
            }, "audit-key");
            auto.AddToClassList("is-on");
            links.Add(qty);
            links.Add(unit);
            links.Add(fee);
            links.Add(auto);
            links.SetEnabled(false);

            void Clear()
            {
                tape.text = "草稿计算器";
                edit.value = "";
                accumulator = 0;
                op = "";
                replace = true;
            }

            void Insert(int number)
            {
                edit.value = number.ToString();
                replace = true;
            }

            void Press(string key)
            {
                if (key == "C") { Clear(); return; }
                if (char.IsDigit(key[0]))
                {
                    if (replace || edit.value == "0") edit.value = key;
                    else if (edit.value.Length < edit.maxLength) edit.value += key;
                    replace = false;
                    return;
                }
                if (string.IsNullOrEmpty(edit.value) && op != "" && key != "=")
                {
                    op = key;
                    tape.text = accumulator + " " + op;
                    return;
                }
                if (!int.TryParse(edit.value, out int n)) { tape.text = "请先输入数字"; return; }
                long result = op switch { "×" => (long)accumulator * n, "+" => (long)accumulator+n, _ => n };
                if (result > 999999999 || n < 0)
                {
                    Clear();
                    tape.text = "超出范围，请重新输入";
                    return;
                }
                string formula = op == "" ? n.ToString() : accumulator + " " + op + " " + n;
                accumulator = (int)result;
                op = key == "=" ? "" : key;
                replace = true;
                edit.value = op == "" ? result.ToString() : "";
                tape.text = op == "" ? formula + " =" : accumulator + " " + op;
            }
            string[] keys = { "7","8","9","C","4","5","6","×","1","2","3","+","0","00","删除","=" };
            VisualElement line = null;
            for (int i=0;i<keys.Length;i++)
            {
                if (i%4 == 0)
                {
                    line = Desk.Box("duty-row");
                    machine.Add(line);
                }
                string key = keys[i];
                var keyButton = Desk.Action(key, () =>
                {
                    if (key != "删除") Press(key);
                    else if (edit.value.Length > 0)
                    {
                        edit.value = edit.value.Substring(0,edit.value.Length-1);
                        replace = false;
                    }
                }, "audit-key");
                keyButton.name = "calc-" + i;
                if (key == "=") keyButton.AddToClassList("is-on");
                line.Add(keyButton);
            }

            var status = Desk.Text("可标记核对过的凭证，也可以直接更正。", "duty-note");
            var verified = Desk.Action("勾销此行", () =>
            {
                if (selected < 0) return;
                checkedOff[selected] = !checkedOff[selected];
                items[selected].EnableInClassList("audited", checkedOff[selected]);
                status.text = "已勾销 " + Array.FindAll(checkedOff, v => v).Length + " 张，重复点击可撤销。";
            }, "chip");
            verified.SetEnabled(false);

            void Select(int i)
            {
                if (selected != i) Clear();
                selected = i;
                selectedId.text = "凭证 A" + (first+i) + "    /    更正金额";
                for (int j=0; j<items.Length; j++) items[j].EnableInClassList("selected", i == j);
                qty.text = "股 " + quantities[i];
                unit.text = "价 " + prices[i];
                fee.text = "费 " + fees[i];
                links.SetEnabled(true);
                verified.SetEnabled(true);
                status.text = "已选 A" + (first+i) + "。可直接输入金额，或点击股数、单价、手续费和运算键。";
                edit.Focus();
            }
            for (int i = 0; i < items.Length; i++)
            {
                int count = quantities[i] = _random.Range(1,9) * 100;
                int price = prices[i] = _random.Range(8,65);
                int cost = fees[i] = _random.Range(3,25);
                int due = count*price + cost;
                total += due;
                if (i == error)
                {
                    answer = due;
                    offset = _deck[_round] switch {
                        0 => -cost, 1 => cost, 2 => count, 3 => -price,
                        _ => _random.Range(1,5) * (_random.Range(0,2) == 0 ? 10 : -10)
                    };
                }
                int n = i;
                var row = Row(new[] { "A" + (first+i), count.ToString(), price.ToString(), cost.ToString(),
                    (due + (i == error ? offset : 0)).ToString() }, false);
                items[i] = row;
                row.name = "voucher-" + i;
                // [任务 09c] 鼠标整行可点，键盘也可选择下一张凭证。
                row.focusable = true;
                row.tooltip = "更正这张凭证";
                row.RegisterCallback<ClickEvent>(_ => Select(n));
                row.RegisterCallback<NavigationSubmitEvent>(evt => { Select(n); evt.StopPropagation(); });
            }
            var receipt = Desk.Box("audit-summary");
            // [任务 09c] [任务 03] 让玩家先看汇总，再定位错单，金额不夹杂单位。
            void Amount(string label, int number)
            {
                var column = Desk.Box("duty-fill");
                column.Add(Desk.Text(label + "（元）", "audit-summary-title"));
                column.Add(Desk.Text(number.ToString("N0"), "audit-total"));
                receipt.Add(column);
            }
            Amount("银行回单", total);
            Amount("账面合计", total + offset);
            grid.Add(receipt);
            var checks = Desk.Box("duty-row");
            status.AddToClassList("duty-fill");
            checks.Add(status);
            checks.Add(verified);
            _stage.Add(checks);
            bool Ready()
            {
                if (selected < 0) { status.text = "请先选中存在差错的那张凭证。"; return false; }
                if (op != "") { status.text = "先按等号完成运算，或用 C 清空后填写。"; return false; }
                if (int.TryParse(edit.value, out int value) && value > 0) return true;
                status.text = "更正金额需要填写正整数。";
                return false;
            }
            Submit("核销本页", Ready, () => (selected == error && int.Parse(edit.value) == answer,
                "A" + (first+error) + "    " + quantities[error] + " × " + prices[error] + " + " + fees[error] +
                " = " + answer + " 元。原账" + (offset > 0 ? "多记" : "少记") + Math.Abs(offset) + " 元。"));
        }
    }
}
