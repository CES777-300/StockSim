using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using StockSim.Core;
using StockSim.Unity;

namespace StockSim.Tests
{
    public class MarketFlowPlayModeTests
    {
        [SetUp]
        public void IsolatePreferences()
        {
            TerminalPrefs.PersistenceEnabled = false;
        }

        [TearDown]
        public void RestorePersistence()
        {
            ClearSessions();
            SessionLaunch.AutoSave = true;
            ProfileStore.Enabled = true;
            TerminalPrefs.PersistenceEnabled = true;
            SessionLaunch.Resident = false;
        }

        [UnityTest]
        public IEnumerator FirstSession_OpeningDecisionAndForecastReachActualReview()
        {
            ClearSessions();
            SessionLaunch.ChapterId = "1929";
            var go = new GameObject("FirstSession");
            var session = go.AddComponent<MarketSession>();
            yield return null;
            var screen = go.GetComponent<UIDocument>().rootVisualElement;
            void Click(string name)
            {
                var button = screen.Q<Button>(name);
                Assert.IsNotNull(button, name);
                Assert.IsTrue(button.enabledInHierarchy, name);
                using (var evt = NavigationSubmitEvent.GetPooled())
                {
                    evt.target = button;
                    button.SendEvent(evt);
                }
            }
            bool HasText(string text) => screen.Query<Label>().ToList().Exists(l => l.text?.Contains(text) == true);
            Assert.IsTrue(HasText("20000.00"));
            Click("news-proceed");
            Assert.IsNotNull(screen.Q("mission-panel"));
            Assert.IsTrue(HasText("本金 20%"));
            Click("era-option-0");
            Click("outlook-nav");
            var input = screen.Q<TextField>("outlook-note");
            Assert.IsNotNull(input);
            input.value = "核对存单回款";
            Click("outlook-save");
            Click("to-close");
            Assert.IsTrue(session.ReviewVisible);
            StringAssert.Contains("累计成交额", session.ReviewText);
            StringAssert.Contains("核对存单回款", session.ReviewText);
            StringAssert.Contains("对照结果", session.ReviewText);
            Click("review-hide");
            Assert.IsFalse(session.ReviewVisible);
            Click("review-reopen");
            Assert.IsTrue(session.ReviewVisible);
        }

        [UnityTest]
        public IEnumerator BuyThenSellNextDay_ShowsReview()
        {
            yield return null;
            ClearSessions();
            var go = new GameObject("BuySell");
            MarketSession session = go.AddComponent<MarketSession>();
            yield return null;

            CommandResult buy = session.SubmitMarket(Side.Buy, 100);
            Assert.IsTrue(buy.Ok, buy.Message);

            Assert.IsTrue(session.GoToNextOpen());
            CommandResult sell = session.SubmitMarket(Side.Sell, 100);
            Assert.IsTrue(sell.Ok, sell.Message);

            session.RunToReview();
            Assert.IsTrue(session.ReviewVisible);
            StringAssert.Contains("拿到收盘", session.ReviewText);
        }

        [UnityTest]
        public IEnumerator ChartFlow_AcrossSectorsAndExchanges_LogsNoError()
        {
            var errors = new List<string>();
            Application.LogCallback handler = (message, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception)
                    errors.Add(type + ": " + message);
            };
            Application.logMessageReceived += handler;
            SessionLaunch.Resident = false;
            try
            {
                ClearSessions();
                var go = new GameObject("ChartFlow");
                MarketSession session = go.AddComponent<MarketSession>();
                yield return null;
                yield return null;

                session.ShowMarketBoard("dongfang");
                yield return null;

                session.ShowSectorBoard("银行");
                yield return null;

                CommandResult opened = session.ShowStockBoard("DF002");
                Assert.IsTrue(opened.Ok, opened.Message);
                Assert.AreEqual("DF002", session.ActiveTicker);
                Assert.AreEqual("dongfang", session.ActiveExchange);
                StringAssert.Contains("季报", session.EarningsText);
                StringAssert.Contains("信用 A", session.CareerText);
                yield return null;

                session.ShowMinuteChart();
                yield return null;
                Assert.IsTrue(session.UsingMinuteChart);

                session.ShowDailyChart();
                yield return null;
                Assert.IsFalse(session.UsingMinuteChart);

                session.ShowSettingsBoard();
                yield return null;
                session.ApplyDailyChartPrefs(60, false);
                yield return null;
                Assert.AreEqual(60, session.ChartDailyWindow);
                Assert.IsFalse(session.ChartShowsPrevClose);

                session.ShowDailyChart();
                yield return null;

                CommandResult foreign = session.ShowStockBoard("US001");
                Assert.IsTrue(foreign.Ok, foreign.Message);
                Assert.AreEqual("US001", session.ActiveTicker);
                Assert.AreEqual("xindalu", session.ActiveExchange);
                yield return null;

                session.ShowMinuteChart();
                yield return null;
                session.ShowDailyChart();
                yield return null;
            }
            finally
            {
                Application.logMessageReceived -= handler;
            }

            Assert.AreEqual(0, errors.Count, string.Join("\n", errors.ToArray()));
        }

