using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace StockSim.Unity
{
    internal static class Desk
    {
        // [任务 01] 文字、交互和画布色与 Market.uss 同步
        public static readonly Color Ink = new Color32(218, 228, 239, 255);
        public static readonly Color Muted = new Color32(159, 177, 198, 255);
        public static readonly Color Accent = new Color32(128, 200, 237, 255);
        public static readonly Color Amber = new Color32(245, 158, 11, 255);
        public static readonly Color Violet = new Color32(129, 140, 248, 255);
        public static readonly Color Background = new Color32(13, 19, 28, 255);

        // [任务 01] 静态区域在 UI Builder 中编排。动态列表和回调仍由页面实例管理。
        public static VisualElement Template(string name)
        {
            var frame = new VisualElement();
            Resources.Load<VisualTreeAsset>(name).CloneTree(frame);
            var view = frame[0];
            view.RemoveFromHierarchy();
            return view;
        }

        // [任务 10/12] 同一幅图集分成六个场景，内收三个像素，避免双线性采样串色。
        public static Image Scene(string id)
        {
            int cell = id == "1929" ? 0 : id == "2009" ? 1 : id == "2017" ? 2 :
                       id == "2000" ? 3 : id == "2100" ? 4 : 5;
            var atlas = Resources.Load<Texture2D>("Stories");
            float x = 3f / atlas.width, y = 3f / atlas.height;
            var image = new Image {
                image = atlas, pickingMode = PickingMode.Ignore, scaleMode = ScaleMode.ScaleAndCrop,
                uv = new Rect(cell % 2 * .5f + x, (2 - cell / 2) / 3f + y, .5f - 2*x, 1f/3f - 2*y)
            };
            image.AddToClassList("story-art");
            return image;
        }

        // [任务 14] 只在页面真正切换时启动，行情刷新不重放。交互区域始终保持可点击。
        public static void Reveal(VisualElement view)
        {
            view.AddToClassList("reveal");
            view.AddToClassList("arriving");
            view.schedule.Execute(() => view.RemoveFromClassList("arriving")).StartingIn(16);
        }

        // [任务 01] 在弹窗背后铺两层偏移的透明色阶，独立于内容和鼠标命中。
        public static void Elevate(VisualElement panel)
        {
            // [任务 01/09c] 独立执勤窗口也可能在主题加载前创建。投影始终脱离布局流，
            // 避免定位回调改变父节点高度，反过来再次移动弹窗。
            var shade = Box("shade");
            shade.style.position = Position.Absolute;
            shade.pickingMode = PickingMode.Ignore;
            var core = Box("shade-core");
            core.style.position = Position.Absolute;
            core.pickingMode = PickingMode.Ignore;
            shade.Add(core);
            panel.parent.Insert(0, shade);
            panel.RegisterCallback<GeometryChangedEvent>(e =>
            {
                Rect box = e.newRect;
                shade.style.left = box.x - 10;
                shade.style.top = box.y + 1;
                shade.style.width = box.width + 20;
                shade.style.height = box.height + 18;
            });
        }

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
            // [任务 01/09c] 单独启动岗位与通过交易页打开时使用同一个基础样式。
            var theme = Resources.Load<StyleSheet>("Market");
            if (!screen.styleSheets.Contains(theme)) screen.styleSheets.Add(theme);
            var layer = Box("overlay");
            layer.name = "desk-modal";
            var close = new Action(() => layer.RemoveFromHierarchy());
            // [任务 01/14] 浮层有轻微投影和短入场，不修改窗口子项的索引。
            var panel = build(close);
            layer.Add(panel);
            Elevate(panel);
            Reveal(panel);
            // 弹窗自己吃下 Esc：不再需要找角落里的小按钮，也不会穿透到底层的行情快捷键。
            layer.focusable = true;
            layer.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Escape) return;
                e.StopPropagation();
                close();
            });
            screen.Add(layer);
            layer.Focus();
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
            // [任务 09c] 弹窗底部按钮紧凑右对齐
            var footer = Box("dialog-actions");
            footer.Add(Action("知道了", close, "primary"));
            panel.Add(footer);
            return panel;
        }
    }
}
