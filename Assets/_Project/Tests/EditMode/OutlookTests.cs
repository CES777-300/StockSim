using NUnit.Framework;
using StockSim.Core;
using UnityEngine;
using System.IO;

namespace StockSim.Tests
{
    public class OutlookTests
    {
        static SimConfig Config()
        {
            var config = SimConfig.Load(Path.Combine(Application.dataPath, "_Project", "Data"));
            config.WarmupDays = 0;
            config.StartDate = new CivilDate(2026, 3, 31);
            config.News = null;
            config.Events.Clear();
            config.Investigation = true;
            config.Events.Add(new NewsEvent {
                TradingDayIndex = 1, MinuteOfDay = 605, Headline = "全市场严查违规减持", ArchetypeId = "macro-dongfang-crackdown"
            });
            return config;
        }

        [Test]
        public void Report_FollowsTheActualReleaseAndLocksTheNote()
        {
            var sim = GameSimulation.Start(Config());
            var row = sim.ReadOutlook().Find(e => e.Category == "财报");
            Assert.IsNotNull(row);
            Assert.IsFalse(row.Published);
            Assert.IsTrue(sim.SetOutlookMark(row.Key, true, "观察 \"订单\"\n等待报告"));
            Assert.IsFalse(sim.SetOutlookMark(row.Key, true, new string('x', OutlookNote.MaxLength+1)));
            Assert.IsEmpty(sim.CommandLog);
            var copy = sim.Capture("standard",false,"test");
            Assert.IsTrue(sim.SetOutlookMark(row.Key, false, "修改"));
            var save = SaveData.Parse(copy.ToJson());
            var config = Config();
            GameSimulation.PrepareConfig(config,save);
            var read = GameSimulation.Restore(config,save);
            Assert.AreEqual("观察 \"订单\"\n等待报告", read.OutlookMark(row.Key).Text);
            Assert.IsTrue(read.OutlookMark(row.Key).Follow);
            read.RunToReview();
            var released = read.ReadOutlook().Find(e => e.Key == row.Key);
            Assert.AreEqual(read.FindBook(row.Topic).LastEarningsHeadline,released.Result);
            Assert.IsTrue(released.Published);
            Assert.IsFalse(read.SetOutlookMark(row.Key,false,"更改此前判断"));
            Assert.IsTrue(read.SetOutlookMark(row.Key,false,read.OutlookMark(row.Key).Text));
        }

        [Test]
        public void Policy_BriefingOnlyReadsPublishedItemsAndSurvivesReplay()
        {
            var sim = GameSimulation.Start(Config());
            OutlookIssue First() => sim.ReadOutlook().Find(e => e.Key == "rules/2");
            Assert.IsEmpty(First().Clippings);
            Assert.IsTrue(sim.AdvanceToNextOpen());
            Assert.IsEmpty(First().Clippings);
            sim.RunToReview();
            Assert.AreEqual(1,First().Clippings.Count);
            Assert.IsFalse(First().Published);
            Assert.IsTrue(sim.AdvanceToNextOpen());
            sim.RunToReview();
            StringAssert.Contains("收紧",First().Result);
            var save = SaveData.Parse(sim.Capture("standard", false, "").ToJson());
            var config = Config();
            GameSimulation.PrepareConfig(config,save);
            var replay = GameSimulation.Restore(config,save);
            Assert.AreEqual(First().Result,replay.ReadOutlook().Find(e => e.Key == "rules/2").Result);
        }

        [Test]
        public void Chapter_ShowsOnlyReleasedDispatchesAndReachableDeadlines()
        {
            var config = Config();
            config.Chapters[0].Apply(config);
            var sim = GameSimulation.Start(config);
            var rows = sim.ReadOutlook();
            Assert.IsTrue(rows.TrueForAll(e => !e.Published && e.DueDay < config.WarmupDays + config.Chapter.Days));
            sim.RunToReview();
            var published = sim.ReadOutlook().Find(e => e.Published && e.Category == "特稿");
            Assert.AreEqual(config.Chapter.Events[0],published.Result);
        }
    }
}
