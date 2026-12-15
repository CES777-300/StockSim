using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace StockSim.Unity
{
    internal static class Desk
    {
        public static readonly Color Ink = new Color32(241, 245, 249, 255);
        public static readonly Color Muted = new Color32(148, 163, 184, 255);
        public static readonly Color Accent = new Color32(56, 189, 248, 255);
        public static readonly Color Amber = new Color32(251, 191, 36, 255);
        public static readonly Color Violet = new Color32(167, 139, 250, 255);
        public static readonly Color Background = new Color32(11, 15, 23, 255);

        public static VisualElement Box(string css)
        {
            var box = new VisualElement();
            box.AddToClassList(css);
            return box;
        }

        public static Label Text(string text, string css = "copy")
        {
            var label = new Label(text);
            label.AddToClassList(css);
            return label;
        }

        public static Button Action(string text, Action action, string css = "chip")
        {
            var button = new Button(action) { text = text };
            button.AddToClassList(css);
            return button;
        }

        public static void Center(ScrollView scroll, int width = 1100)
        {
            scroll.style.minHeight = 0;
            scroll.style.flexGrow = 1;
            var content = scroll.contentContainer;
            content.style.alignSelf = Align.Center;
            content.style.width = Length.Percent(96);
            content.style.maxWidth = width;
            content.style.paddingTop = 16;
            content.style.paddingBottom = 30;
        }

        public static void Modal(VisualElement origin, Func<Action, VisualElement> build)
        {
            VisualElement screen = origin;
            while (screen.parent != null && !screen.ClassListContains("screen")) screen = screen.parent;
            var layer = Box("overlay");
            layer.name = "desk-modal";
            layer.Add(build(() => layer.RemoveFromHierarchy()));
            screen.Add(layer);
        }

        public static VisualElement Guide(Action close)
        {
            var panel = Box("dialog");
            panel.style.width = 850;
            panel.Add(Text("新手入门    /    第一天", "eyebrow"));
            panel.Add(Text("第一次看盘，从这里开始", "headline"));
            string[] lines = {
                "一股代表公司的一小份所有权。游戏里的公司、资金和价格都是虚构的。",
                "从「市场」挑一个行业板块，再点公司名。搜索框也能按名字或代码查找。",
                "现价是最近一次成交的价格。涨跌幅比较现价和上个交易日的收盘价。",
                "分时线记录今天每一分钟的价格。下方柱子越高，这一分钟成交的数量越多。",
                "每根日 K 代表一天。收盘高于开盘为涨，低于开盘为跌。默认红涨绿跌，灰色表示平盘。",
                "上下细线标出最高价和最低价。成交量柱与对应的 K 线同色。在「设置」中可以互换红绿。",
                "新闻会改变公司的经营预期。点开报道查看消息来源和当分钟反应，价格也会受其他因素影响。",
                "点击分时或分钟 K 切换周期，滚轮缩放。MA 展示最近 5 个、20 个周期的平均收盘价。",
                "盘口按委托数量显示成交价。新开局的深度随流通盘、成交量、波动和买卖压力变化。点击档位可填入限价。",
                "委托是提交给市场的请求。市价单按当时可成交的价格撮合，限价单可能一直等不到成交。",
                "持仓是已买入的数量，可卖是今天允许卖出的数量。东方市场默认要到下一交易日才能卖出。",
                "现金、持仓市值和负债各有变化。收盘后可以在复盘里检查成交、费用和盈亏。",
                "随时用底栏暂停。去「存档」保留进度，或在「帮助」里查术语、重看这份说明。"
            };
            var scroll = new ScrollView();
            scroll.style.maxHeight = 490;
            for (int i = 0; i < lines.Length; i++)
            {
                var row = Box("guide-line");
                row.Add(Text((i + 1).ToString("00"), "index"));
                row.Add(Text(lines[i]));
                scroll.Add(row);
            }
            panel.Add(scroll);
            panel.Add(Action("知道了", close, "primary"));
            return panel;
        }
    }
}
