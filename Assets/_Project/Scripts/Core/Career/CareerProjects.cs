using System;

namespace StockSim.Core
{
    /// <summary>人物的首项职责和可选的后续职责。报酬按实际交付的班次结算。</summary>
    public sealed class ProjectOffer
    {
        public readonly string Id, Contact, Title, Brief, FollowUp, Outcome;
        public readonly string FirstJob, NextJob;
        public readonly int FirstScore, NextScore, MinPrestige;
        public readonly Money Cost, Pay, NextCost, NextPay;
        public LifestyleItem RequiredAsset => LifestyleCatalog.Find(Id);
        public readonly bool NeedsByline;
        public bool FirstRequiresByline => FirstJob == "editor";

        ProjectOffer(string id, string contact, string title, string brief, string followUp, string outcome,
            int prestige, string job, int score, int cost, int pay, string nextJob, int nextScore, int nextCost, int nextPay)
        {
            Id = id;
            Contact = contact;
            Title = title;
            Brief = brief;
            FollowUp = followUp;
            Outcome = outcome;
            MinPrestige = prestige;
            FirstJob = job;
            FirstScore = score;
            Cost = Money.FromYuan(cost);
            Pay = Money.FromYuan(pay);
            NextJob = nextJob;
            NextScore = nextScore;
            NextCost = Money.FromYuan(nextCost);
            NextPay = Money.FromYuan(nextPay);
            NeedsByline = job == "editor" || nextJob == "editor";
        }

