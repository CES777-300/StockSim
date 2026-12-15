using System;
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
    public sealed class ShiftStationPlayModeTests
    {
        GameObject _host;
        PanelSettings _panel;
        VisualElement _root;
        GameSimulation _sim;
        int _settled;

        void Open(string job)
        {
            var config = SimConfig.Load(Path.Combine(Application.dataPath,"_Project","Data"));
            _sim = GameSimulation.Start(config);
            Assert.IsTrue(_sim.TakeJob(job).Ok);
            _host = new GameObject("ShiftStation");
            _panel = UnityEngine.Object.Instantiate(Resources.Load<PanelSettings>("StockSimPanel"));
            var doc = _host.AddComponent<UIDocument>();
            doc.panelSettings = _panel;
            _root = doc.rootVisualElement;
            _root.AddToClassList("screen");
            _root.styleSheets.Add(Resources.Load<StyleSheet>("Market"));
            _root.styleSheets.Add(Resources.Load<StyleSheet>("Shifts"));
            _settled = 0;
            DutyDesk.Open(_root, _sim, command =>
            {
                _settled++;
                Assert.IsTrue(command.Apply(_sim).Ok);
            });
        }

        [TearDown]
        public void Close()
        {
            if (_host) UnityEngine.Object.DestroyImmediate(_host);
            if (_panel) UnityEngine.Object.DestroyImmediate(_panel);
        }

        Button Key(string name) => _root.Q<Button>(name);

        void Click(string name)
        {
            Button button = Key(name);
            Assert.IsNotNull(button,name);
            Assert.IsTrue(button.enabledInHierarchy,name);
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = button;
            button.SendEvent(evt);
        }

        [UnityTest]
        public IEnumerator Night_MarksClosedBarsAndRequiresBothReports()
        {
            Open("night_desk");
            yield return null;
            int history = _sim.DailyHistory.Count;
            for (int round=0;round<5;round++)
            {
                Assert.IsFalse(Key("submit-task").enabledSelf);
                Click("night-bar-0");
                if (round>=2)
                {
                    Assert.IsFalse(Key("submit-task").enabledSelf);
                    Click("night-bar-1");
                }
                Assert.IsTrue(Key("submit-task").enabledSelf);
                Click("submit-task");
                yield return null;
                if (round<4) Click("next-task");
            }
            Assert.AreEqual(history, _sim.DailyHistory.Count);
            Assert.AreEqual(1,_settled);
            Assert.AreEqual(5,_root.Query<Label>(className:"duty-log-detail").ToList().Count);
        }

        [UnityTest]
        public IEnumerator Editor_SwapsAndRecallsBothClippingsBeforeSigning()
        {
            Open("editor");
            yield return null;
            Click("newswire-0");
            string first = Key("proof-0").text;
            Assert.IsFalse(Key("submit-task").enabledSelf);
            Click("newswire-2");
            Click("swap-proof");
            Assert.AreEqual(first, Key("proof-1").text);
            Click("proof-1");
            Assert.IsFalse(Key("submit-task").enabledSelf);
            Click("newswire-1");
            Click("submit-task");
            yield return null;
            Assert.IsNotNull(Key("next-task"));
            Click("leave-shift");
            Assert.AreEqual(0,_settled);
        }

        [UnityTest]
        public IEnumerator Assistant_CanUseKeypadOrEnterAmountDirectly()
        {
            Open("assistant");
            yield return null;
            foreach (int key in new[] { 8, 9, 7, 10, 11, 2, 15 }) Click("calc-" + key);
            var field = _root.Q<TextField>("correct-value");
            Assert.AreEqual("45", field.value);
            Click("calc-3");
            Assert.AreEqual("", field.value);
            Click("submit-task");
            Assert.IsNotNull(Key("submit-task"));
            Assert.AreEqual(0,_settled);
        }

        [UnityTest]
        public IEnumerator Manager_CanUndoAndSolveAllAppointments()
        {
            Open("manager");
            yield return null;
            for (int round=0;round<5;round++)
            {
                Click("ticket-0");
                Click("queue-back");
                Assert.IsFalse(Key("queue-reset").enabledSelf);
                var rows = _root.Query<Button>(className:"service-ticket").ToList();
                var order = new int[rows.Count];
                int Minute(string value) =>
                    int.Parse(value.Substring(0,2))*60 + int.Parse(value.Substring(3,2));
                bool Find(int used, int clock)
                {
                    if (used == order.Length) return true;
                    for (int n=0;n<rows.Count;n++)
                    {
                        if (Array.IndexOf(order,n,0,used)>=0) continue;
                        var cells = rows[n].Query<Label>(className:"service-col").ToList();
                        int end = Math.Max(Minute(cells[0].text),clock) + int.Parse(cells[1].text.Split(' ')[0]);
                        if (end > Minute(cells[2].text)) continue;
                        order[used] = n;
                        if (Find(used+1,end)) return true;
                    }
                    return false;
                }
                Assert.IsTrue(Find(0,0));
                foreach(int id in order) Click("ticket-" + id);
                Click("submit-task");
                yield return null;
                if (round<4) Click("next-task");
            }
            Assert.AreEqual(80, _sim.Comeback.Satisfaction);
            Assert.AreEqual(1,_settled);
        }
    }
}
