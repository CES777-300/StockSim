using System.Text;

namespace StockSim.Core
{
    public sealed class EraDecisionCommand : ICommand
    {
        public readonly int Stage, Option;
        public EraDecisionCommand(int stage, int option) { Stage = stage; Option = option; }
        public CommandResult Apply(GameSimulation simulation) => simulation.DecideEra(this);
    }

    internal sealed class EraChoice
    {
        internal readonly string Label, Effect, Headline, Metric;
        internal readonly int Issuer, Delta;

        internal EraChoice(string label, string effect, int issuer, int delta, string metric, string headline)
        {
            Label = label;
            Effect = effect;
            Issuer = issuer;
            Delta = delta;
            Metric = metric;
            Headline = headline;
        }
    }

    public sealed class EraDecision
    {
        static readonly int[] Days = { 1, 3, 7 };
        internal static int DayOf(int stage) => Days[stage];
        internal static readonly string DaysText = string.Join("、", Days);
        public readonly int Stage;
        public readonly string Title, Prompt;
        internal readonly EraChoice A, B;
        public int Day => DayOf(Stage);
        public string ChoiceA => A.Label;
        public string ChoiceB => B.Label;
        public string ResultA => A.Effect;
        public string ResultB => B.Effect;

        internal EraDecision(int stage, string title, string prompt, EraChoice a, EraChoice b)
        {
            Stage = stage;
            Title = title;
            Prompt = prompt;
            A = a;
            B = b;
        }
    }

    public sealed partial class GameSimulation
    {
        readonly int[] _eraPicks = { -1, -1, -1 };
        readonly EraChoice[] _eraHistory = new EraChoice[3];
        int ActiveStage
        {
            get
            {
                if (!_live || !Goals.Decisions || Finished) return -1;
                for (int stage = 0; stage < _eraPicks.Length; stage++)
                    if (_eraPicks[stage] < 0 && RunDay == EraDecision.DayOf(stage))
                        return stage;
                return -1;
            }
        }

        public bool PendingDecision => ActiveStage >= 0;
        public EraDecision CurrentDecision
        {
            get
            {
                int stage = ActiveStage;
                if (stage < 0) return null;
                switch (Chapter.Id)
                {
                    case "1929": return RailwayDecision(stage);
                    case "2009": return FactoryDecision(stage);
                    case "2017": return RefundDecision(stage);
                    case "2000": return AudienceDecision(stage);
                    case "2100": return DomeDecision(stage);
                    default: return null;
                }
            }
        }

        // 选项只从当时已经公开的报道、自己的决定和调查结果推演。
        // 在命令里排定后续快讯，使存档重放后的传播时间、作用标的与行情一致。
        internal CommandResult DecideEra(EraDecisionCommand command)
        {
            var item = CurrentDecision;
            if (item == null || item.Stage != command.Stage || command.Option < 0 || command.Option > 1)
                return CommandResult.Fail("该决定尚未开启、已提交或已经过期");
            Note(command);
            EraChoice choice = command.Option == 0 ? item.A : item.B;
            _eraPicks[item.Stage] = command.Option;
            _eraHistory[item.Stage] = choice;
            _news.Events.Events.Add(new NewsEvent
            {
                TradingDayIndex = _day + 1, MinuteOfDay = 615, Major = true,
                Ticker = "SC0" + choice.Issuer, FairDeltaBps = choice.Delta, Metric = choice.Metric,
                Headline = choice.Headline, DurationDays = 3,
                ArchetypeId = "era:" + Chapter.Id + ":" + item.Stage + ":" + command.Option
            });
            return CommandResult.Success(choice.Label + " · " + choice.Effect);
        }

        public string StorySummary
        {
            get
            {
                if (!Goals.Decisions) return "";
                var text = new StringBuilder();
                for (int i = 0; i < _eraHistory.Length; i++)
                {
                    int day = EraDecision.DayOf(i);
                    if (day > RunDay) break;
                    if (text.Length > 0) text.AppendLine();
                    text.Append("第 ").Append(day).Append(" 日  ");
                    EraChoice entry = _eraHistory[i];
                    if (entry == null) text.Append(day < RunDay ? "错过决定" : "等待决定");
                    else text.Append(entry.Label).Append(" · ").Append(entry.Effect);
                }
                return text.ToString();
            }
        }