        public static readonly ProjectOffer[] All = {
            new ProjectOffer("route", "站长 · 周围", "最后一份晚餐",
                "社区中心换了门牌。替新骑手跑完晚高峰，把交接簿交还站里。",
                "站长发现两张配送联用了同一编号。留在清算室，逐项核对餐补和签收联。",
                "重复的餐补退回了社区，站长把下周的排班表交给你。",
                0, "rider", 60, 0, 180, "assistant", 60, 40, 450),
            new ProjectOffer("mentor", "导师 · 林澈", "新人的错单簿",
                "新人把撤回回单和成交联夹在一起。找出应退的费用，替他补齐交接单。",
                "客户要求当面说明。带新人接待回访，核准对方的请求后再办结。",
                "新人独立完成了下一次交接。林澈把你的名字写进带教簿。",
                0, "assistant", 80, 150, 760, "manager", 80, 350, 1650),
            new ProjectOffer("byline", "主编 · 严荷", "署名的代价",
                "署名栏空了一周。给城市版签发一班没有差错的短讯。",
                "读者拿来一叠旧报纸。给回访台当班，逐条核验投诉和更正请求。",
                "首份署名专栏寄到了报亭，来信处理结果也一起公开。",
                0, "editor", 100, 80, 640, "manager", 80, 150, 1080),
            new ProjectOffer("commons", "馆长 · 简清", "街角档案馆",
                "社区档案馆正在筹办口述史展。接待来访者，确认资料授权范围。",
                "一张捐赠凭据的日期对不上。对照原始账册，重做展柜目录。",
                "首批街区档案正式开放。馆长把总目录的校核交给了你。",
                20, "manager", 60, 220, 900, "assistant", 80, 300, 1500),
            new ProjectOffer("desk_triple", "清算员 · 夏弦", "三联单断档",
                "三块屏分别留着委托、成交和退款记录。替夜间清算室找出错行。",
                "错行来自相同的值班时段。接手下一班监控，交回完整交班记录。",
                "晚间交接改成双人签名，漏页的那本账终于补齐。",
                15, "assistant", 60, 120, 550, "night_desk", 60, 180, 980),
            new ProjectOffer("asset_coupe", "调度员 · 沈朔", "封路后的接力",
                "医院到社区的临时车道关闭了。替站点把晚间餐盒转到另一条线路。",
                "接力单上漏了两位独居老人。到回访台核验签收信息。",
                "新线路接通了两个街区。调度站请你长期维护交接表。",
                30, "rider", 70, 320, 1150, "manager", 60, 400, 1950),
            new ProjectOffer("desk_studio", "驻站记者 · 宋林", "撤回的通稿",
                "工作室收到两个版本的新闻稿。核对出处，按时送出校样。",
                "一张撤回通知仍在传阅。转入清算室，核对受影响的业务单据。",
                "重印版列出了原始出处。宋林留下了下一期的约稿函。",
                40, "editor", 80, 500, 1550, "assistant", 80, 600, 2600),
            new ProjectOffer("asset_flat", "楼委会 · 柳歆", "汛期名单",
                "借出大平层做临时联络处，核对住户求助信息，保护个人资料。",
                "电梯还没恢复。转入配送站，补上隔离楼层的晚餐。",
                "楼道恢复照明，住户贴出了下一次应急轮值表。",
                85, "manager", 80, 900, 2850, "rider", 70, 1300, 4750),
            new ProjectOffer("desk_quant", "风控主管 · 李瑜", "异常时段重建",
                "投研中心有一段监控失联。接下值守班，补做交班记录。",
                "系统发现重复记账。带清算员核对归档前的最后一批记录。",
                "两份异地备份核对一致。中心把下一轮演练交给你主持。",
                90, "night_desk", 80, 1100, 3750, "assistant", 100, 1600, 6200),
            new ProjectOffer("asset_yacht", "测绘员 · 江屿", "失联的浮标",
                "借出甲板做海上测绘站。核准复航通告里的时间和适用范围。",
                "风浪后有三艘小船请求靠岸。接管岸上联络台的核验工作。",
                "新的航道图贴上了码头，观测站给你留了一把钥匙。",
                180, "editor", 80, 2100, 6750, "manager", 80, 3200, 11200),
            new ProjectOffer("desk_penthouse", "理事 · 何琳", "顶层听证室",
                "借顶层会议厅办公开听证。按授权逐一回应客户诉求。",
                "散会后各方说法不一。留在新闻室复核纪要，确保事实和意见各归其位。",
                "理事会采纳更正意见，把长期接待权交给你。",
                220, "manager", 100, 3800, 11000, "editor", 100, 5200, 18300),
            new ProjectOffer("asset_winery", "修复师 · 漆远", "山庄的旧信",
                "山地庄园修缮时发现百年前的工单。对清修复预算和每张收据。",
                "遗失的账页被找回了。整理档案，替地方报纸签发勘误版。",
                "修复室对外开放，工人家属收到一套署有本名的影印件。",
                360, "assistant", 80, 5700, 17300, "editor", 100, 8600, 29600),
            new ProjectOffer("asset_jet", "运力协调员 · 景书", "末班接驳",
                "机场临时改降。用公务机补上空缺，在联络台复核受影响的旅客请求。",
                "改签清单和收据有出入。留下来复查补偿款，核对最后一笔报销。",
                "所有旅客的清单完成核销。协调组把后续跨城值班交给你。",
                680, "manager", 80, 13000, 38600, "assistant", 100, 19500, 66500)
        };

        public static ProjectOffer Find(string id) => Array.Find(All, item => item.Id == id);
    }

    public enum ProjectStage { First, Decide, FollowUp }

    public sealed class CareerProject
    {
        public readonly int Ticket;
        public readonly ProjectOffer Offer;
        public ProjectStage Stage { get; internal set; }
        public int DueDay { get; internal set; }
        public string Job => Stage == ProjectStage.First ? Offer.FirstJob : Offer.NextJob;
        public int Score => Stage == ProjectStage.First ? Offer.FirstScore : Offer.NextScore;

        internal CareerProject(int ticket, ProjectOffer offer, int dueDay)
        {
            Ticket = ticket;
            Offer = offer;
            DueDay = dueDay;
        }
    }
}
