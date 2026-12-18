using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    public sealed partial class BankPage
    {
        string _page = "home", _receipt = "";
        bool _error;
        // [任务 08] 保留一次会话内用户对屏幕键盘的偏好。
        bool _showKeypad;
        BankVault Vault => _sim.Vault(_bank.Id);
        Color Brand => BankIdentity.Accent(_bank.Id);

        void SelectPage(string page)
        {
            _page = page;
            _receipt = "";
            _error = false;
            Draw();
        }

        void DrawBranch()
        {
            var v = Vault;
            var housing = Desk.Box("atm");
            housing.name = "bank-atm-" + _bank.Id;
            Root.Add(housing);
            // [任务 07 / 08] 行徽与文字并列，品牌色仅用于细分隔、余额卡和原有实体键。
            var mast = Desk.Box("bn-mast");
            mast.style.borderBottomColor = Brand;
            var back = Desk.Box("atm-wing");
            back.Add(Action("‹   返回银行大厅", Back, "bank-back"));
            mast.Add(back);
            mast.Add(BankIdentity.Badge(_bank.Id, _bank.Name));
            var identity = Desk.Box("atm-wing");
            identity.Add(Text("ATM   /   " + _bank.Id.ToUpperInvariant() + "   " + CountryLabel(_bank.CountryName), "bn-clock"));
            // [任务 03] 日期和时间保留独立数字列。
            var clock = Text(_sim.Clock.Date + "   " + _sim.Clock.TimeText, "bn-clock");
            clock.AddToClassList("bn-tabular");
            identity.Add(clock);
            mast.Add(identity);
            housing.Add(mast);

            var body = Desk.Box("bn-body");
            body.name = "bank-atm-body";
            SizeBody(body, Root.contentViewport.layout.height);
            housing.Add(body);
            var left = Desk.Box("atm-keys");
            var right = Desk.Box("atm-keys");
            left.name = "bank-left";
            right.name = "bank-right";
            void Key(VisualElement side, string id, string label)
            {
                bool selected = _page == id;
                var key = Action(label, () => SelectPage(id), "bank-tab-" + id, "atm-key");
                key.EnableInClassList("is-on", selected);
                if (selected) key.style.backgroundColor = Brand;
                var light = Desk.Box("atm-lamp");
                light.pickingMode = PickingMode.Ignore;
                if (side == left) light.style.right = 9;
                else light.style.left = 9;
                if (selected) light.style.backgroundColor = Color.white;
                else if (id == "security" && v.Blocked) light.style.backgroundColor = Desk.Amber;
                key.Add(light);
                side.Add(key);
            }
            Key(left, "home", "账户总览");
            Key(left, "deposit", "存入现金");
            Key(left, "withdraw", "取出现金");
            Key(left, "transfer", "跨行转账");
            Key(left, "flow", "账户流水");
            Key(right, "limit", "每日限额");
            Key(right, "goal", "储蓄目标");
            Key(right, "security", v.Blocked ? "柜员复核" : "安全中心");
            Key(right, "cards", "银行卡");
            Key(right, "special", v.SpecialName);
            body.Add(left);
            var screen = new ScrollView(ScrollViewMode.Vertical) { name = "bank-screen" };
            screen.AddToClassList("atm-glass");
            var center = Desk.Box("bn-main");
            center.name = "bank-content-" + _page;
            screen.Add(center);
            if (!string.IsNullOrEmpty(_receipt))
            {
                var receipt = Text((_error ? "未完成    " : "业务回执    ") + _receipt, "bn-receipt");
                receipt.name = "bank-receipt";
                receipt.style.borderLeftColor = _error ? (Color)new Color32(255,155,121,255) : Brand;
                center.Add(receipt);
            }
            switch (_page)
            {
                case "home":
                    Overview(center,v);
                    break;
                case "flow":
                    Heading(center,"账户流水","按发生顺序倒排，最多保留最近 120 条记录。");
                    Statement(center, v, v.Entries.Count);
                    break;
                case "cards":
                    Cards(center,v);
                    break;
                case "security":
                    Security(center,v);
                    break;
                default: Form(center, v); break;
            }
            body.Add(screen);
            body.Add(right);
            var service = Desk.Box("atm-service");
            service.Add(Text(_bank.Name + "    /    柜员  " + v.Staff, "bn-muted"));
            var status = Text(v.Blocked ? v.Guidance : "账户" + v.Status + "      可用存款   " + Cash(v.Available));
            status.style.flexGrow = 1;
            status.style.marginLeft = 18;
            if (v.Blocked) status.style.color = Desk.Amber;
            service.Add(status);
            service.Add(Action(v.Blocked ? "处理限制" : "柜员服务", () => SelectPage("security"), "bank-staff"));
            housing.Add(service);
        }

        static void SizeBody(VisualElement body, float height)
        {
            if (body != null && height > 0) body.style.height = Mathf.Max(345, height - 177);
        }

        static void Heading(VisualElement target, string title, string text)
        {
            target.Add(Text(title, "bn-title"));
            target.Add(Text(text, "bn-copy"));
        }

        static VisualElement Pair(string key, string value)
        {
            var line = Desk.Box("bn-pair");
            var left = Text(key,"bn-muted");
            left.style.flexGrow = 1;
            line.Add(left);
            line.Add(Text(value));
            return line;
        }

        void Overview(VisualElement center, BankVault v)
        {
            var card = Desk.Box("bn-account");
            card.style.backgroundColor = Brand;
            card.Add(Etching(_sim.BankBook.Banks.IndexOf(_bank)));
            card.Add(Text(_bank.Name + "    /    存款余额（元）","bn-white"));
            var bal = Text(v.Balance.ToYuanString(), "bn-balance");
            // [任务 03] ATM 余额等宽字体左对齐显示
            bal.AddToClassList("bn-tabular");
            bal.style.unityTextAlign = TextAnchor.MiddleLeft;
            card.Add(bal);
            card.Add(Text("可用存款    " + Cash(v.Available) + "         账户状态    " + v.Status,"bn-white"));
            center.Add(card);

            var totals = Desk.Box("bn-totals");
            totals.Add(Metric("可存交易现金",Cash(_sim.BankCashAvailable)));
            totals.Add(Metric("今日已转出",Cash(v.SpentToday)));
            totals.Add(Metric("剩余日限额",v.DailyLimit.Units > 0 ? Cash(v.Remaining) : "未设置"));
            center.Add(totals);
            var detail = Desk.Box("bn-pair");
            var benefits = Desk.Box("atm-benefits");
            benefits.Add(Text("本行专属    /    " + v.SpecialName, "bn-subhead"));
            benefits.Add(Text(v.SpecialDescription));
            detail.Add(benefits);
            detail.Add(Action("办理服务", () => SelectPage("special"), "bank-plan"));
            center.Add(detail);
            Goal(center,v);
            var top = Desk.Box("bn-row");
            var title = Text("近期流水","bn-subhead");
            title.style.flexGrow = 1;
            top.Add(title);
            top.Add(Action("查看全部", () => SelectPage("flow")));
            center.Add(top);
            Statement(center,v,4);
        }

        static VisualElement Etching(int identity)
        {
            var waves = Desk.Box("bn-etching");
            waves.pickingMode = PickingMode.Ignore;
            waves.generateVisualContent += ctx =>
            {
                var p = ctx.painter2D;
                float w = waves.contentRect.width, h = waves.contentRect.height;
                if (w < 1 || h < 1) return;
                p.lineWidth = 1.25f;
                p.strokeColor = new Color(1,1,1,.21f);
                for (int k=0;k<24;k++)
                {
                    p.BeginPath();
                    for (int j=0;j<=48;j++)
                    {
                        float x = j / 48f;
                        float z = .12f + k*.038f + .16f*Mathf.Sin(x*(5 + identity%6) + k*.095f + identity*.72f)
                            + (x-.5f)*.56f;
                        var pt = new Vector2(x*w,z*h);
                        if (j == 0) p.MoveTo(pt); else p.LineTo(pt);
                    }
                    p.Stroke();
                }
            };
            return waves;
        }

        void Goal(VisualElement target, BankVault v)
        {
            var box = Desk.Box("bn-progress-box");
            var top = Desk.Box("bn-row");
            var label = Text(v.Goal.Units > 0 ? "储蓄目标    " + Cash(v.Goal) +
                (v.Goal <= v.Balance ? "    已达成" : "    还差 " + Cash(v.Goal - v.Balance)) : "还没有为本行设置储蓄目标");
            label.style.flexGrow = 1;
            top.Add(label);
            if (_page != "goal")
                top.Add(Action("设置目标", () => SelectPage("goal")));
            box.Add(top);
            if (v.Goal.Units > 0)
            {
                var track = Desk.Box("bn-progress");
                var fill = Desk.Box("bn-filled");
                fill.style.width = Length.Percent(Math.Min(100, (float)v.Balance.Units * 100 / v.Goal.Units));
                track.Add(fill);
                box.Add(track);
            }
            target.Add(box);
        }

        static void Statement(VisualElement target, BankVault v, int count)
        {
            if (v.Entries.Count == 0)
            {
                target.Add(Text("暂无流水。存取款、转账或修改服务后，可在这里核对记录。","bn-copy"));
                return;
            }
            void Line(string day, string title, string movement, string after, bool header = false)
            {
                var row = Desk.Box(header ? "bn-headline" : "bn-line");
                row.Add(Text(day,"bn-day"));
                row.Add(Text(title,"bn-memo"));
                var mv = Text(movement, "bn-number");
                var af = Text(after, "bn-number");
                // [任务 03] 纯数字列用等宽字形，列头和破折号按中文排版。
                if (!header)
                {
                    if (movement != "—") mv.AddToClassList("bn-tabular");
                    af.AddToClassList("bn-tabular");
                }
                row.Add(mv);
                row.Add(af);
                target.Add(row);
            }
            Line("交易日","业务", "收支（元）","余额（元）",true);
            for (int i=v.Entries.Count-1; i>=Math.Max(0,v.Entries.Count-count); i--)
            {
                var entry = v.Entries[i];
                Line("第 "+entry.Day+" 日",entry.Title, entry.Delta.Units == 0 ? "—" : entry.Delta.ToSignedYuanString(),entry.Balance.ToYuanString());
            }
        }

        void Security(VisualElement box, BankVault v)
        {
            Heading(box,"安全中心", "挂失与复核只影响本行存款账户，其他银行与交易卡的市场权限保持不变。");
            box.Add(Pair("账户状态", v.Status));
            box.Add(Pair("经办柜员", v.Staff));
            box.Add(Text(v.Blocked ? v.Guidance :
                "当日连续三次取款或转账余额不足，或超出每日累计限额，本行将暂时停止收付，等待柜员复核。", "bn-copy"));
            box.Add(Text("最近操作","bn-subhead"));
            Statement(box,v,3);
            if (v.ReviewRequired)
                box.Add(Action("请 " + v.Staff + " 复核并恢复账户", () => Submit(VaultAction.Review),"bank-submit","primary"));
            else if (v.Locked)
                box.Add(Action("解除挂失", () => Submit(VaultAction.Unlock),"bank-submit","primary"));
            else
                box.Add(Action("挂失并暂停本行收付", () => Submit(VaultAction.Lock),"bank-submit"));
        }

        void Cards(VisualElement center, BankVault v)
        {
            var banking = _sim.Banking;
            var catalog = _sim.BankBook;
            var equity = _sim.Equity();
            Heading(center,"银行卡","银行卡管理市场准入。独立存款账户的余额不随用卡切换。");
            center.Add(Pair("发卡行",_bank.Name));
            center.Add(Pair("开卡与升级费用",Cash(_bank.IssueFee)));
            center.Add(Pair("外盘基础附加费率",Bps(_bank.FxBps + _bank.CommissionExtraBps)));
            center.Add(Pair("当前交易卡",banking.Label(catalog)));
            foreach (string kind in _bank.KindList)
            {
                var owned = banking.Find(_bank.Id,kind);
                int best = catalog.BestRank(_bank,kind,equity);
                string deny = catalog.Deny(_bank,kind,equity,banking);
                var line = Desk.Box("bn-pair");
                var state = Text(catalog.KindName(kind) + "    /    " + (owned == null ? "未开通" : catalog.RankLabel(owned.Rank)));
                state.style.flexGrow = 1;
                line.Add(state);
                if (owned != null)
                {
                    bool active = banking.ActiveBankId == _bank.Id && banking.ActiveKind == kind;
                    var use = Action(active ? "当前用卡" : "使用此卡", () => _onUse(_bank.Id,kind), "bank-use-"+kind);
                    use.SetEnabled(!active);
                    line.Add(use);
                }
                if (owned == null || best > owned.Rank)
                {
                    var button = Action((owned == null ? "开通" : "升级") + (best > 0 ? catalog.RankLabel(best) : ""),
                        () => _onOpen(_bank.Id,kind), "bank-issue-"+kind);
                    button.SetEnabled(deny == null && best > 0);
                    line.Add(button);
                }
                center.Add(line);
                if (deny != null) center.Add(Text(deny,"bn-copy"));
            }
        }

        void Submit(VaultAction action, long units = 0, string target = "")
        {
            var cmd = new VaultCommand(_bank.Id, action, units, target);
            var result = Transact == null ? cmd.Apply(_sim) : Transact(cmd);
            _receipt = result.Message;
            _error = !result.Ok;
            if (_error && Vault.Blocked) _page = "security";
            Draw();
        }

        static bool TryAmount(string raw, out long units)
        {
            units = 0;
            string text = (raw ?? "").Trim();
            int dot = text.IndexOf('.');
            if (dot >= 0 && text.Length - dot > 3) return false;
            if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal amount)
                || amount < 0 || amount > long.MaxValue / (decimal)Money.UnitsPerYuan) return false;
            units = (long)(amount * Money.UnitsPerYuan);
            return true;
        }

        void Form(VisualElement box, BankVault v)
        {
            VaultAction action;
            string submit;
            string caption = "金额（元）";
            bool needsAmount = true, needsTarget = false;
            switch (_page)
            {
                case "deposit":
                    action = VaultAction.Deposit;
                    Heading(box,"存入现金","将可用交易现金存到本行。挂单冻结与考核拨款不能存入。");
                    submit = "确认存入";
                    break;
                case "withdraw":
                    action = VaultAction.Withdraw;
                    Heading(box,"取出现金","从本行转回交易现金，取出后立即可用。与跨行转账共用每日限额。");
                    submit = "确认取出";
                    break;
                case "transfer":
                    action = VaultAction.Transfer;
                    Heading(box,"跨行转账","在本人不同银行的存款账户间划转。到账后可在双方流水中核对。");
                    submit = "确认转账";
                    needsTarget = true;
                    break;
                case "limit":
                    action = VaultAction.Limit;
                    Heading(box,"每日限额","限制本行当日累计取出和转账额度。填 0 取消限制。已用额度到下个交易日开盘清零。");
                    box.Add(Pair("当前限额", v.DailyLimit.Units == 0 ? "未设置" : Cash(v.DailyLimit)));
                    box.Add(Pair("今日已用", Cash(v.SpentToday)));
                    caption = "每日限额（元）";
                    submit = "保存限额";
                    break;
                case "goal":
                    action = VaultAction.Goal;
                    Heading(box,"储蓄目标","按本行存款余额显示储蓄进度，目标不锁定资金。填 0 清除目标。");
                    Goal(box,v);
                    caption = "储蓄目标（元）";
                    submit = "保存目标";
                    break;
                default:
                    action = VaultAction.Special;
                    Heading(box,v.SpecialName,v.SpecialDescription);
                    box.Add(Text("服务记录    /    " + v.SpecialStatus,"bn-copy"));
                    submit = v.SpecialButton;
                    needsAmount = v.SpecialAmount;
                    needsTarget = v.SpecialTarget;
                    if (_bank.Id == "jiangzuo" || _bank.Id == "maodian") caption = "希望保留的余额（元）";
                    if (_bank.Id == "yunxiu" || _bank.Id == "qianceng") caption = "目标可用现金（元）";
                    break;
            }

            var metrics = Desk.Box("bn-totals");
            metrics.Add(Metric("本行存款", Cash(v.Balance)));
            metrics.Add(Metric("可存交易现金", Cash(_sim.BankCashAvailable)));
            long spendable = Math.Min(v.Available.Units,v.Remaining.Units);
            metrics.Add(Metric("本日可转出", Cash(Money.FromUnits(spendable))));
            box.Add(metrics);
            if (v.Blocked)
            {
                box.Add(Text(v.Guidance, "bn-copy"));
                box.Add(Action("前往安全中心", () => SelectPage("security"), "bank-resolve","primary"));
                return;
            }

            DropdownField destination = null;
            var ids = new List<string>();
            if (needsTarget)
            {
                box.Add(Text("收款银行", "bn-field-label"));
                var names = new List<string>();
                foreach (var bank in _sim.BankBook.Banks)
                {
                    if (bank.Id == _bank.Id) continue;
                    names.Add(bank.Name + "    /    " + CountryLabel(bank.CountryName) + "    /    " + _sim.Vault(bank.Id).Status);
                    ids.Add(bank.Id);
                }
                destination = new DropdownField(names, -1) { name = "bank-target" };
                destination.AddToClassList("bn-select");
                destination.formatSelectedValueCallback = value => string.IsNullOrEmpty(value) ? "请选择收款银行" : value;
                box.Add(destination);
            }

            // [任务 08] 直接键入、快捷金额与可展开数字键盘共用同一金额。
            var inputs = Desk.Box("atm-inputs");
            var fields = Desk.Box("atm-fields");
            inputs.Add(fields);
            box.Add(inputs);
            const string help = "支持键盘输入，最多两位小数。";
            var message = Text(needsAmount ? help : "", "bn-feedback");
            TextField amount = null;
            if (needsAmount)
            {
                var keypad = Desk.Box("atm-pad");
                keypad.name = "bank-keypad";
                var title = Desk.Box("bn-entry-label");
                title.Add(Text(caption, "bn-field-label"));
                var toggle = new Button { name = "bank-keypad-toggle" };
                toggle.AddToClassList("bn-key-toggle");
                title.Add(toggle);
                fields.Add(title);
                void ApplyKeypad()
                {
                    keypad.style.display = _showKeypad ? DisplayStyle.Flex : DisplayStyle.None;
                    toggle.text = _showKeypad ? "收起数字键盘" : "显示数字键盘";
                    toggle.EnableInClassList("is-on", _showKeypad);
                }
                toggle.clicked += () =>
                {
                    _showKeypad = !_showKeypad;
                    ApplyKeypad();
                };
                ApplyKeypad();
                amount = new TextField { name = "bank-amount", maxLength = 18 };
                amount.AddToClassList("bare-field");
                amount.AddToClassList("bn-money");
                amount.textEdition.placeholder = "0.00";
                fields.Add(amount);
                var quick = Desk.Box("bn-quick");
                foreach (var value in new[] { "100", "1000", "5000", "10000" })
                    quick.Add(Action(value, () => amount.value = value, "bank-quick-" + value, "bn-amount"));
                if (action == VaultAction.Deposit || action == VaultAction.Transfer || action == VaultAction.Withdraw)
                {
                    var all = action == VaultAction.Deposit ? _sim.BankCashAvailable : Money.FromUnits(spendable);
                    quick.Add(Action("全部", () => amount.value = all.ToYuanString()));
                }
                if (action == VaultAction.Goal || action == VaultAction.Limit)
                    quick.Add(Action("清除", () => amount.value = "0"));
                fields.Add(quick);
                foreach (string digit in new[] { "1","2","3","4","5","6","7","8","9",".","0","退格" })
                    keypad.Add(Action(digit, () =>
                    {
                        string value = amount.value ?? "";
                        if (digit == "退格") amount.value = value.Length > 0 ? value.Substring(0,value.Length-1) : "";
                        else if (digit != "." || !value.Contains("."))
                            amount.value = value.Length == 0 && digit == "." ? "0." : value + digit;
                    }, "bank-digit-" + digit, "atm-digit"));
                inputs.Add(keypad);
                amount.RegisterValueChangedCallback(e =>
                {
                    // [任务 08] 提交前区分空值、格式错误、限额和实际到账余额。
                    message.RemoveFromClassList("is-warning");
                    if (string.IsNullOrWhiteSpace(e.newValue)) { message.text = help; return; }
                    if (!TryAmount(e.newValue, out long n))
                    {
                        message.AddToClassList("is-warning");
                        message.text = "请输入有效的非负金额，最多两位小数。";
                        return;
                    }
                    message.text = "";
                    if (action == VaultAction.Transfer || action == VaultAction.Withdraw)
                    {
                        message.EnableInClassList("is-warning", n > spendable);
                        if (n > v.Available.Units) message.text = "申请金额超过本行可用余额。";
                        else if (v.DailyLimit.Units > 0 && n > v.Remaining.Units)
                            message.text = "超出今日剩余额度，继续提交将暂停本行收付并进入柜员复核。";
                        else message.text = "办理后本行余额    " + Cash(v.Balance - Money.FromUnits(n));
                    }
                    if (action == VaultAction.Deposit)
                    {
                        message.EnableInClassList("is-warning", n > _sim.BankCashAvailable.Units);
                        message.text = n > _sim.BankCashAvailable.Units ? "可存交易现金不足。" :
                            "存入后本行余额    " + Cash(v.Balance + Money.FromUnits(n));
                    }
                });
            }
            fields.Add(message);
            var confirm = Action(submit, () =>
            {
                if (needsTarget && (destination.index < 0 || destination.index >= ids.Count))
                {
                    message.AddToClassList("is-warning");
                    message.text = "请先选择收款银行。";
                    return;
                }
                long units = 0;
                if (needsAmount && !TryAmount(amount.value, out units))
                {
                    message.AddToClassList("is-warning");
                    message.text = "请输入有效的非负金额，最多两位小数。";
                    return;
                }
                Submit(action, units, needsTarget ? ids[destination.index] : "");
            }, "bank-submit", "primary");
            // [任务 08 / 09c] 统一确认按钮的颜色与宽度。
            fields.Add(confirm);
        }
    }
}