        public Money HouseholdReserve => !Goals.Reserve || _eraPicks[0] < 0 ? Money.Zero
            : Money.FromYuan(_eraPicks[0] == 0 ? 30000 : 12000);

        public string EraEpilogue
        {
            get
            {
                if (!Goals.Decisions) return "";
                string reserve = "";
                if (Goals.Reserve)
                {
                    reserve = HouseholdReserve == Money.Zero ? "家里没有收到储备承诺。"
                        : "家庭储备 " + HouseholdCash.ToYuanString() + " / " + HouseholdReserve.ToYuanString()
                           + " 元，" + (HouseholdCash >= HouseholdReserve ? "过冬的钱够了。" : "还得另筹过冬的钱。");
                    reserve += "\n";
                }
                string last = _eraHistory[2]?.Headline;
                if (last == null)
                {
                    if (RunDay <= EraDecision.DayOf(2)) return reserve + "第七日决定将改变故事走向。";
                    switch (Chapter.Id)
                    {
                        case "1929": last = "债权人没有收到你的回函。松岭铁路卖掉了两节车厢，保住最后一条货线。"; break;
                        case "2009": last = "复工单无人签字，车间只留了一个检修班。"; break;
                        case "2017": last = "编辑撤下专题，读者只收到一页退款公告摘录。"; break;
                        case "2000": last = "广告主没有拿到核验口径，余款继续冻结。"; break;
                        case "2100": last = "委员会沿用旧配额，第二排温室留作空舱。"; break;
                    }
                }
                if (FinishedEarly && RunDay == EraDecision.DayOf(2)) last = "协议约定的后续安排 · " + last;
                return reserve + last;
            }
        }

        bool ConfirmedByRelease => Clues.Count >= 4 && _trueBid;

        EraDecision RailwayDecision(int stage)
        {
            if (stage == 0)
                return new EraDecision(stage, "厨房抽屉里的信封", "家中约四成积蓄已投进海湾信托和松岭铁路。母亲让你填一个数字，结算时交易账户要留多少现金？中途仍可周转，储备扣除债务与外部收入。",
                    new EraChoice("留足 30000 元", "过冬和来年学费一起留。家里撤回对粮行的赊销担保。", 3, -145, "订单量",
                        "码头商户跟随你家改用现款，晨光面粉暂停两条赊销送货线。"),
                    new EraChoice("先留 12000 元", "先保房租和口粮。仓库继续为粮行担保，铁路若失约就要退还仓位。", 3, 105, "订单量",
                        "家族仓库续签周转担保，晨光面粉接下三家面包房的月结订单。"));
            bool pledged = _eraPicks[0] == 1;
            if (stage == 1)
                return new EraDecision(stage, "车站催款单", (pledged ? "仓库也押在这批货上。" : "铁路公司请你代表货主核账。") + "账册记着四十车皮，能不能抵本周债息？今天只有一班车，选一处核对。",
                    new EraChoice("去银行验收据", "索取到账存根。若随后展期，可指定收款账户。", 1, -130, "市场情绪",
                        "货主出示你的核账申请，海湾信托暂停把松岭铁路的未达款当作已收款。"),
                    new EraChoice("到货场点车皮", "登记可抵押的存货。若随后催收，粮行能用实物抵欠。", 2, -90, "运量",
                        "按你递交的盘点单，松岭铁路封存待核货车，当日发运班次缩减。"));
            bool receipts = _eraPicks[1] == 0;
            bool cargo = _eraPicks[1] == 1;
            bool cover = ConfirmedByRelease;
            bool secured = cover || (Solved && receipts);
            return new EraDecision(stage, "七日宽限书",
                (cover ? "货款足以付本周债息，但铁路还欠仓库运费。" : "本周债息仍有缺口，铁路提出延期七日。")
                + (Solved && receipts ? "你提前核对的存根换来了银行代收承诺。" : cargo ? "货场已按你的清单封存实物。" : "仓库等你签字。"),
                new EraChoice("接受延期", secured ? "保住货线，下一批运费优先还仓库。" : "货线暂时不停，家里要承担铁路再次失约的风险。",
                    2, secured ? 370 : -285, "运量", secured
                        ? "松岭铁路拿到宽限，按你签下的顺序支付仓费，最早一班面粉专列开回港口。"
                        : pledged ? "松岭铁路未能如期补款。担保生效，家里退还西仓，晨光面粉另找码头。"
                            : "松岭铁路第二次失约，仓库免掉一季租金才保住支线。家中的预留现金没有被追索。"),
                new EraChoice("要求当日结清", cargo ? "按盘点单以货抵欠，保住仓库。" : "坚持现金交割，铁路得卖掉车皮。", cargo ? 3 : 2,
                    cargo ? 225 : -355, cargo ? "订单量" : "运量", cargo
                        ? "货主照你的盘点单以货抵欠，晨光面粉接收原粮，仓库留下了装卸班。"
                        : "仓库收到现金。为筹齐欠款，松岭铁路拍卖了最后一批备用车皮，夜班再未恢复。"));
        }

