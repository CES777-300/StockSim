using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    public sealed partial class GameSimulation
    {
        readonly Dictionary<string, int> _completed = new Dictionary<string, int>();
        readonly Dictionary<string, int> _contactReturn = new Dictionary<string, int>();
        int _lastProjectTicket;
        public CareerProject ActiveProject { get; private set; }
        public int ProjectPrestige => _completed.Count * 5 + (MentorGraduated ? 10 : 0);
        public Money ProjectNet { get; private set; }
        public int CompletedProjects(string id) => _completed.TryGetValue(id, out int count) ? count : 0;

        public string ProjectReminder
        {
            get
            {
                var work = ActiveProject;
                if (work == null) return "";
                string need = work.Stage == ProjectStage.Decide ? "选择交接或跟进"
                    : _comebackRules.FindJob(work.Job)?.Name + " " + work.Score + " 分";
                return work.Offer.Title + " · " + need + " · "
                    + (work.DueDay == RunDay ? "今日收盘截止" : "第 " + work.DueDay + " 日收盘截止");
            }
        }

        // 界面和命令共用资格检查。已完成的班次不能追认成新委托。
        public string ProjectBlock(ProjectOffer offer)
        {
            if (!CareerProjects) return "仅开放于新版普通生涯";
            if (Imprisoned) return "服刑期间暂停接单";
            if (offer == null) return "找不到委托";
            if (offer.Id == "mentor" && !MentorGraduated) return "林澈的转正函";
            if (offer.Id == "byline" && (EditorialTrust < 75 || CorrectionsPending > 0))
                return "报社来源信誉达到 75 并处理全部勘误";
            if (offer.RequiredAsset != null && !OwnsAsset(offer.Id))
                return "持有" + offer.RequiredAsset.Name;
            if (Prestige < offer.MinPrestige) return "声望达到 " + offer.MinPrestige;
            if (_contactReturn.TryGetValue(offer.Id, out int day) && day > RunDay)
                return "第 " + day + " 日可再接";
            if (ActiveProject != null) return "已有进行中的委托";
            if (Phase != SessionPhase.Trading) return "开盘后可接";
            return JobBlock(offer.FirstJob, offer.Cost);
        }

        public string FollowUpBlock()
        {
            if (ActiveProject?.Stage != ProjectStage.Decide) return "先完成首项职责";
            if (Phase != SessionPhase.Trading) return "开盘后可继续";
            return JobBlock(ActiveProject.Offer.NextJob, ActiveProject.Offer.NextCost);
        }

        string JobBlock(string jobId, Money cost)
        {
            var job = _comebackRules.FindJob(jobId);
            if (job == null) return "本局无对应岗位";
            if ((int)_career.Credit > (int)job.MinCredit) return "信用达到 " + job.MinCredit;
            if (_comeback.FiredFrom == jobId && _day <= _comeback.BlockedThrough) return "该岗位尚在冷静期";
            if (jobId == "editor" && (EditorialTrust < 60 || CorrectionsPending > 0)) return "报社来源信誉达到 60 并完成勘误";
            if (TradableSpendable < cost) return "可用现金不足";
            return "";
        }

        internal CommandResult HandleCareerAction(CareerActionCommand action)
        {
            if (!CareerProjects || Imprisoned || _career.GameOver)
                return CommandResult.Fail("本局无法处理生涯事项。");

            CommandResult result;
            switch (action.Action)
            {
                case CareerAction.ReviewFill:
                    result = ReviewReceipt(action.Ticket, action.Answer);
                    break;
                case CareerAction.Graduate:
                    result = Graduate();
                    break;
                case CareerAction.Correct:
                    result = CorrectProof(action.Ticket, action.Answer);
                    break;
                case CareerAction.Accept:
                    result = BeginProject(ProjectOffer.Find(action.Contact));
                    break;
                case CareerAction.HandOver:
                case CareerAction.Continue:
                case CareerAction.Cancel:
                    result = RespondToProject(action);
                    break;
                default:
                    return CommandResult.Fail("没有这个生涯操作。");
            }
            if (result.Ok) Note(action);
            return result;
        }

        int NewDeadline => RunDay + (_comeback.DutyDay == _day ? 2 : 1);

        CommandResult BeginProject(ProjectOffer offer)
        {
            string block = ProjectBlock(offer);
            if (block.Length > 0) return CommandResult.Fail(block);
            ActiveProject = new CareerProject(++_lastProjectTicket, offer, NewDeadline);
            PayProject(-offer.Cost);
            string message = offer.Contact + "委托「" + offer.Title + "」，支出 " + offer.Cost.ToYuanString() + " 元。" + ProjectReminder;
            LogCareer(message);
            return CommandResult.Success(message);
        }

        CommandResult RespondToProject(CareerActionCommand action)
        {
            var project = ActiveProject;
            if (project == null || project.Ticket != action.Ticket) return CommandResult.Fail("该委托已结束。");
            if (action.Action == CareerAction.Cancel)
                return CommandResult.Success(EndProject("主动退出，已付成本不退。"));
            if (project.Stage != ProjectStage.Decide)
                return CommandResult.Fail("当前没有待交接的职责。");
            if (action.Action == CareerAction.HandOver)
                return CommandResult.Success(EndProject("委托人接手后续。首项报酬已保留。"));

            string block = FollowUpBlock();
            if (block.Length > 0) return CommandResult.Fail(block);
            project.Stage = ProjectStage.FollowUp;
            project.DueDay = NewDeadline;
            PayProject(-project.Offer.NextCost);
            string message = "亲自跟进，追加支出 " + project.Offer.NextCost.ToYuanString() + " 元。" + ProjectReminder;
            LogCareer(message);
            return CommandResult.Success(message);
        }

        void PayProject(Money amount)
        {
            // 与工资一样，单独记入考核公司的外部资金，不改变导师损益。
            Inject(amount);
            ProjectNet += amount;
        }

        string ProjectShift(string jobId, int score)
        {
            var project = ActiveProject;
            if (project == null || project.Stage == ProjectStage.Decide || jobId != project.Job) return "";
            if (_comeback.Job == null) return EndProject("因岗位解聘终止，已付成本不退。");
            var offer = project.Offer;
            if (score < project.Score)
                return "委托需 " + project.Score + " 分。" + (project.DueDay > RunDay ? "明日还可补班。" : "已无可用班次。");
            if (project.Stage == ProjectStage.First)
            {
                project.Stage = ProjectStage.Decide;
                project.DueDay = RunDay + 1;
                PayProject(offer.Pay);
                string message = offer.Title + "首项交付，已到账 " + offer.Pay.ToYuanString()
                    + " 元。" + offer.FollowUp + " 明日收盘前去「人物委托」选择交接或跟进。";
                LogCareer(message);
                return message;
            }
            PayProject(offer.NextPay);
            int count = CompletedProjects(offer.Id) + 1;
            _completed[offer.Id] = count;
            return EndProject(offer.Outcome + " 后续报酬到账 " + offer.NextPay.ToYuanString()
                + " 元。" + (count == 1 ? "首次完整交付，声望 +5。" : "累计完整交付 " + count + " 次。"));
        }

        string EndProject(string reason)
        {
            var offer = ActiveProject.Offer;
            string message = "「" + offer.Title + "」" + reason;
            ActiveProject = null;
            _contactReturn[offer.Id] = RunDay + 2;
            LogCareer(message);
            return message;
        }

        void TickProject()
        {
            var project = ActiveProject;
            if (project == null) return;
            if (!Imprisoned && RunDay < project.DueDay) return;
            string reason = Imprisoned ? "因服刑中止。"
                : project.Stage == ProjectStage.Decide ? "交接截止，由同事收尾，保留首项收入。"
                : "到期未交付，已付成本不退。";
            string message = EndProject(reason);
            if (!Imprisoned)
                CareerNotice = string.IsNullOrEmpty(CareerNotice) ? message : CareerNotice + "\n" + message;
        }
    }
}
