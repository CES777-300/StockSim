using System.Collections;
using System.IO;
using NUnit.Framework;
using StockSim.Core;
using StockSim.Unity;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace StockSim.Tests
{
    public class TerminalPlayModeTests
    {
        GameObject _host;
        PanelSettings _settings;
        VisualElement _root;
        GameSimulation _sim;

        [SetUp]
        public void Setup()
        {
            var config = SimConfig.Load(Path.Combine(Application.dataPath,"_Project","Data"));
            config.Chapters[0].Apply(config);
            _sim = GameSimulation.Start(config);
            _host = new GameObject("TerminalActions");
            _settings = Object.Instantiate(Resources.Load<PanelSettings>("StockSimPanel"));
            // Match MarketSession so the first row is on screen even in the batch editor.
            _settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            _settings.screenMatchMode = PanelScreenMatchMode.Expand;
            _settings.referenceResolution = new Vector2Int(1920, 1080);
            var doc = _host.AddComponent<UIDocument>();
            doc.panelSettings = _settings;
            _root = doc.rootVisualElement;
            _root.AddToClassList("screen");
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_host);
            Object.DestroyImmediate(_settings);
        }

        static void Activate(Button button)
        {
            Assert.IsNotNull(button);
            Assert.IsNotNull(button.panel,button.name);
            Assert.IsTrue(button.enabledInHierarchy,button.name);
            using (var evt = NavigationSubmitEvent.GetPooled())
            {
                evt.target = button;
                button.SendEvent(evt);
            }
        }

        // NavigationSubmit can invoke a button even when a mouse cannot reach it.
        static void ClickAt(Button button, VisualElement surface)
        {
            Assert.IsNotNull(button);
            Assert.IsNotNull(surface);
            var point = surface.worldBound.center;
            var hit = button.panel.Pick(point);
            Assert.AreSame(button, hit, $"{button.name} at {point}, pickingMode={button.pickingMode}, hit {hit?.name} ({hit?.GetType().Name})");
            var mouse = new Event { mousePosition = point, button = 0, clickCount = 1, type = EventType.MouseDown };
            using (var down = PointerDownEvent.GetPooled(mouse))
            {
                down.target = hit;
                hit.SendEvent(down);
            }
            mouse.type = EventType.MouseUp;
            using (var up = PointerUpEvent.GetPooled(mouse))
            {
                up.target = hit;
                hit.SendEvent(up);
            }
        }

        [UnityTest]
        public IEnumerator Mouse_AtmLabelLogoAndReturnOpenTheRightBank()
        {
            var ui = new MarketView(_root);
            ui.BindPrefs(new TerminalPrefs());
            ui.ShowBank(_sim, (id, kind) => { }, (id, kind) => { }, () => { });
            yield return null;
            yield return null;
            var first = _root.Q<Button>("bank-open-jiangzuo");
            var enter = first.Query<Label>().ToList().Find(label => label.text.Contains("进入 ATM"));
            ClickAt(first, enter);
            yield return null;
            Assert.IsNotNull(_root.Q("bank-atm-jiangzuo"));
            var deposit = _root.Q<Button>("bank-tab-deposit");
            ClickAt(deposit, deposit);
            yield return null;
            Assert.IsNotNull(_root.Q("bank-content-deposit"));
            var back = _root.Q<Button>("bank-back");
            ClickAt(back, back);
            yield return null;
            yield return null;
            var next = _root.Q<Button>("bank-open-linchuan");
            ClickAt(next, next.Q<Image>("brand-linchuan"));
            Assert.IsNotNull(_root.Q("bank-atm-linchuan"));
        }

        [UnityTest]
        public IEnumerator Mouse_OutlookCardSelectsAnotherStory()
        {
            var ui = new MarketView(_root);
            ui.BindPrefs(new TerminalPrefs());
            ui.ShowOutlook(_sim);
            yield return null;
            yield return null;
            var cards = _root.Query<Button>(className: "outlook-card").ToList();
            Assert.GreaterOrEqual(cards.Count, 2);
            var next = cards[1];
            var key = next.name;
            Assert.IsFalse(next.ClassListContains("outlook-chosen"));
            ClickAt(next, next.Q<Label>(className: "outlook-question"));
            Assert.IsTrue(_root.Q<Button>(key).ClassListContains("outlook-chosen"));
        }

        [UnityTest]
        public IEnumerator Atm_AllThirtyBanksHaveTwoRowsOfFiveKeysAndIndependentServices()
        {
            var ui = new MarketView(_root);
            ui.BindPrefs(new TerminalPrefs());
            ui.ShowBank(_sim, (id, kind) => { }, (id, kind) => { }, () => { });
            ui.Bank.Transact = cmd => cmd.Apply(_sim);
            Assert.AreEqual(30, _sim.BankBook.Banks.Count);
            var services = new System.Collections.Generic.HashSet<string>();
            foreach (var bank in _sim.BankBook.Banks)
            {
                _root.Q<TextField>("bank-search").value = bank.Id;
                yield return null;
                var card = _root.Q<Button>("bank-open-" + bank.Id);
                ClickAt(card, card);
                var atm = _root.Q("bank-atm-" + bank.Id);
                Assert.IsNotNull(atm, bank.Id);
                var logo = atm.Q<Image>("brand-" + bank.Id);
                Assert.IsNotNull(logo.image);
                Assert.AreEqual(5, atm.Q("bank-left").childCount);
                Assert.AreEqual(5, atm.Q("bank-right").childCount);
                Assert.IsTrue(services.Add(atm.Q<Button>("bank-tab-special").text));
                Activate(atm.Q<Button>("bank-tab-special"));
                Assert.IsNotNull(_root.Q("bank-content-special"));
                Activate(_root.Q<Button>("bank-back"));
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator Atm_KeypadTransfersStatementsAndAccountReview()
        {
            var ui = new MarketView(_root);
            ui.BindPrefs(new TerminalPrefs());
            int operations = 0;
            ui.Bank.Transact = cmd => { operations++; return cmd.Apply(_sim); };
            ui.ShowBank(_sim, (id, kind) => { }, (id, kind) => { }, () => { });
            void Key(string name) => Activate(_root.Q<Button>("bank-" + name));
            Key("open-jiangzuo");
            yield return null;
            // [任务 08] PC 默认接受直接输入。展开数字盘后才可用实体按键。
            Key("tab-deposit");
            Assert.AreEqual(DisplayStyle.None, _root.Q("bank-keypad").style.display.value);
            Key("keypad-toggle");
            Assert.AreEqual(DisplayStyle.Flex, _root.Q("bank-keypad").style.display.value);
            foreach (char digit in "1000") Key("digit-" + digit);
            Key("keypad-toggle");
            Assert.AreEqual("1000", _root.Q<TextField>("bank-amount").value);
            Key("submit");
            var source = _sim.Vault("jiangzuo");
            Assert.AreEqual(Money.FromYuan(1000), source.Balance);
            Assert.IsNotNull(_root.Q("bank-receipt"));
            Key("tab-withdraw");
            _root.Q<TextField>("bank-amount").value = "120";
            Key("submit");
            Assert.AreEqual(Money.FromYuan(880), source.Balance);
            Key("tab-transfer");
            _root.Q<DropdownField>("bank-target").index = 0;
            _root.Q<TextField>("bank-amount").value = "240";
            Key("submit");
            var target = _sim.Vault(_sim.BankBook.Banks.Find(b => b.Id != "jiangzuo").Id);
            Assert.AreEqual(Money.FromYuan(640), source.Balance);
            Assert.AreEqual(Money.FromYuan(240), target.Balance);
            Key("tab-flow");
            Assert.IsNotNull(_root.Q("bank-content-flow"));
            Key("tab-withdraw");
            for (int i = 0; i < 3; i++)
            {
                _root.Q<TextField>("bank-amount").value = "800";
                Key("submit");
            }
            Assert.IsTrue(source.ReviewRequired);
            Assert.IsFalse(target.Blocked);
            Assert.IsNotNull(_root.Q("bank-content-security"));
            Key("submit");
            Assert.IsFalse(source.Blocked);
            Assert.AreEqual(7, operations);
            Assert.AreEqual(Money.FromYuan(640), source.Balance);
        }

        [UnityTest]
        public IEnumerator Journal_CompareTagConfirmAndLockBeforePublication()
        {
            var ui = new MarketView(_root);
            ui.BindPrefs(new TerminalPrefs());
            for (int d = 0; d < 3; d++) _sim.AdvanceToNextOpen();
            Assert.AreEqual(3, _sim.Clues.Count);
            void Draw() => ui.ShowJournal(_sim, cmd => { cmd.Apply(_sim); Draw(); });
            Draw();
            yield return null;
            void Click(string name) => Activate(_root.Q<Button>(name));
            Click("evidence-1");
            Click("evidence-mark-2");
            Assert.AreEqual(EvidenceStance.Disputes, _sim.EvidenceAt(1));
            Click("verdict-yes");
            Assert.IsFalse(_sim.Verdict.HasValue);
            Click("verdict-submit");
            Assert.AreEqual(true, _sim.Verdict);
            Assert.IsNull(_root.Q<Button>("evidence-mark-1"));
            Assert.IsNull(_root.Q<Button>("verdict-no"));
            Click("journal-tab-1");
            Assert.IsNull(_root.Q("evidence-1"));
            Click("journal-tab-0");
            Assert.IsNotNull(_root.Q("evidence-1"));
        }

        [UnityTest]
        public IEnumerator QuotePalette_ChangesBothDirectionsAndKeepsFlatNeutral()
        {
            bool previous = QuoteColors.RedUp;
            try
            {
                var ui = new MarketView(_root);
                var prefs = new TerminalPrefs();
                ui.BindPrefs(prefs);
                ui.PrefsChanged += () => ui.ApplyLive(prefs);
                ui.ShowSettings();
                yield return null;

                var red = _root.Q<Button>("red-up");
                var green = _root.Q<Button>("green-up");
                Color up = QuoteColors.ForChange(1);
                Color down = QuoteColors.ForChange(-1);
                Color flat = QuoteColors.ForChange(0);
                Assert.Greater(up.r, up.g);
                Assert.Greater(down.g, down.r);
                Assert.AreEqual(flat.r, flat.g);
                Assert.AreEqual(flat.g, flat.b);
                Assert.IsTrue(red.ClassListContains("is-on"));
                Activate(green);
                yield return null;
                Assert.IsFalse(prefs.RedUp);
                Assert.IsTrue(green.ClassListContains("is-on"));
                Assert.IsFalse(red.ClassListContains("is-on"));
                Assert.AreEqual(down, QuoteColors.ForChange(1));
                Assert.AreEqual(up, QuoteColors.ForChange(-1));
                Assert.AreEqual(flat, QuoteColors.ForChange(0));
                Activate(red);
                yield return null;
                Assert.IsTrue(prefs.RedUp);
                Assert.AreEqual(up, QuoteColors.ForChange(1));
                Assert.AreEqual(down, QuoteColors.ForChange(-1));
            }
            finally { QuoteColors.RedUp = previous; }
        }

        // [任务 01/03/04/05/06c/10a] 验证实际导入的模板、字体和默认布局的可视面积。
        [UnityTest]
        public IEnumerator Terminal_TemplatesAllocateSpaceAndKeepDraftAcrossDrawers()
        {
            var ui = new MarketView(_root);
            ui.BindPrefs(new TerminalPrefs { SimpleLayout = true });
            ui.ShowStock();
            ui.RefreshTerminal(_sim);
            yield return null;
            yield return null;
            var chart = _root.Q("desk-chart");
            Assert.AreSame(chart, ui.Chart.parent);
            Assert.Greater(ui.Chart.worldBound.height, _root.worldBound.height * 0.70f);
            Assert.Greater(ui.Chart.worldBound.width, _root.worldBound.width * 0.70f);
            Assert.AreSame(_root.Q(className: "board-row"), _root.Q("objectives").parent);
            Assert.NotNull(Resources.Load<Font>("TerminalMono"));
            Assert.NotNull(Resources.Load<Texture2D>("Stories"));
            var card = Resources.Load<VisualTreeAsset>("ChapterCard").CloneTree();
            Assert.NotNull(card.Q<Button>("start"));
            Assert.NotNull(card.Q<Button>("details"));
            var field = _root.Q<TextField>("order-quantity");
            field.value = "300";
            Assert.AreEqual(DisplayStyle.None, _root.Q("desk-depth").style.display.value);
            Activate(_root.Q<Button>("toggle-depth"));
            Activate(_root.Q<Button>("toggle-ledger"));
            Activate(_root.Q<Button>("ledger-tab-2"));
            yield return null;
            Assert.AreEqual(DisplayStyle.Flex, _root.Q("desk-depth").style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, _root.Q(className: "orders-log").style.display.value);
            // [任务 04/06d] 账本收起后仍能直接点击其他标签，保留委托草稿。
            Activate(_root.Q<Button>("ledger-collapse"));
            yield return null;
            Assert.AreEqual(DisplayStyle.None, _root.Q(className: "orders-log").style.display.value);
            Activate(_root.Q<Button>("ledger-tab-3"));
            Assert.AreEqual(DisplayStyle.Flex, _root.Q(className: "fills-log").style.display.value);
            Assert.AreEqual("300", field.value);
        }

        // [任务 13a/13b] 普通生涯财报跨多页，跳页、越界与非数字输入都保留可见的有效页码。
        [UnityTest]
        public IEnumerator Outlook_PageJumpValidatesInputAndUpdatesResults()
        {
            var config = SimConfig.Load(Path.Combine(Application.dataPath, "_Project", "Data"));
            var ui = new MarketView(_root);
            ui.BindPrefs(new TerminalPrefs());
            ui.ShowOutlook(GameSimulation.Start(config));
            yield return null;
            Activate(_root.Query<Button>(className: "outlook-tab").ToList().Find(b => b.text == "待公布"));
            var field = _root.Q<TextField>("outlook-page-input");
            var jump = _root.Q<Button>("outlook-jump");
            var first = _root.Q<Button>(className: "outlook-card").name;
            field.value = "2";
            Activate(jump);
            Assert.AreEqual("2", field.value);
            Assert.AreNotEqual(first, _root.Q<Button>(className: "outlook-card").name);
            field.value = "abc";
            Activate(jump);
            Assert.AreEqual("2", field.value);
            field.value = "0";
            Activate(jump);
            Assert.AreEqual("1", field.value);
            Assert.AreEqual(first, _root.Q<Button>(className: "outlook-card").name);
        }

        [UnityTest]
        public IEnumerator Terminal_SwitchesPeriodAndPrefillsPriceWithoutSubmitting()
        {
            var ui = new MarketView(_root);
            ui.BindPrefs(new TerminalPrefs());
            ui.ShowStock();
            ui.MinuteClicked += () => ui.SetChartMode(true);
            ui.RefreshTerminal(_sim);
            yield return null;
            Activate(_root.Q<Button>("interval-5"));
            yield return null;
            Assert.AreEqual(5,ui.Interval);
            Assert.IsTrue(ui.Chart.IntradayCandles);
            Activate(_root.Q<Button>("ask-1"));
            yield return null;
            Assert.IsFalse(ui.IsMarket);
            Assert.AreEqual(_sim.EstimateBand(Side.Buy,1).Value.Price.ToYuanString(),ui.LimitText);
            Assert.IsEmpty(_sim.OpenOrders);
            Activate(_root.Q<Button>("chart-focus"));
            yield return null;
            Assert.IsTrue(ui.MaxChart);
            ui.RestoreChart();
            Assert.IsFalse(ui.MaxChart);
            Assert.IsTrue(_sim.PlaceOrder(Side.Buy, OrderType.Limit,1,_sim.Market.Prices.LimitDownPrice.Units).Ok);
            Assert.AreEqual(1,_sim.OpenOrders.Count);
            int id = _sim.OpenOrders[0].Id;
            ui.CancelRequested += o => _sim.CancelOrder(o);
            ui.RefreshTerminal(_sim);
            Activate(_root.Q<Button>("cancel-"+id));
            yield return null;
            Assert.IsEmpty(_sim.OpenOrders);
        }

        [UnityTest]
        public IEnumerator Terminal_LeaveOrderIntactAcrossStockSwitch()
        {
            var ui = new MarketView(_root);
            ui.BindPrefs(new TerminalPrefs());
            ui.ShowStock();
            string before = _sim.ActiveTicker;
            string next = null;
            foreach (var b in _sim.Books)
                if (b.Ticker != before && b.Rules.Id == _sim.Rules.Id) { next = b.Ticker; break; }
            Assert.IsNotNull(next);
            Assert.IsTrue(_sim.PlaceOrder(Side.Buy, OrderType.Limit, 1, _sim.Market.Prices.LimitDownPrice.Units).Ok);
            void Switch(string ticker) => Assert.IsTrue(_sim.SwitchStock(ticker).Ok);
            ui.ConfirmSwitch(_sim, next, Switch);
            yield return null;
            Assert.AreEqual(next, _sim.ActiveTicker);
            Assert.AreEqual(1, _sim.OpenOrders.Count);
            Assert.AreEqual(before, _sim.OpenOrders[0].Ticker);
            Assert.IsNull(_root.Q("desk-modal"));
        }

        [UnityTest]
        public IEnumerator Delivery_PauseAndResumeFreezeTheClock()
        {
            var arcade = new DeliveryArcade(_root,false,99);
            arcade.StartShiftForTest();
            yield return null;
            var pause = _root.Q<Button>("pause-delivery");
            Activate(pause);
            yield return null;
            float before = arcade.Game.ShiftLeft;
            arcade.TickForTest(.2f,default);
            Assert.AreEqual(before,arcade.Game.ShiftLeft);
            Activate(pause);
            yield return null;
            arcade.TickForTest(.2f,default);
            Assert.Less(arcade.Game.ShiftLeft,before);
            arcade.Close();
        }

        [UnityTest]
        public IEnumerator Audit_SelectingAndCorrectingEachWrongLineSettlesOneShift()
        {
            Assert.IsTrue(_sim.TakeJob("assistant").Ok);
            int shifts = 0;
            DutyDesk.Open(_root,_sim,cmd => { shifts++; Assert.IsTrue(cmd.Apply(_sim).Ok); });
            yield return null;
            for (int i=0; i<5; i++)
            {
                var field = _root.Q<TextField>("correct-value");
                Assert.IsNotNull(field);
                foreach (var row in _root.Query<VisualElement>(className:"audit-line").ToList())
                {
                    int Value(int col) => int.Parse(((Label)row[col]).text);
                    int expected = Value(1)*Value(2)+Value(3);
                    if (Value(4) == expected) continue;
                    using (var evt = ClickEvent.GetPooled())
                    {
                        evt.target = row;
                        row.SendEvent(evt);
                    }
                    field.value = expected.ToString();
                    break;
                }
                Activate(_root.Q<Button>(className:"primary"));
                yield return null;
                if (i == 4) break;
                Activate(_root.Q<Button>(className:"primary"));
                yield return null;
            }
            Assert.AreEqual(1, shifts);
            Assert.AreEqual(80,_sim.Comeback.Satisfaction);
        }
    }
}