        EraDecision FactoryDecision(int stage)
        {
            if (stage == 0)
                return new EraDecision(stage, "小厂的两张支票", "老供应商等着结清模具费，工人等着补发工资。厂账只够先开一张支票。",
                    new EraChoice("先付模具费", "保留供应商的排产位，工人要等下周才归队。", 2, 120, "产能",
                        "小厂付清模具尾款，高原汽车拿回一套原计划拍卖的冲压模具。"),
                    new EraChoice("先发欠薪", "熟练工留在厂里，模具只能先租后买。", 1, -115, "市场情绪",
                        "你把工资发到工人手中。产业园多家工厂跟进，新岸银行收回周转款的时间推后。"));
            bool tools = _eraPicks[0] == 0;
            if (stage == 1)
                return new EraDecision(stage, "公交通知单", (tools ? "模具已到，老师傅还在外地。" : "师傅们到齐了，隔壁厂愿意短租模具。") + "高原汽车来问，能不能同时交付两种车型的零件？",
                    new EraChoice("保留双线工位", "预留两条线，回款不足时要承担停机。", 2, tools ? 220 : 95, "产能",
                        "小厂把双线排班送交车企，高原汽车将两批试制件合在一周验收。"),
                    new EraChoice("先做维修件", "单线小单先回款，可用作日后过渡。", 2, -135, "产能",
                        "你将一半工位改做维修件，高原汽车延后第二种车型的试装。"));
            bool both = _eraPicks[1] == 0;
            bool enough = ConfirmedByRelease;
            bool viable = enough || (Solved && !both);
            return new EraDecision(stage, "复工章盖在哪儿",
                (enough ? "公交订单的首付款足够开两条线。" : "首付款仅够一条线。")
                + (Solved && !enough && !both ? "你提前留出的维修件回款能接上第二班。" : tools ? "模具等着上机。" : "工人等着排班。"),
                new EraChoice("整厂复工", viable ? "按工位分批开机，供应商恢复月结。" : "必须垫资，第二条线可能再停。",
                    2, viable ? (both ? 480 : 240) : -365, "开工率", viable
                        ? (tools ? "老模具重新压出第一片叶板，厂长把双线工时表交给高原汽车。" : "首批师傅带徒返岗，高原汽车把下季返修业务也交给了这家小厂。")
                        : "高原汽车的第二笔款没有赶上发薪。你的双线复工只维持了两天，供应商改收现款。"),
                new EraChoice("与工人轮班保岗", "留一条线交付，另一班轮流培训。", 2, both ? -85 : 180, "开工率",
                    both ? "小厂给高原汽车退回一半工位，交货推迟一周。轮班表上保留了所有人的名字。"
                        : "维修费接上工资，轮班没有中断。高原汽车让老师傅负责下一批售后培训。"));
        }

