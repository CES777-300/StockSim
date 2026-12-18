using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;
using StockSim.Core;

namespace StockSim.Unity
{
    public sealed partial class MarketSession : MonoBehaviour
    {
        enum Shell
        {
            Market,
            Sector,
            Stock,
            Watch,
            Settings,
            Bank,
            Outlook,
            Career,
            Saves,
            Help,
            News,
            Journal,
            Growth
        }

        GameSimulation _sim;
        CommandQueue _queue;
        MarketView _ui;
        TerminalPrefs _prefs;
        Shell _shell = Shell.Market;
        string _browseExchange = "dongfang";
        string _openSector = "";
        int _speed;
        // 暂停前跑在几档。空格恢复时回到这一档，而不是失忆成 1x。
        int _speedBeforePause = 1;
        float _accumulator;
        bool _minuteChart = true;
        bool _debug;
        bool _priceSeeded;
        int _paintedBars = -1;
        SessionPhase _paintedPhase;
        bool _resident;
        SandboxSettings _sandbox;
        bool _savesPainted;
        HelpBook _help;
        Profile _profile;
        IAchievementService _achievements;
        RunStats _stats;
        int _newsKinds;
        int _sectorCount;
        List<MilestoneText> _achievementText = new List<MilestoneText>();
        List<MilestoneText> _endingText = new List<MilestoneText>();
        string _ending;
        readonly HashSet<string> _endingsThisRun = new HashSet<string>();
        int _seenFills;
        string _tipShowing;
        int _savedDay = -1;
        VisualElement _root;
        DeliveryArcade _arcade;

        public bool ReviewVisible => _ui != null && _ui.ReviewVisible;
        public string ReviewText => _ui == null ? "" : _ui.ReviewText;
        public string LastMessage { get; private set; }
        public string ActiveTicker => _sim == null ? "" : _sim.ActiveTicker;
        public Money Equity => _sim == null ? Money.Zero : _sim.Equity();
        public IReadOnlyList<Book> Books => _sim == null ? new List<Book>() : (IReadOnlyList<Book>)_sim.Books;
        public string ActiveExchange => _sim == null ? "" : _sim.Rules.Id;
        public bool UsingMinuteChart => _minuteChart;
        public int ChartDailyWindow => _prefs == null ? 0 : _prefs.DailyWindow;
        public bool ChartShowsPrevClose => _prefs != null && _prefs.ShowPrevClose;
        public string EarningsText => _sim == null ? "" : _sim.ActiveEarnings;
        public string CareerText { get; private set; }
        public string WatchGroupName => _prefs == null ? TerminalPrefs.DefaultGroup : _prefs.WatchGroup;
        public int WatchGroupCount => _prefs == null ? 0 : _prefs.GroupNames().Length;
        public bool AttentionVisible => _prefs != null && _prefs.ShowAttention;
        public string DifficultyId => _prefs == null ? DifficultyPreset.Standard : DifficultyPreset.Normalize(_prefs.Difficulty);
        /// <summary>外卖跑单小游戏是否开着；开着时行情暂停，由本组件每帧驱动。</summary>
        public bool ArcadeOpen => _arcade != null;
        public DeliveryArcade Arcade => _arcade;
        /// <summary>今天的外卖班次是否已经上过（成绩已记入生涯）。</summary>
        public bool DeliveryDutyDone => _sim != null && _sim.Comeback.DutyDay == _sim.Clock.TradingDayIndex;
        /// <summary>最近一次跑单结算文案（ShiftCommand 的返回）。</summary>
        public string DeliveryShiftReport => _sim == null ? "" : _sim.Comeback.ShiftReport;

        PanelSettings _panel;
        public string StartupError { get; private set; }

        void OnDestroy()
        {
            if (_arcade != null)
            {
                _arcade.Settled -= OnArcadeSettled;
                _arcade.Closed -= OnArcadeClosed;
                _arcade.Close();
                _arcade = null;
            }
            if (_panel != null)
                Destroy(_panel);
        }

        void Awake()
        {
            try
            {
                Initialize();
            }
            catch (Exception error)
            {
                StartupError = "无法进入游戏，请检查游戏文件或选择其他存档。";
                SessionLaunch.RestoreSlot = null;
                SessionLaunch.Sandbox = null;
                Debug.LogException(error);
                gameObject.SetActive(false);
                Destroy(gameObject);
            }
        }

        void Initialize()
        {
            var panel = Instantiate(Resources.Load<PanelSettings>("StockSimPanel"));
            _panel = panel;
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.screenMatchMode = PanelScreenMatchMode.Expand;
            panel.referenceResolution = new Vector2Int(1920, 1080);
            panel.clearColor = true;
            panel.colorClearValue = new Color(0.039f, 0.039f, 0.039f, 1f);
            panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UnityDefaultRuntimeTheme");

            var document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = panel;

            _prefs = TerminalPrefs.Load();
            _profile = ProfileStore.Load();
            string dir = Application.isEditor
                ? Path.Combine(Application.dataPath, "_Project", "Data")
                : Path.Combine(Application.streamingAssetsPath, "StockSim");
            SimConfig config = SimConfig.Load(dir);
            _chapters = config.Chapters;
            string helpPath = Path.Combine(dir, "help.json");
            _help = File.Exists(helpPath) ? HelpBook.Read(JsonValue.ReadFile(helpPath)) : HelpBook.Empty();
            string difficulty = string.IsNullOrEmpty(SessionLaunch.Difficulty)
                ? _prefs.Difficulty
                : SessionLaunch.Difficulty;
            SaveData restore = string.IsNullOrEmpty(SessionLaunch.RestoreSlot) ? null : SaveGame.Read(SessionLaunch.RestoreSlot);
            if (!string.IsNullOrEmpty(SessionLaunch.RestoreSlot) && restore == null)
                throw new InvalidDataException("存档无法读取");
            SessionLaunch.RestoreSlot = null;
            if (restore != null)
            {
                GameSimulation.PrepareConfig(config, restore);
                _prefs.Difficulty = DifficultyPreset.Normalize(restore.Difficulty);
                _resident = restore.Resident;
                _sandbox = restore.Sandbox;
                _sim = GameSimulation.Restore(config, restore);
                _savedDay = _sim.Clock.TradingDayIndex;
            }
            else
            {
                if (!string.IsNullOrEmpty(SessionLaunch.ChapterId))
                {
                    string selected = SessionLaunch.ChapterId;
                    SessionLaunch.ChapterId = null;
                    config.Chapters.Find(c => c.Id == selected).Apply(config);
                }
                // Fresh campaigns vary the case and market. Saves and sandbox preserve their seed.
                if (SessionLaunch.Sandbox == null)
                {
                    var random = new PcgRandom((ulong)DateTime.UtcNow.Ticks);
                    config.Seed = ((ulong)random.NextUInt() << 32) | random.NextUInt();
                }
                config.Investigation = true;
                DifficultyPreset.Apply(config, difficulty);
                _prefs.Difficulty = DifficultyPreset.Normalize(difficulty);
                _resident = SessionLaunch.Resident;
                _sandbox = SessionLaunch.Sandbox;
                SessionLaunch.Sandbox = null;
                if (_sandbox != null)
                {
                    _resident = _sandbox.Resident;
                    _sandbox.Apply(config);
                }
                foreach (KeyValuePair<string, int> pair in _profile.Skills)
                    config.Skills[pair.Key] = pair.Value;
                if (_sandbox == null)
                    _profile.Runs++;
                _sim = GameSimulation.Start(config, _resident);
                _intro = true;
                _savedDay = _sim.Clock.TradingDayIndex;
            }
            if (_sandbox != null)
                _profile = new Profile();
            _achievements = new LocalAchievementService(_profile);
            _stats = restore?.Stats ?? new RunStats { StartDay = config.WarmupDays, PeakEquity = _sim.Equity() };
            if (restore?.Stats != null)
            {
                _endingsThisRun.UnionWith(restore.Endings);
                _seenFills = _sim.TodayFills.Count;
            }
            _newsKinds = config.News == null ? 0 : config.News.Archetypes.Count;
            var sectors = new HashSet<string>();
            for (int i = 0; i < _sim.Books.Count; i++)
                sectors.Add(_sim.Books[i].Rules.Id + "/" + _sim.Books[i].Sector);
            _sectorCount = sectors.Count;
            string milestones = Path.Combine(dir, "milestones.json");
            if (File.Exists(milestones))
            {
                JsonValue root = JsonValue.ReadFile(milestones);
                _achievementText = Milestones.Read(root, "achievements");
                _endingText = Milestones.Read(root, "endings");
            }
            _queue = new CommandQueue();
            _root = document.rootVisualElement;
            _ui = new MarketView(_root);
            // [任务 06b] 从实际报道对象回读原文，不清空收件箱，也不改变选中的品种。
            _ui.Chart.StoryClicked += item =>
            {
                if (item == null || _ui.DialogOpen) return;
                Desk.Modal(_root, close =>
                {
                    var paper = Desk.Box("story-reader");
                    paper.Add(NewsPage.Article(_sim, item, item.IsSocial, Skills.Level(_sim.SkillLevels, Skills.Feel)));
                    var actions = Desk.Box("dialog-actions");
                    actions.Add(Desk.Action("返回图表", close));
                    paper.Add(actions);
                    return paper;
                });
            };
            _ui.Bank.Transact = RunBank;
            _ui.OutlookClicked += () => { _shell = Shell.Outlook; Refresh(true); };
            _ui.TaskClicked += OpenTasks;
            _ui.SettleClicked += ConfirmSettlement;
            _ui.ReviewShowClicked += () => { _hiddenReviewDay = -1; Refresh(true); };
            _ui.ReviewHideClicked += () => { _hiddenReviewDay = _sim.RunDay; Refresh(true); };
            _minuteChart = _prefs.DefaultMinute;
            _speed = _prefs.DefaultSpeed;
            _browseExchange = _sim.Rules.Id;
            _ui.BindPrefs(_prefs);
            _ui.SetSearchSource(_sim.Books);
            _ui.SetChartMode(_minuteChart);
            _ui.SetMarketMode(_prefs.DefaultMarket);
            _ui.SetCustomLabel(_prefs.CustomFractionBps / 100);
            _ui.QuantityText = (_sim.Rules.LotSize * _prefs.DefaultLots).ToString();
            ShowIdentity();
            Wire();
            _ui.Career.RiderDuty = () => OpenRiderDuty();
            Refresh(true);
        }

