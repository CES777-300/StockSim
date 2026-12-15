using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    // A pulse is shared by an exchange or sector. Everyone observes the same closed
    // minute. A ticker appearing earlier in stocks.json cannot front-run its peers.
    sealed class MarketPulse
    {
        PcgRandom _rng;
        long _net, _weight;
        int _release;
        public int Cycle, Flow, Echo;
        public MarketPulse(ulong seed) { _rng = new PcgRandom(seed); }
        public void Open()
        {
            Cycle = Cycle * 84 / 100 + _rng.Range(-100,101);
            Flow /= 3;
            Echo /= 3;
            _net = _weight = _release = 0;
        }
        public void Add(int change, int weight)
        {
            _net += (long)change * weight;
            _weight += weight;
        }
        public void Broadcast(int change) { _release += change; }
        public void Advance(int intensity)
        {
            int prior = _weight == 0 ? 0 : (int)(_net / _weight);
            Echo = MarketDynamics.Limit(Echo * 84 / 100 + _release, -600,600);
            Flow = MarketDynamics.Limit(Flow * 70 / 100 + _rng.Range(-intensity,intensity+1) +
                MarketDynamics.Limit(prior / 10,-165,165),-850,850);
            _net = _weight = _release = 0;
        }
    }

    sealed class MarketClimate
    {
        readonly ulong _seed;
        readonly List<MarketPulse> _venues = new List<MarketPulse>();
        readonly List<MarketPulse> _sectors = new List<MarketPulse>();
        PcgRandom _world;
        public int Rates, Demand, Inputs, Risk, Minute;
        public MarketClimate(ulong seed)
        {
            _seed = seed;
            _world = new PcgRandom(MarketBooks.MixSeed(seed,"macro"));
        }

        public void Connect(List<Book> books)
        {
            var byVenue = new Dictionary<string,MarketPulse>();
            var bySector = new Dictionary<string,MarketPulse>();
            foreach (var b in books)
            {
                if (!byVenue.TryGetValue(b.Rules.Id, out var venue))
                {
                    venue = new MarketPulse(MarketBooks.MixSeed(_seed,"venue/"+b.Rules.Id));
                    byVenue.Add(b.Rules.Id,venue);
                    _venues.Add(venue);
                }
                if (!bySector.TryGetValue(b.Sector, out var sector))
                {
                    sector = new MarketPulse(MarketBooks.MixSeed(_seed,"sector/"+b.Sector));
                    bySector.Add(b.Sector,sector);
                    _sectors.Add(sector);
                }
                b.Drivers = new MarketDynamics(b,this,venue,sector);
                b.Engine.Prices.Drivers = b.Drivers;
            }
            foreach (var b in books) b.Drivers.Link(bySector);
        }

        public void Open()
        {
            Rates = Rates * 94 / 100 + _world.Range(-48,49);
            Demand = Demand * 88 / 100 + _world.Range(-85,86) - Rates / 17;
            Inputs = Inputs * 83 / 100 + _world.Range(-115,116) + Demand / 12;
            Risk = Risk * 72 / 100 + _world.Range(-84,85) - Rates / 7;
            foreach (var p in _venues) p.Open();
            foreach (var p in _sectors) p.Open();
        }

        public void Advance(int minute)
        {
            Minute = minute;
            foreach (var p in _venues) p.Advance(138);
            foreach (var p in _sectors) p.Advance(215);
        }
    }

    // Exposure to credit conditions, final demand and raw material prices.
    // An explicit network separates end customers from upstream suppliers.
    readonly struct Exposure
    {
        public readonly string Driver, Link;
        public readonly int Rates, Demand, Inputs, Risk, Beta, LinkWeight, Multiple;
        Exposure(string driver,int rates,int demand,int inputs,int risk,int beta,int multiple,string link="",int weight=0)
        {
            Driver=driver; Rates=rates; Demand=demand; Inputs=inputs; Risk=risk;
            Beta=beta; Multiple=multiple; Link=link; LinkWeight=weight;
        }

        public static Exposure For(Book b)
        {
            switch (b.Ticker)
            {
                case "LJ001": return new Exposure("海外订单与钢材成本",-25,124,-106,71,98,18,"螺纹钢",-48);
                case "DF002": return new Exposure("存贷利差与地产敞口",82,42,-8,31,65,9,"房地产",76);
                case "DF003": return new Exposure("临床里程碑与研发支出",-61,15,-24,98,149,34,"生物科技",34);
                case "XB101": return new Exposure("流片良率与终端排产",-88,136,-26,126,174,46,"消费电子",58);
                case "XB102": return new Exposure("盐湖产量与电池订单",-44,108,110,85,146,24,"新能源",64);
                case "US001": return new Exposure("算力需求与资本开支",-110,124,-46,148,124,39,"半导体",73);
                case "US002": return new Exposure("同店客流与固定租金",-36,157,-73,27,76,14,"房地产信托",-36);
                case "HK001": return new Exposure("再融资与预售回款",-205,97,-92,121,161,8,"银行",38);
                case "CC001": return new Exposure("协议升级与网络活跃度",-86,27,0,201,178,0,"二层网络",53);
                case "CM001": return new Exposure("产量配额与库存周期",4,81,209,35,145,0,"天然气",45);
            }
            if (b.Board=="coin")
                return b.Sector=="稳定币" ? new Exposure("锚定偏差",1,0,0,2,4,0) :
                    new Exposure("网络流量与流动性",-95,22,0,189,192,0,"公链",51);
            if (b.Board=="future")
            {
                switch (b.Sector)
                {
                    case "黄金": case "白银": return new Exposure("避险需求与利率",-131,-19,45,-118,85,0);
                    case "大豆": case "玉米": case "白糖": case "棉花": case "生猪":
                        return new Exposure("收成与库存",-21,40,114,12,91,0,"动力煤",11);
                    default: return new Exposure("工业库存与产量",-28,123,153,29,121,0,"工业制造",53);
                }
            }
            switch (b.Sector)
            {
                case "银行": case "保险": case "金融": return new Exposure("息差与信贷质量",52,59,0,42,72,11,"房地产",28);
                case "证券": return new Exposure("市场活跃与风险偏好",-18,50,0,163,135,17,"银行",19);
                case "房地产": case "房地产信托": case "地产": return new Exposure("资金成本与销售回款",-168,101,-51,64,119,12,"建筑建材",32);
                case "医药生物": case "生物科技": case "医疗器械": case "医药":
                    return new Exposure("研发与审批",-60,32,-23,70,109,31,"生物科技",39);
                case "电信": case "电力公用": case "公用事业": case "供水":
                    return new Exposure("长期合同与能源成本",-48,16,-61,8,48,15,"动力煤",-41);
                case "软件服务": case "互联网": case "传媒": case "游戏": case "人工智能":
                    return new Exposure("订阅增长与研发投入",-102,92,-13,128,139,35,"半导体",37);
                case "半导体": case "通信设备": case "存储": case "消费电子":
                    return new Exposure("库存与芯片周期",-79,136,-57,97,141,26,"消费电子",57);
                case "油气": case "有色金属": case "能源":
                    return new Exposure("资源品报价与供给",-8,72,170,53,122,14,"原油",68);
                case "交通运输": case "航空航天": case "航空": case "货运":
                    return new Exposure("客货运量与燃料价格",-40,113,-139,52,100,16,"原油",-84);
                case "汽车": case "新能源": case "家用电器":
                    return new Exposure("耐用品需求与部件成本",-84,140,-75,75,116,21,"半导体",-31);
                case "食品饮料": case "餐饮": case "商贸零售": case "食品":
                    return new Exposure("客单价与原料成本",-23,110,-82,25,74,19,"大豆",-48);
                default: return new Exposure("订单与原材料",-48,108,-69,69,101,18,"工业制造",35);
            }
        }
    }
}
