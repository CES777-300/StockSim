using System;
using System.Collections.Generic;

namespace StockSim.Core
{
    public static class DifficultyPreset
    {
        public const string Casual = "casual";
        public const string Standard = "standard";
        public const string Hard = "hard";
        public const string Hardcore = "hardcore";

        public static string Normalize(string id)
        {
            if (id == Casual || id == Hard || id == Hardcore)
                return id;
            return Standard;
        }

        public static string Label(string id)
        {
            switch (Normalize(id))
            {
                case Casual:
                    return "轻松";
                case Hard:
                    return "严格";
                case Hardcore:
                    return "硬核";
                default:
                    return "标准";
            }
        }

        public static void Apply(SimConfig config, string id)
        {
            if (config == null)
                return;

            string key = Normalize(id);
            config.Difficulty = key;
            int noise = config.NoiseTicks;
            int impulse = config.EventImpulseBps;
            int drift = config.DailyDriftBps;
            switch (key)
            {
                case Casual:
                    config.NoiseTicks = Math.Max(1, noise / 2);
                    config.EventImpulseBps = Math.Max(500, impulse / 2);
                    config.DailyDriftBps = drift / 2;
                    config.Hardcore = false;
                    ThinNews(config, 3);
                    ScaleRegulation(config, 2, 1);
                    break;
                case Hard:
                    config.NoiseTicks = noise < 1 ? 2 : noise * 2;
                    config.EventImpulseBps = impulse + impulse / 2;
                    config.DailyDriftBps = drift + drift / 2;
                    config.Hardcore = false;
                    ScaleRegulation(config, 1, 2);
                    break;
                case Hardcore:
                    config.NoiseTicks = noise < 1 ? 2 : noise * 2;
                    config.EventImpulseBps = impulse < 1 ? 1000 : impulse * 2;
                    config.DailyDriftBps = drift * 2;
                    config.Hardcore = true;
                    ScaleRegulation(config, 1, 3);
                    break;
                default:
                    config.Hardcore = false;
                    break;
            }
        }

        static void ThinNews(SimConfig config, int keepEvery)
        {
            if (keepEvery < 2)
                return;
            config.NewsEveryDays *= keepEvery;
            if (config.Events.Count == 0)
                return;
            var kept = new List<NewsEvent>();
            int generated = 0;
            for (int i = 0; i < config.Events.Count; i++)
            {
                NewsEvent item = config.Events[i];
                if (item.Major)
                {
                    kept.Add(item);
                    continue;
                }
                if (generated % keepEvery == 0)
                    kept.Add(item);
                generated++;
            }
            config.Events.Clear();
            for (int i = 0; i < kept.Count; i++)
                config.Events.Add(kept[i]);
        }

        internal static void ScaleRegulation(SimConfig config, int decayMul, int scoreMul)
        {
            if (config.Regulation == null || config.Regulation.Rules == null)
                return;
            RegulationRules rules = config.Regulation.Rules;
            rules.CalmDecay = Math.Max(1, rules.CalmDecay * decayMul);
            rules.ScoreNumerator = Math.Max(1, rules.ScoreNumerator * scoreMul);
            rules.Validate();
        }
    }
}
