using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    public sealed class MarketBrowse
    {
        public readonly VisualElement Root;
        readonly ScrollView _main = new ScrollView();
        readonly ScrollView _rail = new ScrollView();
        string _sort = "change";

        public event Action SortChanged;

        // 行情行 / 板块卡 / 标签页全部对象池化：每帧只改文本，不再整棵 DOM 推倒重建。
        // 附带好处：按钮实例不被销毁，16 倍速下点击不再被重建吃掉，MarketSession 的按住冻结 hack 随之删除。
        sealed class QuoteRowView
        {
            public readonly Button Root;
            readonly Label _name = new Label(), _ticker = new Label(), _exchange = new Label(),
                _sector = new Label(), _price = new Label(), _value = new Label();
            string _code;
            Action<string> _open;

            public QuoteRowView()
            {
                Root = new Button(() => _open?.Invoke(_code));
                Root.AddToClassList("quote-row");
                // [任务 03] 名称与交易所保留中文字型，代码和数值使用定宽字型。
                _ticker.AddToClassList("num");
                _price.AddToClassList("num");
                _value.AddToClassList("num");
                _name.AddToClassList("instrument");
                _name.style.flexGrow = 1;
                _name.style.overflow = Overflow.Hidden;
                _name.style.textOverflow = TextOverflow.Ellipsis;
                _name.pickingMode = PickingMode.Ignore;
                Root.Add(_name);
                foreach (Label label in new[] { _ticker, _exchange, _sector, _price, _value })
                {
                    label.AddToClassList("value");
                    label.pickingMode = PickingMode.Ignore;
                    Root.Add(label);
                }
                _price.style.width = 85;
                _value.style.width = 85;
            }

            public void Bind(Book book, Action<string> open, bool detailed, string metric)
            {
                _code = book.Ticker;
                _open = open;
                _name.text = book.Name;
                if (detailed) Root.style.height = 50;
                else Root.style.height = StyleKeyword.Null;
                Show(_ticker, detailed);
                Show(_exchange, detailed);
                Show(_sector, detailed);
                if (detailed)
                {
                    _ticker.text = book.Ticker;
                    _exchange.text = book.Rules.Name;
                    _sector.text = book.Sector;
                }
                Show(_price, metric == "change");
                if (metric == "change")
                {
                    _price.text = book.Engine.Prices.Last.ToYuanString();
                    _price.style.color = Desk.Muted;
                }
                _value.text = metric == "price" ? book.Engine.Prices.Last.ToYuanString()
                    : metric == "volume" ? Volume(book).ToString("N0") : Percent(book.ChangeBps());
                _value.style.color = QuoteColors.ForChange(book.ChangeBps());
            }

            static void Show(VisualElement element, bool on) =>
                element.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        }

        sealed class SectorCardView
        {
            public readonly VisualElement Root;
            readonly Button _head;
            readonly VisualElement _upBar = new VisualElement(), _flatBar = new VisualElement(), _downBar = new VisualElement();
            readonly List<QuoteRowView> _rows = new List<QuoteRowView>();
            string _sector;
            Action<string> _onSector;

            public SectorCardView()
            {
                Root = new VisualElement();
                Root.AddToClassList("market-tile");
                Root.style.marginRight = 8;
                Root.style.marginBottom = 8;
                _head = new Button(() => _onSector?.Invoke(_sector));
                _head.style.unityTextAlign = TextAnchor.MiddleLeft;
                _head.style.backgroundColor = new Color(0f, 0f, 0f, 0f);
                _head.style.borderTopWidth = 0;
                _head.style.borderBottomWidth = 0;
                _head.style.borderLeftWidth = 0;
                _head.style.borderRightWidth = 0;
                _head.style.fontSize = 16;
                _head.style.height = 38;
                Root.Add(_head);
                var bar = new VisualElement();
                bar.style.flexDirection = FlexDirection.Row;
                bar.style.height = 6;
                bar.style.marginBottom = 6;
                _upBar.style.backgroundColor = QuoteColors.Up;
                _downBar.style.backgroundColor = QuoteColors.Down;
                _flatBar.style.backgroundColor = (Color)new Color32(91, 91, 91, 255);
                bar.Add(_upBar);
                bar.Add(_flatBar);
                bar.Add(_downBar);
                Root.Add(bar);
            }

            public void Bind(IReadOnlyList<Book> books, List<int> sorted, string sector, float widthPercent,
                int preview, Action<string> onSector, Action<string> onStock)
            {
                _sector = sector;
                _onSector = onSector;
                Root.style.width = new Length(widthPercent, LengthUnit.Percent);
                int up = 0, down = 0, sum = 0;
                for (int i = 0; i < sorted.Count; i++)
                {
                    int bps = books[sorted[i]].ChangeBps();
                    sum += bps;
                    if (bps > 0) up++;
                    else if (bps < 0) down++;
                }
                int average = sorted.Count == 0 ? 0 : sum / sorted.Count;
                _head.text = sector + "    " + Percent(average) + "    " + up + "涨 " + down + "跌";
                _head.style.color = QuoteColors.ForChange(average);
                _upBar.style.flexGrow = up;
                _downBar.style.flexGrow = down;
                _flatBar.style.flexGrow = sorted.Count - up - down;

                int shown = preview < sorted.Count ? preview : sorted.Count;
                while (_rows.Count < shown)
                {
                    var row = new QuoteRowView();
                    _rows.Add(row);
                    Root.Add(row.Root);
                }
                for (int i = 0; i < _rows.Count; i++)
                {
                    _rows[i].Root.style.display = i < shown ? DisplayStyle.Flex : DisplayStyle.None;
                    if (i < shown)
                        _rows[i].Bind(books[sorted[i]], onStock, false, "change");
                }
            }
        }

        readonly VisualElement _sectorsHost = new VisualElement();
        readonly VisualElement _exchangeRow = new VisualElement();
        readonly VisualElement _grid = new VisualElement();
        readonly VisualElement _namesHost = new VisualElement();
        readonly VisualElement _watchHost = new VisualElement();
        readonly VisualElement _railTabs = new VisualElement();
        readonly List<SectorCardView> _cards = new List<SectorCardView>();
        readonly List<QuoteRowView> _namesRows = new List<QuoteRowView>();
        readonly List<QuoteRowView> _watchRows = new List<QuoteRowView>();
        readonly List<QuoteRowView> _railRows = new List<QuoteRowView>();
        readonly List<Button> _exchangeTabs = new List<Button>();
        readonly List<Button> _groupTabs = new List<Button>();
        readonly List<int> _indexes = new List<int>();
        readonly List<string> _sectors = new List<string>();
        readonly Button _back = new Button { text = "返回市场" };
        readonly Button _addGroup = new Button { text = "新建分组" };
        readonly Label _namesTitle = new Label();
        readonly Label _watchTitle = new Label("自选分组");
        readonly Label _watchEmpty = new Label("这个分组还是空的。个股页里可以加入自选。");
        readonly Button _sortChange, _sortPrice, _sortVolume;
        Action _onBack, _onAddGroup;
        Action<string> _onExchange, _onGroup;

        public MarketBrowse()
        {
            Root = new VisualElement();
            Root.style.flexGrow = 1;
            Root.style.flexDirection = FlexDirection.Row;
            Root.style.minHeight = 0;
            _main.style.flexGrow = 1;
            _main.style.minWidth = 0;
            _rail.style.flexShrink = 0;
            _rail.style.width = 340;
            _rail.style.marginLeft = 10;
            // [任务 01/02] 排行栏与板块复用终端背景。
            _rail.AddToClassList("rail");
            _rail.style.paddingLeft = 8;
            _rail.style.paddingRight = 8;
            _rail.style.paddingTop = 8;

            _sectorsHost.style.flexDirection = FlexDirection.Column;
            _exchangeRow.style.flexDirection = FlexDirection.Row;
            _exchangeRow.style.flexWrap = Wrap.Wrap;
            _exchangeRow.style.marginBottom = 8;
            _grid.style.flexDirection = FlexDirection.Row;
            _grid.style.flexWrap = Wrap.Wrap;
            _sectorsHost.Add(_exchangeRow);
            _sectorsHost.Add(_grid);

            _back.style.height = 38;
            _back.style.marginBottom = 8;
            _back.clicked += () => _onBack?.Invoke();
            _namesTitle.style.fontSize = 22;
            _namesTitle.style.marginBottom = 8;
            _namesHost.Add(_back);
            _namesHost.Add(_namesTitle);

            _watchTitle.style.fontSize = 22;
            _watchTitle.style.marginBottom = 8;
            var tabs = new VisualElement { name = "watch-tabs" };
            tabs.style.flexDirection = FlexDirection.Row;
            tabs.style.flexWrap = Wrap.Wrap;
            tabs.style.marginBottom = 8;
            _addGroup.style.height = 38;
            _addGroup.clicked += () => _onAddGroup?.Invoke();
            _watchHost.Add(_watchTitle);
            _watchHost.Add(tabs);
            _watchHost.Add(_watchEmpty);
            tabs.Add(_addGroup); // 新建分组按钮固定在末尾，分组标签插在它前面

            _railTabs.style.flexDirection = FlexDirection.Row;
            _sortChange = SortTab("涨幅", "change");
            _sortPrice = SortTab("价格", "price");
            _sortVolume = SortTab("分钟量", "volume");
            _railTabs.Add(_sortChange);
            _railTabs.Add(_sortPrice);
            _railTabs.Add(_sortVolume);
            _rail.Add(_railTabs);

            _main.Add(_sectorsHost);
            _main.Add(_namesHost);
            _main.Add(_watchHost);
            Root.Add(_main);
            Root.Add(_rail);
        }

        Button SortTab(string text, string key)
        {
            var button = new Button { text = text };
            button.style.height = 36;
            button.style.marginRight = 4;
            button.style.marginBottom = 6;
            button.clicked += () =>
            {
                _sort = key;
                SortChanged?.Invoke();
            };
            return button;
        }

        void Swap(VisualElement host, bool rail)
        {
            _sectorsHost.style.display = host == _sectorsHost ? DisplayStyle.Flex : DisplayStyle.None;
            _namesHost.style.display = host == _namesHost ? DisplayStyle.Flex : DisplayStyle.None;
            _watchHost.style.display = host == _watchHost ? DisplayStyle.Flex : DisplayStyle.None;
            _rail.style.display = rail ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public void ShowSectors(IReadOnlyList<Book> books, string exchangeId, int columns, int preview, Action<string> onSector, Action<string> onStock, Action<string> onExchange)
        {
            Swap(_sectorsHost, true);
            BindExchangeTabs(books, exchangeId, onExchange);
            _sectors.Clear();
            for (int i = 0; i < books.Count; i++)
            {
                if (books[i].Rules.Id != exchangeId)
                    continue;
                if (!_sectors.Contains(books[i].Sector))
                    _sectors.Add(books[i].Sector);
            }
            float width = columns <= 2 ? 48f : (columns == 3 ? 32f : 24f);
            while (_cards.Count < _sectors.Count)
            {
                var card = new SectorCardView();
                _cards.Add(card);
                _grid.Add(card.Root);
            }
            for (int i = 0; i < _cards.Count; i++)
            {
                bool on = i < _sectors.Count;
                _cards[i].Root.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                if (!on) continue;
                Indexes(books, exchangeId, _sectors[i]);
                Sort(_indexes, books);
                _cards[i].Bind(books, _indexes, _sectors[i], width, preview, onSector, onStock);
            }
            FillRail(books, exchangeId, null, onStock);
        }

        public void ShowNames(IReadOnlyList<Book> books, string exchangeId, string sector, Action onBack, Action<string> onStock)
        {
            Swap(_namesHost, true);
            _onBack = onBack;
            _namesTitle.text = sector;
            Indexes(books, exchangeId, sector);
            Sort(_indexes, books);
            while (_namesRows.Count < _indexes.Count)
            {
                var row = new QuoteRowView();
                _namesRows.Add(row);
                _namesHost.Add(row.Root);
            }
            for (int i = 0; i < _namesRows.Count; i++)
            {
                bool on = i < _indexes.Count;
                _namesRows[i].Root.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                if (on)
                    _namesRows[i].Bind(books[_indexes[i]], onStock, true, "change");
            }
            FillRail(books, exchangeId, sector, onStock);
        }

        public void ShowWatch(IReadOnlyList<Book> books, TerminalPrefs prefs, Action<string> onStock, Action<string> onGroup, Action onAdd)
        {
            Swap(_watchHost, false);
            _onGroup = onGroup;
            _onAddGroup = onAdd;
            if (prefs == null)
            {
                _watchEmpty.style.display = DisplayStyle.None;
                return;
            }

            string[] groups = prefs.GroupNames();
            var tabs = _watchHost.Q("watch-tabs");
            while (_groupTabs.Count < groups.Length)
            {
                var tab = new Button();
                tab.style.height = 38;
                tab.style.marginRight = 6;
                tab.style.marginBottom = 6;
                int slot = _groupTabs.Count;
                tab.clicked += () => _onGroup?.Invoke(_groupTabs[slot].text);
                _groupTabs.Add(tab);
                tabs.Insert(slot, tab);
            }
            for (int i = 0; i < _groupTabs.Count; i++)
            {
                bool on = i < groups.Length;
                _groupTabs[i].style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                if (!on) continue;
                _groupTabs[i].text = groups[i];
                _groupTabs[i].EnableInClassList("is-on", groups[i] == prefs.WatchGroup);
            }

            string watch = prefs.TickersIn(prefs.WatchGroup);
            _watchEmpty.style.display = string.IsNullOrEmpty(watch) ? DisplayStyle.Flex : DisplayStyle.None;
            int count = 0;
            if (!string.IsNullOrEmpty(watch))
            {
                string[] parts = watch.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    Book book = Find(books, parts[i]);
                    if (book == null)
                        continue;
                    while (_watchRows.Count <= count)
                    {
                        var row = new QuoteRowView();
                        _watchRows.Add(row);
                        _watchHost.Add(row.Root);
                    }
                    _watchRows[count].Root.style.display = DisplayStyle.Flex;
                    _watchRows[count].Bind(book, onStock, true, "change");
                    count++;
                }
            }
            for (int i = count; i < _watchRows.Count; i++)
                _watchRows[i].Root.style.display = DisplayStyle.None;
        }

        void BindExchangeTabs(IReadOnlyList<Book> books, string exchangeId, Action<string> onExchange)
        {
            _onExchange = onExchange;
            var seen = new List<string>();
            for (int i = 0; i < books.Count; i++)
            {
                string id = books[i].Rules.Id;
                if (!seen.Contains(id))
                    seen.Add(id);
            }
            while (_exchangeTabs.Count < seen.Count)
            {
                var button = new Button();
                button.style.height = 38;
                button.style.marginRight = 6;
                button.style.marginBottom = 6;
                int slot = _exchangeTabs.Count;
                button.clicked += () => _onExchange?.Invoke((string)_exchangeTabs[slot].userData);
                _exchangeTabs.Add(button);
                _exchangeRow.Add(button);
            }
            for (int i = 0; i < _exchangeTabs.Count; i++)
            {
                bool on = i < seen.Count;
                _exchangeTabs[i].style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                if (!on) continue;
                string id = seen[i];
                _exchangeTabs[i].userData = id;
                _exchangeTabs[i].text = Find(books, id, true)?.Rules.Name ?? id;
                _exchangeTabs[i].EnableInClassList("is-on", id == exchangeId);
            }
        }

        void FillRail(IReadOnlyList<Book> books, string exchangeId, string sector, Action<string> onStock)
        {
            _sortChange.EnableInClassList("is-on", _sort == "change");
            _sortPrice.EnableInClassList("is-on", _sort == "price");
            _sortVolume.EnableInClassList("is-on", _sort == "volume");
            Indexes(books, exchangeId, sector);
            Sort(_indexes, books);
            int limit = _indexes.Count < 24 ? _indexes.Count : 24;
            while (_railRows.Count < limit)
            {
                var row = new QuoteRowView();
                _railRows.Add(row);
                _rail.Add(row.Root);
            }
            for (int i = 0; i < _railRows.Count; i++)
            {
                bool on = i < limit;
                _railRows[i].Root.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                if (on)
                    _railRows[i].Bind(books[_indexes[i]], onStock, false, _sort);
            }
        }

        void Sort(List<int> indexes, IReadOnlyList<Book> books)
        {
            indexes.Sort((a, b) =>
            {
                if (_sort == "price")
                    return books[b].Engine.Prices.Last.Units.CompareTo(books[a].Engine.Prices.Last.Units);
                if (_sort == "volume")
                    return Volume(books[b]).CompareTo(Volume(books[a]));
                return books[b].ChangeBps().CompareTo(books[a].ChangeBps());
            });
        }

        static long Volume(Book book)
        {
            if (book.Engine.Today.Count == 0)
                return 0;
            return book.Engine.Today[book.Engine.Today.Count - 1].Volume;
        }

        void Indexes(IReadOnlyList<Book> books, string exchangeId, string sector)
        {
            _indexes.Clear();
            for (int i = 0; i < books.Count; i++)
            {
                if (exchangeId != null && books[i].Rules.Id != exchangeId)
                    continue;
                if (sector != null && books[i].Sector != sector)
                    continue;
                _indexes.Add(i);
            }
        }

        static Book Find(IReadOnlyList<Book> books, string key, bool byExchange = false)
        {
            for (int i = 0; i < books.Count; i++)
            {
                if (byExchange ? books[i].Rules.Id == key : books[i].Ticker == key)
                    return books[i];
            }
            return null;
        }

        static string Percent(int bps)
        {
            int abs = Math.Abs(bps);
            string text = (abs / 100) + "." + (abs % 100).ToString("00") + "%";
            if (bps > 0)
                return "+" + text;
            if (bps < 0)
                return "-" + text;
            return text;
        }
    }
}