        EraDecision RefundDecision(int stage)
        {
            if (stage == 0)
                return new EraDecision(stage, "周刊征集令", "退款热线占满了编辑部的座机。今晚的第一版用来征集什么？",
                    new EraChoice("征集退款回执", "保留读者的到账时间，可逐笔追踪退款。", 3, -165, "市场情绪",
                        "周刊发出回执征集令，云岬支付把等待退款的工单单独列入日报。"),
                    new EraChoice("发函托管方", "先取得划款权限清单，后续可以核查余额口径。", 3, 90, "市场情绪",
                        "应周刊书面请求，云岬支付同意逐项列示托管资金中已冻结的部分。"));
            bool receipts = _eraPicks[0] == 0;
            if (stage == 1)
                return new EraDecision(stage, "截稿前四小时", (receipts ? "一位读者寄来两张时间相同的回执。" : "托管方回函写着一行小字，冻结款单列。") + "印刷厂只留一块图版，你要把它交给谁？",
                    new EraChoice("读者排队时间线", "公布处理延时，附上补录渠道。", 3, receipts ? -245 : -95, "市场情绪",
                        "周刊刊出第一条到账时间线，云岬支付增设人工补录席位。"),
                    new EraChoice("托管余额对照表", "列明可动用与冻结金额，留下复核底稿。", 3, receipts ? 65 : 170, "市场情绪",
                        "编辑部公开对账表格式，云岬支付同意让两名独立会计核对退款口径。"));
            bool enough = ConfirmedByRelease;
            bool timeline = _eraPicks[1] == 0;
            if (!Solved)
                return new EraDecision(stage, "撤版通知", (Verdict.HasValue ? "公告推翻了你的判断。" : "你错过了核查截止时间。")
                    + "主编撤掉封面。补救可以保护读者，本期核查成绩已经锁定。",
                    new EraChoice("刊登补充核查", "把误差和原始凭证放在同一页，署名权暂时交回编辑部。", 3, -180, "市场情绪",
                        "周刊刊出署名更正，云岬支付重新核对未结工单。编辑部收回了本期专题署名。"),
                    new EraChoice("开通读者回访", "逐笔回访，下一期再交调查稿。", 3, 75, "市场情绪",
                        "读者专线接通了最后一名等待退款的人。你留在回访组，封面专题延期。"));
            return new EraDecision(stage, "封面最后一栏", (enough ? "核查确认托管余额够用，但排队还在继续。" : "核查确认托管余额有缺口，读者追问谁先拿到钱。")
                + (timeline ? "排队名单已经整理完毕。" : "编辑部留有余额底稿。"),
                new EraChoice("追踪最后一笔退款", "联系工单持有人，逐日更新到账进度。", 3, timeline ? 310 : 125, "市场情绪",
                    enough ? "云岬支付按周刊整理的清单退到最后一笔，读者把回执寄给了你。"
                        : "云岬支付按周刊公布的次序先退小额账款。仍有缺口的人在次期封面留下了名字。"),
                new EraChoice("公开托管核查方法", "刊出查账底稿，推动平台按同一口径披露。", 3, timeline ? 135 : 295, "市场情绪",
                    "跨年刊印上了你的核查表。云岬支付开始分别披露可用余额和冻结款，其他两家平台随后跟进。"));
        }

