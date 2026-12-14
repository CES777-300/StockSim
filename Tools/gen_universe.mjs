// 生成五个交易所的上市品种（每个交易所至少 15 个板块）、板块词汇和新闻原型。
// 用法：node Tools/gen_universe.mjs
// 输出：Assets/_Project/Data/stocks.json、news/entities.json、news/archetypes.json
// 全部虚构；同一个种子每次生成同样的结果。
import { writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const ROOT = join(dirname(fileURLToPath(import.meta.url)), "..", "Assets", "_Project", "Data");

let state = 20260105;
function rnd(low, high) {
  state = (state * 1103515245 + 12345) & 0x7fffffff;
  return low + (state % (high - low + 1));
}
function pick(list) {
  return list[rnd(0, list.length - 1)];
}
function sample(list, count) {
  const copy = list.slice();
  const out = [];
  while (out.length < count && copy.length > 0) out.push(copy.splice(rnd(0, copy.length - 1), 1)[0]);
  return out;
}

// ---------- 板块：公司名后缀、产品、板块专属新闻 ----------
// 专属新闻：[指标, 指标方向, 股价方向, 事实]
const EQUITY = {
  银行: { suffix: ["银行", "农商行", "城商行"], products: ["对公贷款", "按揭贷款", "信用卡业务", "理财产品", "同业存单", "小微贷款", "票据贴现", "跨境结算"],
    special: [["净息差", 1, 1, "净息差较上季走阔"], ["不良率", 1, -1, "不良贷款率抬头"]] },
  证券: { suffix: ["证券", "资本", "投行"], products: ["经纪业务", "两融业务", "投行承销", "自营盘", "资管计划", "做市业务", "研究服务", "衍生品柜台"],
    special: [["经纪佣金价", 1, 1, "成交量放大带动佣金收入"], ["自营成本", 1, -1, "自营盘出现浮亏"]] },
  保险: { suffix: ["保险", "人寿", "财险"], products: ["寿险保单", "车险业务", "健康险", "养老年金", "再保险合同", "投资组合", "代理人渠道", "银保渠道"],
    special: [["新单保费", 1, 1, "新单保费超出预期"], ["赔付成本", 1, -1, "赔付率明显上升"]] },
  房地产: { suffix: ["地产", "置业", "发展"], products: ["住宅项目", "商业综合体", "土地储备", "物业服务", "长租公寓", "产业园区", "代建业务", "预售资金"],
    special: [["销售面积", 1, 1, "楼盘开盘去化超过八成"], ["融资成本", 1, -1, "开发贷利率上浮"]] },
  建筑建材: { suffix: ["建工", "建材", "水泥"], products: ["水泥熟料", "玻璃原片", "防水材料", "基建订单", "装配式构件", "钢结构工程", "管材", "石膏板"],
    special: [["开工率", 1, 1, "重点工程集中开工"], ["燃料成本", 1, -1, "窑炉燃料涨价"]] },
  交通运输: { suffix: ["航运", "物流", "港口", "航空"], products: ["集装箱航线", "干散货船队", "港口吞吐", "快递网络", "航空货运", "冷链车队", "铁路专线", "仓储中心"],
    special: [["运价", 1, 1, "主要航线运价上涨"], ["燃油成本", 1, -1, "燃油附加费跟不上油价"]] },
  食品饮料: { suffix: ["食品", "酒业", "乳业"], products: ["高端白酒", "常温奶", "速冻食品", "调味品", "啤酒", "休闲零食", "饮用水", "预制菜"],
    special: [["出厂价", 1, 1, "核心单品提价"], ["渠道库存成本", 1, -1, "经销商库存偏高"]] },
  家用电器: { suffix: ["电器", "家电", "厨电"], products: ["空调", "冰箱", "洗衣机", "厨房小电", "扫地机器人", "热水器", "电视面板", "压缩机"],
    special: [["终端销量", 1, 1, "以旧换新带动销量"], ["铜材成本", 1, -1, "铜价上涨压缩毛利"]] },
  商贸零售: { suffix: ["零售", "商贸", "百货"], products: ["线下门店", "会员体系", "自有品牌", "社区团购", "电商平台", "免税店", "便利店网络", "供应链中台"],
    special: [["客流量", 1, 1, "节假日客流创新高"], ["租金费用", 1, -1, "核心商圈租金上调"]] },
  医药生物: { suffix: ["医药", "生物", "制药"], products: ["创新药管线", "仿制药", "原料药", "疫苗", "中成药", "生物类似药", "临床试验", "医保目录品种"],
    special: [["新药销量", 1, 1, "新药获批上市"], ["中标价", -1, -1, "集采中标价大幅下降"]] },
  半导体: { suffix: ["半导体", "微电子", "芯片"], products: ["晶圆代工", "存储芯片", "模拟芯片", "封装测试", "光刻胶", "功率器件", "设计授权", "车规芯片"],
    special: [["晶圆产能", 1, 1, "新产线良率爬坡顺利"], ["设备成本", 1, -1, "进口设备交期拉长、价格上涨"]] },
  软件服务: { suffix: ["软件", "数据", "信息"], products: ["企业软件", "云服务", "数据库", "安全产品", "办公套件", "行业解决方案", "开发平台", "运维外包"],
    special: [["订阅收入价", 1, 1, "大客户续约并提价"], ["人力费用", 1, -1, "研发人员薪酬上涨"]] },
  通信设备: { suffix: ["通信", "光电", "网络"], products: ["基站设备", "光模块", "交换机", "光纤光缆", "卫星终端", "物联网模组", "天线", "路由器"],
    special: [["出货量", 1, 1, "运营商集采份额提升"], ["芯片成本", 1, -1, "上游芯片缺货涨价"]] },
  新能源: { suffix: ["新能源", "光伏", "锂业"], products: ["光伏组件", "锂电池", "储能系统", "风电整机", "逆变器", "电解液", "硅料", "充电桩"],
    special: [["装机量", 1, 1, "新增装机超预期"], ["硅料价", -1, -1, "产业链价格继续下跌"]] },
  电力公用: { suffix: ["电力", "能源", "水务"], products: ["火电机组", "水电站", "城市燃气", "供水管网", "垃圾发电", "热电联产", "输配电", "核电项目"],
    special: [["上网电价", 1, 1, "上网电价上调"], ["煤炭成本", 1, -1, "电煤价格走高"]] },
  机械设备: { suffix: ["精密", "机械", "重工", "装备"], products: ["数控机床", "工程机械", "工业机器人", "液压件", "轴承", "减速机", "注塑机", "盾构机"],
    special: [["订单量", 1, 1, "海外经销商追加订单"], ["钢材成本", 1, -1, "钢材采购价上涨"]] },
  汽车: { suffix: ["汽车", "汽配", "动力"], products: ["新能源轿车", "商用车", "动力总成", "智能座舱", "底盘部件", "车灯", "轮胎", "出口车型"],
    special: [["终端销量", 1, 1, "新车型订单火爆"], ["促销费用", 1, -1, "终端折扣加大"]] },
  传媒: { suffix: ["传媒", "文化", "影业"], products: ["院线电影", "网络剧", "手游", "出版物", "广告投放", "短视频", "演出票务", "版权库"],
    special: [["票房", 1, 1, "新片票房超出预期"], ["内容成本", 1, -1, "头部内容采购价飙升"]] },
  化工: { suffix: ["化工", "化学", "材料"], products: ["聚氨酯", "钛白粉", "化肥", "农药中间体", "有机硅", "纯碱", "涂料", "电子化学品"],
    special: [["产品价", 1, 1, "主营产品报价上调"], ["原油成本", 1, -1, "原料油价走高"]] },
  有色金属: { suffix: ["矿业", "有色", "冶炼"], products: ["铜精矿", "电解铝", "黄金矿山", "稀土", "锂矿", "铅锌矿", "镍铁", "钨精矿"],
    special: [["金属价", 1, 1, "金属价格上涨"], ["电力成本", 1, -1, "冶炼电价上调"]] },
  互联网: { suffix: ["网络", "互联", "在线"], products: ["社交平台", "搜索广告", "短视频应用", "在线支付", "云游戏", "外卖平台", "二手交易", "会员订阅"],
    special: [["活跃用户量", 1, 1, "日活用户再创新高"], ["获客费用", 1, -1, "流量采购成本上涨"]] },
  消费电子: { suffix: ["电子", "科技", "智能"], products: ["智能手机", "平板电脑", "可穿戴设备", "耳机", "笔记本电脑", "摄像模组", "显示屏", "快充配件"],
    special: [["出货量", 1, 1, "新机首销售罄"], ["存储成本", 1, -1, "内存价格上涨"]] },
  生物科技: { suffix: ["生物", "基因", "生命"], products: ["基因疗法", "单抗药物", "细胞治疗", "诊断试剂", "临床三期项目", "授权合作", "合成生物产品", "罕见病药物"],
    special: [["授权收入价", 1, 1, "临床数据积极，获大额授权"], ["研发费用", 1, -1, "关键临床试验延期"]] },
  医疗器械: { suffix: ["医疗", "器械", "医械"], products: ["影像设备", "心脏支架", "体外诊断", "手术机器人", "人工关节", "监护仪", "内窥镜", "耗材"],
    special: [["装机量", 1, 1, "大型医院采购放量"], ["中标价", -1, -1, "耗材集采降价"]] },
  餐饮: { suffix: ["餐饮", "餐厅", "食品"], products: ["连锁门店", "外卖业务", "咖啡品牌", "火锅品牌", "加盟体系", "中央厨房", "会员储值", "快餐套餐"],
    special: [["同店客流量", 1, 1, "同店客流回升"], ["食材成本", 1, -1, "肉菜价格上涨"]] },
  航空航天: { suffix: ["航空", "航天", "宇航"], products: ["商用发动机", "卫星发射", "机身结构件", "航电系统", "无人机", "维修服务", "火箭", "复合材料"],
    special: [["交付量", 1, 1, "新一批飞机按期交付"], ["钛材成本", 1, -1, "钛合金供应紧张"]] },
  油气: { suffix: ["石油", "油气", "能源"], products: ["页岩油井", "海上平台", "炼油厂", "天然气管道", "加油站网络", "液化天然气", "油田服务", "储油设施"],
    special: [["油价", 1, 1, "实现油价上涨"], ["开采成本", 1, -1, "钻井服务涨价"]] },
  房地产信托: { suffix: ["信托", "地产基金", "物业"], products: ["写字楼组合", "数据中心物业", "购物中心", "仓储物流园", "公寓组合", "酒店资产", "医疗物业", "租约"],
    special: [["出租率", 1, 1, "出租率回升"], ["融资成本", 1, -1, "再融资利率上升"]] },
  工业制造: { suffix: ["工业", "制造", "集团"], products: ["工业自动化", "暖通设备", "电气设备", "农机", "叉车", "工业气体", "管阀", "测量仪器"],
    special: [["订单量", 1, 1, "积压订单创纪录"], ["物流成本", 1, -1, "零部件运费上涨"]] },
  公用事业: { suffix: ["公用", "电力", "燃气"], products: ["城市燃气", "电网", "供水", "污水处理", "热力管网", "电厂", "隧道收费", "公交"],
    special: [["收费价", 1, 1, "公用事业收费上调"], ["燃料成本", 1, -1, "燃料采购价上涨"]] },
  博彩酒店: { suffix: ["酒店", "度假", "娱乐"], products: ["综合度假村", "贵宾厅", "中场业务", "酒店客房", "会展中心", "购物中心", "演艺秀场", "渡轮"],
    special: [["访客量", 1, 1, "访客量明显回升"], ["人力费用", 1, -1, "员工薪酬上调"]] },
  电信: { suffix: ["电讯", "通讯", "电信"], products: ["移动套餐", "宽带业务", "数据中心", "企业专线", "海底光缆", "国际漫游", "物联网卡", "云业务"],
    special: [["用户量", 1, 1, "新增用户超预期"], ["频谱费用", 1, -1, "频谱续费大幅上涨"]] },
  教育: { suffix: ["教育", "学院", "培训"], products: ["职业培训", "高校业务", "在线课程", "国际学校", "教材出版", "考试辅导", "教育硬件", "留学服务"],
    special: [["招生量", 1, 1, "招生人数大增"], ["场地租金", 1, -1, "校区租金上涨"]] },
};

const CRYPTO = {
  公链: ["主网", "验证节点", "质押池", "开发者生态", "区块浏览器", "治理提案", "代币", "钱包"],
  二层网络: ["排序器", "欺诈证明", "跨层桥", "代币", "钱包", "开发者生态", "手续费市场", "治理提案"],
  去中心化金融: ["借贷池", "流动性池", "清算机器人", "治理代币", "收益金库", "稳定币兑换", "期权协议", "预言机报价"],
  稳定币: ["储备资产", "铸造通道", "赎回通道", "审计报告", "流通量", "抵押金库", "跨链版本", "托管银行"],
  平台币: ["交易平台", "质押理财", "合约市场", "上币通道", "钱包", "储备证明", "回购销毁", "会员权益"],
  预言机: ["喂价节点", "数据源", "质押池", "报价网络", "跨链服务", "治理代币", "节点奖励", "随机数服务"],
  跨链桥: ["锁仓合约", "中继节点", "多签钱包", "流动性池", "桥接代币", "安全审计", "费用池", "监控系统"],
  存储: ["存储节点", "存储订单", "检索网络", "质押池", "代币", "数据备份服务", "矿工网络", "开发者生态"],
  隐私币: ["匿名交易", "混币池", "钱包", "节点网络", "代币", "审计接口", "交易平台通道", "开发者社区"],
  链游: ["游戏道具", "公会", "玩家钱包", "代币", "新赛季", "交易市场", "开发工作室", "治理提案"],
  数字藏品: ["藏品系列", "交易市场", "创作者社区", "版税机制", "地板价", "铸造活动", "钱包", "代币"],
  人工智能币: ["算力网络", "模型市场", "数据集", "代币", "推理节点", "开发者生态", "质押池", "治理提案"],
  社交币: ["社交协议", "创作者代币", "钱包", "内容平台", "社区基金", "代币", "邀请机制", "治理提案"],
  支付币: ["支付通道", "商户网络", "钱包", "清算节点", "代币", "跨境汇款", "储备池", "手续费"],
  迷因币: ["社区", "代币", "流动性池", "持币地址", "营销活动", "钱包", "交易平台通道", "表情包"],
};

const COMMODITY = {
  原油: ["近月合约", "远月合约", "现货船货", "交割油库", "炼厂需求", "进口配额"],
  天然气: ["管道气", "液化气船货", "储气库", "近月合约", "工业用气", "居民用气"],
  动力煤: ["港口现货", "电厂采购", "近月合约", "进口煤", "坑口价", "长协煤"],
  黄金: ["现货金", "近月合约", "金条", "央行储备", "金矿产量", "首饰需求"],
  白银: ["现货银", "近月合约", "光伏用银", "银条", "矿产量", "工业需求"],
  铜: ["电解铜", "铜精矿", "近月合约", "保税区现货", "冶炼加工费", "电网采购"],
  铝: ["电解铝", "氧化铝", "铝锭现货", "近月合约", "铝棒", "冶炼产能"],
  锌镍: ["镍板", "锌锭", "镍铁", "近月合约", "不锈钢需求", "电池用镍"],
  铁矿石: ["港口现货", "进口矿", "近月合约", "钢厂补库", "矿山发运", "球团"],
  螺纹钢: ["螺纹现货", "近月合约", "钢厂产量", "建筑需求", "社会库存", "电炉钢"],
  大豆: ["进口大豆", "豆粕", "豆油", "近月合约", "压榨利润", "新季种植"],
  玉米: ["新粮", "深加工需求", "饲料需求", "近月合约", "临储拍卖", "进口玉米"],
  棉花: ["新棉", "纺纱需求", "进口棉", "近月合约", "棉纱", "储备棉"],
  白糖: ["新榨季", "进口糖", "近月合约", "甘蔗收购", "饮料需求", "糖厂库存"],
  生猪: ["出栏量", "能繁母猪", "近月合约", "屠宰量", "冻肉库存", "饲料成本"],
};

// ---------- 交易所：每个至少 15 个板块 ----------
const EXCHANGES = [
  { id: "dongfang", code: "DF", perSector: 8, prefixes: ["临川", "青浦", "云岫", "白露", "长风", "听潮", "望舒", "拾光", "南枝", "秋水", "栖霞", "兰亭", "未央", "澄明", "疏影", "晚晴", "归舟", "听雨", "抱朴", "知微", "观复", "循理", "致远", "怀瑾", "照野", "平沙", "远舟", "青鸟", "月白", "松风", "石渠", "梧桐", "嘉木", "听松", "望潮", "疏桐", "清越", "晏如", "知止", "照川"],
    sectors: ["银行", "证券", "保险", "房地产", "建筑建材", "交通运输", "食品饮料", "家用电器", "商贸零售", "医药生物", "半导体", "软件服务", "通信设备", "新能源", "电力公用", "机械设备", "汽车", "传媒"] },
  { id: "xindalu", code: "NL", perSector: 7, prefixes: ["枫湾", "湖区", "岩城", "松谷", "银湾", "西岭", "雪松", "橡林", "蓝岭", "灯塔", "谷仓", "麦田", "矿脉", "新田", "长岛", "高地", "外滩", "内河", "双河", "三湖", "四风", "五岭", "六湾", "七星", "八里", "九原", "北风", "南潮", "东林", "西洲", "晨星", "暮云", "远山", "近水", "白桦", "黑松", "红枫", "青杉", "金麦", "银杏"],
    sectors: ["半导体", "软件服务", "互联网", "消费电子", "生物科技", "医疗器械", "银行", "保险", "商贸零售", "餐饮", "汽车", "航空航天", "油气", "传媒", "房地产信托", "工业制造"] },
  { id: "xiangjiang", code: "XJ", perSector: 6, prefixes: ["澜湾", "澄港", "听港", "望港", "栖港", "云港", "星港", "月港", "风港", "雨港", "青港", "白港", "长港", "远港", "归港", "拾港", "兰港", "松港", "梧港", "嘉港", "照港", "平港", "疏港", "晚港", "知港", "观港", "循港", "致港", "怀港", "晏港", "清港", "石港", "舟港", "潮港", "露港", "枝港", "水港", "影港", "未港", "鸟港"],
    sectors: ["银行", "保险", "房地产", "公用事业", "交通运输", "互联网", "消费电子", "食品饮料", "博彩酒店", "医药生物", "汽车", "有色金属", "电信", "商贸零售", "教育"] },
];

const FIXED = [
  ["LJ001", "临江精密", "dongfang", "机械设备", "main", null, 123400, 200000],
  ["DF002", "江左银行", "dongfang", "银行", "main", null, 86000, 800000],
  ["DF003", "青禾医药", "dongfang", "医药生物", "main", null, 214500, 300000],
  ["XB101", "星澜科技", "dongfang", "半导体", "growth", 2000, 312000, 80000],
  ["XB102", "北境锂业", "dongfang", "新能源", "growth", 2000, 156800, 60000],
  ["XB103", "潮声传媒", "dongfang", "传媒", "growth", 2000, 98000, 50000],
  ["US001", "北岸科技", "xindalu", "软件服务", "main", null, 1860000, 500000],
  ["US002", "河谷零售", "xindalu", "商贸零售", "main", null, 420000, 800000],
  ["HK001", "港湾地产", "xiangjiang", "房地产", "main", null, 76000, 1000000],
  ["HK002", "维港航运", "xiangjiang", "交通运输", "main", null, 54000, 700000],
  ["CC001", "链上金币", "crypto", "公链", "coin", null, 640000, 2000000],
  ["CC002", "雾域币", "crypto", "迷因币", "coin", null, 28000, 5000000],
  ["CM001", "北海原油", "dazong", "原油", "future", null, 780000, 100000],
  ["CM002", "江州大豆", "dazong", "大豆", "future", null, 450000, 80000],
  ["CM003", "赤铜", "dazong", "铜", "future", null, 320000, 60000],
];

const COIN_HEADS = ["北风", "潮汐", "灯塔", "谷壳", "白盒", "慢雾", "回声", "锚点", "浅层", "夜航", "沙漏", "纸船", "盐粒", "枫叶", "星砂", "雾灯", "石桥", "银杏", "蓝鲸", "赤狐", "松针", "晨钟", "暮鼓", "竹影", "青瓦", "橙光", "墨点", "云梯", "冰川", "火种", "麦穗", "风铃", "海螺", "雪豹", "月轮", "铁砧", "琥珀", "苔原", "灰鸽", "金蝉", "雷鸣", "山岚", "孤帆", "柳絮", "渔火"];
const COIN_TAILS = { 公链: "链", 二层网络: "层", 去中心化金融: "协议", 稳定币: "稳定币", 平台币: "平台币", 预言机: "预言机", 跨链桥: "桥", 存储: "存储币", 隐私币: "隐私币", 链游: "游戏币", 数字藏品: "藏品币", 人工智能币: "智算币", 社交币: "社交币", 支付币: "支付币", 迷因币: "币" };
const GOODS = { 原油: ["北海原油", "澄江轻质原油"], 天然气: ["澄江天然气", "北海液化气"], 动力煤: ["黑煤", "江州动力煤"], 黄金: ["江州黄金", "银湾金"], 白银: ["银锭", "江州白银"], 铜: ["赤铜", "青铜精矿"], 铝: ["青铝", "江州铝锭"], 锌镍: ["镍板", "锌锭"], 铁矿石: ["赤铁", "北海铁矿"], 螺纹钢: ["江州螺纹", "临江螺纹"], 大豆: ["江州大豆", "澄江豆粕"], 玉米: ["江州玉米", "北原玉米"], 棉花: ["江州棉花", "西岭棉花"], 白糖: ["江州白糖", "南枝白糖"], 生猪: ["江州生猪", "云岫生猪"] };

// ---------- 城市和人物：一个虚构世界 ----------
const CITIES = ["临江", "青浦", "云岫", "雾桥", "江州", "澄江", "白露", "长风", "南枝", "枫湾", "岩城", "松谷", "银湾", "澜湾", "澄港", "星港", "北海", "石渠", "平沙", "西岭"];
const SURNAMES = ["秦", "沈", "陆", "顾", "韩", "霍", "温", "苏", "林", "许", "程", "邵", "闻", "宋", "江", "叶", "梁", "方", "褚", "柏"];
const GIVEN = ["望舒", "承川", "知远", "砚秋", "晚晴", "怀瑾", "照野", "清越", "疏桐", "鸣岐", "临渊", "若谷", "听澜", "见山", "守拙", "雨眠", "长庚", "季白", "曼青", "思齐"];
const ROLES = { equity: ["董事长", "总经理", "财务总监", "董秘", "研发负责人", "首席分析师", "工会代表", "独立董事"],
  crypto: ["创始人", "核心开发者", "社区版主", "链上分析师", "做市商代表", "安全审计员", "基金会理事", "早期投资人"],
  commodity: ["产业分析师", "仓库主管", "贸易商", "期货研究员", "种植户代表", "矿山经理", "航运经纪人", "气象顾问"] };

function figures(kind) {
  return sample(ROLES[kind], 8).map(role => role + pick(SURNAMES) + pick(GIVEN));
}

// ---------- 新闻句式：每条都要用到 {company} {product} {city} {figure} ----------
const EQUITY_FRAMES = [
  "{figure}在{city}的投资者交流会上说，{company}的{product}%s。",
  "据{city}方面消息，{company}{product}%s，{figure}已经确认。",
  "{company}公告：{product}%s，{figure}将在{city}说明详情。",
  "{city}调研纪要显示，{company}的{product}%s，{figure}表示会持续跟进。",
  "记者从{city}获悉，{company}{product}%s，{figure}未作更多评论。",
  "{figure}签发的内部通知提到，{company}在{city}的{product}%s。",
];
const CRYPTO_FRAMES = [
  "链上数据显示，{company}的{product}%s，{figure}在{city}社区回应了此事。",
  "{city}的链上监测账户发现，{company}{product}%s，{figure}转发了截图。",
  "{figure}在{city}的线下聚会上说，{company}{product}%s，链上地址已有异动。",
  "据{city}链上分析师统计，{company}的{product}%s，{figure}未置可否。",
  "{company}{product}%s，{city}几家平台的资金费率随之跳动，{figure}提醒注意杠杆。",
  "{figure}在{city}直播时提到{company}的{product}%s，当晚资金费率明显波动。",
];
const COMMODITY_FRAMES = [
  "{city}仓库的库存数据显示，{company}的{product}%s，{figure}在周报里做了说明。",
  "{figure}在{city}调研后说，{company}{product}%s，库存变化值得盯紧。",
  "受天气影响，{city}一带{company}的{product}%s，{figure}已上调预估。",
  "{figure}发布的{city}产区天气简报提到，{company}{product}%s。",
  "交易所公布的{city}交割库库存显示，{company}{product}%s，{figure}表示意外。",
  "{city}的贸易商说，{company}的{product}%s，{figure}认为天气是主因。",
];
const SECTOR_FRAMES = [
  "{figure}在{city}的行业会议上说，{company}的{product}%s。",
  "{city}多家机构调研后认为，{company}{product}%s，{figure}给出了同样的判断。",
  "行业协会在{city}发布数据：{company}{product}%s，{figure}解读了原因。",
  "{figure}在{city}接受采访时表示，{company}的{product}%s。",
];
const MACRO_FRAMES = [
  "{figure}在{city}宣布，{company}的{product}%s。",
  "{city}传来消息：{company}{product}%s，{figure}随后作了说明。",
  "{figure}在{city}的发布会上表示，{company}{product}%s。",
  "据{city}方面通报，{company}的{product}%s，{figure}称将密切关注市场。",
];

function templates(frames, facts) {
  const out = [];
  for (const frame of frames) out.push(frame.replace("%s", facts[out.length % facts.length]));
  return out;
}

const archetypes = [];
function archetype(id, sectors, metric, sign, effect, intensities, duration, facts, frames, extra = {}) {
  archetypes.push({ id, sectors, metric, intensities, sign, effect, durationDays: duration, followUps: extra.followUps || [], templates: templates(frames, facts), ...(extra.phase ? { phase: extra.phase } : {}), ...(extra.scope ? { scope: extra.scope } : {}), ...(extra.exchanges ? { exchanges: extra.exchanges } : {}) });
}

const equitySectors = [...new Set(EXCHANGES.flatMap(e => e.sectors))];
const cryptoSectors = Object.keys(CRYPTO);
const commoditySectors = Object.keys(COMMODITY);
const COMPANY = [40, 120, 300];
const SECTOR = [30, 80, 200];
const MACRO = [40, 120, 280];

// 个股通用新闻：[id, 指标, 指标方向, 股价方向, 持续天数, 事实, 后续]
const GENERIC_EQUITY = [
  ["order-win", "订单量", 1, 1, 30, ["拿下一笔大额订单", "签下多年框架协议"]],
  ["order-loss", "订单量", -1, -1, 30, ["丢掉了一个大客户", "被主要客户削减采购"]],
  ["capacity-up", "产能", 1, 1, 60, ["新产线提前投产", "扩产项目通过验收"]],
  ["cost-up", "原料成本", 1, -1, 40, ["上游原料涨价", "关键原料供应商提价"]],
  ["cost-down", "原料成本", -1, 1, 40, ["采购成本明显下降", "换用了更便宜的原料方案"]],
  ["price-up", "出厂价", 1, 1, 40, ["上调了出厂价", "提价后经销商仍在补货"]],
  ["price-war", "出厂价", -1, -1, 40, ["被迫跟进降价", "陷入价格战"]],
  ["marketing-up", "销售费用", 1, -1, 30, ["大幅增加营销投入", "广告预算翻倍"]],
  ["buyback", "市场估值", 1, 1, 15, ["宣布回购计划", "动用自有资金回购股份"]],
  ["insider-sell", "市场情绪", -1, -1, 15, ["大股东计划减持", "高管集中减持"]],
  ["insider-buy", "市场情绪", 1, 1, 15, ["高管自掏腰包增持", "大股东承诺增持"]],
  ["rating-up", "机构评级", 1, 1, 10, ["获多家机构上调评级", "被列入机构重点推荐名单"]],
  ["rating-down", "机构评级", -1, -1, 10, ["遭机构下调评级", "被移出重点推荐名单"]],
  ["lawsuit", "诉讼费用", 1, -1, 45, ["卷入专利诉讼", "被竞争对手起诉"]],
  ["fine", "合规费用", 1, -1, 30, ["收到监管罚单", "被责令限期整改"]],
  ["accident", "开工率", -1, -1, 20, ["发生安全事故，部分产线停工", "厂区意外停电"]],
  ["recall", "销量", -1, -1, 30, ["召回一批问题产品", "被曝质量问题"]],
  ["launch", "销量", 1, 1, 45, ["新品发布反响热烈", "新品首批预订售罄"]],
  ["patent", "产品单价", 1, 1, 60, ["拿到关键专利授权", "核心技术通过认证"]],
  ["exec-leave", "市场情绪", -1, -1, 20, ["核心高管突然离职", "技术带头人被挖走"]],
  ["exec-join", "市场情绪", 1, 1, 20, ["请来行业老将出任总经理", "引入战略投资者"]],
  ["subsidy", "管理费用", -1, 1, 30, ["收到一笔地方补贴", "获得税收返还"]],
  ["strike", "开工率", -1, -1, 15, ["工人罢工", "停工协商仍无结果"]],
  ["supply-cut", "产能", -1, -1, 30, ["关键零部件断供", "主要供应商停产"]],
  ["export-up", "出口销量", 1, 1, 40, ["海外订单增加", "打开了新的出口市场"]],
  ["debt-worry", "融资成本", 1, -1, 30, ["债务展期压力浮出水面", "评级机构下调其信用展望"]],
  ["placement", "市场情绪", -1, -1, 20, ["计划定向增发", "拟发行可转债补充资金"]],
  ["pledge", "市场情绪", -1, -1, 20, ["大股东质押比例升高", "控股股东股份被冻结"]],
  ["stock-pile", "库存成本", 1, -1, 30, ["存货积压", "仓库爆满只能折价清货"]],
  ["channel-hot", "销量", 1, 1, 30, ["渠道调研显示动销加快", "经销商反映补货频繁"]],
  ["data-leak", "合规费用", 1, -1, 30, ["发生用户数据泄露", "信息系统被入侵"]],
  ["env-fix", "开工率", -1, -1, 25, ["因环保整改限产", "排污许可被暂停"]],
  ["dividend", "市场估值", 1, 1, 15, ["公布高比例分红方案", "提高了分红承诺"]],
  ["cooperation", "订单量", 1, 1, 30, ["与大客户成立合资公司", "进入了头部客户的供应链"]],
];

for (const [id, metric, sign, effect, days, facts] of GENERIC_EQUITY)
  archetype(id, equitySectors, metric, sign, effect, COMPANY, days, facts, EQUITY_FRAMES);

// 传闻 → 证实或辟谣
const RUMORS = [
  ["merger", "市场情绪", ["传出将被并购的消息", "被曝正与同行洽谈合并"], ["证实正在洽谈并购", "公告启动重大资产重组"], ["辟谣：并购传闻不实", "澄清从未与任何方面洽谈合并"], 1],
  ["probe", "市场情绪", ["传闻被监管立案调查", "被曝财务数据存疑"], ["证实收到立案调查通知", "承认部分账目需要更正"], ["辟谣：并未收到任何调查通知", "审计机构确认账目没有问题"], -1],
  ["bigdeal", "订单量", ["传闻拿下海外大单", "被曝即将中标重点项目"], ["证实中标重点项目", "公告签下海外大单"], ["辟谣：所谓大单并不存在", "项目最终由对手中标"], 1],
];
for (const [key, metric, rumor, confirm, deny, way] of RUMORS) {
  archetype("rumor-" + key, equitySectors, metric, way, way, COMPANY, 10, rumor, EQUITY_FRAMES, { followUps: ["confirm-" + key, "deny-" + key] });
  archetype("confirm-" + key, equitySectors, metric, way, way, COMPANY, 20, confirm, EQUITY_FRAMES);
  archetype("deny-" + key, equitySectors, metric, -way, -way, COMPANY, 10, deny, EQUITY_FRAMES);
}

// 停产和复产：只用于有工厂的板块
const PLANT_SECTORS = ["建筑建材", "家用电器", "半导体", "通信设备", "新能源", "电力公用", "机械设备", "汽车", "化工", "有色金属", "消费电子", "航空航天", "油气", "工业制造", "食品饮料", "医药生物"];
archetype("mill-halt", PLANT_SECTORS, "开工率", -1, -1, COMPANY, 20, ["主力工厂全面停产", "被要求停产检修"], EQUITY_FRAMES, { phase: "停产", followUps: ["mill-resume"] });
archetype("mill-resume", PLANT_SECTORS, "开工率", 1, 1, COMPANY, 20, ["停产的工厂恢复生产", "检修完毕重新开工"], EQUITY_FRAMES, { phase: "复产" });

// 板块专属
let specialIndex = 0;
for (const sector of equitySectors) {
  for (const [metric, sign, effect, fact] of EQUITY[sector].special)
    archetype("sp-" + (specialIndex++), [sector], metric, sign, effect, COMPANY, 30, [fact], EQUITY_FRAMES);
}

// 板块新闻
const SECTOR_NEWS = [
  ["policy-up", "市场情绪", 1, 1, ["迎来新一轮政策扶持", "被写进重点支持名单"]],
  ["rectify", "合规费用", 1, -1, ["面临行业整顿", "被要求全面自查"]],
  ["price-war", "出厂价", -1, -1, ["爆发价格战", "陷入集体降价"]],
  ["demand-up", "销量", 1, 1, ["需求明显回暖", "订单普遍排到下个季度"]],
  ["demand-down", "销量", -1, -1, ["需求转弱", "渠道普遍反映动销放缓"]],
  ["input-up", "原料成本", 1, -1, ["上游原料集体涨价", "能源成本普遍上调"]],
  ["breakthrough", "产品单价", 1, 1, ["出现技术突破", "新标准落地抬高了门槛"]],
  ["export-block", "出口销量", -1, -1, ["出口受阻", "遭遇海外反倾销调查"]],
  ["fund-in", "市场情绪", 1, 1, ["获得机构资金集中流入", "成为本周资金最青睐的方向"]],
  ["fund-out", "市场情绪", -1, -1, ["遭机构资金集中撤出", "被基金经理集体调低仓位"]],
];
for (const [id, metric, sign, effect, facts] of SECTOR_NEWS)
  archetype("sector-" + id, equitySectors, metric, sign, effect, SECTOR, 20, facts, SECTOR_FRAMES, { scope: "sector" });

// 加密：用链上数据和资金费率代替财报
const CRYPTO_NEWS = [
  ["upgrade", "链上活跃度", 1, 1, ["顺利完成升级", "新版本上线后交易笔数激增"]],
  ["hack", "链上资金", -1, -1, ["遭黑客攻击，资金被转走", "合约漏洞被利用"]],
  ["whale-in", "链上资金", 1, 1, ["出现巨鲸地址大额买入", "多个新地址持续吸筹"]],
  ["whale-out", "链上资金", -1, -1, ["巨鲸地址集中转入交易平台", "早期持有者大额抛售"]],
  ["listing", "流动性", 1, 1, ["登陆新的交易平台", "开通了合约交易"]],
  ["delisting", "流动性", -1, -1, ["被一家交易平台下架", "交易对被暂停"]],
  ["crowded-long", "资金费率", 1, -1, ["多头过度拥挤", "杠杆多单堆积到历史高位"]],
  ["crowded-short", "资金费率", -1, 1, ["空头过度拥挤", "做空仓位创新高，随时可能被挤爆"]],
  ["unlock", "流通量", 1, -1, ["迎来大额代币解锁", "团队份额开始释放"]],
  ["staking", "质押率", 1, 1, ["质押率持续上升", "锁仓量创新高"]],
  ["dev-leave", "开发活跃度", -1, -1, ["核心开发者宣布退出", "代码提交量大幅下滑"]],
  ["partner", "链上活跃度", 1, 1, ["宣布与知名机构合作", "被一家大型支付公司接入"]],
  ["gas-spike", "链上手续费", 1, -1, ["手续费突然飙升，转账拥堵", "网络一度出现卡顿"]],
  ["airdrop", "链上活跃度", 1, 1, ["宣布空投计划", "新一轮激励计划启动"]],
  ["governance", "治理参与度", 1, 1, ["治理提案高票通过", "社区投票通过销毁方案"]],
  ["rug", "链上资金", -1, -1, ["被指项目方暗中转移资金", "流动性被大额撤出"]],
];
for (const [id, metric, sign, effect, facts] of CRYPTO_NEWS)
  archetype("coin-" + id, cryptoSectors, metric, sign, effect, COMPANY, 15, facts, CRYPTO_FRAMES);

// 大宗：用供需和库存、天气代替财报
const COMMODITY_NEWS = [
  ["draw", "库存", -1, 1, ["库存大幅下降", "连续几周去库"]],
  ["build", "库存", 1, -1, ["库存快速累积", "到港量远超消耗"]],
  ["bad-weather", "产量", -1, 1, ["减产预期升温", "主产区出现灾害"]],
  ["good-weather", "产量", 1, -1, ["丰产预期增强", "产区风调雨顺"]],
  ["strike", "供应量", -1, 1, ["主产区罢工", "主要矿山停产"]],
  ["demand-up", "需求量", 1, 1, ["下游开工率回升", "采购商集中补货"]],
  ["demand-down", "需求量", -1, -1, ["下游开工率下滑", "采购商推迟提货"]],
  ["import-surge", "供应量", 1, -1, ["进口到港量激增", "海外货源大量涌入"]],
  ["reserve-sell", "供应量", 1, -1, ["国家储备开始投放", "储备拍卖规模扩大"]],
  ["reserve-buy", "需求量", 1, 1, ["国家储备开始收储", "收储价格高于市场预期"]],
  ["squeeze", "可交割量", -1, 1, ["交割库存告急，逼仓传闻四起", "可交割货源所剩无几"]],
  ["fund-long", "持仓情绪", 1, 1, ["基金净多头大幅增加", "投机资金集中做多"]],
  ["fund-short", "持仓情绪", -1, -1, ["基金净空头大幅增加", "投机资金集中做空"]],
  ["freight", "运输成本", 1, 1, ["运费上涨推高到岸价", "航运受阻，到岸成本抬升"]],
];
for (const [id, metric, sign, effect, facts] of COMMODITY_NEWS)
  archetype("goods-" + id, commoditySectors, metric, sign, effect, COMPANY, 20, facts, COMMODITY_FRAMES);

// 宏观：整个交易所
const MACRO_NEWS = {
  dongfang: [["rate-cut", 1, ["意外降准降息", "宣布下调存款准备金率"]], ["support", 1, ["平准基金入场护盘", "护盘资金大举买入权重股"]], ["stamp", 1, ["下调印花税", "交易费用全面下调"]],
    ["ipo-fast", -1, ["新股发行明显提速", "一周内批出十余家新股"]], ["crackdown", -1, ["监管层表态严查违规减持和恶意做空", "交易所发布异常交易监控新规"]], ["pmi-weak", -1, ["制造业景气指数低于预期", "工业产值增速放缓"]]],
  xindalu: [["rate-hike", -1, ["央行意外加息", "利率路径被上调"]], ["jobs", 1, ["就业数据强劲", "失业率降到多年低位"]], ["inflation", -1, ["通胀数据超预期", "核心物价再次抬头"]],
    ["rate-pause", 1, ["央行暗示暂停加息", "利率会议纪要偏鸽派"]], ["bank-stress", -1, ["一家地区银行出现挤兑", "银行间拆借利率飙升"]], ["stimulus", 1, ["国会通过刺激法案", "基建拨款提前到位"]]],
  xiangjiang: [["inflow", 1, ["南向资金大举流入", "长线资金加仓港股"]], ["peg", -1, ["联系汇率承压", "金管局出手维持汇价"]], ["property", 1, ["推出楼市支持措施", "放宽按揭成数"]],
    ["outflow", -1, ["外资持续流出", "大型基金减持本地股"]], ["tourism", 1, ["访客人数大增", "过关旅客创新高"]], ["rate-follow", -1, ["跟随新大陆加息", "银行同业拆息走高"]]],
  crypto: [["crackdown", -1, ["多国监管机构联合表态收紧", "大型平台被要求停止部分业务"]], ["etf", 1, ["现货基金获批", "大型机构获准配置数字资产"]], ["exchange-run", -1, ["一家大型交易平台被曝挪用资金", "平台提币通道暂停"]],
    ["halving", 1, ["主流公链迎来产出减半", "通缩机制正式生效"]], ["depeg", -1, ["主流稳定币短暂脱锚", "稳定币储备遭质疑"]], ["adoption", 1, ["大型商户宣布接受数字资产支付", "银行开通数字资产托管"]]],
  dazong: [["dollar-up", -1, ["美元指数走强", "主要货币兑美元贬值"]], ["dollar-down", 1, ["美元指数走弱", "美元信用遭质疑"]], ["cut", 1, ["产油国联盟宣布减产", "主要出口国限制出口"]],
    ["recession", -1, ["全球衰退担忧升温", "主要经济体需求转弱"]], ["el-nino", 1, ["厄尔尼诺天气加剧", "多个产区遭遇极端天气"]], ["shipping", 1, ["关键航道受阻", "海运保费大涨"]]],
};
const MACRO_VOICE = {
  dongfang: { company: "东方市场", products: ["沪深指数", "两融余额", "成交额", "新股节奏", "外资持仓", "利率曲线"], figures: ["央行行长", "证监会主席", "交易所理事长", "平准基金负责人", "首席经济学家", "财政部长"] },
  xindalu: { company: "新大陆市场", products: ["基准指数", "国债收益率", "就业报告", "通胀数据", "企业盈利预期", "信贷利差"], figures: ["央行主席", "财政部长", "首席经济学家", "交易所总裁", "参议员", "大型基金经理"] },
  xiangjiang: { company: "香江市场", products: ["恒港指数", "港元汇率", "同业拆息", "南向资金", "楼市成交", "新股认购"], figures: ["金管局总裁", "财政司长", "交易所行政总裁", "首席经济学家", "地产商会会长", "大型基金经理"] },
  crypto: { company: "加密市场", products: ["总市值", "稳定币流通量", "合约持仓", "现货基金", "链上交易量", "挖矿难度"], figures: ["监管机构负责人", "大型平台创始人", "链上分析师", "基金会理事", "做市商代表", "早期投资人"] },
  dazong: { company: "大宗市场", products: ["商品指数", "美元指数", "全球库存", "海运运价", "产区天气", "期货持仓"], figures: ["产油国部长", "气象顾问", "首席商品分析师", "大型贸易商", "航运经纪人", "储备局负责人"] },
};
for (const [exchange, list] of Object.entries(MACRO_NEWS)) {
  for (const [id, way, facts] of list)
    archetype("macro-" + exchange + "-" + id, ["宏观"], "市场情绪", way, way, MACRO, 10, facts, MACRO_FRAMES, { scope: "macro", exchanges: [exchange] });
}

// ---------- 上市品种 ----------
const rows = FIXED.map(r => r.slice());
const used = new Set(rows.map(r => r[1]));
const count = (ex, sector) => rows.filter(r => r[2] === ex && r[3] === sector).length;
for (const ex of EXCHANGES) {
  let seq = 1000;
  for (const sector of ex.sectors) {
    const names = [];
    for (const p of ex.prefixes) for (const s of EQUITY[sector].suffix) names.push(p + s);
    while (count(ex.id, sector) < ex.perSector) {
      const name = names.splice(rnd(0, names.length - 1), 1)[0];
      if (used.has(name)) continue;
      used.add(name);
      seq++;
      rows.push([ex.code + seq, name, ex.id, sector, "main", null, rnd(200, 8000) * 100, rnd(80, 2000) * 1000]);
    }
  }
}
let coinSeq = 2;
for (const sector of cryptoSectors) {
  while (count("crypto", sector) < 3) {
    const name = pick(COIN_HEADS) + COIN_TAILS[sector];
    if (used.has(name)) continue;
    used.add(name);
    coinSeq++;
    rows.push(["CC" + String(coinSeq).padStart(3, "0"), name, "crypto", sector, "coin", null, rnd(20, 9000) * 100, rnd(500, 8000) * 1000]);
  }
}
let goodsSeq = 3;
for (const sector of commoditySectors) {
  for (const name of GOODS[sector]) {
    if (used.has(name)) continue;
    used.add(name);
    goodsSeq++;
    rows.push(["CM" + String(goodsSeq).padStart(3, "0"), name, "dazong", sector, "future", null, rnd(200, 9000) * 100, rnd(40, 400) * 1000]);
  }
}

const stocks = rows.map(([ticker, name, exchange, sector, board, limitBps, price, shares]) => {
  const item = { ticker, name, exchange, sector, board, startPriceUnits: price, floatShares: shares };
  if (limitBps !== null) item.limitBps = limitBps;
  return item;
});

// ---------- 板块词汇 ----------
const entities = [];
for (const sector of equitySectors)
  entities.push({ id: "sector:" + sector, company: sector, sector, products: EQUITY[sector].products, cities: sample(CITIES, 8), figures: figures("equity") });
for (const sector of cryptoSectors)
  entities.push({ id: "sector:" + sector, company: sector, sector, products: CRYPTO[sector], cities: sample(CITIES, 8), figures: figures("crypto") });
for (const sector of commoditySectors)
  entities.push({ id: "sector:" + sector, company: sector, sector, products: COMMODITY[sector], cities: sample(CITIES, 8), figures: figures("commodity") });
for (const [exchange, voice] of Object.entries(MACRO_VOICE))
  entities.push({ id: "macro:" + exchange, company: voice.company, sector: "宏观", products: voice.products, cities: sample(CITIES, 6), figures: voice.figures.map(role => role + pick(SURNAMES) + pick(GIVEN)) });

const json = value => JSON.stringify(value, null, 2) + "\n";
writeFileSync(join(ROOT, "stocks.json"), json(stocks));
writeFileSync(join(ROOT, "news", "entities.json"), json({ entities }));
writeFileSync(join(ROOT, "news", "archetypes.json"), json({ archetypes }));

const summary = {};
for (const s of stocks) {
  summary[s.exchange] = summary[s.exchange] || new Set();
  summary[s.exchange].add(s.sector);
}
for (const [ex, set] of Object.entries(summary)) console.log(ex, set.size, "个板块,", stocks.filter(s => s.exchange === ex).length, "个品种");
console.log("总计", stocks.length, "个品种,", archetypes.length, "种新闻原型,", entities.length, "份词汇");
