namespace StockSim.Core
{
    /// <summary>版面和事后的勘误单共用材料。0、1 分别为主标题和补充事实的原始出处。</summary>
    public sealed class EditorialBrief
    {
        public readonly string Lead, Detail;
        public readonly string[] Slips;

        EditorialBrief(string lead, string detail, params string[] slips)
        {
            Lead = lead;
            Detail = detail;
            Slips = slips;
        }

        public string Source(int index) => Slips[index].Split('|')[0];
        public string Fact(int index) => Slips[index].Split('|')[1];
        public string Citation(int index) => Source(index) + " · " + Fact(index);

        public static readonly EditorialBrief[] Briefs = {
            new EditorialBrief("工厂复产进度","仍在检修的设备",
                "今日排班表|一号线复产，早班已到岗", "检修记录|二号线还要更换两组轴承",
                "上周停工通知|两条产线全部暂停", "匿名聊天截图|设备已修好，全厂恢复生产"),
            new EditorialBrief("本季营业收入","本季利润变化",
                "季报 · 营业收入|收入同比增长 8%", "季报 · 净利润|原料成本上升，利润同比减少 3%",
                "上季财报|净利润同比增长 8%", "宣传海报|预计全年收入增长两成"),
            new EditorialBrief("航站楼开放时间","旅客绕行安排",
                "机场公告|二号航站楼周五恢复开放", "交通接驳图|机场大巴临时改停东广场",
                "试运营计划 · 已撤回|二号楼周三试开", "匿名旅行帖|大巴会直接开到登机口"),
            new EditorialBrief("门店实际开业数","未开门店进度",
                "今日营业清单|新开九家社区门店", "装修验收单|另有三家仍在验收",
                "去年招商计划|计划新开十二家", "旧店转租海报|两家旧店暂停营业"),
            new EditorialBrief("并购谈判阶段","未决审批事项",
                "双方联合公告|收购双方签署意向书", "公司治理记录|交易仍须股东大会表决",
                "会议室门外照片|收购款已到账", "上月董事会决议|仓储用地获批"),
            new EditorialBrief("交付的实际数量","剩下订单的去向",
                "仓库签收联|首批二十台冷柜送达", "车队调度单|余下八台周一出库",
                "发货计划初稿|二十八台将同时交付", "销售工单|另有五名客户申请报价"),
            new EditorialBrief("台风后的航线现状","货物积压原因",
                "港务局通告|外海航线今晨复航", "码头检修单|两座吊机停用，装卸速度减半",
                "气象局昨日预警|所有航线暂停", "乘客短评|候船厅不再拥挤"),
            new EditorialBrief("停水涉及的区域","受影响居民如何取水",
                "供水公司公告|河西片区明晚停水", "街道办通知|社区广场增设两处临时供水点",
                "旧施工计划|河东片区停水三天", "公共交通简讯|四路公交改道"),
            new EditorialBrief("本月签约情况","订单金额能否确定",
                "采购公告|签署年度设备采购框架协议", "合同附件|未约定最低数量和总价",
                "行业博主推算|本月订单总额已锁定", "上年结算表|去年实际采购八百万元"),
            new EditorialBrief("新片首映日期","本次放映规模",
                "发行通知|新片定档本周六", "排片表|首轮只在三家影院点映",
                "预告片评论|下周全国同步公映", "去年票房回顾|前作首周覆盖百家影院")
        };
    }

    public sealed class EditorialCorrection
    {
        public readonly int Ticket;
        public readonly string PrintedOn;
        public readonly EditorialBrief Brief;
        public readonly int Lead, Detail;
        public string Printed => Lead < 0 ? "交班记录缺少两处来源，请补齐引文。" :
            Brief.Citation(Lead) + "。" + Brief.Citation(Detail) + "。";
        public string Corrected => Brief.Citation(0) + "。" + Brief.Citation(1) + "。";

        public EditorialCorrection(int ticket, string printedOn, int code)
        {
            Ticket = ticket;
            PrintedOn = printedOn;
            Brief = EditorialBrief.Briefs[code / 16];
            Lead = code < 0 ? -1 : code % 16 / 4;
            Detail = code < 0 ? -1 : code % 4;
        }

        public static int Encode(int index, int lead, int detail) => index * 16 + lead * 4 + detail;

        public static bool IsError(int code) => code >= 0 && code / 16 < EditorialBrief.Briefs.Length
            && code % 16 != 1 && code % 16 / 4 != code % 4;
    }
}
