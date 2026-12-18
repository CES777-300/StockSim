using System;
using System.Collections.Generic;
using StockSim.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace StockSim.Unity
{
    public sealed partial class MarketView
    {
        public int Interval { get; private set; }
        public event Action<int> CancelRequested;
        public event Action ChartChanged;
        public int Zoom { get; private set; }
        public bool MaxChart { get; private set; }
        readonly Dictionary<int, Button> _intervals = new Dictionary<int, Button>();
        readonly ScrollView _symbols = new ScrollView(ScrollViewMode.Vertical) { name = "symbols" };
        readonly List<SymbolRow> _symbolsPool = new List<SymbolRow>();
        readonly List<Book> _shownBooks = new List<Book>();
        readonly List<Button> _filters = new List<Button>();
        readonly List<Button> _ledgerTabs = new List<Button>();
        readonly List<VisualElement> _ledgerPages = new List<VisualElement>();
        readonly List<DepthRow> _depth = new List<DepthRow>();
        readonly List<VisualElement> _minuteRows = new List<VisualElement>();
        readonly Label _mid = new Label();
        readonly Label _midChange = new Label();
        readonly Label _spread = new Label();
        readonly Label _tapeEmpty = new Label("等待首分钟收盘");
        readonly Label _noSymbols = new Label();
        readonly Label _volume = new Label();
        readonly Label _open = new Label();
        readonly Label _changeSort = new Label("涨跌幅");
        readonly Label _priceSort = new Label("最新");
        readonly Label _maReadout = new Label();
        readonly Button _ma = Btn("MA");
        readonly Button _boll = Btn("BOLL");
        readonly Button _expand = Btn("放大");
        readonly VisualElement _ledger = Desk.Box("ledger");
        readonly ScrollView _positionsTable = new ScrollView();
        readonly ScrollView _ordersTable = new ScrollView();
        readonly ScrollView _fillsTable = new ScrollView();
        GameSimulation _current;
        int _filter, _sort;
        string _symbolKey;
        int _placed = -1, _executed = -1, _dayId = -1, _newestOrderId = -1;
        string _selected;
        int _held = -1;
        VisualElement _leftPane, _depthPane, _ticketPane;
        VisualElement _advancedBar;
        Button _depthToggle, _ledgerToggle;
        // [任务 04/06c] 盘口和底部抽屉独立展开。保留各自的标签和滚动位置。
        bool _depthOpen, _ledgerOpen, _ledgerCollapsed;
        readonly Button _collapse = Btn("收起明细", "ledger-collapse");
        int _ledgerIndex;
        readonly Label _spreadInfo = Desk.Text("", "spread-info");
        readonly Button _layoutToggle = Btn("简洁");

        void SelectInterval(int value)
        {
            Interval = value;
            Zoom = 0;
            Chart.ResetPan();
            if (value < 0) DailyClicked?.Invoke();
            else MinuteClicked?.Invoke();
        }

        void ScaleChart(int direction)
        {
            Zoom = Mathf.Clamp(Zoom + direction, -2, 4);
            ChartChanged?.Invoke();
        }

        public void RestoreChart() { if (MaxChart) ExpandChart(); }

        void ExpandChart()
        {
            MaxChart = !MaxChart;
            _expand.text = MaxChart ? "还原" : "放大";
            Show(_ticketPane, !MaxChart);
            ApplyLayout();
        }

        /// <summary>简洁布局（Polymarket 式聚焦）：默认只留价格、图表、下单卡片；盘口与持仓收进折叠条，专业模式完整呈现。</summary>
        public void ApplyLayout()
        {
            bool simple = _prefs != null && _prefs.SimpleLayout;
            _root.EnableInClassList("simple", simple);
            Show(_leftPane, !simple && !MaxChart);
            Show(_depthPane, !MaxChart && (!simple || _depthOpen));
            Show(_ledger, !MaxChart && (!simple || _ledgerOpen));
            Show(_newsStrip, !MaxChart);
            Show(_advancedBar, simple && !MaxChart);
            if (_depthToggle != null)
                _depthToggle.text = _depthOpen ? "收起盘口" : "盘口";
            if (_ledgerToggle != null)
                _ledgerToggle.text = _ledgerOpen ? "收起记录" : "交易记录";
            _layoutToggle.text = simple ? "专业" : "简洁";
            _layoutToggle.tooltip = simple ? "切换到专业布局：盘口、持仓与全部数据同屏" : "切换到简洁布局：聚焦价格、图表与下单";
            On(_depthToggle, _depthOpen);
            On(_ledgerToggle, _ledgerOpen);
            UpdateLedgerSize();
            ApplyTicketLayout(simple);
        }

        static VisualElement Columns(string css, params string[] titles)
        {
            var row = Row(css);
            for (int i = 0; i < titles.Length; i++)
            {
                var label = new Label(titles[i]) { pickingMode = PickingMode.Ignore };
                label.AddToClassList(i == 0 ? "cell-first" : "cell");
                row.Add(label);
            }
            return row;
        }

        static string Signed(int bps) => (bps > 0 ? "+" : "") + (bps / 100m).ToString("0.00") + "%";
        static string MinuteAt(int t) => (t/60).ToString("00") + ":" + (t%60).ToString("00");
        static string SizeText(long value) => value >= 100000000 ? (value / 100000000m).ToString("0.00") + "亿" :
            value >= 10000 ? (value / 10000m).ToString("0.00") + "万" : value.ToString();

        sealed class SymbolRow
        {
            public readonly Button Root;
            readonly Label _symbol = new Label(), _code = new Label(), _price = new Label(), _pct = new Label();
            string _ticker;
            public SymbolRow(Action<string> select)
            {
                Root = new Button(() => select(_ticker));
                Root.AddToClassList("symbol-line");
                var name = Col("symbol-title");
                // [任务 03] 证券代码和价格使用定宽字形。
                _code.AddToClassList("mono");
                _code.AddToClassList("subtle");
                name.Add(_symbol);
                name.Add(_code);
                Root.Add(name);
                _price.AddToClassList("symbol-num");
                _price.AddToClassList("num");
                _pct.AddToClassList("symbol-num");
                _pct.AddToClassList("num");
                Root.Add(_price);
                Root.Add(_pct);
            }
            public void Bind(Book b, bool active)
            {
                if (_ticker != b.Ticker)
                {
                    _ticker = b.Ticker;
                    _symbol.text = b.Name;
                    _code.text = b.Ticker;
                    Root.tooltip = b.Name + "    " + b.Sector;
                }
                Root.EnableInClassList("selected", active);
                _price.text = b.Engine.Prices.Last.ToYuanString();
                int change = b.ChangeBps();
                _pct.text = Signed(change);
                _pct.style.color = QuoteColors.ForChange(change);
            }
        }

        void PickStock(string ticker)
        {
            if (_current == null || ticker == _current.ActiveTicker) return;
            StockClicked?.Invoke(ticker);
        }

        public void ConfirmSwitch(GameSimulation sim, string ticker, Action<string> open)
        {
            // 委托现已按品种独立挂单，切换股票不再撤销未成交委托，直接流畅切换。
            if (ticker == sim.ActiveTicker) return;
            open(ticker);
        }

        // [任务 01] 行情和盘口填充 UXML 提供的容器。
        VisualElement BuildSymbols(VisualElement box)
        {
            var bar = Row("panel-tabs");
            foreach (string name in new[] { "行情", "自选", "持仓" })
            {
                int i = _filters.Count;
                var button = Btn(name);
                button.clicked += () => { _filter = i; _symbolKey = null; RefreshSymbols(); };
                _filters.Add(button);
                bar.Add(button);
            }
            box.Add(bar);
            var head = Row("symbol-head");
            var names = new Label("品种 / 代码");
            names.AddToClassList("symbol-title");
            names.RegisterCallback<ClickEvent>(_ => SortBy(0));
            head.Add(names);
            _priceSort.AddToClassList("symbol-num");
            _changeSort.AddToClassList("symbol-num");
            _priceSort.RegisterCallback<ClickEvent>(_ => SortBy(1));
            _changeSort.RegisterCallback<ClickEvent>(_ => SortBy(2));
            head.Add(_priceSort);
            head.Add(_changeSort);
            box.Add(head);
            _noSymbols.AddToClassList("table-empty");
            _symbols.Add(_noSymbols);
            box.Add(_symbols);
            return box;
        }

        void SortBy(int mode)
        {
            _sort = _sort == mode ? -mode : mode;
            _symbolKey = null;
            RefreshSymbols();
        }

        void RefreshSymbols()
        {
            if (_current == null) return;
            var active = _current.FindBook(_current.ActiveTicker);
            string key = active.Rules.Id + "/" + _filter + "/" + _sort + "/" + _prefs.WatchGroup + "/" + _prefs.Watch;
            if (key != _symbolKey || _filter == 2 || _sort != 0)
            {
                for (int i = 0; i < _filters.Count; i++) On(_filters[i], i == _filter);
                _priceSort.text = "最新" + (Math.Abs(_sort) == 1 ? _sort < 0 ? " ↑" : " ↓" : "");
                _changeSort.text = "涨跌幅" + (Math.Abs(_sort) == 2 ? _sort < 0 ? " ↑" : " ↓" : "");
                var watch = new HashSet<string>(_prefs.TickersIn(_prefs.WatchGroup).Split(','));
                _shownBooks.Clear();
                foreach (var b in _current.Books)
                    if (_filter == 0 ? b.Rules.Id == active.Rules.Id : _filter == 1 ? watch.Contains(b.Ticker) : _current.HasPosition(b.Ticker))
                        _shownBooks.Add(b);
                if (_sort != 0)
                    _shownBooks.Sort((a,b) =>
                    {
                        int n = Math.Abs(_sort) == 1 ? a.Engine.Prices.Last.Units.CompareTo(b.Engine.Prices.Last.Units) :
                            a.ChangeBps().CompareTo(b.ChangeBps());
                        return n == 0 ? string.CompareOrdinal(a.Ticker, b.Ticker) : _sort < 0 ? n : -n;
                    });
                if (_symbolKey != key)
                {
                    _symbols.scrollOffset = Vector2.zero;
                    _symbolKey = key;
                }
                _noSymbols.text = _filter == 1 ? "当前组还没有自选品种" : "当前没有持仓";
                Show(_noSymbols, _shownBooks.Count == 0);
                while (_symbolsPool.Count < _shownBooks.Count)
                {
                    var item = new SymbolRow(PickStock);
                    _symbols.Add(item.Root);
                    _symbolsPool.Add(item);
                }
                for (int i = 0; i < _symbolsPool.Count; i++) Show(_symbolsPool[i].Root, i < _shownBooks.Count);
            }
            for (int i = 0; i < _shownBooks.Count; i++)
            {
                var b = _shownBooks[i];
                bool selected = b == active;
                _symbolsPool[i].Bind(b, selected);
                if (selected && _selected != active.Ticker && _sort == 0)
                {
                    var row = _symbolsPool[i].Root;
                    _symbols.schedule.Execute(() => { if (row.panel != null && row.visible) _symbols.ScrollTo(row); });
                }
            }
        }

        sealed class DepthRow
        {
            public readonly Button Root;
            readonly VisualElement _bar = Desk.Box("depth-bar");
            readonly Label _price = new Label(), _size = new Label();
            readonly Side _side;
            readonly bool _ask;
            readonly int _level;
            string _value;
            // [任务 14] 每个档位仅在实际价格变化时点亮，复用定时器。
            long _prior;
            IVisualElementScheduledItem _fade;

            public DepthRow(int level, bool ask, Action<string> setLimit)
            {
                _level = level;
                _ask = ask;
                _side = ask ? Side.Buy : Side.Sell;
                Root = new Button(() => { if (_value != null) setLimit(_value); }) { name = (ask ? "ask-" : "bid-") + level };
                Root.AddToClassList("depth-line");
                Root.Add(_bar);
                Root.Add(Desk.Text((ask ? "卖 " : "买 ") + level, "level"));
                _price.AddToClassList("cell");
                _price.AddToClassList("num");
                _size.AddToClassList("cell");
                _size.AddToClassList("num");
                Root.Add(_price);
                Root.Add(_size);
                foreach (var child in Root.Children()) child.pickingMode = PickingMode.Ignore;
            }

            public int Shares { get; private set; }

            public void Scale(int maximum)
            {
                _bar.style.width = Length.Percent(96f * Shares / Math.Max(1, maximum));
            }

            public void Bind(GameSimulation sim)
            {
                OrderBook live = sim.EnsureLiveOrderBook();
                var levels = _ask ? live.Asks : live.Bids;
                int idx = _level - 1;
                bool has = idx < levels.Count;
                int qty = has ? levels[idx].Quantity : 0;
                Money px = has ? levels[idx].Price : Money.Zero;
                int mine = has ? sim.PlayerRestingShares(_ask ? Side.Sell : Side.Buy, px) : 0;
                Shares = qty;
                _value = has ? px.ToYuanString() : null;
                _price.text = _value ?? "—";
                Color tone = _ask ? QuoteColors.Down : QuoteColors.Up;
                // [任务 14] 深度底条继续表达量，短暂底色标示跳价方向。
                if (_prior > 0 && has && _prior != px.Units)
                {
                    Color flash = QuoteColors.ForChange(px.Units - _prior);
                    Root.style.backgroundColor = new Color(flash.r, flash.g, flash.b, 0.22f);
                    if (_fade == null)
                        _fade = Root.schedule.Execute(() => Root.style.backgroundColor = StyleKeyword.Null);
                    _fade.ExecuteLater(180);
                }
                _prior = px.Units;
                _price.style.color = has ? tone : Desk.Muted;
                _bar.style.backgroundColor = new Color(tone.r, tone.g, tone.b, mine > 0 ? 0.30f : 0.15f);
                _size.text = !has ? "—" : qty.ToString("N0") + (mine > 0 ? " *" : "");
                _bar.visible = has;
                Root.SetEnabled(has);
                Root.tooltip = !has
                    ? (_ask ? "涨停或卖盘枯竭，该档暂无卖单" : "跌停或买盘枯竭，该档暂无买单")
                    : "实时撮合盘口 · 点击填入限价 " + _value + (mine > 0 ? "（含你挂单 " + mine + " 股）" : "");
            }
        }

        // [任务 03/04] 价差与最新价分行，长数字不会挤掉中间价。
        VisualElement BuildDepth(VisualElement box)
        {
            var cap = Desk.Text("实时五档     /    撮合", "strip-title");
            cap.tooltip = "由持久化十档撮合引擎实时维护：成交真实消耗深度，涨跌停显示封单墙，玩家限价单以 * 标注。点击价位填入限价。";
            box.Add(cap);
            box.Add(Columns("table-head", "档位", "价格", "挂单量"));
            for (int i = 5; i >= -5; i--)
            {
                if (i == 0)
                {
                    var mid = Row("mid-line");
                    _mid.AddToClassList("num");
                    _midChange.AddToClassList("num");
                    _spread.AddToClassList("spread-label");
                    mid.Add(_mid); mid.Add(_midChange); mid.Add(_spread);
                    box.Add(mid);
                    box.Add(_spreadInfo);
                    continue;
                }
                var band = new DepthRow(Math.Abs(i), i > 0, value =>
                {
                    SetMarketMode(false);
                    LimitText = value;
                    LimitClicked?.Invoke();
                });
                box.Add(band.Root);
                _depth.Add(band);
            }
            box.Add(Desk.Text("分时成交", "strip-title"));
            box.Add(Columns("table-head", "时间", "成交价", "分钟量"));
            var tape = Col("time-sales");
            tape.Add(_tapeEmpty);
            _tapeEmpty.AddToClassList("table-empty");
            for (int i = 0; i < 14; i++)
            {
                var line = Columns("tape-line", "", "", "");
                // [任务 03] 右列含万、亿，保持单位的中文字形。
                line[0].AddToClassList("mono");
                line[1].AddToClassList("num");
                _minuteRows.Add(line);
                tape.Add(line);
            }
            box.Add(tape);
            return box;
        }

        void RefreshDepth()
        {
            int maximum = 1;
            foreach (var row in _depth)
            {
                row.Bind(_current);
                maximum = Math.Max(maximum, row.Shares);
            }
            foreach (var row in _depth) row.Scale(maximum);
            _mid.text = _current.Market.Prices.Last.ToYuanString();
            int change = _current.FindBook(_current.ActiveTicker).ChangeBps();
            _midChange.text = Signed(change);
            _midChange.style.color = QuoteColors.ForChange(change);
            // Polymarket 式中间价/价差：一眼看出挂单厚薄和滑点成本。
            OrderBook liveTop = _current.EnsureLiveOrderBook();
            if (liveTop.Bids.Count > 0 && liveTop.Asks.Count > 0)
            {
                long bid = liveTop.Bids[0].Price.Units, ask = liveTop.Asks[0].Price.Units;
                long midUnits = (bid + ask) / 2;
                long gap = ask - bid;
                _spread.text = "价差 " + Money.FromUnits(gap).ToYuanString();
                _spreadInfo.text = "中间价  " + Money.FromUnits(midUnits).ToYuanString() +
                    "    差幅  " + (midUnits > 0 ? gap * 10000m / midUnits / 100m : 0m).ToString("0.00") + "%";
            }
            else { _spread.text = "价差 —"; _spreadInfo.text = "等待双向报价"; }
            var bars = _current.TodayMinutes;
            Show(_tapeEmpty, bars.Count == 0);
            long total = 0;
            foreach (var candle in bars) total += candle.Volume;
            _volume.text = SizeText(total);
            _open.text = bars.Count == 0 ? "—" : bars[0].Open.ToYuanString();
            for (int i = 0; i < _minuteRows.Count; i++)
            {
                var line = _minuteRows[i];
                Show(line, i < bars.Count);
                if (i >= bars.Count) continue;
                var bar = bars[bars.Count-i-1];
                ((Label)line[0]).text = MinuteAt(bar.MinuteOfDay);
                ((Label)line[1]).text = bar.Close.ToYuanString();
                ((Label)line[2]).text = SizeText(bar.Volume);
                line[1].style.color = QuoteColors.ForChange(bar.Close.Units - bar.Open.Units);
            }
        }

        VisualElement BuildWorkspace()
        {
            // [任务 01/04] 静态布局由 TerminalDesk.uxml 负责，保留原始交互实例。
            var row = Desk.Template("TerminalDesk");
            _leftPane = BuildSymbols(row.Q("desk-symbols"));
            var plot = row.Q("desk-chart");
            var toolbar = row.Q("desk-tools");
            toolbar.Add(_minute);
            foreach (int step in new [] { 1, 5, 15, 30 })
            {
                var button = Btn(step + "分");
                button.name = "interval-" + step;
                button.clicked += () => SelectInterval(step);
                _intervals.Add(step, button);
                toolbar.Add(button);
            }
            toolbar.Add(_daily);
            toolbar.Add(_ma);
            _ma.tooltip = "MA5(黄) / MA20(青) / MA60(紫) 均线与 RSI(14)";
            _ma.clicked += () =>
            {
                SoundDesk.PlayClick();
                Chart.MovingAverages = !Chart.MovingAverages;
                On(_ma, Chart.MovingAverages);
                ChartChanged?.Invoke();
            };
            toolbar.Add(_boll);
            _boll.tooltip = "20 期布林带通道（±2σ）";
            _boll.clicked += () =>
            {
                SoundDesk.PlayClick();
                Chart.BollingerBands = !Chart.BollingerBands;
                On(_boll, Chart.BollingerBands);
                ChartChanged?.Invoke();
            };
            var space = new VisualElement();
            space.style.flexGrow = 1;
            toolbar.Add(space);
            var smaller = Btn("−");
            var larger = Btn("+");
            smaller.clicked += () => ScaleChart(-1);
            larger.clicked += () => ScaleChart(1);
            Chart.RegisterCallback<WheelEvent>(evt =>
            {
                ScaleChart(evt.delta.y > 0 ? -1 : 1);
                evt.StopPropagation();
            });
            toolbar.Add(smaller);
            toolbar.Add(larger);
            // [任务 04] 将简洁布局的两项抽屉控制放进图表工具栏。
            _advancedBar = Row("advanced-bar");
            _depthToggle = Btn("盘口");
            _depthToggle.name = "toggle-depth";
            _depthToggle.clicked += () => { SoundDesk.PlayClick(); _depthOpen = !_depthOpen; ApplyLayout(); };
            _ledgerToggle = Btn("交易记录");
            _ledgerToggle.name = "toggle-ledger";
            _ledgerToggle.clicked += () => { SoundDesk.PlayClick(); _ledgerOpen = !_ledgerOpen; ApplyLayout(); };
            _advancedBar.Add(_depthToggle);
            _advancedBar.Add(_ledgerToggle);
            toolbar.Add(_advancedBar);
            toolbar.Add(_expand);
            _expand.name = "chart-focus";
            _expand.clicked += ExpandChart;
            _layoutToggle.name = "layout-toggle";
            _layoutToggle.clicked += () =>
            {
                SoundDesk.PlayClick();
                _prefs.SimpleLayout = !_prefs.SimpleLayout;
                PrefsChanged?.Invoke();
            };
            toolbar.Add(_layoutToggle);
            var indicators = row.Q("desk-indicators");
            _hover.AddToClassList("plot-hover");
            _maReadout.AddToClassList("plot-ma");
            indicators.Add(_hover);
            indicators.Add(_maReadout);
            Chart.AddToClassList("chart");
            plot.Add(Chart);
            _newsStrip.Add(_reaction);
            _newsStrip.Add(_story);
            _newsStrip.RegisterCallback<ClickEvent>(_ => NavNewsClicked?.Invoke());
            plot.Add(_newsStrip);
            _depthPane = BuildDepth(row.Q("desk-depth"));
            _attentionRow.AddToClassList("attention");
            _attentionTrack.AddToClassList("attention-track");
            _attentionFill.AddToClassList("attention-fill");
            _attentionTrack.Add(_attentionFill);
            Style(_attentionLabel, "attention-label");
            _attentionRow.Add(_attentionTrack);
            _attentionRow.Add(_attentionLabel);
            _ticketPane = row.Q<ScrollView>("desk-ticket");
            _ticketPane.Add(BuildTicket());
            return row;
        }

        // [任务 06c] 每次展示一张表。空表只占一行，有数据时容纳至多四行再滚动。
        void UpdateLedgerSize()
        {
            int count = _ledgerIndex == 0 ? _held : _ledgerIndex == 2 ? _placed : _executed;
            // [任务 04/06d] 专业模式保留持仓和成交计数，允许只收起明细。
            int height = _ledgerCollapsed ? 36 : _ledgerIndex == 1 ? 202 : count <= 0 ? 84 : 80 + 32 * Mathf.Min(4, count);
            if (_ledger.style.height.value.value != height) _ledger.style.height = height;
        }

        void ShowLedger(int index)
        {
            _ledgerIndex = index;
            _ledgerCollapsed = false;
            _collapse.text = "收起明细";
            for (int i = 0; i < _ledgerTabs.Count; i++)
            {
                On(_ledgerTabs[i], index == i);
                Show(_ledgerPages[i], i == index);
            }
            UpdateLedgerSize();
        }

        static VisualElement Table(string id, ScrollView contents, params string[] names)
        {
            var block = Col("ledger-block");
            block.AddToClassList("records");
            block.AddToClassList(id);
            // [任务 06d] 操作列和实际按钮保持相同宽度。
            var head = Columns("table-head", names);
            if (id != "fills-log") head[head.childCount - 1].AddToClassList("action-heading");
            block.Add(head);
            block.Add(contents);
            return block;
        }

        VisualElement BuildLedger()
        {
            var bar = Row("panel-tabs");
            _ledger.Add(bar);
            var totals = Row("account-strip");
            totals.Add(Desk.Text("总资产", "subtle"));
            _equity.AddToClassList("num");
            totals.Add(_equity);
            totals.Add(Desk.Text("账户现金", "subtle"));
            _cash.AddToClassList("num");
            totals.Add(_cash);
            void Tab(string title, VisualElement page)
            {
                int i = _ledgerPages.Count;
                var btn = Btn(title);
                btn.name = "ledger-tab-" + i;
                _ledgerTabs.Add(btn);
                btn.clicked += () => ShowLedger(i);
                bar.Add(btn);
                _ledgerPages.Add(page);
                _ledger.Add(page);
            }
            // [任务 06c] 分表页签同时展示数量。公司与财报保留原来的 1 号页。
            Tab("持仓", Table("holdings", _positionsTable, "品种", "数量", "成本", "现价", "浮动盈亏", "操作"));
            var detail = Row("ledger-page");
            foreach (var item in new [] { _company, _report, _career }) item.style.whiteSpace = WhiteSpace.Normal;
            foreach (var info in new [] { Card("公司与调研", _company, _research), Card("财报", _report, "orders"), Card("职业", _career, "orders") })
            {
                var scroll = new ScrollView();
                scroll.AddToClassList("ledger-block");
                scroll.Add(info);
                detail.Add(scroll);
            }
            Tab("公司与财报", detail);
            Tab("委托", Table("orders-log", _ordersTable, "时间", "代码", "类型", "数量", "价格", "操作"));
            Tab("成交", Table("fills-log", _fillsTable, "时间", "代码", "方向", "数量", "成交价", "费用"));
            var journal = Btn("交易手记  ↗");
            journal.clicked += () => JournalClicked?.Invoke();
            bar.Add(journal);
            bar.Add(totals);
            // [任务 04/06d] 重新点击任一标签可还原表格，保留滚动位置和委托草稿。
            _collapse.name = "ledger-collapse";
            _collapse.clicked += () =>
            {
                if (_ledgerCollapsed) { ShowLedger(_ledgerIndex); return; }
                _ledgerCollapsed = true;
                _collapse.text = "展开明细";
                Show(_ledgerPages[_ledgerIndex], false);
                UpdateLedgerSize();
            };
            bar.Add(_collapse);
            ShowLedger(0);
            return _ledger;
        }

        public void RefreshTerminal(GameSimulation sim)
        {
            _current = sim;
            bool changed = _selected != sim.ActiveTicker || _dayId != sim.Clock.TradingDayIndex;
            if (changed) { _symbolKey = null; Chart.ResetPan(); }
            if (!Input.GetMouseButton(0) || changed) RefreshSymbols();
            RefreshDepth();
            int orders = sim.OpenOrders.Count;
            int fills = sim.TodayFills.Count;
            int newestOrder = orders == 0 ? -1 : sim.OpenOrders[orders - 1].Id;
            if (changed || orders != _placed || fills != _executed || newestOrder != _newestOrderId)
            {
                _newestOrderId = newestOrder;
                _ordersTable.Clear();
                _fillsTable.Clear();
                if (orders == 0) _ordersTable.Add(Desk.Text("暂无挂单", "table-empty"));
                if (fills == 0) _fillsTable.Add(Desk.Text("今天尚无成交", "table-empty"));
                for (int i = orders - 1; i >= 0; i--)
                {
                    var o = sim.OpenOrders[i];
                    string kind = o.Type == OrderType.StopLoss ? "止损"
                        : o.Type == OrderType.TakeProfit ? "止盈"
                        : o.Side == Side.Buy ? "限买" : "限卖";
                    string code = string.IsNullOrEmpty(o.Ticker) ? sim.ActiveTicker : o.Ticker;
                    var row = Columns("ledger-line", MinuteAt(o.MinuteOfDay), code, kind,
                        o.Quantity.ToString(), o.LimitPrice.ToYuanString());
                    // [任务 03] 委托与成交的时间、代码字段同样等宽。
                    row[0].AddToClassList("mono");
                    row[1].AddToClassList("mono");
                    row[3].AddToClassList("num");
                    row[4].AddToClassList("num");
                    var cancel = Desk.Action("撤单", () => { SoundDesk.PlayClick(); CancelRequested?.Invoke(o.Id); }, "cancel-line");
                    cancel.name = "cancel-" + o.Id;
                    row.Add(cancel);
                    _ordersTable.Add(row);
                }
                for (int i = fills - 1; i >= 0; i--)
                {
                    var f = sim.TodayFills[i];
                    var fillRow = Columns("ledger-line", MinuteAt(f.MinuteOfDay), f.Ticker, f.Side == Side.Buy ? "买入" : "卖出",
                        f.Quantity.ToString(), f.Price.ToYuanString(), f.Fee.ToYuanString());
                    fillRow[0].AddToClassList("mono");
                    fillRow[1].AddToClassList("mono");
                    fillRow[3].AddToClassList("num");
                    fillRow[4].AddToClassList("num");
                    fillRow[5].AddToClassList("num");
                    _fillsTable.Add(fillRow);
                }
            }
            int held = 0;
            foreach (var b in sim.Books) if (sim.HasPosition(b.Ticker)) held++;
            if (changed || _held != held || _executed != fills || _placed != orders)
            {
                _positionsTable.Clear();
                foreach (var b in sim.Books)
                {
                    if (!sim.HasPosition(b.Ticker)) continue;
                    var holding = Columns("ledger-line", b.Name, "", "", "", "");
                    for (int col = 1; col <= 4; col++) holding[col].AddToClassList("num");
                    holding.userData = b;
                    holding.tooltip = "查看 " + b.Ticker;
                    holding.AddToClassList("holding");
                    holding.RegisterCallback<ClickEvent>(_ => PickStock(b.Ticker));
                    var sell = Desk.Action("卖出", () => { SoundDesk.PlayClick(); QuickSellClicked?.Invoke(b.Ticker); }, "cancel-line");
                    sell.name = "sell-" + b.Ticker;
                    sell.tooltip = "切到 " + b.Ticker + "，以市价卖出全部可卖数量（下单前有确认）";
                    sell.RegisterCallback<ClickEvent>(evt => evt.StopPropagation());
                    holding.Add(sell);
                    _positionsTable.Add(holding);
                }
                if (_positionsTable.childCount == 0) _positionsTable.Add(Desk.Text("暂无持仓", "table-empty"));
            }
            foreach (var row in _positionsTable.Children())
            {
                if (!(row.userData is Book b)) continue;
                var pos = sim.PositionSnapshot(b.Ticker);
                var last = b.Engine.Prices.Last;
                var pnl = pos.UnrealizedPnl(last);
                ((Label)row[1]).text = pos.Quantity.ToString();
                ((Label)row[2]).text = pos.AverageCost.ToYuanString();
                ((Label)row[3]).text = last.ToYuanString();
                long costBasis = pos.AverageCost.Units * (long)Math.Abs(pos.Quantity);
                decimal pnlPct = costBasis > 0 ? pnl.Units * 100m / costBasis : 0m;
                ((Label)row[4]).text = pnl.ToSignedYuanString() + " (" + pnlPct.ToString("+0.00;-0.00;0.00") + "%)";
                row[4].style.color = QuoteColors.ForChange(pnl.Units);
            }
            // [任务 06c/14] 数量改变时同步抽屉、列头与成交反馈。
            if (_held != held || _placed != orders || _executed != fills)
            {
                _ledgerTabs[0].text = "持仓  " + held;
                _ledgerTabs[2].text = "委托  " + orders;
                _ledgerTabs[3].text = "成交  " + fills;
                _ledgerPages[0].EnableInClassList("empty", held == 0);
                _ledgerPages[2].EnableInClassList("empty", orders == 0);
                _ledgerPages[3].EnableInClassList("empty", fills == 0);
                if (!changed && _executed >= 0 && fills > _executed)
                {
                    Desk.Reveal(_fillsTable[0]);
                    _ledgerTabs[3].AddToClassList("just-filled");
                    _ledgerTabs[3].schedule.Execute(() => _ledgerTabs[3].RemoveFromClassList("just-filled")).StartingIn(420);
                }
            }
            _held = held;
            _placed = orders;
            _executed = fills;
            UpdateLedgerSize();
            _selected = sim.ActiveTicker;
            _dayId = sim.Clock.TradingDayIndex;
            // 在图表上叠加当前持仓成本线与已挂止损/止盈触发线
            Chart.CostBasisUnits = sim.Account.Position.Quantity != 0 ? sim.Account.Position.AverageCost.Units : 0;
            long sl = 0, tp = 0;
            for (int i = 0; i < sim.OpenOrders.Count; i++)
            {
                Order o = sim.OpenOrders[i];
                if (o.Status != OrderStatus.Open) continue;
                string code = string.IsNullOrEmpty(o.Ticker) ? sim.ActiveTicker : o.Ticker;
                if (code != sim.ActiveTicker) continue;
                if (o.Type == OrderType.StopLoss) sl = o.LimitPrice.Units;
                else if (o.Type == OrderType.TakeProfit) tp = o.LimitPrice.Units;
            }
            Chart.StopLossUnits = sl;
            Chart.TakeProfitUnits = tp;
        }

        public void ChartCaption(IReadOnlyList<Candle> bars)
        {
            bool show = Chart.MovingAverages || Chart.BollingerBands;
            Show(_maReadout, show);
            if (!show) return;
            _maReadout.text = "MA5 " + PriceChart.AverageText(bars, 5)
                + "  ·  MA20 " + PriceChart.AverageText(bars, 20)
                + "  ·  MA60 " + PriceChart.AverageText(bars, 60)
                + "  ·  RSI14 " + PriceChart.RsiText(bars, 14);
        }
    }
}
