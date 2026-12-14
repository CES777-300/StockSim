# -*- coding: utf-8 -*-
"""生成三个股票交易所的板块公司，外加加密和大宗清单。"""
import json
from pathlib import Path

OUT = Path(__file__).resolve().parents[1] / "Assets" / "_Project" / "Data" / "stocks.json"

FIXED = [
    ("LJ001", "临江精密", "dongfang", "工业", "main", None, 123400, 200000),
    ("DF002", "江左银行", "dongfang", "金融", "main", None, 86000, 800000),
    ("DF003", "青禾医药", "dongfang", "医药", "main", None, 214500, 300000),
    ("XB101", "星澜科技", "dongfang", "科技", "growth", 2000, 312000, 80000),
    ("XB102", "北境锂业", "dongfang", "能源", "growth", 2000, 156800, 60000),
    ("XB103", "潮声传媒", "dongfang", "消费", "growth", 2000, 98000, 50000),
    ("US001", "北岸科技", "xindalu", "科技", "main", None, 1860000, 500000),
    ("US002", "河谷零售", "xindalu", "消费", "main", None, 420000, 800000),
    ("HK001", "港湾地产", "xiangjiang", "地产", "main", None, 76000, 1000000),
    ("HK002", "维港航运", "xiangjiang", "交运", "main", None, 54000, 700000),
    ("CC001", "链上金币", "crypto", "币", "coin", None, 640000, 2000000),
    ("CC002", "雾域币", "crypto", "币", "coin", None, 28000, 5000000),
    ("CM001", "北海原油", "dazong", "能源", "future", None, 780000, 100000),
    ("CM002", "江州大豆", "dazong", "农产品", "future", None, 450000, 80000),
    ("CM003", "赤铜", "dazong", "金属", "future", None, 320000, 60000),
]

PREFIX = {
    "dongfang": ["临川", "青浦", "云岫", "白露", "长风", "听潮", "望舒", "拾光", "南枝", "秋水", "栖霞", "兰亭", "未央", "澄明", "疏影", "晚晴", "归舟", "听雨", "抱朴", "知微", "观复", "循理", "致远", "怀瑾", "照野", "平沙", "远舟", "青鸟", "月白", "松风", "石渠", "梧桐", "嘉木", "听松", "望潮", "疏桐", "清越", "晏如", "知止", "照川"],
    "xindalu": ["枫湾", "湖区", "岩城", "松谷", "银湾", "西岭", "雪松", "橡林", "蓝岭", "灯塔", "谷仓", "麦田", "矿脉", "新田", "长岛", "高地", "外滩", "内河", "双河", "三湖", "四风", "五岭", "六湾", "七星", "八里", "九原", "北风", "南潮", "东林", "西洲", "晨星", "暮云", "远山", "近水", "白桦", "黑松", "红枫", "青杉", "金麦", "银杏"],
    "xiangjiang": ["澜湾", "澄港", "听港", "望港", "栖港", "云港", "星港", "月港", "风港", "雨港", "青港", "白港", "长港", "远港", "归港", "拾港", "兰港", "松港", "梧港", "嘉港", "照港", "平港", "疏港", "晚港", "知港", "观港", "循港", "致港", "怀港", "晏港", "清港", "石港", "舟港", "潮港", "露港", "枝港", "水港", "影港", "未港", "鸟港"],
}

SUFFIX = {
    "金融": ["银行", "证券", "保险", "信托", "租赁", "资管"],
    "交运": ["航运", "物流", "港口", "航空", "铁路", "高速"],
    "消费": ["食品", "零售", "酒业", "家电", "服饰", "餐饮"],
    "地产": ["地产", "置业", "园区", "物业", "建筑", "装饰"],
    "工业": ["精密", "机械", "材料", "化工", "装备", "部件"],
    "能源": ["能源", "锂业", "电力", "燃气", "煤炭", "光伏"],
    "科技": ["科技", "软件", "半导体", "通信", "数据", "智能"],
    "医药": ["医药", "生物", "器械", "制药", "诊断", "健康"],
}

TARGETS = [
    ("dongfang", ["金融", "交运", "消费", "地产", "工业", "能源", "科技", "医药"]),
    ("xindalu", ["科技", "消费", "医药", "工业"]),
    ("xiangjiang", ["金融", "地产", "交运", "消费"]),
]

COINS = ["北风币", "潮汐币", "灯塔币", "谷壳币", "白盒币", "慢雾币", "回声币", "锚点币", "浅层币", "夜航币", "沙漏币", "纸船币", "盐粒币", "枫叶币"]
GOODS = [
    ("黑煤", "能源"), ("澄江天然气", "能源"), ("页岩油", "能源"), ("燃料油", "能源"),
    ("江州玉米", "农产品"), ("江州小麦", "农产品"), ("江州棉花", "农产品"), ("江州白糖", "农产品"),
    ("江州橡胶", "农产品"), ("江州菜粕", "农产品"), ("江州棕榈", "农产品"),
    ("赤铁", "金属"), ("青铝", "金属"), ("银锭", "金属"), ("镍板", "金属"), ("锌锭", "金属"),
]

STATE = 20260105


def rnd(low, high):
    global STATE
    STATE = (STATE * 1103515245 + 12345) & 0x7FFFFFFF
    return low + STATE % (high - low + 1)


def main():
    rows = []
    used = set()
    for item in FIXED:
        rows.append(item)
        used.add(item[1])

    seq = {"dongfang": 1000, "xindalu": 1000, "xiangjiang": 1000}

    def count(exchange, sector):
        return sum(1 for row in rows if row[2] == exchange and row[3] == sector)

    for exchange, sectors in TARGETS:
        for sector in sectors:
            names = [p + s for p in PREFIX[exchange] for s in SUFFIX[sector]]
            for name in names:
                if count(exchange, sector) >= 20:
                    break
                if name in used:
                    continue
                used.add(name)
                seq[exchange] += 1
                prefix = {"dongfang": "DF", "xindalu": "NL", "xiangjiang": "XJ"}[exchange]
                ticker = prefix + str(seq[exchange])
                price = rnd(200, 8000) * 100
                shares = rnd(80, 2000) * 1000
                rows.append((ticker, name, exchange, sector, "main", None, price, shares))

    for index, name in enumerate(COINS, start=3):
        if name in used:
            continue
        rows.append(("CC%03d" % index, name, "crypto", "币", "coin", None, rnd(20, 9000) * 100, rnd(500, 8000) * 1000))
    for index, (name, sector) in enumerate(GOODS, start=4):
        rows.append(("CM%03d" % index, name, "dazong", sector, "future", None, rnd(200, 9000) * 100, rnd(40, 400) * 1000))

    payload = []
    for ticker, name, exchange, sector, board, limit_bps, price, shares in rows:
        item = {
            "ticker": ticker,
            "name": name,
            "exchange": exchange,
            "sector": sector,
            "board": board,
            "startPriceUnits": price,
            "floatShares": shares,
        }
        if limit_bps is not None:
            item["limitBps"] = limit_bps
        payload.append(item)

    OUT.write_text(json.dumps(payload, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    summary = {}
    for item in payload:
        key = item["exchange"] + "/" + item["sector"]
        summary[key] = summary.get(key, 0) + 1
    for key in sorted(summary):
        print("%s %d" % (key, summary[key]))
    print("total", len(payload))


if __name__ == "__main__":
    main()
