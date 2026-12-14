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

        public MarketBrowse()
        {
            Root = new VisualElement();
            Root.style.flexGrow = 1;
            Root.style.flexDirection = FlexDirection.Row;
            Root.style.minHeight = 0;
            _main.style.flexGrow = 1;
            _main.style.minWidth = 0;
            _rail.AddToClassList("rail");
            _rail.style.flexShrink = 0;
            _rail.style.width = 340;
            _rail.style.marginLeft = 10;
            _rail.style.backgroundColor = new Color(0.063f, 0.063f, 0.063f, 1f);
            _rail.style.paddingLeft = 8;
            _rail.style.paddingRight = 8;
            _rail.style.paddingTop = 8;
            Root.Add(_main);
            Root.Add(_rail);
        }

        public void ShowSectors(IReadOnlyList<Book> books, string exchangeId, int columns, int preview, Action<string> onSector, Action<string> onStock, Action<string> onExchange)
        {
            _main.Clear();
            _rail.style.display = DisplayStyle.Flex;
            _main.Add(ExchangeRow(books, exchangeId, onExchange));
            var grid = new VisualElement();
            grid.style.flexDirection = FlexDirection.Row;
            grid.style.flexWrap = Wrap.Wrap;
            var sectors = new List<string>();
            for (int i = 0; i < books.Count; i++)
            {
                if (books[i].Rules.Id != exchangeId)
                    continue;
                if (!sectors.Contains(books[i].Sector))
                    sectors.Add(books[i].Sector);
            }
            float width = columns <= 2 ? 48f : (columns == 3 ? 32f : 24f);
            for (int s = 0; s < sectors.Count; s++)
            {
                string sector = sectors[s];
                grid.Add(SectorCard(books, exchangeId, sector, width, preview, onSector, onStock));
            }
            _main.Add(grid);
            FillRail(books, exchangeId, null, onStock);
        }

        public void ShowNames(IReadOnlyList<Book> books, string exchangeId, string sector, Action onBack, Action<string> onStock)
        {
            _main.Clear();
            _rail.style.display = DisplayStyle.Flex;
            var back = new Button { text = "返回市场" };
            back.style.height = 38;
            back.style.marginBottom = 8;
            back.clicked += () => onBack();
            _main.Add(back);
            var title = new Label(sector);
            title.style.fontSize = 22;
            title.style.marginBottom = 8;
            _main.Add(title);
            var indexes = Indexes(books, exchangeId, sector);
            Sort(indexes, books);
            for (int i = 0; i < indexes.Count; i++)
            {
                Book book = books[indexes[i]];
                _main.Add(QuoteRow(book, onStock, true));
            }
            FillRail(books, exchangeId, sector, onStock);
        }

        public void ShowWatch(IReadOnlyList<Book> books, TerminalPrefs prefs, Action<string> onStock, Action<string> onGroup, Action onAdd)
        {
            _main.Clear();
            _rail.style.display = DisplayStyle.Flex;
            _rail.style.display = DisplayStyle.None;
            var title = new Label("自选分组");
            title.style.fontSize = 22;
            title.style.marginBottom = 8;
            _main.Add(title);
            if (prefs == null)
            {
                _rail.Clear();
                return;
            }

            var tabs = new VisualElement();
            tabs.style.flexDirection = FlexDirection.Row;
            tabs.style.flexWrap = Wrap.Wrap;
            tabs.style.marginBottom = 8;
            string[] groups = prefs.GroupNames();
            for (int i = 0; i < groups.Length; i++)
            {
                string group = groups[i];
                var tab = new Button { text = group };
                tab.style.height = 38;
                tab.style.marginRight = 6;
                tab.style.marginBottom = 6;
                if (group == prefs.WatchGroup)
                    tab.AddToClassList("is-on");
                tab.clicked += () => onGroup(group);
                tabs.Add(tab);
            }
            var add = new Button { text = "新建分组" };
            add.style.height = 38;
            add.clicked += () => onAdd();
            tabs.Add(add);
            _main.Add(tabs);

            string watch = prefs.TickersIn(prefs.WatchGroup);
            if (string.IsNullOrEmpty(watch))
            {
                _main.Add(new Label("这个分组还是空的。个股页里可以加入自选。"));
                _rail.Clear();
                return;
            }
            string[] parts = watch.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                Book book = Find(books, parts[i]);
                if (book == null)
                    continue;
                _main.Add(QuoteRow(book, onStock, true));
            }
            _rail.Clear();
        }

        VisualElement ExchangeRow(IReadOnlyList<Book> books, string exchangeId, Action<string> onExchange)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginBottom = 8;
            var seen = new List<string>();
            for (int i = 0; i < books.Count; i++)
            {
                string id = books[i].Rules.Id;
                if (seen.Contains(id))
                    continue;
                seen.Add(id);
                string name = books[i].Rules.Name;
                var button = new Button { text = name };
                button.style.height = 38;
                button.style.marginRight = 6;
                button.style.marginBottom = 6;
                if (id == exchangeId)
                    button.AddToClassList("is-on");
                string chosen = id;
                button.clicked += () => onExchange(chosen);
                row.Add(button);
            }
            return row;
        }

        VisualElement SectorCard(IReadOnlyList<Book> books, string exchangeId, string sector, float widthPercent, int preview, Action<string> onSector, Action<string> onStock)
        {
            int up = 0;
            int down = 0;
            int sum = 0;
            int count = 0;
            var indexes = Indexes(books, exchangeId, sector);
            for (int i = 0; i < indexes.Count; i++)
            {
                int bps = books[indexes[i]].ChangeBps();
                sum += bps;
                count++;
                if (bps > 0)
                    up++;
                else if (bps < 0)
                    down++;
            }
            int average = count == 0 ? 0 : sum / count;
            Sort(indexes, books);

            var card = new VisualElement();
            card.AddToClassList("market-tile");
            card.style.width = new Length(widthPercent, LengthUnit.Percent);
            card.style.marginRight = 8;
            card.style.marginBottom = 8;
            var head = new Button { text = sector + "    " + Percent(average) + "    " + up + "涨 " + down + "跌" };
            head.style.unityTextAlign = TextAnchor.MiddleLeft;
            head.style.color = QuoteColors.ForChange(average);
            head.style.backgroundColor = new Color(0f, 0f, 0f, 0f);
            head.style.borderTopWidth = 0;
            head.style.borderBottomWidth = 0;
            head.style.borderLeftWidth = 0;
            head.style.borderRightWidth = 0;
            head.style.fontSize = 16;
            head.style.height = 38;
            string chosenSector = sector;
            head.clicked += () => onSector(chosenSector);
            card.Add(head);

            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.height = 6;
            bar.style.marginBottom = 6;
            var upBar = new VisualElement();
            upBar.style.flexGrow = up;
            upBar.style.backgroundColor = QuoteColors.Up;
            var downBar = new VisualElement();
            downBar.style.flexGrow = down;
            downBar.style.backgroundColor = QuoteColors.Down;
            bar.Add(upBar);
            var flat = new VisualElement();
            flat.style.flexGrow = count - up - down;
            flat.style.backgroundColor = (Color)new Color32(91, 91, 91, 255);
            bar.Add(flat);
            bar.Add(downBar);
            card.Add(bar);

            int shown = preview;
            if (shown > indexes.Count)
                shown = indexes.Count;
            for (int i = 0; i < shown; i++)
            {
                Book book = books[indexes[i]];
                card.Add(QuoteRow(book, onStock, false));
            }
            return card;
        }

        void FillRail(IReadOnlyList<Book> books, string exchangeId, string sector, Action<string> onStock)
        {
            _rail.Clear();
            var tabs = new VisualElement();
            tabs.style.flexDirection = FlexDirection.Row;
            tabs.Add(SortTab("涨幅", "change"));
            tabs.Add(SortTab("价格", "price"));
            tabs.Add(SortTab("分钟量", "volume"));
            _rail.Add(tabs);
            var indexes = Indexes(books, exchangeId, sector);
            Sort(indexes, books);
            int limit = indexes.Count < 24 ? indexes.Count : 24;
            for (int i = 0; i < limit; i++)
            {
                Book book = books[indexes[i]];
                _rail.Add(QuoteRow(book, onStock, false, _sort));
            }
        }

        static Button QuoteRow(Book book, Action<string> open, bool detailed, string metric = "change")
        {
            var row = Desk.Action("", () => open(book.Ticker), "quote-row");
            var name = new Label(book.Name);
            name.AddToClassList("instrument");
            name.style.flexGrow = 1;
            name.style.overflow = Overflow.Hidden;
            name.style.textOverflow = TextOverflow.Ellipsis;
            row.Add(name);
            if (detailed)
            {
                row.style.height = 50;
                row.Add(Desk.Text(book.Ticker, "value"));
                row.Add(Desk.Text(book.Rules.Name, "value"));
                row.Add(Desk.Text(book.Sector, "value"));

            }
            if (metric == "change")
            {
                var price = Desk.Text(book.Engine.Prices.Last.ToYuanString(), "value");
                price.style.width = 85;
                price.style.color = Desk.Muted;
                row.Add(price);
            }
            var value = Desk.Text(metric == "price" ? book.Engine.Prices.Last.ToYuanString()
                : metric == "volume" ? Volume(book).ToString("N0") : Percent(book.ChangeBps()), "value");
            value.style.width = 85;
            value.style.color = QuoteColors.ForChange(book.ChangeBps());
            row.Add(value);
            foreach (var child in row.Children()) child.pickingMode = PickingMode.Ignore;
            return row;
        }

        Button SortTab(string text, string key)
        {
            var button = new Button { text = text };
            button.style.height = 36;
            button.style.marginRight = 4;
            button.style.marginBottom = 6;
            if (_sort == key)
                button.AddToClassList("is-on");
            button.clicked += () =>
            {
                _sort = key;
                if (SortChanged != null)
                    SortChanged();
            };
            return button;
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

        static List<int> Indexes(IReadOnlyList<Book> books, string exchangeId, string sector)
        {
            var indexes = new List<int>();
            for (int i = 0; i < books.Count; i++)
            {
                if (exchangeId != null && books[i].Rules.Id != exchangeId)
                    continue;
                if (sector != null && books[i].Sector != sector)
                    continue;
                indexes.Add(i);
            }
            return indexes;
        }

        static Book Find(IReadOnlyList<Book> books, string ticker)
        {
            for (int i = 0; i < books.Count; i++)
            {
                if (books[i].Ticker == ticker)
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
