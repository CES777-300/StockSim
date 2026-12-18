using System;
using StockSim.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace StockSim.Unity
{
    public sealed partial class CareerPage
    {
        void OpenTab(int tab, GameSimulation sim, Action<ICommand> run)
        {
            SoundDesk.PlayClick();
            _tab = tab;
            Invalidate();
            Show(sim, run);
            Root.scrollOffset = Vector2.zero;
        }

        VisualElement Header(GameSimulation sim, Action<ICommand> run)
        {
            var header = Desk.Box("career-head");
            header.Add(Desk.Text("我的生涯", "headline"));
            header.Add(Desk.Text("第 " + sim.RunDay + " 日      " + sim.DeskName + "      声望 " + sim.Prestige
                + "      信用 " + sim.Career.Credit + "      账户净值 " + EarningsCalendar.Big(sim.Equity()), "career-summary"));
            header.Add(Desk.Action("个人档案", () => Desk.Modal(Root, close =>
            {
                var panel = Desk.Box("dialog");
                var scroll = new ScrollView();
                scroll.style.maxHeight = 450;
                scroll.Add(Status(sim, run));
                panel.Add(scroll);
                panel.Add(Desk.Action("返回生涯", close));
                return panel;
            })));
            return header;
        }

        static void Confirm(VisualElement origin, string title, string note, string label, Action submit)
        {
            Desk.Modal(origin, close =>
            {
                var panel = Desk.Box("dialog");
                panel.Add(Desk.Text(title, "headline"));
                panel.Add(Desk.Text(note));
                var actions = Desk.Box("btn-row");
                actions.Add(Desk.Action("返回", close));
                actions.Add(Desk.Action(label, () => { close(); submit(); }, "primary"));
                panel.Add(actions);
                return panel;
            });
        }

        VisualElement Mentor(GameSimulation sim, Action<ICommand> run)
        {
            var body = new VisualElement();
            var mentor = Card("林澈    /    " + (sim.MentorGraduated ? "正式带教员" : "交易见习"));
            var rail = Desk.Box("career-rail");
            int step = sim.MentorGraduated ? 4 : sim.MentorReviews == 2 ? 3 : sim.MentorReviews == 1 ? 2 : sim.Trades.Count == 0 ? 0 : 1;
            string[] names = { "首次成交", "核对首份回单", "跨日复核", "累计净利达标" };
            for (int i = 0; i < names.Length; i++)
            {
                var stop = Desk.Text((i < step ? "已完成    " : "0" + (i + 1) + "    ") + names[i], "career-stop");
                stop.EnableInClassList("achieved", i < step);
                stop.EnableInClassList("now", i == step);
                rail.Add(stop);
            }
            mentor.Add(rail);
            mentor.Add(Desk.Text(sim.MentorNext, "career-callout"));
            mentor.Add(Kv("累计平仓净利    /    转正目标", sim.MentorProfit.ToSignedYuanString() + "   /   " + sim.GoalProfit.ToYuanString() + " 元"));
            mentor.Add(Note("自主平仓和自动清仓都计入累计净利，已扣开平仓费用。只有自主平仓产生待复核回单。工资、委托、资产买卖和存取款单独记账。"));
            if (sim.CanGraduate)
            {
                var sign = Desk.Action("签收转正函    /    声望 +10", () => run(new CareerActionCommand(CareerAction.Graduate)), "primary");
                sign.SetEnabled(!sim.Imprisoned);
                mentor.Add(sign);
            }
            body.Add(mentor);

            var fill = sim.MentorReceipt;
            if (fill != null)
            {
                var receipt = Card(fill.DateText + "    /    回单 #" + fill.Id + "    /    " + fill.Ticker + "    "
                    + (fill.Side == Side.Buy ? "平空" : "卖出") + " " + fill.Quantity + " 股");
                Money totalFees = fill.OpeningFee + fill.Fee;
                receipt.Add(Kv("成交价差合计（扣费前）", (fill.ClosedPnl.Value + totalFees).ToSignedYuanString() + " 元"));
                receipt.Add(Kv("分摊的开仓费用    /    本次平仓费用", fill.OpeningFee.ToYuanString() + "    /    " + fill.Fee.ToYuanString() + " 元"));
                if (!string.IsNullOrEmpty(fill.Context)) receipt.Add(Note("成交时消息    " + fill.Context));
                receipt.Add(Desk.Text("林澈问，这笔回单的实际结果属于哪一种？", "career-callout"));
                var answers = Desk.Box("career-rail");
                foreach (ReceiptResult result in Enum.GetValues(typeof(ReceiptResult)))
                {
                    var answer = Btn(GameSimulation.ReceiptLabel(result), () =>
                        run(new CareerActionCommand(CareerAction.ReviewFill, fill.Id, (int)result)));
                    answer.name = "audit-fill-" + result;
                    answer.SetEnabled(!sim.Imprisoned);
                    answers.Add(answer);
                }
                receipt.Add(answers);
                body.Add(receipt);
            }
            var work = Card("人物委托    /    " + (sim.ActiveProject == null ? "尚未接单" : sim.ActiveProject.Offer.Contact));
            work.Add(Line(sim.ActiveProject == null ? "站长正在找人送最后一份晚餐" : sim.ProjectReminder,
                "每位委托人首次完整交付可得 5 声望。声望达到 20 后，简馆长会请你接手街角档案馆。",
                Btn("查看委托", () => OpenTab(1, sim, run))));
            if (sim.CareerLog.Count > 0) work.Add(Note(sim.CareerLog[sim.CareerLog.Count - 1]));
            body.Add(work);
            // [任务 12] 导师与当前回单并排放置，收入分账可直接进入生涯记录。
            var overview = Desk.Box("career-overview");
            body.AddToClassList("career-main");
            overview.Add(body);
            var side = Desk.Box("career-brief");
            side.Add(Desk.Scene("career"));
            side.Add(Desk.Text("收入分账", "section"));
            side.Add(Kv("交易净利", sim.MentorProfit.ToSignedYuanString()));
            side.Add(Kv("人物委托净收入", sim.ProjectNet.ToSignedYuanString()));
            side.Add(Kv("工作与比赛所得", sim.Comeback.Earned.ToYuanString()));
            side.Add(Desk.Action("查看生涯记录", () => OpenTab(7, sim, run)));
            overview.Add(side);
            return overview;
        }

        static string WorkTerms(GameSimulation sim, ProjectOffer offer, bool follow)
        {
            var job = sim.ComebackBook.FindJob(follow ? offer.NextJob : offer.FirstJob);
            return (job == null ? "岗位未开放" : job.Name + "  " + (follow ? offer.NextScore : offer.FirstScore) + " 分，信用 " + job.MinCredit)
                + "    /    支出 " + (follow ? offer.NextCost : offer.Cost).ToYuanString()
                + "    /    交付收款 " + (follow ? offer.NextPay : offer.Pay).ToYuanString() + " 元";
        }

        VisualElement Contacts(GameSimulation sim, Action<ICommand> run)
        {
            var body = new VisualElement();
            if (sim.ActiveProject != null) body.Add(ProjectCard(sim, run));
            var guide = Card("委托簿    /    累计净收入 " + sim.ProjectNet.ToSignedYuanString() + " 元");
            guide.Add(Note("同一时间只能接一单。每项职责有两个可用执勤日，每天限执勤一次。交付当场收款，后续可交给同事，也可继续跟进。"));
            guide.Add(Note("首次完整交付每位委托人的两项职责，声望 +5。任务结束后隔一个交易日可再接。主动退出或到期未完成，已付成本不退。"));
            if (sim.ActiveProject == null)
            {
                foreach (var offer in ProjectOffer.All)
                {
                    if (sim.ProjectBlock(offer).Length > 0) continue;
                    var line = Desk.Box("career-offer");
                    int count = sim.CompletedProjects(offer.Id);
                    var accept = Btn("核对并接单", () => Confirm(Root, offer.Title,
                        offer.Brief + "\n\n首项    " + WorkTerms(sim, offer, false) + "\n后续    " + WorkTerms(sim, offer, true)
                        + "\n\n自首个可用班次起，两日内交付首项。接单时扣除首项成本，需另行上岗执勤。",
                        "确认接单", () => run(new CareerActionCommand(CareerAction.Accept, contact: offer.Id))));
                    accept.name = "project-accept-" + offer.Id;
                    line.Add(Line(offer.Title + "    /    " + offer.Contact + (count > 0 ? "    已完成 " + count + " 次" : ""),
                        offer.Brief, accept));
                    line.Add(Note(WorkTerms(sim, offer, false)));
                    guide.Add(line);
                }
            }
            body.Add(guide);
            if (sim.ActiveProject == null)
            {
                var locked = Card("还需要什么    /    持有资产或满足资格可接单");
                foreach (var offer in ProjectOffer.All)
                {
                    string gate = sim.ProjectBlock(offer);
                    if (gate.Length > 0) locked.Add(Kv(offer.Title + "    ·    " + offer.Contact, gate));
                }
                body.Add(locked);
            }
            return body;
        }

        VisualElement ProjectCard(GameSimulation sim, Action<ICommand> run)
        {
            var project = sim.ActiveProject;
            var offer = project.Offer;
            var card = Card(offer.Contact + "    /    " + offer.Title + "    /    " + (project.Stage == ProjectStage.First ? "首项" :
                project.Stage == ProjectStage.Decide ? "等待交接" : "本人跟进"));
            card.Add(Desk.Text(sim.ProjectReminder, "career-callout"));
            bool first = project.Stage == ProjectStage.First;
            card.Add(Desk.Text(first ? offer.Brief : offer.FollowUp));
            card.Add(Note(WorkTerms(sim, offer, !first)));
            var actions = Desk.Box("career-rail");
            if (project.Stage == ProjectStage.Decide)
            {
                card.Add(Note("首项报酬已到账。交接截止前未选择，委托人会自动接手后续。"));
                actions.Add(Btn("交给同事", () => run(new CareerActionCommand(CareerAction.HandOver, project.Ticket))));
                string block = sim.FollowUpBlock();
                var follow = Btn("亲自跟进    支出 " + offer.NextCost.ToYuanString() + " 元", () =>
                    run(new CareerActionCommand(CareerAction.Continue, project.Ticket)));
                follow.SetEnabled(block.Length == 0);
                actions.Add(follow);
                if (block.Length > 0) card.Add(Note("亲自跟进条件    " + block));
            }
            else
            {
                bool done = sim.Comeback.DutyDay == sim.Clock.TradingDayIndex;
                bool same = sim.Comeback.Job?.Id == project.Job;
                var assignment = Btn(done ? "今日已执勤" : same ? "去执勤" : "切换到委托岗位", () =>
                {
                    if (!same) run(new TakeJobCommand(project.Job));
                    OpenTab(2, sim, run);
                });
                assignment.SetEnabled(!done && sim.Phase == SessionPhase.Trading && !sim.Imprisoned);
                actions.Add(assignment);
                actions.Add(Btn("退出委托", () => Confirm(card, "退出「" + offer.Title + "」",
                    "已付成本不退，首项已领取的报酬保留。", "确认退出",
                    () => run(new CareerActionCommand(CareerAction.Cancel, project.Ticket)))));
            }
            card.Add(actions);
            return card;
        }

        static VisualElement History(GameSimulation sim)
        {
            const int pageSize = 12;
            var card = Card("生涯记录    /    按发生时间倒序");
            var entries = new VisualElement();
            card.Add(entries);
            if (sim.CareerLog.Count == 0)
            {
                entries.Add(Note("尚无记录。回单复核、执勤交接、勘误、委托和资产转让会保留在这里。"));
                return card;
            }
            int page = 0;
            var actions = Desk.Box("career-rail");
            Button newer = null, older = null;
            var label = Desk.Text("", "career-summary");
            newer = Btn("较新", () => { page--; Draw(); });
            older = Btn("较早", () => { page++; Draw(); });
            actions.Add(newer);
            actions.Add(label);
            actions.Add(older);
            card.Add(actions);
            void Draw()
            {
                entries.Clear();
                int top = sim.CareerLog.Count - 1 - page * pageSize;
                for (int i = top; i >= 0 && i > top - pageSize; i--)
                    entries.Add(Desk.Text(sim.CareerLog[i], "career-log"));
                label.text = (page + 1) + " / " + ((sim.CareerLog.Count + pageSize - 1) / pageSize);
                newer.SetEnabled(page > 0);
                older.SetEnabled(top >= pageSize);
            }
            Draw();
            return card;
        }
    }
}
