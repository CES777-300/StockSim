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
        public IEnumerator Terminal_LeaveOrderIntactUnlessSwitchIsConfirmed()
        {
            var ui = new MarketView(_root);
            ui.BindPrefs(new TerminalPrefs());
            ui.ShowStock();
            string before = _sim.ActiveTicker;
            string next = null;
            foreach (var b in _sim.Books)
                if (b.Ticker != before && b.Rules.Id == _sim.Rules.Id) { next = b.Ticker; break; }
            Assert.IsNotNull(next);
            Assert.IsTrue(_sim.PlaceOrder(Side.Buy, OrderType.Limit,1,_sim.Market.Prices.LimitDownPrice.Units).Ok);
            void Switch(string ticker) => Assert.IsTrue(_sim.SwitchStock(ticker).Ok);
            ui.ConfirmSwitch(_sim, next, Switch);
            yield return null;
            var modal = _root.Q("desk-modal");
            Assert.IsNotNull(modal);
            Activate(modal.Query<Button>().ToList().Find(b => b.text == "留在当前品种"));
            yield return null;
            Assert.AreEqual(before, _sim.ActiveTicker);
            Assert.AreEqual(1, _sim.OpenOrders.Count);
            Assert.IsNull(_root.Q("desk-modal"));
            ui.ConfirmSwitch(_sim, next, Switch);
            yield return null;
            Activate(_root.Q("desk-modal").Q<Button>(className:"primary"));
            yield return null;
            Assert.AreEqual(next, _sim.ActiveTicker);
            Assert.IsEmpty(_sim.OpenOrders);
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