        void Wire()
        {
            _ui.PauseClicked += () => SetSpeed(0);
            _ui.Speed1Clicked += () => SetSpeed(1);
            _ui.Speed4Clicked += () => SetSpeed(4);
            _ui.Speed16Clicked += () => SetSpeed(16);
            _ui.Speed32Clicked += () => SetSpeed(32);
            _ui.NextEventClicked += SkipToNextEvent;
            _ui.NextOpenClicked += SkipToNextOpen;
            _ui.MinuteClicked += () => SetChart(true);
            _ui.DailyClicked += () => SetChart(false);
            _ui.MarketClicked += () =>
            {
                _ui.SetOrderMode(OrderType.Market);
                Refresh(false);
            };
            _ui.LimitClicked += () =>
            {
                _ui.SetOrderMode(OrderType.Limit);
                Refresh(false);
            };
            _ui.StopLossClicked += () =>
            {
                _ui.SetOrderMode(OrderType.StopLoss);
                Refresh(false);
            };
            _ui.TakeProfitClicked += () =>
            {
                _ui.SetOrderMode(OrderType.TakeProfit);
                Refresh(false);
            };
            Action<string, int> stance = (archetype, value) =>
            {
                _queue.Enqueue(new StoryStanceCommand(archetype, value));
                CommandResult res = _queue.Drain(_sim);
                LastMessage = res.Message;
                if (!res.Ok) SoundDesk.PlayError();
                Refresh(false);
            };
            _ui.StoryStanceClicked += stance;
            _ui.News.StoryStanceClicked += stance;
            _ui.LeverageSelected += lev =>
            {
                void Apply()
                {
                    _queue.Enqueue(new SetLeverageCommand(lev));
                    CommandResult res = _queue.Drain(_sim);
                    LastMessage = res.Message;
                    if (!res.Ok) SoundDesk.PlayError();
                    Refresh(false);
                }
                if (lev >= 5 && lev != _sim.EffectiveLeverage(_sim.Rules))
                {
                    SoundDesk.PlayError();
                    Desk.Modal(_root, close =>
                    {
                        var panel = Desk.Box("dialog");
                        panel.style.width = 480;
                        panel.Add(Desk.Text("高杠杆警告    /    " + lev + " 倍", "headline"));
                        panel.Add(Desk.Text("盈亏按仓位计算，本金只承担保证金。价格波动对本金放大 " + lev + " 倍："
                            + "\n· 反向波动 " + (100m / lev).ToString("0.#") + "% 即亏光保证金"
                            + "\n· 触及维持线将被强制平仓，不给你犹豫的时间"
                            + "\n· 跳空时亏损可能超过保证金并计入负债", "copy"));
                        var row = Desk.Box("btn-row");
                        row.Add(Desk.Action("取消", close));
                        var send = Desk.Action("用 " + lev + " 倍", () => { close(); Apply(); }, "primary");
                        send.name = "leverage-confirm";
                        row.Add(send);
                        panel.Add(row);
                        return panel;
                    });
                    return;
                }
                Apply();
            };
            _ui.FlattenClicked += FlattenPosition;
            _ui.MinusClicked += () => StepQuantity(-_sim.Rules.LotSize);
            _ui.PlusClicked += () => StepQuantity(_sim.Rules.LotSize);
            _ui.AllClicked += () => SetQuantityFraction(1);
            _ui.HalfClicked += () => SetQuantityFraction(2);
            _ui.ThirdClicked += () => SetQuantityBps(_prefs.CustomFractionBps);
            _ui.BuyClicked += () => Submit(Side.Buy);
            _ui.SellClicked += () => Submit(Side.Sell);
            _ui.ShortClicked += () => Submit(Side.Sell, true);
            _ui.QuickSellClicked += QuickSell;
            _ui.SideSubmitClicked += (side, shortSale) => Submit(side, shortSale);
            _ui.RollClicked += () =>
            {
                _queue.Enqueue(new RollContractCommand());
                CommandResult rolled = _queue.Drain(_sim);
                LastMessage = rolled.Message;
                Refresh(true);
            };
            _ui.CancelClicked += CancelNewest;
            _ui.CancelRequested += CancelById;
            _ui.ChartChanged += () => Refresh(true);
            _ui.ResearchClicked += () => RunBank(new ResearchCommand(_sim.ActiveTicker));
            _ui.DismissClicked += () =>
            {
                if (_intro)
                    _intro = false;
                else if (_ending != null)
                {
                    bool over = Milestones.EndsRun(_ending);
                    _ending = null;
                    if (over)
                    {
                        BackToMenu();
                        return;
                    }
                }
                else if (!string.IsNullOrEmpty(_sim.RegulationNotice))
                    _sim.AcknowledgeRegulation();
                else if (!string.IsNullOrEmpty(_sim.CareerNotice))
                    _sim.AcknowledgeCareer();
                else
                {
                    _sim.AcknowledgeAllInbox();
                    _briefing = false;
                }
                Refresh(true);
            };
            _ui.ReviewNextClicked += () => { if (_sim.Finished) BackToMenu(); else SkipToNextOpen(); };
            _ui.JournalClicked += () => { _shell = Shell.Journal; Refresh(true); };
            _ui.NavMarketClicked += () =>
            {
                _shell = Shell.Market;
                Refresh(true);
            };
            _ui.NavWatchClicked += () =>
            {
                _shell = Shell.Watch;
                Refresh(true);
            };
            _ui.NavSettingsClicked += () =>
            {
                _shell = Shell.Settings;
                Refresh(true);
            };
            _ui.NavBankClicked += () =>
            {
                _shell = Shell.Bank;
                Refresh(true);
            };
            _ui.NavCareerClicked += () =>
            {
                _shell = Shell.Career;
                Refresh(true);
            };
            _ui.NavSaveClicked += () =>
            {
                _shell = Shell.Saves;
                _savesPainted = false;
                Refresh(true);
            };
            _ui.NavHelpClicked += () =>
            {
                _shell = Shell.Help;
                Refresh(true);
            };
            _ui.NavNewsClicked += () =>
            {
                _sim.AcknowledgeAllInbox();
                _briefing = false;
                _shell = Shell.News;
                Refresh(true);
            };
            _ui.NavGrowthClicked += () =>
            {
                _shell = Shell.Growth;
                Refresh(true);
            };
            _ui.ToCloseClicked += () => Jump(PlayerJump.Close);
            _ui.SkipWeekClicked += () => Jump(PlayerJump.Week);
            _ui.TipOkClicked += () => DismissTip(false);
            _ui.TipsOffClicked += () => DismissTip(true);
            _ui.SectorClicked += sector =>
            {
                _openSector = sector;
                _shell = Shell.Sector;
                Refresh(true);
            };
            _ui.ExchangeClicked += id =>
            {
                _browseExchange = id;
                _shell = Shell.Market;
                Refresh(true);
            };
            _ui.StockClicked += ticker => _ui.ConfirmSwitch(_sim, ticker, OpenStock);
            _ui.TradeClicked += () =>
            {
                if (_shell == Shell.Stock) return;
                _shell = Shell.Stock;
                ShowIdentity();
                Refresh(true);
            };
            _ui.BackClicked += () =>
            {
                _shell = string.IsNullOrEmpty(_openSector) ? Shell.Market : Shell.Sector;
                Refresh(true);
            };
            _ui.StarClicked += () =>
            {
                _prefs.ToggleWatch(_sim.ActiveTicker);
                _ui.RefreshTerminal(_sim);
                _prefs.Save();
                LastMessage = _prefs.Watching(_sim.ActiveTicker) ? "已加入自选" : "已移出自选";
                Refresh(false);
            };
            _ui.WatchGroupClicked += group =>
            {
                _prefs.WatchGroup = group;
                _prefs.Save();
                Refresh(true);
            };
            _ui.AddWatchGroupClicked += () => _ui.AskGroupName(_prefs, name =>
            {
                _prefs.AddGroup(name);
                _prefs.Save();
                LastMessage = "已新建 " + _prefs.WatchGroup;
                Refresh(true);
            });
            _ui.PrefsChanged += () =>
            {
                _prefs.Save();
                _ui.ApplyLive(_prefs);
                Refresh(true);
            };
        }

        void OpenStock(string ticker)
        {
            _queue.Enqueue(new SwitchStockCommand(ticker));
            CommandResult result = _queue.Drain(_sim);
            LastMessage = result.Message;
            if (!result.Ok)
            {
                Refresh(true);
                return;
            }
            bool entering = _shell != Shell.Stock;
            _priceSeeded = false;
            _shell = Shell.Stock;
            _ui.OrderFeedback("", true);
            IReadOnlyList<Book> books = _sim.Books;
            for (int i = 0; i < books.Count; i++)
            {
                if (books[i].Ticker != ticker)
                    continue;
                _openSector = books[i].Sector;
                _browseExchange = books[i].Rules.Id;
                break;
            }
            ShowIdentity();
            _ui.QuantityText = (_sim.Rules.LotSize * _prefs.DefaultLots).ToString();
            if (entering && _prefs.AutoResume && _speed == 0)
                _speed = _prefs.DefaultSpeed < 1 ? 1 : _prefs.DefaultSpeed;
            Refresh(true);
        }

