using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    /// <summary>
    /// 生涯页：信用和教训、服刑、打工、自营考核、民间借贷、实盘赛。
    /// 内容按交易日和状态签名重建，不随每分钟的价格跳动重建。
    /// </summary>
    public sealed partial class CareerPage
    {
        public readonly ScrollView Root = new ScrollView(ScrollViewMode.Vertical);
        /// <summary>外卖骑手点「开始执勤」时由宿主打开 2D 跑单小游戏；为 null 时退回文字小游戏。</summary>
        public Action RiderDuty;
        string _painted = "";
        int _tab;

        public CareerPage()
        {
            // [任务 12] 扩展生涯页内容区宽度至 1420，改善宽屏下四周大黑洞留白
            Desk.Center(Root, 1420);
            Root.AddToClassList("career-page");
            var sheet = Resources.Load<StyleSheet>("Career");
            if (sheet != null) Root.styleSheets.Add(sheet);
        }

        public void Invalidate()
        {
            _painted = "";
        }

        public void Show(GameSimulation sim, Action<ICommand> run)
        {
            string key = Signature(sim);
            if (key == _painted)
                return;
            _painted = key;

            Root.Clear();
            if (sim.CareerProjects && !sim.Imprisoned)
                Root.Add(Header(sim, run));
            else
            {
                Root.Add(Desk.Text("我的生涯", "headline"));
                Root.Add(Status(sim, run));
            }
            if (sim.Hardcore)
            {
                var note = Card("硬核模式");
                note.Add(Note("硬核模式没有打工、借贷、比赛和自营考核。破产或入狱就是这一局的结局。"));
                Root.Add(note);
                return;
            }
            var tabs = Desk.Box("career-tabs");
            var names = new[] { "导师", "人物委托", "上岗执勤", "交易室与资产", "自营考核", "实盘赛", "借款与还款", "生涯记录" };
            if (!sim.CareerProjects && (_tab < 2 || _tab == 7)) _tab = 3;
            for (int i = sim.CareerProjects ? 0 : 2; i < (sim.CareerProjects ? names.Length : names.Length - 1); i++)
            {
                int tab = i;
                var button = Desk.Action(names[i], () => OpenTab(tab, sim, run));
                button.name = "career-tab-" + tab;
                button.EnableInClassList("is-on", tab == _tab);
                tabs.Add(button);
            }
            Root.Add(tabs);
            if (sim.CareerProjects && !sim.Imprisoned)
            {
                if (sim.ActiveProject != null && _tab != 1)
                    Root.Add(Line(sim.ProjectReminder, "", Btn("查看委托", () => OpenTab(1, sim, run))));
                if (sim.CorrectionsPending > 0 && _tab != 2)
                    Root.Add(Line("报社待勘误 " + sim.CorrectionsPending + " 版", "下次编辑奖金将扣减 " + sim.EditorBonusPenalty + "%。",
                        Btn("更正校样", () => OpenCorrection(sim, run))));
            }
            switch (_tab)
            {
                case 0: Root.Add(Mentor(sim, run)); break;
                case 1: Root.Add(Contacts(sim, run)); break;
                case 2:
                    Root.Add(Jobs(sim, run, RiderDuty));
                    if (sim.CareerProjects) Root.Add(Newsroom(sim, run));
                    break;
                case 3: Root.Add(Lifestyle(sim, run)); break;
                case 4: Root.Add(Firms(sim, run)); break;
                case 5: Root.Add(Contest(sim, run)); break;
                case 6: Root.Add(Loan(sim, run)); break;
                case 7: Root.Add(History(sim)); break;
            }
        }

        static VisualElement Status(GameSimulation sim, Action<ICommand> run)
        {
            CareerState career = sim.Career;
            ComebackState comeback = sim.Comeback;
            var card = Card("个人档案");
            card.Add(Kv("当前交易室", sim.DeskName + "    ·    声望 " + sim.Prestige));
            card.Add(Kv("信用", career.Credit.ToString()));
            card.Add(Kv("总资产", EarningsCalendar.Big(sim.Equity())));
            if (sim.AssetsResaleTotal.Units > 0)
                card.Add(Kv("实物资产可应急变现", EarningsCalendar.Big(sim.AssetsResaleTotal)));
            card.Add(Kv("靠工作和比赛赚回", EarningsCalendar.Big(comeback.Earned)));
            if (sim.CareerProjects)
            {
                card.Add(Kv("人物委托净收入", sim.ProjectNet.ToSignedYuanString() + " 元"));
                card.Add(Kv("已实现交易净利", sim.MentorProfit.ToSignedYuanString() + " 元"));
                card.Add(Kv("职责与导师声望", sim.ProjectPrestige.ToString()));
            }
            if (career.EasternExchangeBanned)
                card.Add(Kv("东方交易所", "终身禁入"));
            if (career.Bankrupt)
                card.Add(Note("你破产了。先找份工作或参加自营考核，把本金赚回来；总资产回到正数就不算破产了。"));
            if (career.Imprisoned)
            {
                card.Add(Kv("刑期还剩", career.RemainingSentenceDays + " 个交易日"));
                card.Add(Note("服刑期间不能交易、上班或参赛。市场照常运行，出来时已是一两年后。"));
                card.Add(Wide("服完刑期", () => run(new ServeSentenceCommand()), 160));
            }
            if (career.GameOver)
                card.Add(Note("硬核模式：这一局到此结束。"));
            if (career.RecordedLessons.Count > 0)
            {
                var head = new Label("教训");
                head.AddToClassList("card-title");
                head.style.marginTop = 10;
                card.Add(head);
                for (int i = 0; i < career.RecordedLessons.Count; i++)
                    card.Add(Note("· " + career.RecordedLessons[i].Text));
            }
            return card;
        }

        static VisualElement Lifestyle(GameSimulation sim, Action<ICommand> run)
        {
            var root = new VisualElement();
            var deskCard = Card("交易室    /    " + sim.DeskName);
            deskCard.Add(Note("席位按级购置，变卖后按仍持有的最高等级计算。资产不计入交易账户净值。"));
            var assetCard = Card("实物资产    /    声望 " + sim.Prestige);
            assetCard.Add(Note(sim.CareerProjects ? "购置后可在「人物委托」查看专属职责。卖掉关联资产会中止委托，已付成本不退。"
                : "发生资金短缺时，可按标明的比例变卖。"));
            for (int i = 0; i < LifestyleCatalog.Items.Length; i++)
            {
                LifestyleItem item = LifestyleCatalog.Items[i];
                bool owned = sim.OwnsAsset(item.Id);
                string title = item.Name + "    " + EarningsCalendar.Big(item.Price) + "  ·  声望 +" + item.Prestige;
                string detail = item.Perk + (owned ? "（已拥有，紧急变卖可回收 " + EarningsCalendar.Big(item.ResaleValue) + "）" : "");
                string id = item.Id;
                var offer = sim.CareerProjects ? ProjectOffer.Find(id) : null;
                if (offer != null) detail += "\n" + offer.Contact + "    /    " + offer.Title;
                Button btn = owned
                    ? Btn("变卖 " + EarningsCalendar.Big(item.ResaleValue), () =>
                    {
                        if (sim.ActiveProject?.Offer.Id == id)
                            Confirm(deskCard, "确认变卖" + item.Name, "将终止「" + offer.Title + "」，已付成本不退。", "变卖并终止", () => run(new SellAssetCommand(id)));
                        else run(new SellAssetCommand(id));
                    })
                    : Btn("购置", () => run(new BuyAssetCommand(id)));
                if (!owned && (sim.Imprisoned || sim.TradableSpendable.Units < item.Price.Units || (item.DeskLevel > 1 && sim.DeskLevel < item.DeskLevel - 1)))
                    Disable(btn);
                if (owned && sim.Imprisoned)
                    Disable(btn);
                (item.Category == "desk" ? deskCard : assetCard).Add(Line(title, detail, btn));
            }
            root.Add(deskCard);
            root.Add(assetCard);
            return root;
        }

        static VisualElement Jobs(GameSimulation sim, Action<ICommand> run, Action riderDuty)
        {
            ComebackRules rules = sim.ComebackBook;
            JobOffer current = sim.Comeback.Job;
            var card = Card("今日岗位    /    每个交易日可执勤一次");
            bool done = sim.Comeback.DutyDay == sim.Clock.TradingDayIndex;
            bool trading = sim.Phase == SessionPhase.Trading;
            bool rider = current != null && current.Id == "rider";
            if (!string.IsNullOrEmpty(sim.Comeback.ShiftReport))
                card.Add(Desk.Text(sim.Comeback.ShiftReport, "hint"));
            if (current != null && !sim.Imprisoned)
            {
                card.Add(Kv("满意度", sim.Comeback.Satisfaction + " / 100    ·    高分执勤 " + sim.Comeback.GoodShifts + " 次（每 3 次提升信用）"));
                var duty = Desk.Action(done ? "今日已执勤" : "开始执勤", () =>
                {
                    if (rider && riderDuty != null) riderDuty();
                    else DutyDesk.Open(card, sim, run);
                }, "primary");
                duty.SetEnabled(!done && trading);
                card.Add(duty);
                if (!done && !trading)
                    card.Add(Note("收盘后不能再执勤，下一个交易日开盘再来。"));
                else if (rider && !done)
                    card.Add(Note("外卖骑手是 2D 跑单小游戏：120 秒内按路线取餐送餐，成绩计入满意度，奖金按得分结算。跑单时行情会暂停。"));
            }
            card.Add(Note(current == null
                ? "上岗后选择开始执勤。夜班需执勤才发底薪，其他岗位自动发底薪。奖金按满意度和得分结算，满意度低于 25 会被解聘。"
                : "现在在做" + current.Name + "，日薪 " + current.Wage.ToYuanString() + " 元。夜班必须执勤，满意度低于 25 会被解聘。"));
            for (int i = 0; i < rules.Jobs.Count; i++)
            {
                JobOffer job = rules.Jobs[i];
                bool here = current != null && current.Id == job.Id;
                bool allowed = (int)sim.Career.Credit <= (int)job.MinCredit && !sim.Imprisoned;
                string text = job.Name + "  日薪 " + job.Wage.ToYuanString() + " 元 · 信用 " + job.MinCredit + " 以上";
                string id = job.Id;
                Button button = here
                    ? Btn("辞职", () => run(new QuitJobCommand()))
                    : Btn("上岗", () => run(new TakeJobCommand(id)));
                if (done || (!here && !allowed) || (sim.Comeback.FiredFrom == id && sim.Clock.TradingDayIndex <= sim.Comeback.BlockedThrough))
                    Disable(button);
                card.Add(Line(text, job.Note, button));
            }
            return card;
        }

        static VisualElement Firms(GameSimulation sim, Action<ICommand> run)
        {
            ComebackRules rules = sim.ComebackBook;
            ComebackState comeback = sim.Comeback;
            var card = Card("自营交易公司考核");
            if (sim.Chapter != null)
            {
                card.Add(Note("独立章节使用专属账户，不能同时参加自营考核。"));
                return card;
            }
            card.Add(Note("公司拨一笔本金进你的账户。期限内收益到目标、回撤不超线就通过：按分成拿利润，信用升一档。没过的话亏损先由公司本金承担。工资和奖金不算收益。"));
            Challenge active = comeback.Challenge;
            if (active != null)
            {
                Money adjusted = sim.Equity() - active.Outside;
                int gain = ComebackState.Bps(adjusted - active.StartEquity, active.Firm.Stake);
                int drawdown = ComebackState.Bps(active.PeakEquity - adjusted, active.Firm.Stake);
                card.Add(Kv("进行中", active.Firm.Name));
                card.Add(Kv("收益 / 目标", Percent(gain) + " / " + Percent(active.Firm.TargetBps)));
                card.Add(Kv("回撤 / 上限", Percent(Math.Max(0, drawdown)) + " / " + Percent(active.Firm.MaxDrawdownBps)));
                card.Add(Kv("剩余", active.DaysLeft + " 个交易日"));
            }
            for (int i = 0; i < rules.Firms.Count; i++)
            {
                PropFirm firm = rules.Firms[i];
                bool passed = comeback.PassedFirms.Contains(firm.Id);
                string text = firm.Name + "  本金 " + EarningsCalendar.Big(firm.Stake) + " · 目标 " + Percent(firm.TargetBps)
                    + " · 回撤上限 " + Percent(firm.MaxDrawdownBps) + " · " + firm.Days + " 天 · 分成 " + Percent(firm.SplitBps);
                string detail = (firm.Fee.Units > 0 ? "考核费 " + firm.Fee.ToYuanString() + " 元" : "免考核费")
                    + (passed ? " · 已通过" : "")
                    + (comeback.Passed(firm.Requires) ? "" : " · 要先通过上一级");
                string id = firm.Id;
                Button button = Btn("入场笔试", () => DutyDesk.Open(card, sim, run, firm));
                if (active != null || sim.Imprisoned || !comeback.Passed(firm.Requires))
                    Disable(button);
                card.Add(Line(text, detail, button));
            }
            return card;
        }

        static VisualElement Loan(GameSimulation sim, Action<ICommand> run)
        {
            LoanTerms terms = sim.ComebackBook.Loan;
            ComebackState comeback = sim.Comeback;
            Money limit = terms.LimitFor(sim.Career.Credit);
            var card = Card(terms.Name + "    /    模拟借款账户");
            Money room = Money.FromUnits(Math.Max(0, limit.Units - comeback.LoanDebt.Units));
            // [任务 03/09c/12] 额度与账单分栏，数字跟随盘口字面，单独保留中文单位。
            var split = Desk.Box("loan-split");
            card.AddToClassList("loan-half");
            split.Add(card);
            var editor = Card("模拟借款    /    账单预览");
            editor.AddToClassList("loan-half");
            split.Add(editor);
            card.Add(Desk.Text("可用额度（元）", "section"));
            var balanceLabel = Desk.Text(room.ToYuanString(), "mono");
            balanceLabel.AddToClassList("loan-amount");
            card.Add(balanceLabel);
            card.Add(Note("信用 " + sim.Career.Credit + "     总限额 " + limit.ToYuanString()));
            card.Add(Kv("已用额度（含利息）", comeback.LoanDebt.ToYuanString() + " 元"));
            card.Add(Kv("日利率", Percent(terms.DailyBps)));
            int days = comeback.LoanDebt.Units == 0 ? terms.Days : comeback.LoanDaysLeft;
            card.Add(Kv("还款期限", comeback.LoanOverdue ? "已逾期" : days + " 个交易日"));
            card.Add(Note("收盘按未还余额计息。追加借款沿用原到期日。到期自动从可用现金扣款，逾期信用降至 D。"));
            var field = new TextField { value = "1000", isDelayed = false };
            field.AddToClassList("bare-field");
            field.AddToClassList("number-input");
            var row = Desk.Box("dialog-actions");
            var termsText = Desk.Text("", "hint");
            var confirm = Desk.Action("核对账单", () =>
            {
                if (!Amount(out long amount)) return;
                Desk.Modal(card, close =>
                {
                    var panel = Desk.Box("dialog");
                    panel.Add(Desk.Text(terms.Name + "    /    申请确认", "headline"));
                    panel.Add(Desk.Text("本次模拟借款 " + Money.FromYuan(amount).ToYuanString() + " 元"));
                    panel.Add(Desk.Text(termsText.text, "section"));
                    panel.Add(Desk.Text("按日复利。提前还款后按剩余余额计息。仅影响游戏内账户。", "hint"));
                    var actions = Desk.Box("dialog-actions");
                    actions.Add(Desk.Action("返回", close));
                    actions.Add(Desk.Action("确认借入", () => { close(); run(new BorrowCommand(Money.FromYuan(amount).Units)); }, "primary"));
                    panel.Add(actions);
                    return panel;
                });
            });
            bool Amount(out long amount) => long.TryParse(field.value, out amount) && amount > 0 &&
                amount <= room.Units / Money.UnitsPerYuan && !comeback.LoanOverdue && !sim.Imprisoned;
            void Quote()
            {
                bool ok = Amount(out long amount);
                confirm.SetEnabled(ok);
                if (!ok) { termsText.text = "请输入可用额度内的整数金额，逾期或服刑时不可新增借款。"; return; }
                long balance = comeback.LoanDebt.Units + Money.FromYuan(amount).Units;
                long due = balance;
                for (int i = 0; i < days; i++) due += Math.Max(1L, Money.DivRound(due * terms.DailyBps, 10000));
                termsText.text = "含原欠款，" + days + " 天预计新增利息 " + Money.FromUnits(due-balance).ToYuanString() +
                    " 元，到期预计应还 " + Money.FromUnits(due).ToYuanString() + " 元。";
            }
            field.RegisterValueChangedCallback(_ => Quote());
            editor.Add(Desk.Text("借款金额（元）", "section"));
            editor.Add(field);
            editor.Add(termsText);
            Quote();
            confirm.AddToClassList("primary");
            var repay = Desk.Action("用可用现金还款", () => run(new RepayLoanCommand()));
            repay.SetEnabled(comeback.LoanDebt.Units > 0);
            row.Add(repay);
            row.Add(confirm);
            editor.Add(row);
            return split;
        }

        static VisualElement Contest(GameSimulation sim, Action<ICommand> run)
        {
            ContestTerms terms = sim.ComebackBook.Contest;
            ContestEntry entry = sim.Comeback.Contest;
            var card = Card("专属赛场    /    " + terms.Name);
            card.Add(Desk.Text(entry == null ? "报名开放" : "第 " + (terms.Days - entry.DaysLeft + 1) + " 个比赛日", "headline"));
            var prizes = new List<string>();
            for (int i = 0; i < terms.Prizes.Count; i++)
                prizes.Add("第 " + (i + 1) + " 名 " + terms.Prizes[i].ToYuanString() + " 元");
            card.Add(Note(terms.Field + " 人参赛，" + terms.Days + " 个交易日后按总资产收益率排名。" + string.Join("，", prizes) + "。"));
            if (sim.Comeback.ContestsWon > 0)
                card.Add(Kv("拿过奖", sim.Comeback.ContestsWon + " 次"));
            if (entry != null)
            {
                int ret = ComebackState.Bps(sim.Equity() - entry.StartEquity, entry.StartEquity);
                card.Add(Kv("当前收益", Percent(ret)));
                var bar = new ProgressBar { lowValue = 0, highValue = terms.Days, value = terms.Days - entry.DaysLeft, title = "赛程" };
                card.Add(bar);
                card.Add(Kv("剩余", entry.DaysLeft + " 个交易日"));
                int elapsed = Math.Max(1, terms.Days - entry.DaysLeft + 1);
                var board = ComebackState.LiveBoard(ret, elapsed, sim.Seed ^ (ulong)(entry.StartDay + 17) * 0x9E3779B97F4A7C15UL);
                card.Add(Desk.Text("实时榜首对决", "section"));
                for (int i = 0; i < board.Count; i++)
                {
                    ContestStanding rowItem = board[i];
                    var kv = Kv("#" + (i + 1) + "  " + rowItem.Name, Percent(rowItem.ReturnBps));
                    if (rowItem.IsPlayer)
                        kv.AddToClassList("is-on");
                    card.Add(kv);
                }
            }
            Button join = Btn("报名（" + terms.Fee.ToYuanString() + " 元）", () => run(new JoinContestCommand()));
            if (entry != null || sim.Imprisoned)
                Disable(join);
            var row = new VisualElement();
            row.AddToClassList("btn-row");
            join.style.flexGrow = 0;
            join.style.width = 220;
            row.Add(join);
            card.Add(row);
            return card;
        }

        static string Signature(GameSimulation sim)
        {
            CareerState career = sim.Career;
            ComebackState comeback = sim.Comeback;
            return sim.Clock.TradingDayIndex + "|" + sim.Phase + "|" + sim.CareerProjects + "|" + sim.CareerLog.Count
                + "|" + sim.Trades.Count + "|" + career.Credit + career.Bankrupt + career.Imprisoned + career.RemainingSentenceDays
                + "|" + (comeback.Job == null ? "" : comeback.Job.Id)
                + "|" + (comeback.Challenge == null ? "" : comeback.Challenge.Firm.Id + comeback.Challenge.DaysLeft)
                + "|" + comeback.LoanDebt.Units + comeback.LoanOverdue
                + "|" + (comeback.Contest == null ? "" : comeback.Contest.DaysLeft.ToString())
                + "|" + comeback.DutyDay + "|" + comeback.Satisfaction
                + "|" + comeback.PassedFirms.Count + "|" + comeback.ContestsWon
                + "|" + sim.OwnedAssets.Count + "|" + sim.DeskLevel
                + "|" + sim.Account.Cash.Units / Money.UnitsPerYuan / 1000;
        }

        static string Percent(int bps)
        {
            string sign = bps < 0 ? "-" : "";
            int abs = Math.Abs(bps);
            return sign + (abs / 100) + "." + (abs % 100).ToString("00") + "%";
        }

        static VisualElement Line(string text, string detail, Button button)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginTop = 8;
            var col = new VisualElement();
            col.style.flexGrow = 1;
            col.style.flexShrink = 1;
            var label = new Label(text);
            label.AddToClassList("v");
            label.style.whiteSpace = WhiteSpace.Normal;
            col.Add(label);
            if (!string.IsNullOrEmpty(detail))
                col.Add(Note(detail));
            row.Add(col);
            button.style.flexGrow = 0;
            button.style.width = 120;
            row.Add(button);
            return row;
        }

        static VisualElement Card(string title)
        {
            var card = new VisualElement();
            card.AddToClassList("card");
            // [任务 12] 页面统一控制列宽，避免选项卡下方出现窄列。
            card.style.width = Length.Percent(100);
            var head = new Label(title);
            head.AddToClassList("card-title");
            card.Add(head);
            return card;
        }

        static VisualElement Kv(string key, string value)
        {
            var row = new VisualElement();
            row.AddToClassList("kv");
            var k = new Label(key);
            k.AddToClassList("k");
            var v = new Label(value);
            v.AddToClassList("v");
            row.Add(k);
            row.Add(v);
            return row;
        }

        static Label Note(string text)
        {
            var label = new Label(text);
            label.AddToClassList("k");
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginTop = 4;
            return label;
        }

        static Button Wide(string text, System.Action onClick, int width)
        {
            Button button = Btn(text, onClick);
            button.style.flexGrow = 0;
            button.style.width = width;
            button.style.marginTop = 8;
            return button;
        }

        static Button Btn(string text, System.Action onClick)
        {
            var button = new Button { text = text };
            button.AddToClassList("btn");
            button.clicked += onClick;
            return button;
        }

        static void Disable(Button button)
        {
            button.SetEnabled(false);
            button.style.opacity = 0.4f;
        }
    }
}
