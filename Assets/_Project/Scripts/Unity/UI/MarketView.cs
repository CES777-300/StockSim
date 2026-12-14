using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    public sealed class MarketView
    {
        public readonly PriceChart Chart = new PriceChart();
        readonly MarketBrowse _browse = new MarketBrowse();
        readonly VisualElement _workspace = new VisualElement();
        readonly ScrollView _settings = new ScrollView();
        readonly VisualElement _top;
        readonly VisualElement _root;
        readonly Button _navJournal = Btn("手记");
        readonly JournalPage _journal = new JournalPage();
        public event Action JournalClicked;
        readonly Button _navMarket = Btn("市场");
        readonly Button _navWatch = Btn("自选");
        readonly Button _navCareer = Btn("生涯");
        readonly Button _navBank = Btn("银行");
        readonly Button _navSave = Btn("存档");
        readonly Button _navSettings = Btn("设置");
        readonly Button _navHelp = Btn("帮助");
        readonly Button _navNews = Btn("新闻");
        readonly Button _navGrowth = Btn("成长");
        readonly TextField _search = new TextField();
        readonly VisualElement _searchResults = new VisualElement();
        IReadOnlyList<Book> _searchBooks;
        public readonly NewsPage News = new NewsPage();
        public readonly GrowthPage Growth = new GrowthPage();
        public readonly BankPage Bank = new BankPage();
        public readonly CareerPage Career = new CareerPage();
        public readonly SavePage Saves = new SavePage();
        public readonly HelpPage Help = new HelpPage();
        readonly VisualElement _tipBar = new VisualElement();
        readonly Label _tipText = new Label();
        readonly Button _tipOk = Btn("知道了");
        readonly Button _tipsOff = Btn("不再提示");
        readonly Button _back = Btn("返回");
        readonly Button _star = Btn("加入自选");
        TerminalPrefs _prefs;

        readonly Label _name = new Label();
        readonly Label _meta = new Label();
        readonly Label _last = new Label();
        readonly Label _change = new Label();
        readonly Label _prev = new Label();
        readonly Label _high = new Label();
        readonly Label _low = new Label();
        readonly Label _limitUp = new Label();
        readonly Label _limitDown = new Label();
        readonly Label _date = new Label();
        readonly Label _time = new Label();
        readonly Label _hover = new Label();
        readonly Label _cash = new Label();
        readonly Label _spendable = new Label();
        readonly Label _equity = new Label();
        readonly Label _qty = new Label();
        readonly Label _sellable = new Label();
        readonly Label _cost = new Label();
        readonly Label _pnl = new Label();
        readonly Label _orders = new Label();
        readonly Label _fills = new Label();
        readonly Label _power = new Label();
        readonly Label _status = new Label();
        readonly Label _alertBody = new Label();
        readonly Label _reviewBody = new Label();
        readonly Label _debug = new Label();
        readonly TextField _quantity = new TextField { value = "100" };
        readonly TextField _limit = new TextField();
        readonly Button _pause = Btn("暂停");
        readonly Button _x1 = Btn("1x");
        readonly Button _x4 = Btn("4x");
        readonly Button _x16 = Btn("16x");
        readonly Button _nextEvent = Btn("下一事件");
        readonly Button _nextOpen = Btn("下一开盘");
        readonly Button _toClose = Btn("到收盘");
        readonly Button _skipWeek = Btn("跳一周");
        readonly Button _minute = Btn("分时");
        readonly Button _daily = Btn("日K");
        readonly Button _market = Btn("市价");
        readonly Button _limitMode = Btn("限价");
        readonly Button _minus = Btn("-100");
        readonly Button _plus = Btn("+100");
        readonly Button _all = Btn("全仓");
        readonly Button _half = Btn("半仓");
        readonly Button _third = Btn("1/3");
        readonly Button _buy = Btn("买入", "buy");
        readonly Button _sell = Btn("卖出", "sell");
        readonly Button _short = Btn("做空");
        readonly Button _roll = Btn("换月");
        readonly Button _cancel = Btn("撤销最新委托");
        readonly Button _dismiss = Btn("知道了");
        readonly Button _nextDay = Btn("下一交易日");
        readonly VisualElement _press = Desk.Box("overlay");
        readonly VisualElement _newsStrip = Desk.Box("chart-news");
        readonly Label _story = Desk.Text("", "copy");
        readonly Label _reaction = Desk.Text("", "eyebrow");
        NewsEvent _shownNews;
        bool _opening;
        int _page;
        public bool DialogOpen => _root.childCount > 0 && _root[_root.childCount - 1].name == "desk-modal";

        readonly VisualElement _alert = new VisualElement();
        readonly VisualElement _review = new VisualElement();
        readonly VisualElement _debugBox = new VisualElement();
        readonly VisualElement _attentionRow = new VisualElement();
        readonly VisualElement _attentionTrack = new VisualElement();
        readonly VisualElement _attentionFill = new VisualElement();
        readonly Label _attentionLabel = new Label();
        readonly Label _report = new Label();
        readonly Label _career = new Label();
        readonly Label _company = new Label();
        readonly Button _research = Btn("调研");

        public bool IsMarket { get; private set; } = true;
        public string QuantityText { get => _quantity.value; set => _quantity.value = value; }
        public string LimitText { get => _limit.value; set => _limit.value = value; }
        public bool ReviewVisible => _review.style.display == DisplayStyle.Flex;
        public string ReviewText => _reviewBody.text;

        public event Action PauseClicked;
        public event Action Speed1Clicked;
        public event Action Speed4Clicked;
        public event Action Speed16Clicked;
        public event Action NextEventClicked;
        public event Action NextOpenClicked;
        public event Action ToCloseClicked;
        public event Action SkipWeekClicked;
        public event Action NavNewsClicked;
        public event Action NavGrowthClicked;
        public event Action MinuteClicked;
        public event Action DailyClicked;
        public event Action MarketClicked;
        public event Action LimitClicked;
        public event Action MinusClicked;
        public event Action PlusClicked;
        public event Action AllClicked;
        public event Action HalfClicked;
        public event Action ThirdClicked;
        public event Action BuyClicked;
        public event Action SellClicked;
        public event Action ShortClicked;
        public event Action RollClicked;
        public event Action ResearchClicked;
        public event Action CancelClicked;
        public event Action DismissClicked;
        public event Action ReviewNextClicked;
        public event Action NavMarketClicked;
        public event Action NavWatchClicked;
        public event Action NavSettingsClicked;
        public event Action NavBankClicked;
        public event Action NavCareerClicked;
        public event Action NavSaveClicked;
        public event Action NavHelpClicked;
        public event Action TipOkClicked;
        public event Action TipsOffClicked;
        public event Action BackClicked;
        public event Action StarClicked;
        public event Action<string> SectorClicked;
        public event Action<string> StockClicked;
        public event Action<string> ExchangeClicked;
        public event Action<string> WatchGroupClicked;
        public event Action AddWatchGroupClicked;
        public event Action PrefsChanged;

        public void AskGroupName(TerminalPrefs prefs, Action<string> save)
        {
            Desk.Modal(_root, close =>
            {
                var panel = Desk.Box("dialog");
                panel.style.width = 400;
                panel.Add(Desk.Text("新建自选分组", "headline"));
                var input = new TextField { maxLength = 14, value = prefs.NextGroupName() };
                panel.Add(input);
                var hint = Desk.Text("最多 14 个字。建好后，个股页的收藏会加入这个分组。", "hint");
                panel.Add(hint);
                panel.Add(Desk.Action("创建分组", () =>
                {
                    string name = input.value.Trim();
                    if (name.Length == 0 || name.IndexOfAny(new[] { ':', '|', ',' }) >= 0)
                        hint.text = "请填写名称，避开英文冒号、逗号和竖线。";
                    else if (Array.IndexOf(prefs.GroupNames(), name) >= 0)
                        hint.text = "已有同名分组，请换一个名字。";
                    else
                    {
                        close();
                        save(name);
                    }
                }, "primary"));
                panel.Add(Desk.Action("取消", close));
                return panel;
            });
        }

        public bool IsTyping
        {
            get
            {
                if (_root.panel == null || _root.panel.focusController == null)
                    return false;
                var active = _root.panel.focusController.focusedElement as VisualElement;
                return active is TextField || active?.GetFirstAncestorOfType<TextField>() != null;
            }
        }

        public MarketView(VisualElement root)
        {
            StyleSheet sheet = Resources.Load<StyleSheet>("Market");
            if (sheet != null)
                root.styleSheets.Add(sheet);

            root.AddToClassList("screen");
            _root = root;
            root.Add(BuildNav());
            root.Add(BuildTipBar());
            _top = BuildTop();
            root.Add(_top);
            _workspace.Add(BuildWorkspace());
            _workspace.style.flexGrow = 1;
            Desk.Center(_settings, 1340);
            _workspace.style.minHeight = 0;
            _settings.style.display = DisplayStyle.None;
            _workspace.style.display = DisplayStyle.None;
            _top.style.display = DisplayStyle.None;
            root.Add(_browse.Root);
            root.Add(_settings);
            root.Add(_journal.Root);
            _journal.Root.style.display = DisplayStyle.None;
            Bank.Root.style.display = DisplayStyle.None;
            root.Add(Bank.Root);
            Career.Root.style.display = DisplayStyle.None;
            root.Add(Career.Root);
            Saves.Root.style.display = DisplayStyle.None;
            root.Add(Saves.Root);
            Help.Root.style.display = DisplayStyle.None;
            root.Add(Help.Root);
            News.Root.style.display = DisplayStyle.None;
            root.Add(News.Root);
            Growth.Root.style.display = DisplayStyle.None;
            root.Add(Growth.Root);
            root.Add(_workspace);
            root.Add(BuildStatus());
            // 搜索结果浮在所有页面上面，所以挂在根节点、放在页面之后。
            _searchResults.AddToClassList("search-results");
            _searchResults.style.display = DisplayStyle.None;
            root.Add(_searchResults);
            root.Add(BuildOverlay(_review, "日终复盘", _reviewBody, _nextDay));
            root.Add(_press);
            Show(_press, false);
            root.Add(BuildOverlay(_alert, "消息", _alertBody, _dismiss));
            _debugBox.AddToClassList("debug");
            _debugBox.AddToClassList("hidden");
            _debug.AddToClassList("dialog-body");
            _debugBox.Add(_debug);
            root.Add(_debugBox);

            Chart.HoverChanged += text => _hover.text = text;
            _hover.text = "分时价格    /    蓝点标记相关新闻，悬停查看详情";
            SetMarketMode(true);
            SetChartMode(true);
            Hide(_alert);
            Hide(_review);

            _pause.clicked += () => PauseClicked?.Invoke();
            _x1.clicked += () => Speed1Clicked?.Invoke();
            _x4.clicked += () => Speed4Clicked?.Invoke();
            _x16.clicked += () => Speed16Clicked?.Invoke();
            _nextEvent.clicked += () => NextEventClicked?.Invoke();
            _nextOpen.clicked += () => NextOpenClicked?.Invoke();
            _toClose.clicked += () => ToCloseClicked?.Invoke();
            _skipWeek.clicked += () => SkipWeekClicked?.Invoke();
            _navNews.clicked += () => NavNewsClicked?.Invoke();
            _navGrowth.clicked += () => NavGrowthClicked?.Invoke();
            _minute.clicked += () => MinuteClicked?.Invoke();
            _daily.clicked += () => DailyClicked?.Invoke();
            _market.clicked += () => MarketClicked?.Invoke();
            _limitMode.clicked += () => LimitClicked?.Invoke();
            _minus.clicked += () => MinusClicked?.Invoke();
            _plus.clicked += () => PlusClicked?.Invoke();
            _all.clicked += () => AllClicked?.Invoke();
            _half.clicked += () => HalfClicked?.Invoke();
            _third.clicked += () => ThirdClicked?.Invoke();
            _buy.clicked += () => BuyClicked?.Invoke();
            _sell.clicked += () => SellClicked?.Invoke();
            _short.clicked += () => ShortClicked?.Invoke();
            _roll.clicked += () => RollClicked?.Invoke();
            _research.clicked += () => ResearchClicked?.Invoke();
            _cancel.clicked += () => CancelClicked?.Invoke();
            _dismiss.clicked += () => DismissClicked?.Invoke();
            _nextDay.clicked += () => ReviewNextClicked?.Invoke();
            _navMarket.clicked += () => NavMarketClicked?.Invoke();
            _navWatch.clicked += () => NavWatchClicked?.Invoke();
            _navSettings.clicked += () => NavSettingsClicked?.Invoke();
            _navBank.clicked += () => NavBankClicked?.Invoke();
            _navCareer.clicked += () => NavCareerClicked?.Invoke();
            _navSave.clicked += () => NavSaveClicked?.Invoke();
            _navHelp.clicked += () => NavHelpClicked?.Invoke();
            _back.clicked += () => BackClicked?.Invoke();
            _star.clicked += () => StarClicked?.Invoke();
            _browse.SortChanged += () => PrefsChanged?.Invoke();
        }

        public void SetIdentity(string name, string ticker, string exchange)
        {
            _name.text = name;
            _meta.text = ticker + "  ·  " + exchange;
        }

        public void SetClock(string date, string time)
        {
            _date.text = date;
            _time.text = time;
        }

        public void SetQuote(Money last, long diffUnits, long baseUnits, Money prev, Money high, Money low, Money limitUp, Money limitDown)
        {
            _last.text = last.ToYuanString();
            _change.text = SignedBps(diffUnits, baseUnits);
            Color tone = QuoteColors.ForChange(diffUnits);
            _last.style.color = tone;
            _change.style.color = tone;
            _prev.text = prev.ToYuanString();
            _high.text = high.ToYuanString();
            _low.text = low.ToYuanString();
            _limitUp.text = limitUp.ToYuanString();
            _limitDown.text = limitDown.ToYuanString();
            _high.style.color = QuoteColors.Up;
            _low.style.color = QuoteColors.Down;
        }

        public void SetAccount(Money cash, Money spendable, Money equity)
        {
            _cash.text = cash.ToYuanString();
            _spendable.text = spendable.ToYuanString();
            _equity.text = equity.ToYuanString();
        }

        public void SetPosition(int quantity, int sellable, Money cost, Money pnl)
        {
            _qty.text = quantity.ToString();
            _sellable.text = sellable.ToString();
            _cost.text = cost.ToYuanString();
            _pnl.text = pnl.ToSignedYuanString();
            _pnl.style.color = QuoteColors.ForChange(pnl.Units);
        }

        public void SetLists(string orders, string fills)
        {
            _orders.text = orders;
            _fills.text = fills;
        }

        public void SetBuyingPower(int shares)
        {
            _power.text = "可买 " + shares + " 股";
        }

        public void SetStatus(string text)
        {
            _status.text = text;
            _status.tooltip = text;
        }

        public void SetSpeed(int speed, bool forceOne)
        {
            On(_pause, speed == 0);
            On(_x1, speed == 1);
            On(_x4, speed == 4 && !forceOne);
            On(_x16, speed == 16 && !forceOne);
            _x4.SetEnabled(!forceOne);
            _x16.SetEnabled(!forceOne);
        }

        public void SetChartMode(bool minute)
        {
            On(_minute, minute);
            On(_daily, !minute);
        }

        public void SetMarketMode(bool market)
        {
            IsMarket = market;
            On(_market, market);
            On(_limitMode, !market);
            _limit.SetEnabled(!market);
            if (_limit.parent != null)
                _limit.parent.style.display = market ? DisplayStyle.None : DisplayStyle.Flex;
        }

        public void SetAlert(bool visible, string text)
        {
            _alertBody.text = text;
            Show(_alert, visible);
        }

        public void SetRelated(NewsEvent item)
        {
            _story.text = item?.Headline ?? "当天暂无相关报道。消息发布后，图中会出现蓝点。";
            _reaction.text = item == null ? "相关资讯" : NewsPage.Stamp(item) + "    /    " + NewsPage.Reaction(item);
        }

        public void SetPress(GameSimulation sim, bool opening, bool briefing, int feel)
        {
            bool visible = opening || briefing;
            if (!visible)
            {
                Show(_press, false);
                _shownNews = null;
                _opening = false;
                _page = 0;
                return;
            }
            int total = sim.Inbox.Count;
            _page = Mathf.Clamp(_page, 0, Mathf.Max(0,total - 1));
            NewsEvent item = opening ? null : sim.Inbox[total - 1 - _page];
            if (opening == _opening && _shownNews == item && _press.childCount > 0) return;
            _opening = opening;
            _shownNews = item;
            Show(_press, true);
            _press.Clear();
            _press.Add(opening ? NewsPage.Opening(sim) : NewsPage.Article(sim, item, item.IsSocial, feel));
            var actions = Desk.Box("row");
            if (opening)
                actions.Add(Desk.Action("新手入门", () => Desk.Modal(_root, close => Desk.Guide(close))));
            if (!opening && total > 1)
            {
                void Turn(int delta)
                {
                    _page += delta;
                    SetPress(sim, false, true, feel);
                }
                if (_page > 0) actions.Add(Desk.Action("上一条", () => Turn(-1)));
                if (_page + 1 < total) actions.Add(Desk.Action("下一条   " + (_page + 1) + " / " + total, () => Turn(1)));
            }
            actions.Add(Desk.Action(opening ? "进入市场" : "收起并标记已读", () => DismissClicked?.Invoke(), "primary"));
            _press.Add(actions);
        }

        public void SetReport(string text)
        {
            _report.text = string.IsNullOrEmpty(text) ? "尚未公布季报" : text;
        }

        public void SetCompany(string text, string button, bool enabled)
        {
            _company.text = text;
            _research.text = button;
            _research.SetEnabled(enabled);
            _research.style.opacity = enabled ? 1f : 0.45f;
        }

        public void SetCareer(string text)
        {
            _career.text = string.IsNullOrEmpty(text) ? "信用 A" : text;
        }

        public void SetAttention(int attention, string label)
        {
            if (attention < 0)
                attention = 0;
            if (attention > 100)
                attention = 100;
            _attentionFill.style.width = Length.Percent(attention);
            _attentionLabel.text = "监管 " + attention + "  " + label;
            _attentionFill.style.backgroundColor = attention >= 85
                ? new Color(0.72f, 0.18f, 0.16f)
                : attention >= 50
                    ? new Color(0.82f, 0.52f, 0.14f)
                    : new Color(0.32f, 0.55f, 0.42f);
        }

        public void SetReview(bool visible, string text, bool finished = false)
        {
            _nextDay.text = finished ? "完成章节并返回主菜单" : "下一交易日";
            _reviewBody.text = text;
            Show(_review, visible);
        }

        public void SetDebug(bool visible, string text)
        {
            _debug.text = text;
            Show(_debugBox, visible);
        }

        public void SetOrderInfo(int lot, string preview, bool canSell, bool canShort, bool covering)
        {
            _minus.text = "−" + lot;
            _plus.text = "+" + lot;
            _buy.text = covering ? "买入平仓" : "买入";
            _sell.SetEnabled(canSell);
            _short.SetEnabled(canShort);
            _power.text = preview;
        }

        public void SetShortEnabled(bool allowed, bool canRoll)
        {
            _short.style.display = allowed ? DisplayStyle.Flex : DisplayStyle.None;
            _short.style.opacity = allowed ? 1f : 0.35f;
            _roll.parent.style.display = canRoll ? DisplayStyle.Flex : DisplayStyle.None;
            _roll.SetEnabled(canRoll);
            _roll.style.opacity = canRoll ? 1f : 0.35f;
        }

        public void ShowMarket(IReadOnlyList<Book> books, string exchangeId, int columns, int preview)
        {
            ShowShell(true, false, false);
            MarkNav(_navMarket);
            _browse.ShowSectors(books, exchangeId, columns, preview,
                sector => SectorClicked?.Invoke(sector),
                ticker => StockClicked?.Invoke(ticker),
                exchange => ExchangeClicked?.Invoke(exchange));
        }

        public void ShowSector(IReadOnlyList<Book> books, string exchangeId, string sector)
        {
            ShowShell(true, false, false);
            MarkNav(_navMarket);
            _browse.ShowNames(books, exchangeId, sector, () => NavMarketClicked?.Invoke(), ticker => StockClicked?.Invoke(ticker));
        }

        public void ShowWatch(IReadOnlyList<Book> books, TerminalPrefs prefs)
        {
            ShowShell(true, false, false);
            MarkNav(_navWatch);
            _browse.ShowWatch(books, prefs,
                ticker => StockClicked?.Invoke(ticker),
                group => WatchGroupClicked?.Invoke(group),
                () => AddWatchGroupClicked?.Invoke());
        }

        public void SetAttentionVisible(bool visible)
        {
            Show(_attentionRow, visible);
        }

        public void ShowStock()
        {
            ShowShell(false, false, true);
            MarkNav(_navMarket);
        }

        public void ShowSettings()
        {
            ShowShell(false, true, false);
            MarkNav(_navSettings);
        }

        public void ShowSaves(Action<string> onSave, Action<string> onLoad, Action onReturn)
        {
            ShowOnly(Saves.Root);
            MarkNav(_navSave);
            Saves.Show(onSave, onLoad, onReturn);
        }

        public void ShowCareer(GameSimulation sim, Action<ICommand> run)
        {
            ShowOnly(Career.Root);
            MarkNav(_navCareer);
            Career.Show(sim, run);
        }

        public void ShowBank(GameSimulation sim, Action<string, string> onOpen, Action<string, string> onUse, Action onEmigrate)
        {
            ShowOnly(Bank.Root);
            MarkNav(_navBank);
            Bank.Show(sim, onOpen, onUse, onEmigrate);
        }

        public void ShowHelp(HelpBook book, Action onResetTips)
        {
            ShowOnly(Help.Root);
            MarkNav(_navHelp);
            Help.Show(book, onResetTips);
        }

        public void ShowJournal(GameSimulation sim, Action<ICommand> run)
        {
            ShowOnly(_journal.Root);
            MarkNav(_navJournal);
            _journal.Show(sim, run);
        }

        public void ShowNews(GameSimulation sim, int feel, Action<string> open)
        {
            ShowOnly(News.Root);
            MarkNav(_navNews);
            News.Show(sim, feel, open);
        }

        public void ShowGrowth(Profile profile, IReadOnlyDictionary<string, int> active, List<MilestoneText> achievements, List<MilestoneText> endings, int newsKinds, int sectors, Action<string> raise)
        {
            ShowOnly(Growth.Root);
            MarkNav(_navGrowth);
            Growth.Show(profile, active, achievements, endings, newsKinds, sectors, raise);
        }

        /// <summary>顶栏「新闻」按钮上显示没读的快讯条数。</summary>
        public void SetUnreadNews(int count)
        {
            _navNews.text = count > 0 ? "新闻 · " + count : "新闻";
        }

        /// <summary>效率技能：1 级给「到收盘」，2 级再给「跳一周」。</summary>
        public void SetEfficiency(int level)
        {
            _toClose.style.display = level >= 1 ? DisplayStyle.Flex : DisplayStyle.None;
            _skipWeek.style.display = level >= 2 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public void ShowTip(string title, string text)
        {
            _tipText.text = "新手提示 · " + title + "：" + text;
            _tipBar.style.display = DisplayStyle.Flex;
        }

        public void HideTip()
        {
            _tipBar.style.display = DisplayStyle.None;
        }

        public bool TipVisible => _tipBar.style.display == DisplayStyle.Flex;

        public void BindPrefs(TerminalPrefs prefs)
        {
            _prefs = prefs;
            ApplyLive(prefs);
            _settings.Clear();
            _settings.Add(SettingsBody());
        }

        public void ApplyLive(TerminalPrefs prefs)
        {
            _prefs = prefs;
            _root.style.fontSize = prefs.FontSize;
            _root.EnableInClassList("large-print", prefs.FontSize >= 17);
            QuoteColors.RedUp = prefs.RedUp;
            SetCustomLabel(prefs.CustomFractionBps / 100);
            Chart.SetWindow(prefs.DailyWindow, prefs.ShowPrevClose);
        }

        public void SetCustomLabel(int percent)
        {
            _third.text = percent + "%";
        }

        public void SetStarred(bool watching)
        {
            _star.text = watching ? "移出自选" : "加入自选";
            On(_star, watching);
        }

        void ShowShell(bool browse, bool settings, bool stock)
        {
            ShowOnly(browse ? _browse.Root : settings ? _settings : stock ? _workspace : null);
            _top.style.display = stock ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>主区域同一时间只显示一页。</summary>
        void ShowOnly(VisualElement page)
        {
            VisualElement[] pages = { _journal.Root, _browse.Root, _settings, _workspace, Bank.Root, Career.Root, Saves.Root, Help.Root, News.Root, Growth.Root };
            for (int i = 0; i < pages.Length; i++)
                pages[i].style.display = pages[i] == page ? DisplayStyle.Flex : DisplayStyle.None;
            if (page != _workspace)
                _top.style.display = DisplayStyle.None;
        }

        void MarkNav(Button active)
        {
            Button[] nav = { _navJournal, _navMarket, _navWatch, _navNews, _navCareer, _navBank, _navGrowth, _navSave, _navSettings, _navHelp };
            for (int i = 0; i < nav.Length; i++)
                On(nav[i], nav[i] == active);
        }

        VisualElement BuildNav()
        {
            var row = Row("board-row");
            var brand = Desk.Text("STOCK  SIM", "eyebrow");
            brand.style.marginRight = 24;
            brand.style.marginTop = 12;
            row.Add(brand);
            row.Add(_navMarket);
            row.Add(_navWatch);
            row.Add(_navNews);
            row.Add(_navJournal);
            _navJournal.clicked += () => JournalClicked?.Invoke();
            row.Add(_navCareer);
            row.Add(_navBank);
            row.Add(_navGrowth);
            row.Add(_navSave);
            row.Add(_navSettings);
            row.Add(_navHelp);
            var spacer = new VisualElement();
            spacer.style.flexGrow = 1;
            row.Add(spacer);
            _search.AddToClassList("bare-field");
            _search.AddToClassList("search-field");
            _search.textEdition.placeholder = "搜索代码或名字";
            _search.RegisterValueChangedCallback(evt => FillSearch(evt.newValue));
            _search.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                {
                    List<Book> hits = StockSearch.Find(_searchBooks, _search.value, 1);
                    if (hits.Count > 0)
                        OpenFromSearch(hits[0].Ticker);
                }
                else if (evt.keyCode == KeyCode.Escape)
                {
                    _search.value = "";
                }
            }, TrickleDown.TrickleDown);
            row.Add(_search);
            return row;
        }

        public void SetSearchSource(IReadOnlyList<Book> books)
        {
            _searchBooks = books;
        }

        /// <summary>输入代码或名字，下拉列出最多 10 个结果，点一下或按回车直接打开。</summary>
        void FillSearch(string query)
        {
            _searchResults.Clear();
            List<Book> hits = StockSearch.Find(_searchBooks, query, 10);
            if (string.IsNullOrWhiteSpace(query))
            {
                _searchResults.style.display = DisplayStyle.None;
                return;
            }
            if (hits.Count == 0)
            {
                var none = new Label("没有找到「" + query.Trim() + "」");
                none.AddToClassList("k");
                none.style.paddingLeft = 10;
                none.style.paddingTop = 8;
                none.style.paddingBottom = 8;
                _searchResults.Add(none);
            }
            for (int i = 0; i < hits.Count; i++)
            {
                Book book = hits[i];
                var item = new Button { text = book.Ticker + "   " + book.Name + "   " + book.Rules.Name + " · " + book.Sector + "   " + SignedBps(book.Engine.Prices.Last.Units - book.PreviousClose.Units, book.PreviousClose.Units) };
                item.AddToClassList("search-hit");
                item.style.color = QuoteColors.ForChange(book.Engine.Prices.Last.Units - book.PreviousClose.Units);
                string ticker = book.Ticker;
                item.clicked += () => OpenFromSearch(ticker);
                _searchResults.Add(item);
            }
            _searchResults.style.display = DisplayStyle.Flex;
        }

        void OpenFromSearch(string ticker)
        {
            _search.SetValueWithoutNotify("");
            _searchResults.Clear();
            _searchResults.style.display = DisplayStyle.None;
            StockClicked?.Invoke(ticker);
        }

        VisualElement BuildTipBar()
        {
            _tipBar.AddToClassList("tip-bar");
            Style(_tipText, "tip-text");
            _tipText.style.whiteSpace = WhiteSpace.Normal;
            _tipOk.style.flexGrow = 0;
            _tipOk.style.width = 100;
            _tipsOff.style.flexGrow = 0;
            _tipsOff.style.width = 110;
            _tipBar.Add(_tipText);
            _tipBar.Add(_tipOk);
            _tipBar.Add(_tipsOff);
            _tipBar.style.display = DisplayStyle.None;
            _tipOk.clicked += () => TipOkClicked?.Invoke();
            _tipsOff.clicked += () => TipsOffClicked?.Invoke();
            return _tipBar;
        }

        VisualElement SettingsBody()
        {
            var box = new VisualElement();
            box.Add(Desk.Text("终端设置", "headline"));
            box.Add(Desk.Text("修改后自动保存。默认项在下次进入游戏时生效，难度在新游戏中选择。", "hint"));
            var grid = Desk.Box("settings-grid");
            box.Add(grid);
            VisualElement Group(string title)
            {
                var section = Desk.Box("settings-group");
                section.Add(Desk.Text(title, "section"));
                grid.Add(section);
                return section;
            }
            VisualElement group;
            group = Group("行情与图表");
            group.Add(ToggleRow("红涨绿跌", _prefs.RedUp, value => { _prefs.RedUp = value; PrefsChanged?.Invoke(); }));
            group.Add(ToggleRow("默认看分时", _prefs.DefaultMinute, value => { _prefs.DefaultMinute = value; PrefsChanged?.Invoke(); }));
            group.Add(ToggleRow("分时显示昨收线", _prefs.ShowPrevClose, value => { _prefs.ShowPrevClose = value; PrefsChanged?.Invoke(); }));
            group.Add(StepRow("字号", _prefs.FontSize, 13, 18, value => { _prefs.FontSize = value; PrefsChanged?.Invoke(); }, 1));
            group.Add(StepRow("板块列数", _prefs.SectorColumns, 2, 4, value => { _prefs.SectorColumns = value; PrefsChanged?.Invoke(); }, 1));
            group.Add(StepRow("卡片里预览几只", _prefs.PreviewCount, 2, 8, value => { _prefs.PreviewCount = value; PrefsChanged?.Invoke(); }, 1));
            group.Add(StepRow("日K窗口根数", _prefs.DailyWindow, 60, 120, value =>
            {
                _prefs.DailyWindow = value;
                PrefsChanged?.Invoke();
            }, 30));
            group = Group("委托与数量");
            group.Add(ToggleRow("默认市价单", _prefs.DefaultMarket, value => { _prefs.DefaultMarket = value; PrefsChanged?.Invoke(); }));
            group.Add(StepRow("默认手数", _prefs.DefaultLots, 1, 20, value => { _prefs.DefaultLots = value; PrefsChanged?.Invoke(); }, 1));
            group.Add(StepRow("快捷仓位（%）", _prefs.CustomFractionBps / 100, 1, 100, value => { _prefs.CustomFractionBps = value * 100; PrefsChanged?.Invoke(); }, 1));
            group = Group("时间与提醒");
            group.Add(ToggleRow("大事件强制 1 倍速", _prefs.ForceEventSpeed, value => { _prefs.ForceEventSpeed = value; PrefsChanged?.Invoke(); }));
            group.Add(ToggleRow("静音新闻弹窗", _prefs.MuteNews, value => { _prefs.MuteNews = value; PrefsChanged?.Invoke(); }));
            group.Add(ToggleRow("进入个股自动开跑", _prefs.AutoResume, value => { _prefs.AutoResume = value; PrefsChanged?.Invoke(); }));
            group.Add(ToggleRow("显示监管关注度条", _prefs.ShowAttention, value => { _prefs.ShowAttention = value; PrefsChanged?.Invoke(); }));
            group.Add(StepRow("默认倍速", _prefs.DefaultSpeed, 0, 16, value => { _prefs.DefaultSpeed = value; PrefsChanged?.Invoke(); }, 1));
            group.Add(AlertRow("上穿提醒（元，0 关闭）", _prefs.AlertAboveUnits, value => { _prefs.AlertAboveUnits = value; PrefsChanged?.Invoke(); }));
            group.Add(AlertRow("下穿提醒（元，0 关闭）", _prefs.AlertBelowUnits, value => { _prefs.AlertBelowUnits = value; PrefsChanged?.Invoke(); }));
            group = Group("键盘快捷键");
            group.Add(KeyRow("买入热键", _prefs.BuyKey, value => { _prefs.BuyKey = value; PrefsChanged?.Invoke(); }));
            group.Add(KeyRow("卖出热键", _prefs.SellKey, value => { _prefs.SellKey = value; PrefsChanged?.Invoke(); }));
            group.Add(KeyRow("撤单热键", _prefs.CancelKey, value => { _prefs.CancelKey = value; PrefsChanged?.Invoke(); }));
            group.Add(KeyRow("暂停热键", _prefs.PauseKey, value => { _prefs.PauseKey = value; PrefsChanged?.Invoke(); }));
            group.Add(KeyRow("下一事件", _prefs.NextEventKey, value => { _prefs.NextEventKey = value; PrefsChanged?.Invoke(); }));
            group.Add(KeyRow("下一开盘", _prefs.NextOpenKey, value => { _prefs.NextOpenKey = value; PrefsChanged?.Invoke(); }));

            return box;
        }

        VisualElement ToggleRow(string label, bool value, Action<bool> set)
        {
            var row = Row("setting-line");
            row.Add(new Label(label));
            var button = new Button();
            void Render()
            {
                button.text = value ? "已开启" : "已关闭";
                button.EnableInClassList("is-on", value);
            }
            button.clicked += () => { value = !value; Render(); set(value); };
            Render();
            row.Add(button);
            return row;
        }

        VisualElement AlertRow(string label, long units, Action<long> set)
        {
            var row = Row("setting-line");
            row.Add(new Label(label));
            var input = new TextField { value = Money.FromUnits(units).ToYuanString(), isDelayed = true };
            input.AddToClassList("bare-field");
            input.RegisterValueChangedCallback(evt =>
            {
                if (decimal.TryParse(evt.newValue, out decimal amount) && amount >= 0 && amount <= 100000000)
                {
                    units = (long)(amount * Money.UnitsPerYuan);
                    set(units);
                }
                input.SetValueWithoutNotify(Money.FromUnits(units).ToYuanString());
            });
            row.Add(input);
            return row;
        }

        VisualElement StepRow(string label, int value, int min, int max, Action<int> set, int step)
        {
            var row = Row("setting-line");
            row.Add(new Label(label));
            var number = new Label(value.ToString());
            number.style.flexGrow = 0;
            number.style.width = 62;
            number.style.unityTextAlign = TextAnchor.MiddleCenter;
            void Change(int delta)
            {
                value = Mathf.Clamp(value + delta, min, max);
                number.text = value.ToString();
                set(value);
            }
            row.Add(Desk.Action("−", () => Change(-step)));
            row.Add(number);
            row.Add(Desk.Action("+", () => Change(step)));
            return row;
        }

        VisualElement KeyRow(string label, KeyCode code, Action<KeyCode> set)
        {
            var row = Row("setting-line");
            row.Add(new Label(label));
            var key = new Button { text = code.ToString() };
            key.style.width = 156;
            key.clicked += () => { key.text = "请按新键"; key.Focus(); };
            key.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (key.text != "请按新键" || evt.keyCode == KeyCode.None) return;
                evt.StopImmediatePropagation();
                if (evt.keyCode != KeyCode.Escape)
                {
                    code = evt.keyCode;
                    set(code);
                }
                key.text = code.ToString();
            }, TrickleDown.TrickleDown);
            key.RegisterCallback<BlurEvent>(_ => key.text = code.ToString());
            row.Add(key);
            return row;
        }

        VisualElement BuildTop()
        {
            var bar = new VisualElement();
            bar.AddToClassList("topbar");

            var identity = Col("identity");
            Style(_name, "name");
            Style(_meta, "meta");
            identity.Add(_name);
            identity.Add(_meta);

            var quote = Col("quote-block");
            Style(_last, "last");
            Style(_change, "change");
            quote.Add(_last);
            quote.Add(_change);

            var stats = Row("stats");
            stats.Add(Stat("昨收", _prev));
            stats.Add(Stat("最高", _high));
            stats.Add(Stat("最低", _low));
            stats.Add(Stat("涨停", _limitUp));
            stats.Add(Stat("跌停", _limitDown));

            var clock = Col("clock-block");
            Style(_date, "clock-date");
            Style(_time, "clock-time");
            clock.Add(_date);
            clock.Add(_time);

            bar.Add(identity);
            bar.Add(quote);
            bar.Add(stats);
            bar.Add(clock);
            return bar;
        }

        VisualElement BuildWorkspace()
        {
            var row = Row("workspace");
            var chart = Col("chart-col");
            var toolbar = Row("chart-toolbar");
            var title = new Label("价格走势    /    成交量");
            title.AddToClassList("chart-title");
            toolbar.Add(_back);
            toolbar.Add(title);
            toolbar.Add(_star);
            toolbar.Add(_minute);
            toolbar.Add(_daily);
            _attentionRow.AddToClassList("row");
            _attentionRow.AddToClassList("attention");
            _attentionTrack.AddToClassList("attention-track");
            _attentionFill.AddToClassList("attention-fill");
            _attentionTrack.Add(_attentionFill);
            Style(_attentionLabel, "attention-label");
            _attentionRow.Add(_attentionTrack);
            _attentionRow.Add(_attentionLabel);
            Chart.AddToClassList("chart");
            Style(_hover, "hover");
            chart.Add(toolbar);
            chart.Add(_attentionRow);
            chart.Add(Chart);
            chart.Add(_hover);
            _newsStrip.Add(_reaction);
            _newsStrip.Add(_story);
            _newsStrip.RegisterCallback<ClickEvent>(_ => NavNewsClicked?.Invoke());
            chart.Add(_newsStrip);

            var side = Col("sidebar");
            var account = Row("row");
            account.Add(Card("账户", Kv("现金", _cash), Kv("可动用", _spendable), Kv("总资产", _equity)));
            account.Add(Card("持仓", Kv("数量", _qty), Kv("可卖", _sellable), Kv("成本", _cost), Kv("浮盈", _pnl)));
            account[0].style.flexGrow = 1;
            account[1].style.flexGrow = 1;
            account[0].style.marginRight = 10;
            chart.Add(account);
            side.Add(BuildTicket());
            // The ticket stays on screen; everything that can grow scrolls underneath it.
            var more = new ScrollView(ScrollViewMode.Vertical);
            more.AddToClassList("sidebar-more");
            more.Add(Card("委托", _orders, "orders"));
            more.Add(Card("成交", _fills, "orders"));
            _report.AddToClassList("dialog-body");
            _report.style.whiteSpace = WhiteSpace.Normal;
            more.Add(Card("财报", _report, "orders"));
            _career.AddToClassList("dialog-body");
            _career.style.whiteSpace = WhiteSpace.Normal;
            more.Add(Card("职业", _career, "orders"));
            _company.AddToClassList("dialog-body");
            _company.style.whiteSpace = WhiteSpace.Normal;
            _research.style.marginTop = 8;
            more.Add(Card("公司与调研", _company, _research));
            side.Add(more);
            row.Add(chart);
            row.Add(side);
            return row;
        }

        VisualElement BuildTicket()
        {
            var card = new VisualElement();
            card.AddToClassList("card");
            card.AddToClassList("ticket");
            var title = new Label("交易委托");
            title.AddToClassList("card-title");
            card.Add(title);

            var modes = Row("btn-row");
            modes.style.marginTop = 0;
            modes.Add(_market);
            modes.Add(_limitMode);
            card.Add(modes);

            var fields = Row("row");
            fields.style.marginTop = 8;
            fields.Add(Field("委托数量", _quantity));
            fields.Add(Field("限价（元）", _limit));
            card.Add(fields);

            var step = Row("btn-row");
            step.Add(_minus);
            step.Add(_plus);
            card.Add(step);
            var size = Row("btn-row");
            size.Add(_all);
            size.Add(_half);
            size.Add(_third);
            card.Add(size);
            Style(_power, "power");
            card.Add(_power);
            var trade = Row("btn-row");
            trade.Add(_buy);
            trade.Add(_sell);
            trade.Add(_short);
            card.Add(trade);
            var roll = Row("btn-row");
            roll.Add(_roll);
            card.Add(roll);
            var extra = Row("btn-row");
            extra.Add(_cancel);
            card.Add(extra);
            return card;
        }

        VisualElement BuildStatus()
        {
            var bar = Row("statusbar");
            var speeds = Row("speed-row");
            speeds.Add(_pause);
            speeds.Add(_x1);
            speeds.Add(_x4);
            speeds.Add(_x16);
            speeds.Add(_nextEvent);
            speeds.Add(_nextOpen);
            speeds.Add(_toClose);
            speeds.Add(_skipWeek);
            _toClose.style.display = DisplayStyle.None;
            _skipWeek.style.display = DisplayStyle.None;
            Style(_status, "status");
            bar.Add(speeds);
            bar.Add(_status);
            return bar;
        }

        static VisualElement BuildOverlay(VisualElement root, string kind, Label body, Button action)
        {
            root.AddToClassList("overlay");
            var dialog = new VisualElement();
            dialog.AddToClassList("dialog");
            var k = new Label(kind);
            k.AddToClassList("dialog-k");
            body.AddToClassList("dialog-body");
            dialog.Add(k);
            var detail = new ScrollView();
            detail.style.maxHeight = 520;
            detail.Add(body);
            dialog.Add(detail);
            dialog.Add(action);
            root.Add(dialog);
            return root;
        }

        static VisualElement Field(string caption, TextField field)
        {
            var col = new VisualElement();
            col.AddToClassList("field-col");
            var label = new Label(caption);
            label.AddToClassList("field-label");
            field.AddToClassList("bare-field");
            col.Add(label);
            col.Add(field);
            return col;
        }

        static VisualElement Card(string title, params VisualElement[] children)
        {
            var card = new VisualElement();
            card.AddToClassList("card");
            var head = new Label(title);
            head.AddToClassList("card-title");
            card.Add(head);
            for (int i = 0; i < children.Length; i++)
                card.Add(children[i]);
            return card;
        }

        static VisualElement Card(string title, Label body, string bodyClass)
        {
            body.AddToClassList(bodyClass);
            return Card(title, body);
        }

        static VisualElement Kv(string key, Label value)
        {
            var row = Row("kv");
            var k = new Label(key);
            k.AddToClassList("k");
            value.AddToClassList("v");
            row.Add(k);
            row.Add(value);
            return row;
        }

        static VisualElement Stat(string key, Label value)
        {
            var box = Col("stat");
            var k = new Label(key);
            k.AddToClassList("stat-k");
            value.AddToClassList("stat-v");
            box.Add(k);
            box.Add(value);
            return box;
        }

        static VisualElement Row(string cls)
        {
            var row = new VisualElement();
            row.AddToClassList(cls);
            return row;
        }

        static VisualElement Col(string cls)
        {
            var col = new VisualElement();
            col.AddToClassList(cls);
            return col;
        }

        static Button Btn(string text, string extra = null)
        {
            var button = new Button { text = text };
            button.AddToClassList("btn");
            if (!string.IsNullOrEmpty(extra))
                button.AddToClassList(extra);
            return button;
        }

        static void Style(VisualElement element, string cls)
        {
            element.AddToClassList(cls);
        }

        static void On(Button button, bool on)
        {
            if (on)
                button.AddToClassList("is-on");
            else
                button.RemoveFromClassList("is-on");
        }

        static void Show(VisualElement element, bool visible)
        {
            element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (visible)
                element.RemoveFromClassList("hidden");
            else
                element.AddToClassList("hidden");
        }

        static void Hide(VisualElement element)
        {
            Show(element, false);
        }

        static string SignedBps(long diffUnits, long baseUnits)
        {
            Money diff = Money.FromUnits(diffUnits);
            if (baseUnits == 0)
                return diff.ToSignedYuanString();
            long bps = Money.DivRound(diffUnits * 10000L, baseUnits);
            long abs = Math.Abs(bps);
            string percent = (abs / 100) + "." + (abs % 100).ToString("00") + "%";
            string sign = bps > 0 ? "+" : (bps < 0 ? "-" : "");
            return diff.ToSignedYuanString() + "  " + sign + percent;
        }
    }
}