        [UnityTest]
        public IEnumerator Bankruptcy_ShowsOnCareerCard()
        {
            SessionLaunch.Resident = false;
            ClearSessions();
            var go = new GameObject("CareerFlow");
            MarketSession session = go.AddComponent<MarketSession>();
            yield return null;
            CommandResult opened = session.ShowStockBoard("DF002");
            Assert.IsTrue(opened.Ok, opened.Message);
            StringAssert.Contains("信用 A", session.CareerText);
            session.RunBankruptcyForTest();
            yield return null;
            StringAssert.Contains("破产", session.CareerText);
            StringAssert.Contains("止损", session.CareerText);
        }

        [UnityTest]
        public IEnumerator WatchGroupsAndDifficulty_AreVisible()
        {
            SessionLaunch.Resident = false;
            SessionLaunch.Difficulty = DifficultyPreset.Standard;
            ClearSessions();
            var go = new GameObject("WatchFlow");
            MarketSession session = go.AddComponent<MarketSession>();
            yield return null;
            session.ShowWatchBoard();
            yield return null;
            Assert.GreaterOrEqual(session.WatchGroupCount, 1);
            session.AddWatchGroupForTest();
            yield return null;
            Assert.GreaterOrEqual(session.WatchGroupCount, 2);
            CommandResult opened = session.ShowStockBoard("DF002");
            Assert.IsTrue(opened.Ok, opened.Message);
            session.ToggleStarForTest();
            yield return null;
            session.ShowWatchBoard();
            yield return null;
            session.ShowSettingsBoard();
            yield return null;
            session.SetShowAttention(false);
            yield return null;
            Assert.IsFalse(session.AttentionVisible);
            Assert.AreEqual(DifficultyPreset.Standard, session.DifficultyId);
        }

        [UnityTest]
        public IEnumerator BankFlow_OpensCardAndSwitchesBack_LogsNoError()
        {
            var errors = new List<string>();
            Application.LogCallback handler = (message, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception)
                    errors.Add(type + ": " + message);
            };
            Application.logMessageReceived += handler;
            SessionLaunch.Resident = true;
            try
            {
                ClearSessions();
                var go = new GameObject("BankFlow");
                MarketSession session = go.AddComponent<MarketSession>();
                yield return null;

                CommandResult opened = session.ShowStockBoard("LJ001");
                Assert.IsTrue(opened.Ok, opened.Message);
                session.ShowDailyChart();
                yield return Shot("stock-daily");

                session.ShowBankBoard();
                yield return Shot("bank");

                CommandResult credit = session.RunBank(new OpenBankCardCommand("jiangzuo", "credit"));
                Assert.IsTrue(credit.Ok, credit.Message);
                yield return null;
                CommandResult back = session.RunBank(new UseBankCardCommand("jiangzuo", "savings"));
                Assert.IsTrue(back.Ok, back.Message);
                yield return null;

                session.ShowCareerBoard();
                yield return null;
                CommandResult job = session.RunBank(new TakeJobCommand("assistant"));
                Assert.IsTrue(job.Ok, job.Message);
                yield return null;
            }
            finally
            {
                Application.logMessageReceived -= handler;
                SessionLaunch.Resident = false;
            }
            Assert.IsEmpty(errors, string.Join("\n", errors));
        }

        [UnityTest]
        public IEnumerator Sandbox_StartsWithChosenCashAndSearchOpensStock()
        {
            ClearSessions();
            SessionLaunch.Sandbox = new SandboxSettings { StartingCash = Money.FromYuan(3000000), Regulation = SandboxSettings.RegulationOff, WarmupDays = 30 };
            SessionLaunch.Resident = false;
            var go = new GameObject("Sandbox");
            MarketSession session = go.AddComponent<MarketSession>();
            yield return null;
            Assert.IsNull(SessionLaunch.Sandbox, "沙盒设置用完就清掉，下一局不会误用");
            Assert.AreEqual(Money.FromYuan(3000000).Units, session.Equity.Units);
            CommandResult opened = session.ShowStockBoard(StockSearch.Find(session.Books, "青禾", 1)[0].Ticker);
            Assert.IsTrue(opened.Ok, opened.Message);
            Assert.AreEqual("DF003", session.ActiveTicker);
        }

        /// <summary>设置了 STOCKSIM_SHOTS 目录时，把当前画面存成 PNG，方便人眼核对。</summary>
        static IEnumerator Shot(string name)
        {
            yield return null;
            string dir = System.Environment.GetEnvironmentVariable("STOCKSIM_SHOTS");
            // Batch mode never renders a frame, so WaitForEndOfFrame would hang there.
            if (string.IsNullOrEmpty(dir) || Application.isBatchMode)
                yield break;
            yield return new WaitForEndOfFrame();
            var texture = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
            texture.Apply();
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".png"), texture.EncodeToPNG());
            Object.Destroy(texture);
        }

        static void ClearSessions()
        {
            SessionLaunch.AutoSave = false;
            ProfileStore.Enabled = false;
            SessionLaunch.RestoreSlot = null;
            SessionLaunch.Sandbox = null;
            SessionLaunch.Difficulty = DifficultyPreset.Standard;
            MarketSession[] sessions = Object.FindObjectsByType<MarketSession>();
            for (int i = 0; i < sessions.Length; i++)
                Object.DestroyImmediate(sessions[i].gameObject);
        }
    }
}