        float _nextListRefresh;
        void Update()
        {
            if (_sim == null || _ui == null)
                return;

            // 跑单小游戏自己读键盘、按真实时间推进；期间行情完全暂停。
            if (_arcade != null)
            {
                _arcade.Tick(Time.unscaledDeltaTime);
                return;
            }

            if (_ui.DialogOpen) return;
            if (Input.GetKeyDown(KeyCode.F1))
                _debug = !_debug;
            bool blocked = PausedByPage;
            if (!blocked && !_ui.IsTyping)
            {
                if (_shell == Shell.Stock && _ui.MaxChart && Input.GetKeyDown(KeyCode.Escape))
                    _ui.RestoreChart();
                // [任务 05] 解除放大看图模式时对 B/S/X 下单撤单热键的禁用限制
                else if (_shell == Shell.Stock && Input.GetKeyDown(_prefs.BuyKey))
                    Submit(Side.Buy);
                else if (_shell == Shell.Stock && Input.GetKeyDown(_prefs.SellKey))
                    Submit(Side.Sell);
                else if (_shell == Shell.Stock && Input.GetKeyDown(_prefs.CancelKey))
                    CancelNewest();
                else if (Input.GetKeyDown(_prefs.PauseKey))
                    SetSpeed(_speed == 0 ? _speedBeforePause : 0);
                else if (Input.GetKeyDown(_prefs.NextEventKey))
                    SkipToNextEvent();
                else if (Input.GetKeyDown(_prefs.NextOpenKey))
                    SkipToNextOpen();
            }

            int speed = blocked ? 0 : _speed;
            if (_sim.Phase == SessionPhase.Review)
                speed = 0;
            else if (_prefs.ForceEventSpeed && _sim.ShouldForceNormalSpeed && speed > 1)
                speed = 1;

            _accumulator += Time.unscaledDeltaTime * speed;
            int guard = 0;
            while (speed > 0 && _accumulator >= 1f && guard++ < 64 && _sim.Phase == SessionPhase.Trading)
            {
                _accumulator -= 1f;
                int fills = _sim.TodayFills.Count;
                int news = _sim.Inbox.Count;
                if (!_sim.PlayerTick()) break;
                CheckBriefing();
                if (DeskPause(fills, news) || _sim.PlayerBlocked)
                {
                    _speed = 0;
                    _accumulator = 0;
                    break;
                }
                if (PausedByPage) break;
            }
            if (_sim.Phase == SessionPhase.Review)
                _accumulator = 0f;

            if (_sim.Career.GameOver && _ending == null)
            {
                if (_sandbox == null)
                    Progress();
                else
                    _ending = Milestones.Ending(_sim, _stats, _endingsThisRun);
            }
            if (_sim.Clock.TradingDayIndex != _savedDay)
            {
                Progress();
                AutoSave();
            }
            bool structural = _paintedBars != _sim.TodayMinutes.Count || _paintedPhase != _sim.Phase;
            bool listing = _shell == Shell.Market || _shell == Shell.Sector || _shell == Shell.Watch || _shell == Shell.News;
            // 列表页纯节流，0.25s 一次结构刷新。行情行已对象池化，按钮实例不再被重建销毁，
            // 点击不丢，以前“按住鼠标冻结列表”的怪招就此退役。
            if (listing && _sim.Phase == SessionPhase.Trading && structural)
            {
                if (Time.unscaledTime < _nextListRefresh)
                    structural = false;
                else
                    _nextListRefresh = Time.unscaledTime + 0.25f;
            }
            Refresh(structural);
        }

        bool PausedByPage => _sim.PlayerBlocked || _shell == Shell.Outlook || _arcade != null || _ui.DialogOpen || _intro || _ending != null || _shell == Shell.Saves || _shell == Shell.Settings || _shell == Shell.Help || _shell == Shell.Journal || _shell == Shell.Bank || _shell == Shell.Career ||
            !string.IsNullOrEmpty(_sim.RegulationNotice) || !string.IsNullOrEmpty(_sim.CareerNotice) ||
            (!_prefs.MuteNews && _briefing && _sim.Inbox.Count > 0);

