using NUnit.Framework;
using StockSim.Core;
using StockSim.Unity;
using UnityEngine;

namespace StockSim.Tests
{
    public class DifficultyTests
    {
        [Test]
        public void Casual_HalvesNoise_KeepsMajorNews()
        {
            SimConfig config = SimConfig.Load(DataDir());
            int noise = config.NoiseTicks;
            int impulse = config.EventImpulseBps;
            int events = config.Events.Count;
            int majors = 0;
            for (int i = 0; i < config.Events.Count; i++)
            {
                if (config.Events[i].Major)
                    majors++;
            }

            DifficultyPreset.Apply(config, DifficultyPreset.Casual);
            Assert.AreEqual(DifficultyPreset.Casual, config.Difficulty);
            Assert.AreEqual(noise / 2, config.NoiseTicks);
            Assert.AreEqual(impulse / 2, config.EventImpulseBps);
            Assert.IsFalse(config.Hardcore);
            Assert.Less(config.Events.Count, events);
            int keptMajors = 0;
            for (int i = 0; i < config.Events.Count; i++)
            {
                if (config.Events[i].Major)
                    keptMajors++;
            }
            Assert.AreEqual(majors, keptMajors);
            Assert.Greater(config.Regulation.Rules.CalmDecay, 8);
        }

        [Test]
        public void Hardcore_MarksCareerAndRaisesImpulse()
        {
            SimConfig config = SimConfig.Load(DataDir());
            int impulse = config.EventImpulseBps;
            DifficultyPreset.Apply(config, DifficultyPreset.Hardcore);
            Assert.IsTrue(config.Hardcore);
            Assert.AreEqual(impulse * 2, config.EventImpulseBps);
            config.WarmupDays = 0;
            GameSimulation sim = GameSimulation.Start(config);
            Assert.IsTrue(sim.Career.Hardcore);
        }

        [Test]
        public void WatchGroups_MigrateAndAdd()
        {
            var prefs = new TerminalPrefs();
            prefs.Watch = "AAA,BBB";
            prefs.ToggleWatch("CCC");
            Assert.AreEqual(TerminalPrefs.DefaultGroup, prefs.WatchGroup);
            Assert.IsTrue(prefs.Watching("CCC"));
            Assert.IsTrue(prefs.TickersIn(TerminalPrefs.DefaultGroup).Contains("AAA"));
            prefs.AddGroup("短线");
            Assert.AreEqual("短线", prefs.WatchGroup);
            Assert.AreEqual(2, prefs.GroupNames().Length);
            prefs.ToggleWatch("AAA");
            Assert.IsTrue(prefs.Watching("AAA"));
            prefs.WatchGroup = TerminalPrefs.DefaultGroup;
            Assert.IsTrue(prefs.Watching("AAA"));
        }

        static string DataDir()
        {
            return System.IO.Path.Combine(Application.dataPath, "_Project", "Data");
        }
    }
}
