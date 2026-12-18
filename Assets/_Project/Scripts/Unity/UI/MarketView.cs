using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    public sealed partial class MarketView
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
        public event Action TradeClicked;
        readonly Button _navMarket = Btn("市场");
        readonly Button _navTrade = Btn("交易");
        readonly Button _navWatch = Btn("自选");
        readonly Button _navCareer = Btn("生涯");
        readonly Button _navBank = Btn("银行");
        readonly Button _navMore = Btn("更多");
        readonly Button _navOutlook = Btn("前瞻");
        public readonly OutlookPage Outlook = new OutlookPage();
        public event Action OutlookClicked;
        readonly Button _scanner = Btn("", "scanner-pill");
        readonly Label _juiceToast = new Label();
        IVisualElementScheduledItem _juiceHide;
        string _scannerTicker;
        readonly Button _navNews = Btn("新闻");
        readonly TextField _search = new TextField();
        readonly VisualElement _searchResults = new VisualElement();
        IReadOnlyList<Book> _searchBooks;
        public readonly NewsPage News = new NewsPage();
        public readonly GrowthPage Growth = new GrowthPage();
        public readonly BankPage Bank = new BankPage();
        public readonly CareerPage Career = new CareerPage();
        public readonly SavePage Saves = new SavePage();
        public readonly HelpPage Help = new HelpPage();
        // [任务 04/14] 提示与目标放进导航，不改变图表的可用高度。
        readonly Button _tipKey = Btn("提示", "tip-key");
        VisualElement _shownPage;
        readonly VisualElement _tipBar = new VisualElement();
        readonly Label _tipText = new Label();
        readonly Button _tipOk = Btn("知道了");
        readonly Button _tipsOff = Btn("不再提示");
        readonly Button _back = Btn("返回");
        readonly Button _star = Btn("加入自选");
        TerminalPrefs _prefs;

        readonly Label _name = new Label();
        readonly Label _meta = new Label();
        readonly Label _regimeBadge = new Label();
        readonly Label _last = new Label();
        long _prevTickUnits = -1;
        IVisualElementScheduledItem _lastFlashTimer;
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
        readonly Button _x32 = Btn("32x");
        readonly Button _nextEvent = Btn("下一事件");
        readonly Button _nextOpen = Btn("下一开盘");
        readonly Button _toClose = Btn("到收盘");
        readonly Button _skipWeek = Btn("跳一周");
        readonly Button _minute = Btn("分时");
        readonly Button _daily = Btn("日K");
        readonly Button _market = Btn("市价");
        readonly Button _limitMode = Btn("限价");
        readonly Button _stopLossMode = Btn("止损");
        readonly Button _takeProfitMode = Btn("止盈");
        readonly Label _limitCaption = new Label("限价（元）");
        readonly Button[] _levButtons = { Btn("1x"), Btn("2x"), Btn("5x"), Btn("10x") };
        static readonly int[] LevValues = { 1, 2, 5, 10 };
        readonly VisualElement _levRow = Row("btn-row");
        readonly Button _minus = Btn("-100");
        readonly Button _plus = Btn("+100");
        readonly Button _all = Btn("全仓");
        readonly Button _half = Btn("半仓");
        readonly Button _third = Btn("1/3");
        // 简洁模式的下单卡片：买/卖/空分段选择 + 单个主按钮（Polymarket 风格）。
        readonly Button _segBuy = Btn("买入");
        readonly Button _segSell = Btn("卖出");
        readonly Button _segShort = Btn("做空");
        readonly Button _submitBig = Btn("确认买入");
        readonly VisualElement _sideSeg = Row("side-seg");
        VisualElement _classicTradeRow;
        Side _ticketSide = Side.Buy;
        bool _ticketShort, _covering;
        readonly Button _buy = Btn("买入", "buy");
        readonly Button _sell = Btn("卖出", "sell");
        readonly Button _short = Btn("做空", "short-btn");
        readonly Button _flatten = Btn("一键清仓", "flatten-btn");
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

        public OrderType OrderMode { get; private set; } = OrderType.Market;
        public bool IsMarket => OrderMode == OrderType.Market;
        /// <summary>面板根节点；小游戏等整屏叠层挂在这里，保证浮在所有页面之上。</summary>
        public VisualElement Root => _root;
        public string QuantityText { get => _quantity.value; set => _quantity.value = value; }
        public string LimitText { get => _limit.value; set => _limit.value = value; }
        public bool ReviewVisible => _review.style.display == DisplayStyle.Flex;
        public string ReviewText => _reviewBody.text;

        public event Action PauseClicked;
        public event Action Speed1Clicked;
        public event Action Speed4Clicked;
        public event Action Speed16Clicked;
        public event Action Speed32Clicked;
        public event Action NextEventClicked;
        public event Action NextOpenClicked;
        public event Action ToCloseClicked;
        public event Action SkipWeekClicked;
        public event Action NavNewsClicked;
        public event Action NavGrowthClicked;
        public event Action<string, int> StoryStanceClicked;
        public event Action MinuteClicked;
        public event Action DailyClicked;
        public event Action MarketClicked;
        public event Action LimitClicked;
        public event Action StopLossClicked;
        public event Action TakeProfitClicked;
        public event Action<int> LeverageSelected;
        public event Action FlattenClicked;
        public event Action MinusClicked;
        public event Action PlusClicked;
        public event Action AllClicked;
        public event Action HalfClicked;
        public event Action ThirdClicked;
        public event Action BuyClicked;
        public event Action SellClicked;
        public event Action ShortClicked;
        public event Action<Side, bool> SideSubmitClicked;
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
        public event Action<string> QuickSellClicked;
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
                var actions = Desk.Box("dialog-actions");
                var cancel = Desk.Action("取消", close);
                var create = Desk.Action("创建分组", () =>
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
                }, "primary");
                actions.Add(cancel);
                actions.Add(create);
                panel.Add(actions);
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

            // [任务 01/09b] 模块独立加载，新闻的纸报与手机样式不再混在终端样式表中。
            foreach (var name in new[] { "Bank", "Outlook", "Campaign", "Press" })
                root.styleSheets.Add(Resources.Load<StyleSheet>(name));
            root.AddToClassList("screen");
            _root = root;
            root.Add(BuildNav());
            _top = BuildTop();
            root.Add(_top);
            _workspace.Add(BuildWorkspace());
            _workspace.Add(BuildLedger());
            _workspace.AddToClassList("desk-area");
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
            Outlook.Root.style.display = DisplayStyle.None;
            root.Add(Outlook.Root);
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
            // [任务 04] 提示卡浮在内容区和弹窗之间。
            root.Add(BuildTipBar());
            // 搜索结果浮在所有页面上面，所以挂在根节点、放在页面之后。
            _searchResults.AddToClassList("search-results");
            _searchResults.style.display = DisplayStyle.None;
            root.Add(_searchResults);
            root.Add(BuildOverlay(_review, "日终复盘", _reviewBody, _nextDay));
            BuildReviewButtons();
            root.Add(_press);
            Show(_press, false);
            root.Add(BuildOverlay(_alert, "消息", _alertBody, _dismiss));
            _debugBox.AddToClassList("debug");
            _debugBox.AddToClassList("hidden");
            _debug.AddToClassList("dialog-body");
            _debugBox.Add(_debug);
            root.Add(_debugBox);
            _juiceToast.AddToClassList("juice-toast");
            _juiceToast.pickingMode = PickingMode.Ignore;
            _juiceToast.style.display = DisplayStyle.None;
            root.Insert(root.IndexOf(_review), _juiceToast);

            Chart.HoverChanged += text => _hover.text = text;
            // [任务 06b] 保留独立的开高低收读数。
            _hover.text = "移动鼠标查看行情，点图上方的新闻标记阅读原文";
            SetMarketMode(true);
            SetChartMode(true);
            Hide(_alert);
            Hide(_review);

            _pause.clicked += () => { SoundDesk.PlayClick(); PauseClicked?.Invoke(); };
            _x1.clicked += () => { SoundDesk.PlayClick(); Speed1Clicked?.Invoke(); };
            _x4.clicked += () => { SoundDesk.PlayClick(); Speed4Clicked?.Invoke(); };
            _x16.clicked += () => { SoundDesk.PlayClick(); Speed16Clicked?.Invoke(); };
            _x32.clicked += () => { SoundDesk.PlayClick(); Speed32Clicked?.Invoke(); };
            _nextEvent.clicked += () => { SoundDesk.PlayClick(); NextEventClicked?.Invoke(); };
            _nextOpen.clicked += () => { SoundDesk.PlayClick(); NextOpenClicked?.Invoke(); };
            _toClose.clicked += () => { SoundDesk.PlayClick(); ToCloseClicked?.Invoke(); };
            _skipWeek.clicked += () => { SoundDesk.PlayClick(); SkipWeekClicked?.Invoke(); };
            _navNews.clicked += () => { SoundDesk.PlayClick(); NavNewsClicked?.Invoke(); };
            _minute.clicked += () => { SoundDesk.PlayClick(); SelectInterval(0); };
            _daily.clicked += () => { SoundDesk.PlayClick(); SelectInterval(-1); };
            _market.clicked += () => { SoundDesk.PlayClick(); MarketClicked?.Invoke(); };
            _limitMode.clicked += () => { SoundDesk.PlayClick(); LimitClicked?.Invoke(); };
            _stopLossMode.clicked += () => { SoundDesk.PlayClick(); StopLossClicked?.Invoke(); };
            _takeProfitMode.clicked += () => { SoundDesk.PlayClick(); TakeProfitClicked?.Invoke(); };
            for (int i = 0; i < _levButtons.Length; i++)
            {
                int lev = LevValues[i];
                _levButtons[i].clicked += () => { SoundDesk.PlayClick(); LeverageSelected?.Invoke(lev); };
            }
            _flatten.clicked += () => { SoundDesk.PlayClick(); FlattenClicked?.Invoke(); };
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
            _navBank.clicked += () => NavBankClicked?.Invoke();
            _navCareer.clicked += () => NavCareerClicked?.Invoke();
            _back.clicked += () => BackClicked?.Invoke();
            _star.clicked += () => StarClicked?.Invoke();
            _browse.SortChanged += () => PrefsChanged?.Invoke();
        }

        public void SetIdentity(string name, string ticker, string exchange)
        {
            // [任务 14] 换标的时不与上一个标的的价格比较。
            if (_meta.text != ticker + "  ·  " + exchange)
            {
                _prevTickUnits = -1;
                _lastFlashTimer?.Pause();
                _lastFlashTimer = null;
            }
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
            // [任务 14] 最新价变动时产生 240ms 轻柔脉冲高亮
            if (_prevTickUnits > 0 && _prevTickUnits != last.Units)
            {
                _lastFlashTimer?.Pause();
                _last.style.color = QuoteColors.ForChange(last.Units - _prevTickUnits);
                _lastFlashTimer = _last.schedule.Execute(() => _last.style.color = Desk.Ink).StartingIn(240);
            }
            else if (_lastFlashTimer == null)
            {
                _last.style.color = Desk.Ink;
            }
            _prevTickUnits = last.Units;
            _change.style.color = tone;
            _prev.text = prev.ToYuanString();
            _high.text = high.ToYuanString();
            _low.text = low.ToYuanString();
            _limitUp.text = limitUp.ToYuanString();
            _limitDown.text = limitDown.ToYuanString();
            _high.style.color = QuoteColors.ForChange(high.Units - prev.Units);
            _low.style.color = QuoteColors.ForChange(low.Units - prev.Units);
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

        public void SetBuyingPower(int shares)
        {
            _power.text = "可买 " + shares + " 股";
        }

        public void SetStatus(string text)
        {
            _status.text = text;
            _status.tooltip = text;
        }

        public void ShowJuice(string text, bool positive, bool urgent = false)
        {
            if (string.IsNullOrEmpty(text))
                return;
            _juiceToast.text = text;
            Color bg = urgent ? new Color32(120, 52, 54, 250)
                : positive ? new Color32(29, 83, 78, 250)
                : new Color32(36, 73, 102, 250);
            _juiceToast.style.backgroundColor = bg;
            _juiceToast.style.display = DisplayStyle.Flex;
            // [任务 14] 短反馈不阻塞交易。
            Desk.Reveal(_juiceToast);
            _juiceHide?.Pause();
            _juiceHide = _juiceToast.schedule.Execute(() => _juiceToast.style.display = DisplayStyle.None).StartingIn(2400);
        }

        public void SetScanner(string ticker, string label)
        {
            _scannerTicker = ticker;
            if (string.IsNullOrEmpty(ticker) || string.IsNullOrEmpty(label))
            {
                _scanner.style.display = DisplayStyle.None;
                return;
            }
            _scanner.text = "异动  " + label;
            _scanner.tooltip = "点击立刻跳转到异动标的 " + ticker;
            _scanner.style.display = DisplayStyle.Flex;
        }

        public void SetRegime(string badge, bool urgent)
        {
            if (string.IsNullOrEmpty(badge))
            {
                _regimeBadge.style.display = DisplayStyle.None;
                return;
            }
            _regimeBadge.text = badge;
            _regimeBadge.style.display = DisplayStyle.Flex;
            // [任务 02/04] 监管提示和涨跌方向相互独立。
            _regimeBadge.EnableInClassList("urgent", urgent);
        }

        public void SetSpeed(int speed, bool forceOne)
        {
            On(_pause, speed == 0);
            On(_x1, speed == 1);
            On(_x4, speed == 4 && !forceOne);
            On(_x16, speed == 16 && !forceOne);
            On(_x32, speed == 32 && !forceOne);
            _x4.SetEnabled(!forceOne);
            _x16.SetEnabled(!forceOne);
            _x32.SetEnabled(!forceOne);
        }

        public void SetChartMode(bool minute)
        {
            if (!minute) Interval = -1;
            else if (Interval < 0) Interval = 0;
            On(_minute, minute && Interval == 0);
            foreach (var pair in _intervals) On(pair.Value, minute && pair.Key == Interval);
            On(_daily, !minute);
            Chart.IntradayCandles = minute && Interval > 0;
        }

        public void SetMarketMode(bool market)
        {
            SetOrderMode(market ? OrderType.Market : OrderType.Limit);
        }

        public void SetOrderMode(OrderType mode)
        {
            OrderMode = mode;
            bool market = mode == OrderType.Market;
            On(_market, mode == OrderType.Market);
            On(_limitMode, mode == OrderType.Limit);
            On(_stopLossMode, mode == OrderType.StopLoss);
            On(_takeProfitMode, mode == OrderType.TakeProfit);
            _limitCaption.text = mode == OrderType.StopLoss ? "止损触发价（元）"
                : mode == OrderType.TakeProfit ? "止盈触发价（元）"
                : "限价（元）";
            _limit.SetEnabled(!market);
            if (_limit.parent != null)
                _limit.parent.style.display = market ? DisplayStyle.None : DisplayStyle.Flex;
        }

        public void SetLeverageState(int active, int max)
        {
            Show(_levRow, max > 1);
            for (int i = 0; i < _levButtons.Length; i++)
            {
                int lev = LevValues[i];
                bool allowed = lev <= max;
                _levButtons[i].style.display = allowed ? DisplayStyle.Flex : DisplayStyle.None;
                On(_levButtons[i], lev == active);
                _levButtons[i].EnableInClassList("lev-danger", lev >= 5);
            }
        }

        public void SetAlert(bool visible, string text)
        {
            // [任务 14] 避免循环刷新重复启动动画。
            if (visible && _alert.style.display == DisplayStyle.None) Desk.Reveal(_alert);
            _alertBody.text = text;
            Show(_alert, visible);
        }

        public void SetRelated(NewsEvent item)
        {
            _story.tooltip = item?.Headline ?? "";
            _story.text = item?.Headline ?? "暂无相关报道。发布后可点击图上方的新闻标记。";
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
            // [任务 14] 仅在打开或翻页时出现。
            Desk.Reveal(_press);
            _press.Clear();
            _press.Add(opening ? NewsPage.Opening(sim) : NewsPage.Article(sim, item, item.IsSocial, feel));
            var actions = Desk.Box("row");
            if (!opening && item.ArchetypeId != null &&
                item.ArchetypeId.StartsWith("story:", StringComparison.Ordinal) &&
                item.TradingDayIndex == sim.Clock.TradingDayIndex)
            {
                // 主线消息当日批注：认真读过、判断后按兵不动，也是一种响应。
                int? marked = sim.StoryStance(item.ArchetypeId);
                void Stance(string label, int value)
                {
                    var b = Desk.Action(label, () => StoryStanceClicked?.Invoke(item.ArchetypeId, value));
                    b.EnableInClassList("is-on", marked == value);
                    actions.Add(b);
                }
                Stance("看多", 1);
                Stance("观望", 0);
                Stance("看空", -1);
            }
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
            var proceed = Desk.Action(opening ? "进入市场" : "已读", () => DismissClicked?.Invoke(), "primary");
            proceed.name = "news-proceed";
            actions.Add(proceed);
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
            _attentionFill.style.backgroundColor = (Color)(attention >= 70
                ? new Color32(239, 68, 68, 255)
                : attention >= 30
                    ? new Color32(245, 158, 11, 255)
                    : new Color32(34, 211, 133, 255));
        }

        public void SetReview(bool visible, string text, bool finished = false)
        {
            _nextDay.text = finished ? "返回主菜单" : "下一交易日";
            if (visible && _reviewBody.text != text) _review.Q<ScrollView>().scrollOffset = Vector2.zero;
            if (visible) _juiceToast.style.display = DisplayStyle.None;
            // [任务 14] 仅在首次显示时播放。
            if (visible && _review.style.display == DisplayStyle.None) Desk.Reveal(_review);
            _reviewBody.text = text;
            Show(_review, visible);
        }

        public void SetDebug(bool visible, string text)
        {
            _debug.text = text;
            Show(_debugBox, visible);
        }

        void PickSide(Side side, bool shortSale)
        {
            SoundDesk.PlayClick();
            _ticketSide = side;
            _ticketShort = shortSale;
            RefreshSideSeg();
        }

        void RefreshSideSeg()
        {
            On(_segBuy, _ticketSide == Side.Buy);
            On(_segSell, _ticketSide == Side.Sell && !_ticketShort);
            On(_segShort, _ticketShort);
            string verb = _ticketSide == Side.Buy ? (_covering ? "买入平仓" : "买入") : _ticketShort ? "做空" : "卖出";
            _submitBig.text = "确认" + verb;
            // [任务 05] 确认键使用统一蓝色，方向由文字和分段选中态表达。
            _submitBig.SetEnabled(_ticketSide == Side.Buy || (_ticketShort ? _segShort.enabledSelf : _segSell.enabledSelf));
        }

        /// <summary>简洁模式用分段选择 + 单主按钮，专业模式用经典三按钮。</summary>
        void ApplyTicketLayout(bool simple)
        {
            Show(_classicTradeRow, !simple);
            Show(_sideSeg, simple);
            Show(_submitBig, simple);
            if (simple)
                RefreshSideSeg();
        }

        public void SetOrderInfo(int lot, string preview, bool canSell, bool canShort, bool covering)
        {
            _minus.text = "−" + lot;
            _plus.text = "+" + lot;
            _buy.text = covering ? "买入平仓" : "买入";
            _covering = covering;
            _segSell.SetEnabled(canSell);
            _segShort.SetEnabled(canShort);
            RefreshSideSeg();
            _sell.SetEnabled(canSell);
            _short.SetEnabled(canShort);
            _flatten.SetEnabled(canSell || covering);
            _power.text = preview;
            // [任务 05] 专业布局使用低饱和的文字色，反转涨跌后同步变化。
            _buy.style.color = QuoteColors.Up;
            _sell.style.color = QuoteColors.Down;
        }

        public void SetShortEnabled(bool allowed, bool canRoll)
        {
            _short.style.display = allowed ? DisplayStyle.Flex : DisplayStyle.None;
            _short.style.opacity = allowed ? 1f : 0.35f;
            _segShort.style.display = allowed ? DisplayStyle.Flex : DisplayStyle.None;
            if (!allowed && _ticketShort)
            {
                _ticketSide = Side.Buy;
                _ticketShort = false;
            }
            RefreshSideSeg();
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
            MarkNav(_navTrade);
        }

        public void ShowSettings()
        {
            ShowShell(false, true, false);
            MarkNav(_navMore);
        }

        public void ShowSaves(Action<string> onSave, Action<string> onLoad, Action onReturn)
        {
            ShowOnly(Saves.Root);
            MarkNav(_navMore);
            Saves.Show(onSave, onLoad, onReturn);
        }

        public void ShowCareer(GameSimulation sim, Action<ICommand> run)
        {
            ShowOnly(Career.Root);
            MarkNav(_navCareer);
            Career.Show(sim, run);
        }

        public void ShowOutlook(GameSimulation sim)
        {
            ShowOnly(Outlook.Root);
            MarkNav(_navOutlook);
            Outlook.Watched = ticker =>
            {
                if (_prefs == null || string.IsNullOrEmpty(ticker)) return false;
                foreach (string group in _prefs.GroupNames())
                foreach (string entry in _prefs.TickersIn(group).Split(','))
                    if (entry.Trim() == ticker) return true;
                return false;
            };
            Outlook.Show(sim);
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
            MarkNav(_navMore);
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
            MarkNav(_navMore);
            Growth.Show(profile, active, achievements, endings, newsKinds, sectors, raise);
        }

        /// <summary>顶栏「新闻」按钮上显示没读的快讯条数。</summary>
        public void SetUnreadNews(int count)
        {
            _navNews.text = count > 0 ? "新闻 · " + count : "新闻";
        }

        public void SetEfficiency(int level)
        {
            _toClose.style.display = _skipWeek.style.display = _x32.style.display = DisplayStyle.Flex;
            _flatten.style.display = level >= 3 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public void ShowTip(string title, string text)
        {
            // [任务 04] 收起后仍有入口，可展开阅读、确认或停用。
            _tipText.text = title + "\n" + text;
            _tipKey.tooltip = text;
            _tipKey.text = "提示 · " + title;
            Show(_tipKey, true);
        }

        public void HideTip()
        {
            Show(_tipKey, false);
            Show(_tipBar, false);
        }

        public bool TipVisible => _tipKey.style.display == DisplayStyle.Flex;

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
            SoundDesk.Apply(prefs);
            SetCustomLabel(prefs.CustomFractionBps / 100);
            Chart.SetWindow(prefs.DailyWindow, prefs.ShowPrevClose);
            ApplyLayout();
        }

        public void SetCustomLabel(int percent)
        {
            _third.text = percent + "%";
        }

        public void SetStarred(bool watching)
        {
            _star.text = watching ? "已自选" : "+ 自选";
            _star.tooltip = watching ? "从自选分组移除" : "添加到当前自选分组";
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
            // [任务 14] 当前页面持续更新时保持静止。
            bool switched = _shownPage != page;
            _shownPage = page;
            if (page != _workspace) RestoreChart();
            _root.EnableInClassList("terminal", page == _workspace);
            VisualElement[] pages = { _journal.Root, _browse.Root, _settings, _workspace, Bank.Root, Outlook.Root, Career.Root, Saves.Root, Help.Root, News.Root, Growth.Root };
            for (int i = 0; i < pages.Length; i++)
                pages[i].style.display = pages[i] == page ? DisplayStyle.Flex : DisplayStyle.None;
            if (switched && page != null) Desk.Reveal(page);
            if (page != _workspace)
                _top.style.display = DisplayStyle.None;
        }

        void MarkNav(Button active)
        {
            Button[] nav = { _navTrade, _navJournal, _navMarket, _navWatch, _navNews, _navCareer, _navBank, _navMore, _navOutlook };
            for (int i = 0; i < nav.Length; i++)
                On(nav[i], nav[i] == active);
        }

        VisualElement BuildNav()
        {
            var row = Row("board-row");
            var brand = Desk.Text("STOCK / SIM", "wordmark");
            brand.style.marginRight = 16;

            row.Add(BankIdentity.Emblem(36));
            row.Add(brand);
            row.Add(_navMarket);
            _navTrade.name = "trade-tab";
            _navTrade.clicked += () => { SoundDesk.PlayClick(); TradeClicked?.Invoke(); };
            row.Add(_navTrade);
            row.Add(_navWatch);
            row.Add(_navNews);
            _navOutlook.name = "outlook-nav";
            _navOutlook.clicked += () => OutlookClicked?.Invoke();
            row.Add(_navOutlook);
            row.Add(Desk.Box("nav-sep"));
            row.Add(_navJournal);
            _navJournal.clicked += () => { SoundDesk.PlayClick(); JournalClicked?.Invoke(); };
            row.Add(_navCareer);
            row.Add(_navBank);
            _navBank.name = "bank-nav";
            _scanner.style.display = DisplayStyle.None;
            _scanner.clicked += () => { SoundDesk.PlayClick(); if (!string.IsNullOrEmpty(_scannerTicker)) StockClicked?.Invoke(_scannerTicker); };
            row.Add(_scanner);
            // [任务 04] 目标、风险和新手提示与导航共用一行。
            row.Add(BuildObjectives());
            _tipKey.name = "tip-key";
            Show(_tipKey, false);
            _tipKey.clicked += () =>
            {
                bool opening = _tipBar.style.display == DisplayStyle.None;
                Show(_tipBar, opening);
                if (opening) Desk.Reveal(_tipBar);
            };
            row.Add(_tipKey);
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
            row.Add(Desk.Box("nav-sep"));
            _navMore.name = "nav-more";
            _navMore.clicked += () => Desk.Modal(row, close =>
            {
                var panel = Desk.Box("dialog");
                panel.style.width = 500;
                panel.Add(Desk.Text("更多功能", "section"));
                void Link(string id, string title, Action open)
                {
                    var item = Desk.Action(title, () => { close(); open(); }, "more-link");
                    item.name = "nav-" + id;
                    panel.Add(item);
                }
                Link("save", "存档与读档", () => NavSaveClicked?.Invoke());
                Link("growth", "成长、技能与成就", () => NavGrowthClicked?.Invoke());
                Link("settings", "终端设置与快捷键", () => NavSettingsClicked?.Invoke());
                Link("help", "新手帮助与词典", () => NavHelpClicked?.Invoke());
                panel.Add(Desk.Action("返回", close, "primary"));
                return panel;
            });
            row.Add(_navMore);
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
            // [任务 04/09c] 保持两项操作均可直接点击。
            var controls = Desk.Box("dialog-actions");
            controls.Add(_tipsOff);
            controls.Add(_tipOk);
            _tipBar.Add(controls);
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
            group.Add(QuotePaletteRow());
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
            group = Group("界面布局");
            group.Add(ToggleRow("简洁布局：聚焦价格、图表与下单（Polymarket 风格）", _prefs.SimpleLayout, value => { _prefs.SimpleLayout = value; PrefsChanged?.Invoke(); }));
            group = Group("委托与数量");
            group.Add(ToggleRow("下单前确认（防误触）", _prefs.ConfirmOrders, value => { _prefs.ConfirmOrders = value; PrefsChanged?.Invoke(); }));
            group.Add(ToggleRow("默认市价单", _prefs.DefaultMarket, value => { _prefs.DefaultMarket = value; PrefsChanged?.Invoke(); }));
            group.Add(StepRow("默认手数", _prefs.DefaultLots, 1, 20, value => { _prefs.DefaultLots = value; PrefsChanged?.Invoke(); }, 1));
            group.Add(StepRow("快捷仓位（%）", _prefs.CustomFractionBps / 100, 1, 100, value => { _prefs.CustomFractionBps = value * 100; PrefsChanged?.Invoke(); }, 1));
            group = Group("视听与提醒");
            group.Add(ToggleRow("终端音效（成交 / 新闻 / 警报）", _prefs.SoundEnabled, value => { _prefs.SoundEnabled = value; SoundDesk.Apply(_prefs); if (value) SoundDesk.PlayClick(); PrefsChanged?.Invoke(); }));
            group.Add(StepRow("音效音量（%）", _prefs.SoundVolume, 0, 100, value => { _prefs.SoundVolume = value; SoundDesk.Apply(_prefs); SoundDesk.PlayClick(); PrefsChanged?.Invoke(); }, 10));
            group.Add(ToggleRow("大事件强制 1 倍速", _prefs.ForceEventSpeed, value => { _prefs.ForceEventSpeed = value; PrefsChanged?.Invoke(); }));
            group.Add(ToggleRow("挂单成交时暂停（效率 1 级）", _prefs.PauseOnFill, value => { _prefs.PauseOnFill = value; PrefsChanged?.Invoke(); }));
            group.Add(ToggleRow("持仓重大新闻时暂停（效率 2 级）", _prefs.PauseOnNews, value => { _prefs.PauseOnNews = value; PrefsChanged?.Invoke(); }));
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

        VisualElement QuotePaletteRow()
        {
            var row = Row("setting-line");
            row.Add(new Label("涨跌配色"));
            var red = new Button { name = "red-up", text = "红涨绿跌" };
            var green = new Button { name = "green-up", text = "绿涨红跌" };
            void Render()
            {
                On(red, _prefs.RedUp);
                On(green, !_prefs.RedUp);
            }
            void Select(bool redUp)
            {
                if (_prefs.RedUp == redUp) return;
                _prefs.RedUp = redUp;
                Render();
                PrefsChanged?.Invoke();
            }
            red.clicked += () => Select(true);
            green.clicked += () => Select(false);
            row.Add(red);
            row.Add(green);
            Render();
            return row;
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
            // [任务 03/04] 报价带围绕价格、指标、时钟三个信息组分配空间。
            var bar = new VisualElement();
            bar.AddToClassList("topbar");

            var identity = Col("identity");
            Style(_name, "name");
            Style(_meta, "meta");
            identity.Add(_name);
            identity.Add(_meta);

            var quote = Col("quote-block");
            var quoteTop = Row("quote-top");
            Style(_last, "last");
            Style(_last, "num");
            Style(_regimeBadge, "regime-badge");
            _regimeBadge.style.display = DisplayStyle.None;
            quoteTop.Add(_last);
            quoteTop.Add(_regimeBadge);
            Style(_change, "change");
            Style(_change, "num");
            quote.Add(quoteTop);
            quote.Add(_change);

            var stats = Row("stats");
            stats.Add(Stat("今开", _open));
            stats.Add(Stat("成交量", _volume));
            _volume.RemoveFromClassList("num");
            stats.Add(Stat("昨收", _prev));
            stats.Add(Stat("最高", _high));
            stats.Add(Stat("最低", _low));
            stats.Add(Stat("涨停", _limitUp));
            stats.Add(Stat("跌停", _limitDown));

            var clock = Col("clock-block");
            Style(_date, "clock-date");
            Style(_date, "num");
            Style(_time, "clock-time");
            Style(_time, "num");
            clock.Add(_date);
            clock.Add(_time);

            bar.Add(_back);
            bar.Add(identity);
            bar.Add(_star);
            bar.Add(quote);
            bar.Add(stats);
            bar.Add(clock);
            return bar;
        }

        readonly Label _response = Desk.Text("", "trade-response");
        IVisualElementScheduledItem _responseTimer;
        public void OrderFeedback(string message, bool ok)
        {
            _responseTimer?.Pause();
            _response.text = message;
            _response.style.color = ok ? Desk.Ink : Desk.Amber;
            Show(_response, !string.IsNullOrEmpty(message));
            _responseTimer = _response.schedule.Execute(() => Show(_response, false)).StartingIn(6500);
        }

        VisualElement BuildTicket()
        {
            var card = new VisualElement();
            card.AddToClassList("card");
            card.AddToClassList("ticket");
            // [任务 05] 可用资金、委托输入、确认与持仓信息按操作顺序排列。
            var title = new Label("交易委托");
            title.AddToClassList("card-title");
            card.Add(title);
            card.Add(Kv("可用资金", _spendable));
            _spendable.AddToClassList("ticket-balance");

            // [任务 05] 委托模式与杠杆改为紧凑分段器样式
            var modes = Row("btn-row");
            modes.AddToClassList("segmented-row");
            modes.style.marginTop = 0;
            modes.Add(_market);
            modes.Add(_limitMode);
            modes.Add(_stopLossMode);
            modes.Add(_takeProfitMode);
            card.Add(modes);

            _levRow.AddToClassList("segmented-row");
            _levRow.style.marginTop = 4;
            for (int i = 0; i < _levButtons.Length; i++)
                _levRow.Add(_levButtons[i]);
            card.Add(_levRow);

            // [任务 03/05] 步进键紧贴数量，不再独占一行。
            var fields = Col("entry-fields");
            var quantity = Field("委托数量", _quantity);
            var editor = Row("quantity-spin");
            _quantity.RemoveFromHierarchy();
            _quantity.name = "order-quantity";
            _quantity.AddToClassList("number-input");
            _limit.AddToClassList("number-input");
            editor.Add(_minus);
            editor.Add(_quantity);
            editor.Add(_plus);
            quantity.Add(editor);
            fields.Add(quantity);
            var limitCol = new VisualElement();
            limitCol.AddToClassList("field-col");
            _limitCaption.AddToClassList("field-label");
            _limit.AddToClassList("bare-field");
            limitCol.Add(_limitCaption);
            limitCol.Add(_limit);
            fields.Add(limitCol);
            card.Add(fields);

            var size = Row("btn-row");
            size.AddToClassList("sizing");
            size.Add(_all);
            size.Add(_half);
            size.Add(_third);
            card.Add(size);
            Style(_power, "power");
            card.Add(_power);
            _classicTradeRow = Row("btn-row");
            _classicTradeRow.AddToClassList("directions");
            _classicTradeRow.Add(_buy);
            _classicTradeRow.Add(_sell);
            _classicTradeRow.Add(_short);
            card.Add(_classicTradeRow);
            _sideSeg.style.marginTop = 8;
            _segBuy.clicked += () => PickSide(Side.Buy, false);
            _segSell.clicked += () => PickSide(Side.Sell, false);
            _segShort.clicked += () => PickSide(Side.Sell, true);
            _segBuy.name = "seg-buy";
            _segSell.name = "seg-sell";
            _segShort.name = "seg-short";
            _sideSeg.Add(_segBuy);
            _sideSeg.Add(_segSell);
            _sideSeg.Add(_segShort);
            card.Add(_sideSeg);
            _submitBig.AddToClassList("submit-big");
            _submitBig.AddToClassList("primary");
            _submitBig.name = "submit-big";
            _submitBig.clicked += () => { SoundDesk.PlayClick(); SideSubmitClicked?.Invoke(_ticketSide, _ticketShort); };
            card.Add(_submitBig);
            _response.name = "trade-response";
            Show(_response, false);
            card.Add(_response);
            var roll = Row("btn-row");
            roll.Add(_roll);
            card.Add(roll);
            var extra = Row("btn-row");
            extra.Add(_flatten);
            extra.Add(_cancel);
            _flatten.style.display = DisplayStyle.None;
            card.Add(extra);
            // [任务 05] 持仓区作为次级信息，避免与确认按钮争夺注意力。
            card.Add(Desk.Text("当前持仓", "position-title"));
            card.Add(Kv("持仓数量", _qty));
            card.Add(Kv("其中可卖", _sellable));
            card.Add(Kv("持仓成本", _cost));
            card.Add(Kv("持仓浮盈", _pnl));
            card.Add(_attentionRow);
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
            speeds.Add(_x32);
            _x32.style.display = DisplayStyle.None;
            speeds.Add(_nextEvent);
            speeds.Add(_nextOpen);
            speeds.Add(_toClose);
            _skipWeek.name = "skip-week";
            _toClose.name = "to-close";
            _nextOpen.name = "next-open";
            _x32.name = "speed-32";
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
            // [任务 01] 通知和复盘与普通弹窗使用同一投影。
            Desk.Elevate(dialog);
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
            // [任务 03] 金融键值数字统一启用 .num 对齐
            value.AddToClassList("num");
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
            value.AddToClassList("num");
            box.Add(k);
            box.Add(value);
            return box;
        }

        static VisualElement Row(string cls)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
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
            long bps = Book.QuoteChangeBps(diffUnits, baseUnits);
            long abs = Math.Abs(bps);
            string percent = (abs / 100) + "." + (abs % 100).ToString("00") + "%";
            string sign = bps > 0 ? "+" : (bps < 0 ? "-" : "");
            return diff.ToSignedYuanString() + "  " + sign + percent;
        }
    }
}