        int AverageChangeBps()
        {
            IReadOnlyList<Book> books = _sim.Books;
            if (books.Count == 0)
                return 0;
            long sum = 0;
            for (int i = 0; i < books.Count; i++)
                sum += books[i].ChangeBps();
            return (int)(sum / books.Count);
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

        void ShowIdentity()
        {
            string sector = "";
            IReadOnlyList<Book> books = _sim.Books;
            for (int i = 0; i < books.Count; i++)
            {
                if (books[i].Ticker == _sim.ActiveTicker)
                {
                    sector = books[i].Sector;
                    break;
                }
            }
            _ui.SetIdentity(_sim.Company.Name, _sim.ActiveTicker + " · " + sector, _sim.Rules.Name);
        }

        public CommandResult SubmitMarket(Side side, int quantity)
        {
            _ui.SetMarketMode(true);
            _ui.QuantityText = quantity.ToString();
            // 程序化入口（测试、委托推进）不弹确认窗，确认只拦真人误触。
            return Submit(side, confirm: false);
        }

        public void RunToReview() => Jump(PlayerJump.Close);

        public bool GoToNextOpen()
        {
            int day = _sim.RunDay;
            SkipToNextOpen();
            return _sim.RunDay > day;
        }

        public void ShowMarketBoard(string exchangeId)
        {
            if (!string.IsNullOrEmpty(exchangeId))
                _browseExchange = exchangeId;
            _shell = Shell.Market;
            Refresh(true);
        }

        public void ShowSectorBoard(string sector)
        {
            _openSector = sector;
            _shell = Shell.Sector;
            Refresh(true);
        }

        public CommandResult ShowStockBoard(string ticker)
        {
            OpenStock(ticker);
            if (_sim.ActiveTicker != ticker)
                return CommandResult.Fail(LastMessage);
            return CommandResult.Success(LastMessage);
        }

        public void ShowMinuteChart()
        {
            SetChart(true);
        }

        public void ShowDailyChart()
        {
            SetChart(false);
        }

        public void ShowSettingsBoard()
        {
            _shell = Shell.Settings;
            Refresh(true);
        }

        public void SaveTo(string slot)
        {
            try
            {
                SaveGame.Write(slot, CaptureSave());
                LastMessage = "已存到" + SaveGame.Label(slot);
            }
            catch (System.Exception error)
            {
                LastMessage = "存档失败：" + error.Message;
                Debug.LogWarning(LastMessage);
            }
            _savesPainted = false;
            Refresh(true);
        }

        public void LoadFrom(string slot)
        {
            if (SaveGame.Read(slot) == null)
            {
                LastMessage = SaveGame.Label(slot) + "是空的";
                Refresh(false);
                return;
            }
            SessionLaunch.RestoreSlot = slot;
            var next = new GameObject("Market").AddComponent<MarketSession>();
            if (next.StartupError != null)
            {
                LastMessage = next.StartupError;
                Refresh(false);
                return;
            }
            Destroy(gameObject);
        }

        SaveData CaptureSave()
        {
            SaveData save = _sim.Capture(DifficultyId, _resident, SaveGame.Now());
            save.Sandbox = _sandbox;
            save.Stats = _stats;
            save.Endings.UnionWith(_endingsThisRun);
            return save;
        }

        void AutoSave()
        {
            _savedDay = _sim.Clock.TradingDayIndex;
            if (!SessionLaunch.AutoSave)
                return;
            if (_sim.Career != null && _sim.Career.GameOver)
                return;
            try
            {
                SaveGame.Write(SaveGame.Auto, CaptureSave());
            }
            catch (System.Exception error)
            {
                LastMessage = "自动存档失败：" + error.Message;
                Debug.LogWarning(LastMessage);
            }
        }

        int _progressDay = -1;
        bool _intro;
        List<Scenario> _chapters;
        bool _chapterRecorded;

        /// <summary>
        /// 每个新交易日记一次成长：经验、图鉴、破产博物馆、成就、结局。只在开局之后的交易日算。
        /// </summary>
        void Progress()
        {
            int day = _sim.Clock.TradingDayIndex;
            // 沙盒局不计成长：本金和规则都是自己定的。
            if ((day == _progressDay && !_sim.Career.GameOver) || _stats == null || _sandbox != null)
                return;
            _progressDay = day;
            bool wasBankrupt = _stats.EverBankrupt;
            bool wasJailed = _stats.EverJailed;
            bool wasLiquidated = _stats.EverLiquidated;
            _stats.Observe(_sim);
            if (!_sim.Imprisoned && !_sim.Career.GameOver)
                _profile.Xp += 2;
            if (!wasBankrupt && _stats.EverBankrupt)
            {
                Exhibit("破产");
                SoundDesk.PlayAlert();
            }
            if (!wasJailed && _stats.EverJailed)
            {
                Exhibit("入狱");
                SoundDesk.PlayAlert();
            }
            if (!wasLiquidated && _stats.EverLiquidated)
            {
                Exhibit("强平");
                SoundDesk.PlayAlert();
            }

            List<string> unlocked = Milestones.Achieved(_sim, _stats, _profile);
            if (unlocked.Count > 0)
                SoundDesk.PlayFanfare();
            for (int i = 0; i < unlocked.Count; i++)
            {
                _achievements.Unlock(unlocked[i]);
                _profile.Xp += 30;
                LastMessage = "解锁成就：" + MilestoneName(_achievementText, unlocked[i]);
            }

            string ending = Milestones.Ending(_sim, _stats, _endingsThisRun);
            if (ending != null)
            {
                _endingsThisRun.Add(ending);
                _profile.Endings.Add(ending);
                _profile.Xp += 300;
                _ending = ending;
                SetSpeed(0);
            }
            _ui.Growth.Invalidate();
            SaveProfile();
        }

        /// <summary>章节通关进档案：记录通关、结算跨局成就（编年史/题材通/大满贯）和「市场史官」结局。每个章节日结只记一次。</summary>
        void RecordChapterClear()
        {
            if (_chapterRecorded || _sandbox != null || _sim.Chapter == null || !_sim.Finished || !_sim.ReachedTarget)
                return;
            _chapterRecorded = true;
            _profile.ChaptersCleared.Add(_sim.Chapter.Id);
            _profile.Xp += 100;
            List<string> hits = Milestones.ChapterAchieved(_profile, _chapters);
            if (hits.Count > 0)
                SoundDesk.PlayFanfare();
            for (int i = 0; i < hits.Count; i++)
            {
                _achievements.Unlock(hits[i]);
                _profile.Xp += 30;
                LastMessage = "解锁成就：" + MilestoneName(_achievementText, hits[i]);
            }
            string ending = Milestones.Ending(_sim, _stats, _endingsThisRun, Milestones.AllChaptersCleared(_profile, _chapters));
            if (ending != null)
            {
                _endingsThisRun.Add(ending);
                _profile.Endings.Add(ending);
                _profile.Xp += 300;
                _ending = ending;
                SetSpeed(0);
            }
            SaveProfile();
        }

        void Exhibit(string kind)
        {
            _profile.Museum.Add(new MuseumEntry
            {
                Kind = kind,
                GameDate = _sim.Clock.Date.ToString(),
                RealDate = SaveGame.Now(),
                Peak = EarningsCalendar.Big(_stats.PeakEquity),
                Lesson = _sim.Career.CurrentLesson == null ? "" : _sim.Career.CurrentLesson.Text
            });
            _profile.Xp += 100;
        }

        string EndingText()
        {
            for (int i = 0; i < _endingText.Count; i++)
            {
                if (_endingText[i].Id == _ending)
                    return "结局 · " + _endingText[i].Name + "\n" + _endingText[i].Text
                        + (Milestones.EndsRun(_ending) ? "\n\n点「知道了」回到主菜单。" : "\n\n可以继续玩下去。");
            }
            return "结局 · " + _ending;
        }

        static string MilestoneName(List<MilestoneText> list, string id)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Id == id)
                    return list[i].Name;
            }
            return id;
        }

        void SaveAndReturn()
        {
            try
            {
                SaveGame.Write(SaveGame.Auto, CaptureSave());
            }
            catch (System.Exception error)
            {
                LastMessage = "未能保存，已留在本局：" + error.Message;
                Refresh(false);
                return;
            }
            BackToMenu();
        }

        void BackToMenu()
        {
            SaveProfile();
            new GameObject("FrontDoor").AddComponent<FrontDoor>();
            Destroy(gameObject);
        }

        void SaveProfile()
        {
            if (_sandbox == null)
                ProfileStore.Save(_profile);
        }

        void RaiseSkill(string skill)
        {
            if (_sandbox != null)
            {
                LastMessage = "沙盒模式不记录生涯成长";
                Refresh(false);
                return;
            }
            if (_profile.Raise(skill))
            {
                LastMessage = Skills.Name(skill) + " 升到 " + Skills.Level(_profile.Skills, skill) + " 级，下一局生效";
                SaveProfile();
            }
            _ui.Growth.Invalidate();
            Refresh(true);
        }

        void OnApplicationQuit()
        {
            if (StartupError != null)
                return;
            SaveProfile();
            if (_sim != null)
                AutoSave();
        }

        public void ShowCareerBoard()
        {
            _shell = Shell.Career;
            Refresh(true);
        }

        /// <summary>
        /// 外卖骑手「开始执勤」：打开 2D 跑单小游戏。跑单期间行情暂停；结束后把成绩与实收以
        /// ShiftCommand("rider", score, incomeUnits) 交给 Core，跑单飘字是真钱，收盘结算到账。
        /// </summary>
        public bool OpenRiderDuty()
        {
            if (_arcade != null)
                return true;
            if (_sim == null || _ui == null)
                return false;
            if (_sim.Hardcore)
            {
                LastMessage = "硬核模式没有打工";
                Refresh(true);
                return false;
            }
            if (_sim.Imprisoned)
            {
                LastMessage = "服刑期间不能跑单";
                Refresh(true);
                return false;
            }
            if (_sim.Phase != SessionPhase.Trading)
            {
                LastMessage = "收盘后不能再跑单，下一个交易日开盘再来";
                Refresh(true);
                return false;
            }
            if (_sim.Comeback.Job == null || _sim.Comeback.Job.Id != "rider")
            {
                LastMessage = "现在没有外卖骑手的岗位";
                Refresh(true);
                return false;
            }
            if (_sim.Comeback.DutyDay == _sim.Clock.TradingDayIndex)
            {
                LastMessage = "今天的班已经上过了";
                Refresh(true);
                return false;
            }
            _speed = 0;
            ulong seed = MarketBooks.MixSeed(_sim.Seed, "rider") ^ ((ulong)_sim.Clock.TradingDayIndex * 0x9E3779B97F4A7C15UL);
            _arcade = new DeliveryArcade(_root, true, seed);
            _arcade.Settled += OnArcadeSettled;
            _arcade.Closed += OnArcadeClosed;
            LastMessage = "开始跑单，送完这一班再回来看盘";
            Refresh(true);
            return true;
        }

        /// <summary>测试用入口：与生涯页点「开始执勤」等价。</summary>
        public bool OpenRiderDutyForTest()
        {
            ShowCareerBoard();
            return OpenRiderDuty();
        }

        void OnArcadeSettled(DeliveryResult result)
        {
            if (_arcade == null || _sim == null)
                return;
            CommandResult settled = RunBank(new ShiftCommand("rider", result.Score, result.IncomeUnits));
            _ui.Career.Invalidate();
            _arcade.ShowReport(settled.Message);
            LastMessage = settled.Message;
            Refresh(true);
        }

        void OnArcadeClosed()
        {
            if (_arcade != null)
            {
                _arcade.Settled -= OnArcadeSettled;
                _arcade.Closed -= OnArcadeClosed;
            }
            _arcade = null;
            _ui.Career.Invalidate();
            Refresh(true);
        }

        public void ShowBankBoard()
        {
            _shell = Shell.Bank;
            Refresh(true);
        }

        public CommandResult RunBank(ICommand command)
        {
            _queue.Enqueue(command);
            CommandResult result = _queue.Drain(_sim);
            LastMessage = result.Message;
            if (_sandbox == null && result.Ok && command is ResearchCommand research)
            {
                _stats.Researches++;
                _profile.Researched.Add(research.Ticker);
                _profile.Xp += 5;
            }
            if (result.Ok && (command is BuyAssetCommand || command is SellAssetCommand))
            {
                SoundDesk.PlayProfit();
                _ui.ShowJuice(result.Message, true);
            }
            if (result.Ok && command is ServeSentenceCommand)
                Progress();
            _ui.Bank.Invalidate();
            if (result.Ok && (command is VerdictCommand || command is VaultCommand || command is CareerActionCommand))
                AutoSave();
            _ui.Outlook.Invalidate();
            _ui.Career.Invalidate();
            Refresh(true);
            return result;
        }

        public void ShowWatchBoard()
        {
            _shell = Shell.Watch;
            Refresh(true);
        }

        public void AddWatchGroupForTest()
        {
            _prefs.AddGroup(_prefs.NextGroupName());
            _prefs.Save();
            Refresh(true);
        }

        public void ToggleStarForTest()
        {
            _prefs.ToggleWatch(_sim.ActiveTicker);
            _prefs.Save();
            LastMessage = _prefs.Watching(_sim.ActiveTicker) ? "已加入自选" : "已移出自选";
            Refresh(false);
        }

        public void SetShowAttention(bool visible)
        {
            _prefs.ShowAttention = visible;
            _prefs.Save();
            Refresh(true);
        }

        public void ApplyDailyChartPrefs(int window, bool showPrevClose)
        {
            if (window <= 60)
                window = 60;
            else if (window <= 90)
                window = 90;
            else
                window = 120;
            _prefs.DailyWindow = window;
            _prefs.ShowPrevClose = showPrevClose;
            _prefs.Save();
            _ui.ApplyLive(_prefs);
            Refresh(true);
        }

        CommandResult Submit(Side side, bool shortSale = false, bool confirm = true)
        {
            if (!int.TryParse(_ui.QuantityText, out int quantity))
            {
                LastMessage = "数量不是整数";
                Refresh(false);
                _ui.OrderFeedback(LastMessage, false);
                return CommandResult.Fail(LastMessage);
            }

            if (side == Side.Sell && _ui.OrderMode == OrderType.Market && (shortSale ? _sim.Account.Position.Quantity > 0
                : quantity > _sim.Account.Position.AvailableToSell))
            {
                LastMessage = shortSale ? "仍有多头持仓" : "可卖数量不足，卖出不会自动开空";
                SoundDesk.PlayError();
                Refresh(false);
                _ui.OrderFeedback(LastMessage, false);
                return CommandResult.Fail(LastMessage);
            }
            if (side == Side.Sell && _ui.OrderMode == OrderType.Limit && (shortSale ? _sim.Account.Position.Quantity > 0
                : quantity > _sim.Account.Position.AvailableToSell))
            {
                LastMessage = shortSale ? "仍有多头持仓" : "可卖数量不足，卖出不会自动开空";
                SoundDesk.PlayError();
                Refresh(false);
                _ui.OrderFeedback(LastMessage, false);
                return CommandResult.Fail(LastMessage);
            }
            long limitUnits = 0;
            if (!_ui.IsMarket && (!TryParseYuan(_ui.LimitText, out limitUnits) || limitUnits <= 0))
            {
                LastMessage = "价格格式应为 12.34";
                SoundDesk.PlayError();
                Refresh(false);
                _ui.OrderFeedback(LastMessage, false);
                return CommandResult.Fail(LastMessage);
            }

            if (confirm && _prefs.ConfirmOrders)
            {
                ConfirmOrder(side, shortSale, quantity, limitUnits);
                return CommandResult.Success("等待确认");
            }
            return ExecuteOrder(side, shortSale, quantity, limitUnits);
        }

        // 下单前的最后一道人工闸门：把方向、数量、价格和估算金额摆出来，确认才进撮合队列。
        void ConfirmOrder(Side side, bool shortSale, int quantity, long limitUnits)
        {
            string action = shortSale ? "卖出开空" : side == Side.Buy ? "买入" : "卖出";
            Money last = _sim.Market.Prices.Last;
            Money price = _ui.IsMarket ? last : Money.FromUnits(limitUnits);
            string mode = _ui.IsMarket ? "市价" : "限价 " + price.ToYuanString() + " 元";
            Money amount = Money.FromUnits(price.Units * quantity);
            Desk.Modal(_root, close =>
            {
                var panel = Desk.Box("dialog");
                panel.style.width = 480;
                panel.Add(Desk.Text("委托确认", "headline"));
                panel.Add(Desk.Text(action + "  " + _sim.Company.Name + "  " + _sim.ActiveTicker
                    + "\n数量  " + quantity + " 股      " + mode
                    + "\n约 " + amount.ToYuanString() + " 元" + (_ui.IsMarket ? "（按现价估算，以实际成交为准）" : ""), "copy"));
                // [任务 09c] 委托确认弹窗按钮紧凑右对齐
                var row = Desk.Box("dialog-actions");
                row.Add(Desk.Action("返回", close));
                var send = Desk.Action("确认下单", () => { close(); ExecuteOrder(side, shortSale, quantity, limitUnits); }, "primary");
                send.name = "order-confirm-submit";
                row.Add(send);
                panel.Add(row);
                return panel;
            });
        }

        CommandResult ExecuteOrder(Side side, bool shortSale, int quantity, long limitUnits)
        {
            int before = _sim.TodayFills.Count;
            var command = new PlaceOrderCommand(side, _ui.OrderMode, quantity, limitUnits);
            _queue.Enqueue(command);
            CommandResult result = _queue.Drain(_sim);
            LastMessage = result.Message;
            if (result.Ok)
            {
                var fill = _sim.TodayFills.Count > before ? _sim.TodayFills[_sim.TodayFills.Count - 1] : null;
                if (fill != null && fill.ClosedPnl.HasValue)
                {
                    Money net = fill.ClosedPnl.Value;
                    LastMessage = fill.Ticker + "    平仓 " + fill.Quantity + " 股    净损益 " + net.ToSignedYuanString() +
                        " 元，已扣费用 " + (fill.OpeningFee + fill.Fee).ToYuanString() + " 元";
                    if (net.Units > 0) SoundDesk.PlayProfit(); else SoundDesk.PlaySell();
                }
                else
                {
                    if (side == Side.Buy) SoundDesk.PlayBuy();
                    else SoundDesk.PlaySell();
                }
            }
            else
            {
                SoundDesk.PlayError();
            }
            _ui.OrderFeedback(LastMessage, result.Ok);
            Refresh(true);
            return result;
        }

        /// <summary>持仓行「卖出」：切到该品种、市价、填入全部可卖数量，走正常下单确认。</summary>
        void QuickSell(string ticker)
        {
            if (ticker != _sim.ActiveTicker)
            {
                _queue.Enqueue(new SwitchStockCommand(ticker));
                CommandResult switched = _queue.Drain(_sim);
                if (!switched.Ok)
                {
                    LastMessage = switched.Message;
                    SoundDesk.PlayError();
                    Refresh(true);
                    return;
                }
                _priceSeeded = false;
            }
            var pos = _sim.PositionSnapshot(ticker);
            if (pos.AvailableToSell <= 0)
            {
                LastMessage = ticker + " 当前没有可卖数量（当日买入次日才可卖）";
                SoundDesk.PlayError();
                Refresh(true);
                return;
            }
            _ui.SetMarketMode(true);
            _ui.QuantityText = pos.AvailableToSell.ToString();
            Submit(Side.Sell);
        }

        void FlattenPosition()
        {
            var pos = _sim.Account.Position;
            if (pos.Quantity == 0)
            {
                LastMessage = "当前品种无持仓";
                SoundDesk.PlayError();
                Refresh(false);
                return;
            }
            Side closeSide = pos.Quantity > 0 ? Side.Sell : Side.Buy;
            int qty = pos.Quantity > 0 ? pos.AvailableToSell : -pos.Quantity;
            if (qty <= 0)
            {
                LastMessage = "T+1 锁仓中，今日无可平仓位";
                SoundDesk.PlayError();
                Refresh(false);
                return;
            }
            if (_prefs.ConfirmOrders)
            {
                Money estimate = Money.FromUnits(_sim.Market.Prices.Last.Units * qty);
                Desk.Modal(_root, close =>
                {
                    var panel = Desk.Box("dialog");
                    panel.style.width = 480;
                    panel.Add(Desk.Text("一键平仓确认", "headline"));
                    panel.Add(Desk.Text((closeSide == Side.Sell ? "卖出" : "买回") + "  " + _sim.Company.Name + "  "
                        + _sim.ActiveTicker + "\n数量  " + qty + " 股      市价"
                        + "\n约 " + estimate.ToYuanString() + " 元（按现价估算，以实际成交为准）", "copy"));
                    var row = Desk.Box("btn-row");
                    row.Add(Desk.Action("返回", close));
                    var send = Desk.Action("确认平仓", () => { close(); FlattenNow(closeSide, qty); }, "primary");
                    send.name = "order-confirm-submit";
                    row.Add(send);
                    panel.Add(row);
                    return panel;
                });
                return;
            }
            FlattenNow(closeSide, qty);
        }

        void FlattenNow(Side closeSide, int qty)
        {
            _queue.Enqueue(new PlaceOrderCommand(closeSide, OrderType.Market, qty, 0));
            CommandResult res = _queue.Drain(_sim);
            LastMessage = res.Message;
            if (res.Ok) SoundDesk.PlaySell(); else SoundDesk.PlayError();
            Refresh(true);
        }

        void StepQuantity(int delta)
        {
            int.TryParse(_ui.QuantityText, out int quantity);
            int lot = _sim.Rules.LotSize;
            quantity += delta;
            if (quantity < 0)
                quantity = 0;
            quantity = quantity / lot * lot;
            _ui.QuantityText = quantity.ToString();
            Refresh(false);
        }

        void SetQuantityFraction(int divisor)
        {
            if (divisor < 1)
                divisor = 1;
            SetQuantityBps(10000 / divisor);
        }

        void SetQuantityBps(int bps)
        {
            if (bps < 1)
                bps = 1;
            if (bps > 10000)
                bps = 10000;
            int lot = _sim.Rules.LotSize;
            int shares = (int)((long)MaxBuyShares() * bps / 10000L) / lot * lot;
            _ui.QuantityText = shares.ToString();
            Refresh(false);
        }

        /// <summary>合规技能（1/2/3 级分层）：明日预估、平静降档天数、立案倒计时与红线提醒。</summary>
        string ComplianceHint()
        {
            int lv = Skills.Level(_sim.SkillLevels, Skills.Compliance);
            if (lv < 1 || _sim.Regulation == null || _sim.Imprisoned)
                return "";
            RegulationRules rules = _sim.Regulation.Rules;
            int attention = _sim.Regulation.Attention;
            string hint = "";
            if (_sim.NationalTeamActive)
                hint += " · 平准基金护盘中";
            if (lv >= 2)
            {
                int[] steps = { rules.InvestigationAttention, rules.ShortRestrictedAttention, rules.InquiryAttention, rules.WindowGuidanceAttention };
                for (int i = 0; i < steps.Length; i++)
                {
                    if (attention < steps[i])
                        continue;
                    int decay = Mathf.Max(1, rules.CalmDecay);
                    int days = (attention - steps[i]) / decay + 1;
                    hint += " · 平静 " + days + " 天可降到 " + steps[i] + " 以下";
                    break;
                }
            }
            else if (attention >= rules.WindowGuidanceAttention)
            {
                hint += " · 持续空仓明日将上调关注";
            }
            if (lv >= 3 && _sim.Regulation.CountdownActive)
                hint += " · 立案红线剩余 " + _sim.Regulation.CountdownDaysRemaining + " 天";
            return hint;
        }

        /// <summary>做空进阶（1/2/3 级分层）：精确占比（修复净值/流通盘混用Bug）、实时强平预警价、逼空风险雷达。</summary>
        string ShortHint(Book book)
        {
            int lv = Skills.Level(_sim.SkillLevels, Skills.ShortCraft);
            if (lv < 1 || book == null || book.Ticker != _sim.ActiveTicker)
                return "";
            var pos = _sim.Account.Position;
            int shortShares = -pos.Quantity;
            string line = "";
            if (shortShares > 0 && book.FloatShares > 0)
            {
                long floatBps = shortShares * 10000L / book.FloatShares;
                long shortVal = book.Engine.Prices.Last.Units * shortShares;
                long eqUnits = Math.Max(1L, _sim.Equity().Units);
                long eqBps = shortVal * 10000L / eqUnits;
                line += "\n空头：占流通盘 " + (floatBps / 100) + "." + (floatBps % 100).ToString("00") + "% / 占净值 "
                    + (eqBps / 100) + "." + (eqBps % 100).ToString("00") + "%";
                if (book.Rules.Id == "dongfang" && _sim.Regulation != null)
                    line += "（流通盘超 " + (_sim.Regulation.Rules.ScoreExemptBps / 100) + "% 涨关注，净值超 "
                        + (_sim.Regulation.Rules.LargeShortBps / 100) + "% 算大额空单）";
                if (lv >= 2 && pos.MarginUnits > 0)
                {
                    long liqUnits = (pos.CostUnits + pos.MarginUnits / 2L) / shortShares;
                    line += "\n强平预警价：涨至 " + Money.FromUnits(liqUnits).ToYuanString() + " 元触发强制平仓";
                }
            }
            else if (pos.Quantity > 0 && pos.MarginUnits > 0 && lv >= 2)
            {
                long liqUnits = Math.Max(0L, (pos.CostUnits - pos.MarginUnits / 2L) / pos.Quantity);
                line += "\n杠杆多头强平预警价：跌破 " + Money.FromUnits(liqUnits).ToYuanString() + " 元触发强平";
            }
            else
            {
                line += "\n空头：当前无空单。";
            }
            if (lv >= 3 && book.Drivers != null && book.Drivers.SqueezeScore > 0)
                line += "\n逼空雷达：拥挤风险 " + book.Drivers.SqueezeScore + "/100（谨慎追空）";
            return line;
        }

        /// <summary>新成交记进图鉴和本局统计。</summary>
        void TrackFills()
        {
            int fills = _sim.TodayFills.Count;
            if (fills < _seenFills)
                _seenFills = 0;
            if (fills == _seenFills)
                return;
            _stats.Fills += fills - _seenFills;
            _seenFills = fills;
            _stats.TradedExchanges.Add(_sim.Rules.Id);
            if (_sandbox != null)
                return;
            _profile.Exchanges.Add(_sim.Rules.Id);
            Book book = _sim.FindBook(_sim.ActiveTicker);
            if (book != null)
                _profile.Sectors.Add(book.Rules.Id + "/" + book.Sector);
        }

        string CompanyText(Book book)
        {
            if (book == null)
                return "";
            var text = new StringBuilder();
            string story = _sim.StoryTitle(book.Ticker);
            if (story.Length > 0)
                text.Append("主线：").Append(story).Append('\n');
            for (int i = 0; i < book.People.Count; i++)
            {
                Executive person = book.People[i];
                text.Append(person.Position).Append("  ").Append(person.Name).Append("  诚信 ");
                text.Append(person.TryGetIntegrity(out int integrity) ? integrity.ToString() : "未知");
                text.Append('\n');
            }
            if (book.Board == "coin")
                text.Append("加密项目没有季报，调研看的是链上资金和合理价。\n");
            else if (book.Board == "future")
                text.Append("大宗商品没有季报，调研看的是库存、天气和合理价。\n");
            text.Append(GameSimulation.Describe(book));
            text.Append(ShortHint(book));
            return text.ToString();
        }

        bool _briefing;
        NewsEvent _lastNotice;
        int _briefingDay = -1;

        void CheckBriefing()
        {
            int day = _sim.Clock.TradingDayIndex;
            bool morning = day != _briefingDay;
            _briefingDay = day;
            if (_sim.Inbox.Count == 0) return;
            var latest = _sim.Inbox[_sim.Inbox.Count - 1];
            if (_lastNotice != latest)
            {
                _lastNotice = latest;
                if (_sandbox == null && !string.IsNullOrEmpty(latest.ArchetypeId))
                    _profile.NewsKinds.Add(latest.ArchetypeId);
                if (latest.Major || latest.IsSocial || latest.Ticker == _sim.ActiveTicker)
                {
                    _briefing = true;
                    SoundDesk.PlayNews();
                }
            }
            if (morning) _briefing = true;
        }

        const string TipKey = "stocksim.tip.";
        const string TipsOffKey = "stocksim.tips.off";

        /// <summary>按当前页面和局面挑一条还没看过的提示。一次只显示一条。</summary>
        Shell _tipShell;
        void UpdateTips()
        {
            if (_tipShell != _shell)
            {
                _tipShell = _shell;
                _tipShowing = null;
                _ui.HideTip();
            }
            if (_shell == Shell.Help || _shell == Shell.Settings || _shell == Shell.Journal) return;
            if (_tipShowing != null || _help == null || PlayerPrefs.GetInt(TipsOffKey, 0) == 1)
                return;
            if (_shell == Shell.Market || _shell == Shell.Sector)
                ShowTipOnce("market");
            else if (_shell == Shell.Stock)
            {
                ShowTipOnce("stock");
                ShowTipOnce("order");
                if (_sim.TodayFills.Count > 0)
                    ShowTipOnce("fill");
            }
            else if (_shell == Shell.Bank)
                ShowTipOnce("bank");
            else if (_shell == Shell.Career)
                ShowTipOnce("career");
            else if (_shell == Shell.Saves)
                ShowTipOnce("saves");
            if (_sim.Phase == SessionPhase.Review)
                ShowTipOnce("review");
            if (_sim.Inbox.Count > 0)
                ShowTipOnce("news");
            if (_sim.Regulation != null && _sim.Regulation.Attention > 0)
                ShowTipOnce("regulation");
        }

        void ShowTipOnce(string id)
        {
            if (_tipShowing != null || PlayerPrefs.GetInt(TipKey + id, 0) == 1)
                return;
            HelpTip tip = _help.Tip(id);
            if (tip == null)
                return;
            _tipShowing = id;
            _ui.ShowTip(tip.Title, tip.Text);
        }

        void DismissTip(bool all)
        {
            if (_tipShowing != null)
                PlayerPrefs.SetInt(TipKey + _tipShowing, 1);
            if (all)
                PlayerPrefs.SetInt(TipsOffKey, 1);
            PlayerPrefs.Save();
            _tipShowing = null;
            _ui.HideTip();
            Refresh(false);
        }

        void ResetTips()
        {
            for (int i = 0; i < _help.Tips.Count; i++)
                PlayerPrefs.DeleteKey(TipKey + _help.Tips[i].Id);
            PlayerPrefs.DeleteKey(TipsOffKey);
            PlayerPrefs.Save();
            LastMessage = "提示会重新出现";
            Refresh(false);
        }

        void PaintShell()
        {
            IReadOnlyList<Book> books = _sim.Books;
            if (_shell == Shell.Market)
                _ui.ShowMarket(books, _browseExchange, _prefs.SectorColumns, _prefs.PreviewCount);
            else if (_shell == Shell.Sector)
                _ui.ShowSector(books, _browseExchange, _openSector);
            else if (_shell == Shell.Watch)
                _ui.ShowWatch(books, _prefs);
            else if (_shell == Shell.Settings)
                _ui.ShowSettings();
            else if (_shell == Shell.Outlook)
                _ui.ShowOutlook(_sim);
            else if (_shell == Shell.Bank)
                _ui.ShowBank(_sim, (bank, kind) => RunBank(new OpenBankCardCommand(bank, kind)), (bank, kind) => RunBank(new UseBankCardCommand(bank, kind)), () => RunBank(new EmigrateCommand()));
            else if (_shell == Shell.Career)
                _ui.ShowCareer(_sim, command => RunBank(command));
            else if (_shell == Shell.Saves)
            {
                if (!_savesPainted)
                    _ui.ShowSaves(SaveTo, LoadFrom, SaveAndReturn);
                _savesPainted = true;
            }
            else if (_shell == Shell.Help)
                _ui.ShowHelp(_help, ResetTips);
            else if (_shell == Shell.Journal)
                _ui.ShowJournal(_sim, command => RunBank(command));
            else if (_shell == Shell.News)
                _ui.ShowNews(_sim, Skills.Level(_sim.SkillLevels, Skills.Feel), ticker => _ui.ConfirmSwitch(_sim, ticker, OpenStock));
            else if (_shell == Shell.Growth)
                _ui.ShowGrowth(_profile, _sim.SkillLevels, _achievementText, _endingText, _newsKinds, _sectorCount, RaiseSkill);
            else
                _ui.ShowStock();
            _ui.SetShortEnabled(_sim.Rules.AllowShort, _sim.Rules.CanRoll);
            _ui.SetStarred(_prefs.Watching(_sim.ActiveTicker));
        }

        // 委托预览与公司卡都是每帧重算的贵操作（二分撮合模拟、StringBuilder 拼报告），
        // 输入指纹没变就沿用上一帧的结果。
        string _ticketKey = "", _companyKey = "", _companyCache = "";

        int MaxBuyShares()
        {
            int lot = Math.Max(1, _sim.Rules.LotSize);
            Money last = _sim.Market.Prices.Last;
            long basis = last.Units;
            if (!_ui.IsMarket && !TryParseYuan(_ui.LimitText, out basis)) return 0;
            long budget = _sim.Account.Spendable.Units;
            if (basis <= 0 || last.Units <= 0 || budget <= 0) return 0;
            int low = 0, high = (int)Math.Min(int.MaxValue / lot, budget / Math.Min(basis, last.Units) / lot);
            while (low < high)
            {
                int mid = low + (int)(((long)high - low + 1) / 2);
                int quantity = mid * lot;
                Money price = _ui.IsMarket ? _sim.QuoteFill(Side.Buy, quantity)
                    : _sim.QuoteLimit(Side.Buy, quantity, Money.FromUnits(basis));
                if (price.Units <= budget / quantity && (price * quantity + _sim.TradeFee(price * quantity, Side.Buy)).Units <= budget)
                    low = mid;
                else
                    high = mid - 1;
            }
            return low * lot;
        }

        void PreviewTicket(StockSim.Core.Position position)
        {
            int lot = _sim.Rules.LotSize;
            Money last = _sim.Market.Prices.Last;
            string text = "每手 " + lot + "    /    现金可买 " + MaxBuyShares() + "    /    可卖 " + position.AvailableToSell;
            long price = last.Units;
            bool valid = int.TryParse(_ui.QuantityText, out int qty) && qty > 0 && qty % lot == 0;
            if (!valid) text += "\n请输入 " + lot + " 的正整数倍。";
            else if (!_ui.IsMarket && (!TryParseYuan(_ui.LimitText, out price) || price <= 0))
                text += "\n请填写有效的委托价格。";
            else
            {
                price = (_ui.IsMarket ? _sim.QuoteFill(Side.Buy, qty)
                    : _sim.QuoteLimit(Side.Buy, qty, Money.FromUnits(price))).Units;
                if (price > 0 && price <= long.MaxValue / qty / 1000)
                {
                    Money amount = Money.FromUnits(price * qty);
                    Money fee = _sim.TradeFee(amount, Side.Buy);
                    text += "\n预计买入金额  " + amount.ToYuanString() + "    费用  " + fee.ToYuanString();
                    // Polymarket 式回报预览：下单前看到这一笔的盈亏弹性。
                    Money swing = Money.FromUnits(amount.Units / 10);
                    text += "\n涨 10% 约 +" + swing.ToYuanString() + "    跌 10% 约 −" + swing.ToYuanString();
                    if (position.AvailableToSell > 0)
                    {
                        int sellQty = Math.Min(qty, position.AvailableToSell);
                        long sellPrice = _sim.QuoteFill(Side.Sell, sellQty).Units;
                        if (sellPrice > 0 && sellPrice <= long.MaxValue / sellQty / 1000)
                        {
                            Money proceeds = Money.FromUnits(sellPrice * sellQty);
                            text += "\n若卖出 " + sellQty + " 股约回笼  " + proceeds.ToYuanString()
                                + "    费用  " + _sim.TradeFee(proceeds, Side.Sell).ToYuanString();
                        }
                    }
                }
                else text += "\n委托金额超出范围";
            }
            _ui.SetOrderInfo(lot, text, position.AvailableToSell > 0, position.Quantity <= 0 && _sim.Rules.AllowShort, position.Quantity < 0);
        }

        void CancelNewest()
        {
            if (_sim.OpenOrders.Count == 0)
            {
                LastMessage = "没有未成交委托";
                Refresh(false);
                return;
            }
            int id = _sim.OpenOrders[_sim.OpenOrders.Count - 1].Id;
            CancelById(id);
        }

        void CancelById(int id)
        {
            _queue.Enqueue(new CancelOrderCommand(id));
            LastMessage = _queue.Drain(_sim).Message;
            Refresh(true);
        }

        void SkipToNextEvent() => Jump(PlayerJump.NextEvent);
        void SkipToNextOpen() => Jump(PlayerJump.Open);

        bool DeskPause(int fills, int news)
        {
            int level = Skills.Level(_sim.SkillLevels, Skills.Efficiency);
            if (level >= 1 && _prefs.PauseOnFill && _sim.TodayFills.Count > fills)
            {
                LastMessage = "挂单已成交，已暂停";
                return true;
            }
            if (level >= 2 && _prefs.PauseOnNews)
                for (int i = news; i < _sim.Inbox.Count; i++)
                {
                    var item = _sim.Inbox[i];
                    if (item.Major && !string.IsNullOrEmpty(item.Ticker) && _sim.HasPosition(item.Ticker))
                    {
                        LastMessage = "持仓重大消息，已暂停";
                        return true;
                    }
                }
            return false;
        }

        void Jump(PlayerJump dest)
        {
            if (_ui.DialogOpen || _arcade != null || _sim.Finished) return;
            _speed = 0;
            _accumulator = 0;
            _priceSeeded = false;
            int fills = _sim.TodayFills.Count;
            int news = _sim.Inbox.Count;
            int day = _sim.RunDay;
            var why = _sim.AdvancePlayer(dest, () =>
            {
                TrackFills();
                Progress();
                fills = 0;
            }, () => _ending != null || !string.IsNullOrEmpty(_sim.CareerNotice) ||
                !string.IsNullOrEmpty(_sim.RegulationNotice) || DeskPause(fills, news));
            switch (why)
            {
                case JumpStop.Event: LastMessage = "已到下一事件"; _briefing = true; break;
                case JumpStop.Case: LastMessage = "调查即将截稿"; _shownDeadline = false; break;
                case JumpStop.Decision: LastMessage = "剧情等待决定"; _shownTaskDay = -1; break;
                case JumpStop.Ready: LastMessage = "全部条件达成，可以提前结算"; break;
                case JumpStop.Nothing: LastMessage = "暂无更多可推进的内容"; break;
                case JumpStop.Risk: break;
                default: LastMessage = _sim.Phase == SessionPhase.Review ? "已收盘" : "已开盘"; break;
            }
            if (_sim.Phase == SessionPhase.Review) _hiddenReviewDay = -1;
            if (_sim.RunDay != day || _sim.Phase == SessionPhase.Review) AutoSave();
            Refresh(true);
        }

        void UpdateScanner()
        {
            if (_sim.DeskLevel < 1)
            {
                _ui.SetScanner(null, null);
                return;
            }
            Book hot = null;
            int bestScore = 0;
            for (int i = 0; i < _sim.Books.Count; i++)
            {
                Book b = _sim.Books[i];
                if (b.Drivers == null || string.IsNullOrEmpty(b.Drivers.RegimeTag))
                    continue;
                int score = Math.Abs(b.ChangeBps()) + b.Drivers.SqueezeScore * 12;
                if (score > bestScore)
                {
                    bestScore = score;
                    hot = b;
                }
            }
            if (hot == null)
                _ui.SetScanner(null, null);
            else
                _ui.SetScanner(hot.Ticker, hot.Name + " " + hot.Drivers.RegimeTag + " " + Percent(hot.ChangeBps()));
        }

        void SetSpeed(int speed)
        {
            if (speed > 0 && _sim.PlayerBlocked) { OpenTasks(); return; }
            if (speed > 0 && (_shell == Shell.Bank || _shell == Shell.Journal || _shell == Shell.Outlook ||
                _shell == Shell.Career || _shell == Shell.Settings || _shell == Shell.Saves || _shell == Shell.Help))
            {
                _shell = Shell.Stock;
                ShowIdentity();
                Refresh(true);
            }
            if (speed > 1 && _prefs.ForceEventSpeed && _sim.ShouldForceNormalSpeed)
                speed = 1;
            if (speed > 0)
                _speedBeforePause = speed;
            _speed = speed;
            Refresh(false);
        }

        void SetChart(bool minute)
        {
            _minuteChart = minute;
            _ui.SetChartMode(minute);
            Refresh(true);
        }

        void Refresh(bool redrawChart)
        {
            _paintedBars = _sim.TodayMinutes.Count;
            _paintedPhase = _sim.Phase;
            if (redrawChart)
                PaintShell();
            Money last = _sim.Market.Prices.Last;
            Money prev = _sim.Market.Prices.PreviousClose;
            long diff = last.Units - prev.Units;
            DayRange(out Money high, out Money low);

            _ui.SetClock(_sim.Clock.Date.ToString(), _sim.Clock.TimeText);
            _ui.SetQuote(last, diff, prev.Units, prev, high, low, _sim.Market.Prices.LimitUpPrice, _sim.Market.Prices.LimitDownPrice);

            if (!_priceSeeded)
            {
                _ui.LimitText = last.ToYuanString();
                _priceSeeded = true;
            }

            StockSim.Core.Position position = _sim.Account.Position;
            Money equity = _sim.Equity();
            _ui.SetAccount(_sim.Account.Cash, _sim.TradableSpendable, equity);
            _ui.SetPosition(position.Quantity, position.AvailableToSell, position.AverageCost, position.UnrealizedPnl(last));
            _ui.SetLeverageState(_sim.EffectiveLeverage(_sim.Rules), _sim.MaxLeverageFor(_sim.Rules));

            Book active = _sim.FindBook(_sim.ActiveTicker);
            string regime = "";
            bool urgentRegime = false;
            if (_sim.NationalTeamActive && _sim.Rules.Id == "dongfang")
            {
                regime = "平准基金护盘";
                urgentRegime = true;
            }
            else if (active?.Drivers != null && !string.IsNullOrEmpty(active.Drivers.RegimeTag))
            {
                if (Skills.Level(_sim.SkillLevels, Skills.Feel) >= 3 || active.Drivers.RegimeTag == "打板封单" || active.Drivers.RegimeTag == "恐慌踩踏")
                {
                    regime = active.Drivers.RegimeTag;
                    urgentRegime = regime == "打板封单" || regime == "逼空行情" || regime == "恐慌踩踏";
                }
            }
            _ui.SetRegime(regime, urgentRegime);

            if (_shell == Shell.Stock)
            {
                string ticketKey = _sim.ActiveTicker + "|" + last.Units + "|" + _sim.Account.Spendable.Units
                    + "|" + _ui.QuantityText + "|" + _ui.LimitText + "|" + _ui.IsMarket
                    + "|" + position.Quantity + "|" + position.AvailableToSell
                    + "|" + _sim.TodayMinutes.Count + "|" + _sim.TodayFills.Count + "|" + _sim.OpenOrders.Count;
                if (ticketKey != _ticketKey)
                {
                    _ticketKey = ticketKey;
                    PreviewTicket(position);
                }
            }
            CheckBriefing();
            int displayedSpeed = PausedByPage ? 0 : _speed;
            _ui.SetSpeed(displayedSpeed, _prefs.ForceEventSpeed && _sim.ShouldForceNormalSpeed && displayedSpeed > 1);
            _ui.SetDebug(_debug, _debug
                ? "调试  F1 关闭\n种子  " + _sim.Seed + "\n交易日 " + _sim.Clock.TradingDayIndex
                    + "  " + _sim.Clock.Date + "  " + _sim.Clock.TimeText
                    + "\n阶段  " + _sim.Phase + "    速度  " + _speed + "x\n最新  " + last.Units + "    昨收  " + prev.Units
                : "");

            string speedName = displayedSpeed == 0 ? "暂停" : (displayedSpeed + "x");
            if (_sim.IsHalted)
                speedName = "熔断";
            else if (_sim.Phase == SessionPhase.Review)
                speedName = "收盘";
            else if (_prefs.ForceEventSpeed && _sim.ShouldForceNormalSpeed && displayedSpeed > 1)
                speedName = "1x（事件附近限速）";
            _ui.Objectives(_sim);
            string national = _sim.NationalTeamActive ? "  │  平准基金入场" : "";
            _ui.SetStatus(speedName + "  │  " + (string.IsNullOrEmpty(LastMessage)
                ? "全市场 " + Percent(AverageChangeBps()) + national : LastMessage));
            UpdateScanner();
            _ui.SetAttentionVisible(_prefs.ShowAttention && _sim.Regulation != null);
            _ui.SetReport(_sim.ActiveEarnings);
            CareerText = CareerLine();
            bool canResearch = active != null && _sim.Clock.TradingDayIndex - active.ResearchDay >= _sim.EffectiveResearchCooldown;
            string companyKey = active == null ? "" : active.Ticker + "|" + active.ResearchDay + "|"
                + position.Quantity + "|" + last.Units + "|" + equity.Units + "|" + canResearch;
            if (companyKey != _companyKey)
            {
                _companyKey = companyKey;
                _companyCache = CompanyText(active);
            }
            _ui.SetCompany(_companyCache, "调研（" + _sim.ResearchFee.ToYuanString() + " 元）", canResearch);
            _ui.SetCareer(CareerText);
            if (_sim.Regulation != null)
                _ui.SetAttention(_sim.Regulation.Attention, (_sim.Imprisoned ? "入狱" : _sim.Regulation.StageLabel) + ComplianceHint());
            else
                _ui.SetAttention(0, "");

            bool pressing = _ending == null && string.IsNullOrEmpty(_sim.RegulationNotice)
                && string.IsNullOrEmpty(_sim.CareerNotice) && !_prefs.MuteNews && _briefing && _sim.Inbox.Count > 0;
            _ui.SetPress(_sim, _intro, pressing, Skills.Level(_sim.SkillLevels, Skills.Feel));
            if (_ending != null)
                _ui.SetAlert(true, EndingText());
            else if (!string.IsNullOrEmpty(_sim.RegulationNotice))
                _ui.SetAlert(true, _sim.RegulationNotice);
            else if (!string.IsNullOrEmpty(_sim.CareerNotice))
                _ui.SetAlert(true, _sim.CareerNotice);
            else
                _ui.SetAlert(false, "");
            _ui.SetUnreadNews(_prefs.MuteNews ? 0 : _sim.Inbox.Count);
            if (_prefs.MuteNews && _sim.Inbox.Count > 0)
                _sim.AcknowledgeInbox();
            UpdateTips();
            TrackFills();
            _ui.SetEfficiency(Skills.Level(_sim.SkillLevels, Skills.Efficiency));

            if (_sim.Phase == SessionPhase.Review)
            {
                _minuteChart = true;
                _ui.SetChartMode(true);
                if (_reviewDay != _sim.RunDay || _reviewCommands != _sim.CommandLog.Count || _reviewSummary == null)
                {
                    _reviewDay = _sim.RunDay;
                    _reviewCommands = _sim.CommandLog.Count;
                    _reviewSummary = DailyReport();
                    RecordChapterClear();
                    AutoSave();
                }
                _ui.SetReview(_hiddenReviewDay != _sim.RunDay || _sim.Finished, _reviewSummary, _sim.Finished);
            }
            else _ui.SetReview(false, "");
            if (!_intro && !_ui.DialogOpen && _ending == null && !pressing && string.IsNullOrEmpty(_sim.RegulationNotice)
                && string.IsNullOrEmpty(_sim.CareerNotice) && ((_sim.PendingDecision && _shownTaskDay != _sim.RunDay)
                || (_sim.CaseDue && !_shownDeadline))) OpenTasks();

            if (_shell != Shell.Stock)
                return;
            if (!redrawChart)
                return;

            _ui.RefreshTerminal(_sim);
            int period = _ui.Interval;
            int MarkerKey(int minute) => ChartIntervals.Start(minute, period, _sim.Rules);
            var series = new List<Candle>();
            var markers = new List<ChartMarker>();
            if (_minuteChart)
            {
                series = ChartIntervals.Fold(_sim.TodayMinutes, period, _sim.Rules);
                for (int i = 0; i < _sim.TodayFills.Count; i++)
                {
                    Fill fill = _sim.TodayFills[i];
                    if (fill.Ticker != _sim.ActiveTicker) continue;
                    markers.Add(new ChartMarker
                    {
                        Key = MarkerKey(fill.MinuteOfDay),
                        PriceUnits = fill.Price.Units,
                        Buy = fill.Side == Side.Buy
                    });
                }
            }
            else
            {
                for (int i = 0; i < _sim.DailyHistory.Count; i++)
                    series.Add(_sim.DailyHistory[i]);
                if (_sim.TodayMinutes.Count > 0)
                    series.Add(CandleSeries.Aggregate(_sim.TodayMinutes, _sim.Clock.TradingDayIndex));
            }
            NewsEvent related = null;
            foreach (NewsEvent item in _sim.NewsTape)
            {
                if (!NewsDispatcher.Targets(item, active)) continue;
                if (_minuteChart && item.TradingDayIndex != _sim.Clock.TradingDayIndex) continue;
                related = item;
                markers.Add(new ChartMarker {
                    Key = _minuteChart ? MarkerKey(item.MinuteOfDay) : item.TradingDayIndex,
                    // [任务 06b] 同一时刻可能有多条报道，不能只靠标题找回原文。
                    Story = item, Headline = item.Headline
                });
            }
            _ui.SetRelated(related);
            int baseWindow = _minuteChart ? (period == 0 ? 240 : 96) : _prefs.DailyWindow;
            int available = Math.Max(12, series.Count + (_minuteChart ? 3 : 0));
            int slots = Mathf.RoundToInt(Math.Min(baseWindow, available) * Mathf.Pow(0.72f, _ui.Zoom));
            int window = Mathf.Clamp(slots, 6, available);
            _ui.ChartCaption(series);
            _ui.Chart.SetWindow(window, _prefs.ShowPrevClose);
            // [任务 06a] 传入当前交易日历，确保日 K 横轴显示真实 MM-dd 日期
            _ui.Chart.SetReferenceClock(_sim.Clock.TradingDayIndex, _sim.Clock.Date);
            _ui.Chart.SetSeries(series, markers, _minuteChart, prev.Units, last.Units);
            CheckPriceAlert(last);
        }

        void CheckPriceAlert(Money last)
        {
            if (_prefs.AlertAboveUnits <= 0 && _prefs.AlertBelowUnits <= 0)
                return;
            if (_prefs.AlertAboveUnits > 0 && last.Units >= _prefs.AlertAboveUnits)
            {
                LastMessage = "到价提醒：涨过 " + Money.FromUnits(_prefs.AlertAboveUnits).ToYuanString();
                _prefs.AlertAboveUnits = 0;
                _prefs.Save();
            }
            else if (_prefs.AlertBelowUnits > 0 && last.Units <= _prefs.AlertBelowUnits)
            {
                LastMessage = "到价提醒：跌破 " + Money.FromUnits(_prefs.AlertBelowUnits).ToYuanString();
                _prefs.AlertBelowUnits = 0;
                _prefs.Save();
            }
        }

        void DayRange(out Money high, out Money low)
        {
            if (_sim.TodayMinutes.Count == 0)
            {
                high = _sim.Market.Prices.Last;
                low = _sim.Market.Prices.Last;
                return;
            }
            high = _sim.TodayMinutes[0].High;
            low = _sim.TodayMinutes[0].Low;
            for (int i = 1; i < _sim.TodayMinutes.Count; i++)
            {
                if (_sim.TodayMinutes[i].High.Units > high.Units)
                    high = _sim.TodayMinutes[i].High;
                if (_sim.TodayMinutes[i].Low.Units < low.Units)
                    low = _sim.TodayMinutes[i].Low;
            }
        }

        string CareerLine()
        {
            if (_sim.Career == null)
                return "信用 A";
            string text = "信用 " + _sim.Career.Credit;
            if (_sim.Career.Bankrupt)
                text += "  破产";
            if (_sim.Career.Imprisoned)
                text += "  服刑" + _sim.Career.RemainingSentenceDays + "日";
            if (_sim.Career.CurrentLesson != null)
                text += "  " + _sim.Career.CurrentLesson.Text;
            return text;
        }

        public void RunBankruptcyForTest()
        {
            _sim.Account.Cash = Money.Zero;
            _sim.Account.ReservedCash = Money.Zero;
            _sim.Account.Position.Quantity = 0;
            _sim.Account.Position.LockedToday = 0;
            _sim.Account.Position.ReservedSell = 0;
            _sim.Account.Position.CostUnits = 0;
            _sim.Account.Position.MarginUnits = 0;
            _sim.RunToReview();
            _speed = 0;
            Refresh(true);
        }

        static bool TryParseYuan(string text, out long units)
        {
            units = 0;
            if (string.IsNullOrEmpty(text))
                return false;
            string trimmed = text.Trim();
            string[] parts = trimmed.Split('.');
            if (parts.Length > 2 || !long.TryParse(parts[0], out long yuan) || yuan < 0 || yuan > 100000000)
                return false;
            long fen = 0;
            if (parts.Length == 2)
            {
                string frac = parts[1];
                if (frac.Length > 2)
                    frac = frac.Substring(0, 2);
                while (frac.Length < 2)
                    frac += "0";
                if (!long.TryParse(frac, out fen) || fen < 0)
                    return false;
            }
            units = yuan * Money.UnitsPerYuan + fen * Money.UnitsPerFen;
            return true;
        }
    }
}
