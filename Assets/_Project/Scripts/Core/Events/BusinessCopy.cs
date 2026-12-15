namespace StockSim.Core
{
    // Keep the metric used for accounting independent from the vocabulary in the paper.
    public static class BusinessCopy
    {
        static bool Service(string sector)
        {
            switch (sector)
            {
                case "银行": case "证券": case "保险": case "房地产": case "房地产信托":
                case "软件服务": case "商贸零售": case "交通运输": case "传媒": case "互联网":
                case "电信": case "教育": case "餐饮": case "公用事业": case "电力公用":
                    return true;
                default: return sector != null && sector.EndsWith("酒店");
            }
        }

        public static string Metric(string metric, string sector)
        {
            if (!Service(sector)) return metric;
            switch (metric)
            {
                case "出厂价": case "产品单价":
                    return sector == "保险" ? "平均保费" : sector == "银行" || sector == "证券" ? "服务费率" : "平均服务价格";
                case "原料成本": return "运营成本";
                case "订单量": return sector == "保险" ? "新签保单量" : "新增合约量";
                case "出口销量": return "境外业务量";
                case "销量": return "业务量";
                case "产能": return "服务能力";
                case "库存成本": return "闲置资源成本";
                case "开工率": return "正常运营网点占比";
                default: return metric;
            }
        }

        public static string Story(string id, NewsEntity entity, string body)
        {
            string name = entity.Company;
            switch (id)
            {
                case "buyback": return name + "董事会通过回购方案，公告列出了资金上限，实际进度将另行披露。";
                case "dividend": return name + "发布利润分配预案，董事会拟提高本期现金分红。方案仍需股东大会表决。";
                case "insider-sell": return name + "主要股东披露减持计划，公告所列数量为上限，尚无实际成交记录。";
                case "insider-buy": return name + "披露管理层持股变动。多位高管在本周增持，相关交易已完成登记。";
                case "rating-up": return "研究机构上调" + name + "评级。报告把下一季度的收入预期调高，成本假设维持不变。";
                case "rating-down": return "两家研究机构下调" + name + "评级，认为公司上次披露的增长目标面临压力。";
                case "exec-leave": return name + "临时公告一名核心高管离任。继任者尚未确定，相关事务暂由副职接手。";
                case "debt-worry": return name + "的债务续期尚未谈妥。债权人提出新的利率条件，公司披露下季融资支出可能增加。";
                case "rumor-merger": return "网传" + name + "正与一家同行讨论并购。流传的会议纪要缺少签字页，记者尚未获得双方确认。";
                case "confirm-merger": return name + "披露并购意向书，证实此前曾与对方接洽。正式交割仍需完成尽职调查。";
                case "deny-merger": return name + "回应并购传闻，表示双方仅讨论过业务合作，未签署股权转让协议。";
                case "lawsuit": return name + "收到合同纠纷诉讼通知。公司已经聘请外部律师，最终赔偿金额仍待审理。";
                case "marketing-up": return name + "增加本季推广预算，新签渠道费用将按月计入销售支出。";
                case "data-leak": return name + "通报数据泄露事件，已启动第三方审查，预计本期合规支出增加。";
            }
            if (!Service(entity.Sector)) return body;
            string price = Metric("出厂价", entity.Sector);
            switch (id)
            {
                case "price-up": return name + "调整新签合同的计价方式，" + price + "上升，存量合同到期后再议。";
                case "price-war": case "sector-price-war":
                    return name + "跟进同业降价，" + price + "下调。渠道反馈，已有客户要求按新标准续约。";
                case "order-win": return name + "取得大型团体客户年度合约，第一批服务将在下月启动。";
                case "order-loss": return name + "未能与主要团体客户续约，双方将在本季度末完成交接。";
                case "capacity-up": return name + "启用新的服务中心，高峰时段可同时处理的客户申请增加。";
                case "cost-up": case "sector-input-up": return name + "新签外包协议的服务报价上调，运营成本将从本月起增加。";
                case "cost-down": return name + "完成后台服务集中采购，同等服务量下的新合同报价低于上年。";
                case "stock-pile": return name + "披露部分直营网点利用率下滑，空置场地仍需承担固定租金。";
                case "strike": case "supply-cut": case "env-fix": return name + "部分网点暂停服务，积压申请正在分流，恢复时间待定。";
                case "channel-hot": case "sector-demand-up": return name + "本月新客户登记量回升，部分网点已延长服务时间。";
                case "sector-demand-down": return name + "本月新增客户较上期减少，业务量尚未恢复到旺季水平。";
                case "export-up": return name + "新签境外服务合约，海外分支机构将首次为该客户提供全年服务。";
                case "sector-export-block": return name + "境外业务审批周期延长，原定本月生效的部分合同已顺延。";
                case "patent": case "sector-breakthrough": return name + "推出新一代服务系统，首批企业客户签约采用新版收费方案。";
                default:
                    if (string.IsNullOrEmpty(body)) return body;
                    return body
                        .Replace("产能", "服务承载力")
                        .Replace("出厂价", price)
                        .Replace("生产线", "核心业务线")
                        .Replace("车间", "运营中心")
                        .Replace("厂区", "直营网点")
                        .Replace("原材料", "基础运营成本")
                        .Replace("大额订单", "大型机构合约");
            }
        }
    }
}