        EraDecision AudienceDecision(int stage)
        {
            if (stage == 0)
                return new EraDecision(stage, "访问量的两个零", "闪点门户拿来一卷打印纸，上面每次刷新都算新访问。研究组只够核验一种底稿。",
                    new EraChoice("封存服务器日志", "保留重复刷新的时间戳，暂缓广告结算。", 1, -185, "广告订单",
                        "研究组封存闪点门户访问日志，两家广告主延后支付本月尾款。"),
                    new EraChoice("抽取付费订单", "记录真实付费者，保留替代计费证据。", 3, 140, "订单量",
                        "你的研究组委托石桥软件核验付费账号，第一批订单已送达。"));
            bool logs = _eraPicks[0] == 0;
            if (stage == 1)
                return new EraDecision(stage, "机房的空椅子", (logs ? "日志里每隔三秒就有一轮刷新。" : "付费订单中有一批来自同一家公司。") + "广告主请你在重新签约前推荐一种计量方式。",
                    new EraChoice("按独立访客计费", "剔除重复请求，履约与否取决于访客门槛。", 1, logs ? -230 : -125, "广告订单",
                        "广告主采纳独立访客口径，闪点门户暂停把自动刷新计入本月账单。"),
                    new EraChoice("改用付费转化计费", "接入支付台账，服务费分给石桥软件。", 3, logs ? 135 : 235, "订单量",
                        "研究组促成付费转化试点，石桥软件获得一季对账服务订单。"));
            bool qualified = ConfirmedByRelease;
            bool conversion = _eraPicks[1] == 1;
            bool renew = qualified || (Solved && conversion);
            return new EraDecision(stage, "广告尾款签收单", (qualified ? "去重后的独立访客数达到原合同门槛。" : "剔除刷新后，门户未达到原合同门槛。")
                + (Solved && conversion ? "你的转化试点留下了可以单独结算的付费清单。" : "广告主等着你签字。"),
                new EraChoice("保留门户合同", renew ? "按已经核验的条款结算，保留下一季版位。" : "原合同有争议，尾款可能被追回。",
                    1, renew ? 350 : -455, "广告订单", renew
                        ? "广告主按你核过的口径续约。闪点门户撤掉首页自动刷新，留下了负责统计的团队。"
                        : "广告主拒付争议流量。闪点门户退还预付款，研究组撤回了原来的增长预测。"),
                new EraChoice("转向续费业务", "放弃门户的量级，按石桥的实际续费跟踪收入。", 3, conversion ? 330 : 175, "订单量",
                    "研究组把预算转给石桥软件的续约跟踪项目。你的第一份新周报只有一页，列的是确实付过钱的客户。"));
        }

        EraDecision DomeDecision(int stage)
        {
            if (stage == 0)
                return new EraDecision(stage, "一块备用电池", "第二口井刚刚出水，夜间照明和净化泵却要共用最后一块电池。",
                    new EraChoice("给净化泵供电", "连夜处理井水，温室先用自然光。", 1, 225, "产能",
                        "赤沙水务接到你的调度令，净化泵首次完成整夜运转。"),
                    new EraChoice("保温室照明", "保住幼苗进度，供水依赖回收装置。", 3, 160, "开工率",
                        "备用电池接入穹顶农场，第二排幼苗度过低温夜。"));
            bool pump = _eraPicks[0] == 0;
            if (stage == 1)
                return new EraDecision(stage, "降落窗只剩一次", (pump ? "净化泵运转正常，照明电池即将耗尽。" : "幼苗已展开真叶，回收罐液位却一直在降。")
                    + "晨星货运只能替换一个货箱，哪批物资先落地？",
                    new EraChoice("装载净化滤芯", "补上水质冗余，余货改走下个窗口。", 1, pump ? 130 : 260, "产能",
                        "你的优先货箱送达赤沙水务，净化站启用备用滤芯。"),
                    new EraChoice("抢运储能电池", "同时维持两套设备，滤芯继续限量使用。", 2, pump ? 250 : 115, "运量",
                        "晨星货运改装储能货箱，定居点恢复夜间充电时段。"));
            bool enough = ConfirmedByRelease;
            bool filter = _eraPicks[1] == 0;
            bool stable = enough || (Solved && filter && pump);
            return new EraDecision(stage, "第二排温室", (enough ? "净化并留样后，供水达到农场配额。" : "净化并留样后，井水还不够灌满第二排。")
                + (Solved && filter && pump ? "你提早启动的滤芯和净化泵能补处理一批回收水。" : "委员会等你划下灌溉线。"),
                new EraChoice("打开全区灌溉", stable ? "保住第二排，首季蔬菜可供公共食堂。" : "用掉备用水，幼苗面临停灌。",
                    3, stable ? 450 : -420, "开工率", stable
                        ? "穹顶农场送来两排温室的收获记录。食堂黑板第一次写上了本地蔬菜。"
                        : "备用水提前见底，穹顶农场封闭了第二排温室。你的名字留在定额用水令上。"),
                new EraChoice("封存半区水量", "优先保住生活配额，空出的温室改作储水仓。", 1, filter ? 285 : 155, "产能",
                    "第二排温室改成储水仓。下一次货船晚点时，赤沙水务仍能按时给每一户送水。"));
        }
    }
}
