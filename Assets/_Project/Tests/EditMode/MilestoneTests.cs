using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using StockSim.Core;
using UnityEngine;

namespace StockSim.Tests
{
    public sealed class MilestoneTests
    {
        static SimConfig Config() => SimConfig.Load(Path.Combine(Application.dataPath, "_Project", "Data"));

        [Test]
        public void Profile_ChaptersCleared_RoundTrips()
        {
            var profile = new Profile();
            profile.ChaptersCleared.Add("1929");
            profile.ChaptersCleared.Add("theme41");
            Profile parsed = Profile.Parse(profile.ToJson());
            Assert.IsTrue(parsed.ChaptersCleared.Contains("1929"));
            Assert.IsTrue(parsed.ChaptersCleared.Contains("theme41"));
            Assert.AreEqual(2, parsed.ChaptersCleared.Count);
        }

        [Test]
        public void ChapterAchieved_FiresEraThemeAndGrandSlamOnce()
        {
            var chapters = new List<Scenario>
            {
                new Scenario { Id = "1929" },
                new Scenario { Id = "2000" },
                new Scenario { Id = "theme1" },
                new Scenario { Id = "theme2" }
            };
            var profile = new Profile();
            profile.ChaptersCleared.Add("1929");
            profile.ChaptersCleared.Add("2000");
            List<string> hits = Milestones.ChapterAchieved(profile, chapters);
            CollectionAssert.Contains(hits, "era_all");
            CollectionAssert.DoesNotContain(hits, "theme_all");
            CollectionAssert.DoesNotContain(hits, "chapters_all");
            Assert.IsFalse(Milestones.AllChaptersCleared(profile, chapters));
            foreach (string hit in hits)
                profile.Achievements.Add(hit);
            Assert.IsEmpty(Milestones.ChapterAchieved(profile, chapters), "已解锁的成就不再重复");
            profile.ChaptersCleared.Add("theme1");
            profile.ChaptersCleared.Add("theme2");
            hits = Milestones.ChapterAchieved(profile, chapters);
            CollectionAssert.Contains(hits, "theme_all");
            CollectionAssert.Contains(hits, "chapters_all");
            Assert.IsTrue(Milestones.AllChaptersCleared(profile, chapters));
        }

        [Test]
        public void Historian_Ending_WaitsForFullChapterCoverage()
        {
            SimConfig config = Config();
            config.WarmupDays = 0;
            GameSimulation sim = GameSimulation.Start(config);
            var stats = new RunStats { StartDay = 0, PeakEquity = sim.Equity() };
            var reached = new HashSet<string>();
            Assert.IsNull(Milestones.Ending(sim, stats, reached));
            Assert.AreEqual("historian", Milestones.Ending(sim, stats, reached, true));
        }
    }
}
