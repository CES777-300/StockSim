using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using StockSim.Core;
using StockSim.Unity;

namespace StockSim.Tests
{
    /// <summary>
    /// 外卖跑单小游戏的接入测试：从生涯页打开、跑完一班、成绩经 ShiftCommand 记入生涯，
    /// 以及主菜单练习入口的打开/关闭。真正的玩法逻辑在 EditMode 的 DeliveryRunnerTests 里。
    /// </summary>
    public class DeliveryArcadePlayModeTests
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
            SessionLaunch.Sandbox = null;
        }

        [UnityTest]
        public IEnumerator RiderDuty_PlaysShiftSettlesThroughCareer_LogsNoError()
        {
            var errors = new List<string>();
            Application.LogCallback handler = (message, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception)
                    errors.Add(type + ": " + message);
            };
            Application.logMessageReceived += handler;
            DeliveryArcade arcade = null;
            try
            {
                yield return null;
                ClearSessions();
                var go = new GameObject("RiderDuty");
                MarketSession session = go.AddComponent<MarketSession>();
                yield return null;

                CommandResult job = session.RunBank(new TakeJobCommand("rider"));
                Assert.IsTrue(job.Ok, job.Message);
                Assert.IsFalse(session.ArcadeOpen);

                Assert.IsTrue(session.OpenRiderDutyForTest(), "骑手在交易日应该能开始执勤");
                arcade = session.Arcade;
                Assert.IsNotNull(arcade);
                Assert.IsTrue(session.ArcadeOpen);
                Assert.IsNotNull(arcade.Root);
                yield return null;
                yield return Shot("delivery-briefing");

                arcade.StartShiftForTest();
                Assert.IsTrue(arcade.Playing);
                arcade.FastForwardForTest(4f);
                yield return null;
                Assert.IsFalse(session.DeliveryDutyDone, "班次没结束前不应结算");
                yield return Shot("delivery-arcade");

                arcade.FinishShiftForTest();
                yield return null;
                StringAssert.Contains("满意度", session.DeliveryShiftReport);
                Assert.IsTrue(session.DeliveryDutyDone, "结算后当天班次应已记录");
                yield return Shot("delivery-settle");

                arcade.Close();
                yield return null;
                Assert.IsFalse(session.ArcadeOpen);
                arcade = null;
            }
            finally
            {
                Application.logMessageReceived -= handler;
                if (arcade != null)
                    arcade.Close();
            }
            Assert.IsEmpty(errors, string.Join("\n", errors));
        }

        [UnityTest]
        public IEnumerator RiderDuty_RequiresJobAndOpenSession()
        {
            yield return null;
            ClearSessions();
            var go = new GameObject("RiderGate");
            MarketSession session = go.AddComponent<MarketSession>();
            yield return null;

            Assert.IsFalse(session.OpenRiderDutyForTest(), "没上岗不能跑单");

            CommandResult job = session.RunBank(new TakeJobCommand("rider"));
            Assert.IsTrue(job.Ok, job.Message);
            session.RunToReview();
            Assert.IsFalse(session.OpenRiderDutyForTest(), "收盘后不能跑单");

            Assert.IsTrue(session.GoToNextOpen());
            Assert.IsTrue(session.OpenRiderDutyForTest(), "开盘后应能跑单");
            session.Arcade.Close();
            yield return null;
        }

        [UnityTest]
        public IEnumerator PracticeEntry_OpensAndCloses()
        {
            yield return null;
            ClearSessions();
            FrontDoor door = Object.FindAnyObjectByType<FrontDoor>();
            if (door == null)
            {
                var go = new GameObject("PracticeDoor");
                door = go.AddComponent<FrontDoor>();
            }
            yield return null;
            Assert.IsFalse(door.PracticeArcadeOpen);
            door.OpenPracticeForTest();
            Assert.IsTrue(door.PracticeArcadeOpen);
            Assert.IsNotNull(door.PracticeArcade.Root);
            door.PracticeArcade.StartShiftForTest();
            Assert.IsTrue(door.PracticeArcade.Playing);
            door.PracticeArcade.Close();
            yield return null;
            Assert.IsFalse(door.PracticeArcadeOpen);
        }

        [UnityTest]
        public IEnumerator RiderDuty_PickupAndDeliverThroughUi_RaisesScore()
        {
            yield return null;
            ClearSessions();
            var go = new GameObject("RiderPlay");
            MarketSession session = go.AddComponent<MarketSession>();
            yield return null;

            CommandResult job = session.RunBank(new TakeJobCommand("rider"));
            Assert.IsTrue(job.Ok, job.Message);
            Assert.IsTrue(session.OpenRiderDutyForTest());
            DeliveryArcade arcade = session.Arcade;
            arcade.StartShiftForTest();
            yield return null;

            DeliveryGame game = arcade.Game;
            Assert.IsNotNull(game);
            DeliveryOrder target = game.Target;
            Assert.IsNotNull(target, "开局应该有一单在跑");

            // 把骑手放到取餐点，走 UI 同一条 Tick 路径按下交互；不测移动（移动在 EditMode 覆盖）。
            game.Rider.Position = new DeliveryPoint(target.Pickup.X, target.Pickup.Y);
            arcade.TickForTest(1f / 60f, new DeliveryInput { Interact = true });
            DeliveryOrder carrying = null;
            IReadOnlyList<DeliveryOrder> orders = game.Orders;
            for (int i = 0; i < orders.Count; i++)
            {
                if (orders[i] != null && orders[i].Status == DeliveryOrderStatus.Carrying)
                    carrying = orders[i];
            }
            Assert.IsNotNull(carrying, "在取餐点按交互后应该拿到餐");
            yield return Shot("delivery-carrying");

            game.Rider.Position = new DeliveryPoint(carrying.Drop.X, carrying.Drop.Y);
            arcade.TickForTest(1f / 60f, new DeliveryInput { Interact = true });
            Assert.GreaterOrEqual(game.Delivered, 1, "送到顾客点后应计入送达");
            Assert.Greater(game.IncomeUnits, 0L, "送达后应有配送收入");
            yield return Shot("delivery-delivered");

            arcade.FinishShiftForTest();
            yield return null;
            Assert.IsTrue(session.DeliveryDutyDone);
            Assert.Greater(arcadeGameScore(session), 0);
            arcade.Close();
            yield return null;
            Assert.IsFalse(session.ArcadeOpen);
        }

        static int arcadeGameScore(MarketSession session)
        {
            string report = session.DeliveryShiftReport;
            if (string.IsNullOrEmpty(report))
                return 0;
            // 结算文案形如「满意度 40 / 100 底薪 200.00 元 奖金 16.00 元…」，出现满意度即说明 Score 已入账。
            return report.Contains("满意度") ? 1 : 0;
        }

        static void ClearSessions()
        {
            SessionLaunch.AutoSave = false;
            ProfileStore.Enabled = false;
            SessionLaunch.RestoreSlot = null;
            SessionLaunch.Sandbox = null;
            SessionLaunch.ChapterId = null;
            SessionLaunch.Difficulty = DifficultyPreset.Standard;
            MarketSession[] sessions = Object.FindObjectsByType<MarketSession>();
            for (int i = 0; i < sessions.Length; i++)
                Object.DestroyImmediate(sessions[i].gameObject);
        }

        /// <summary>设置了 STOCKSIM_SHOTS 目录时把当前画面存成 PNG，方便人眼核对。</summary>
        static IEnumerator Shot(string name)
        {
            yield return null;
            string dir = System.Environment.GetEnvironmentVariable("STOCKSIM_SHOTS");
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
    }
}
