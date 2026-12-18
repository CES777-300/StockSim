using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace StockSim.Core
{
    /// <summary>破产博物馆里的一件展品：一次失败。</summary>
    public sealed class MuseumEntry
    {
        public string Kind = "";
        public string GameDate = "";
        public string RealDate = "";
        public string Peak = "";
        public string Lesson = "";
    }

    /// <summary>
    /// 跨局保留的成长档案：交易员等级、技能、图鉴、破产博物馆、成就、结局。
    /// 只给信息和效率；不存任何一局里的钱。
    /// </summary>
    public sealed class Profile
    {
        public const int MaxLevel = 30;

        public long Xp;
        public readonly Dictionary<string, int> Skills = new Dictionary<string, int>();
        public readonly HashSet<string> Exchanges = new HashSet<string>();
        public readonly HashSet<string> Sectors = new HashSet<string>();
        public readonly HashSet<string> Researched = new HashSet<string>();
        public readonly HashSet<string> NewsKinds = new HashSet<string>();
        public readonly HashSet<string> Achievements = new HashSet<string>();
        public readonly HashSet<string> Endings = new HashSet<string>();
        public readonly HashSet<string> ChaptersCleared = new HashSet<string>();
        public readonly List<MuseumEntry> Museum = new List<MuseumEntry>();
        public int Runs;

        /// <summary>等级 = √(经验 / 100) + 1，最高 30。</summary>
        public int Level
        {
            get
            {
                int level = (int)Math.Floor(Math.Sqrt(Xp / 100.0)) + 1;
                return Math.Min(MaxLevel, Math.Max(1, level));
            }
        }

        public long XpForLevel(int level)
        {
            long step = level - 1;
            return step * step * 100L;
        }

        public int SkillPoints
        {
            get
            {
                int spent = 0;
                foreach (KeyValuePair<string, int> pair in Skills)
                    spent += pair.Value;
                return Level - 1 - spent;
            }
        }

        public bool Raise(string skill)
        {
            if (Array.IndexOf(Core.Skills.All, skill) < 0 || SkillPoints <= 0)
                return false;
            int now = Core.Skills.Level(Skills, skill);
            if (now >= Core.Skills.MaxLevel)
                return false;
            Skills[skill] = now + 1;
            return true;
        }

        public string ToJson()
        {
            var json = new StringBuilder();
            json.Append("{\"xp\":").Append(Xp.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"runs\":").Append(Runs.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"skills\":{");
            bool first = true;
            foreach (KeyValuePair<string, int> pair in Skills)
            {
                if (!first)
                    json.Append(',');
                first = false;
                CommandCodec.Str(json, pair.Key);
                json.Append(':').Append(pair.Value.ToString(CultureInfo.InvariantCulture));
            }
            json.Append('}');
            Set(json, "exchanges", Exchanges);
            Set(json, "sectors", Sectors);
            Set(json, "researched", Researched);
            Set(json, "news", NewsKinds);
            Set(json, "achievements", Achievements);
            Set(json, "endings", Endings);
            Set(json, "chapters", ChaptersCleared);
            json.Append(",\"museum\":[");
            for (int i = 0; i < Museum.Count; i++)
            {
                MuseumEntry entry = Museum[i];
                if (i > 0)
                    json.Append(',');
                json.Append("{\"kind\":");
                CommandCodec.Str(json, entry.Kind);
                json.Append(",\"game\":");
                CommandCodec.Str(json, entry.GameDate);
                json.Append(",\"real\":");
                CommandCodec.Str(json, entry.RealDate);
                json.Append(",\"peak\":");
                CommandCodec.Str(json, entry.Peak);
                json.Append(",\"lesson\":");
                CommandCodec.Str(json, entry.Lesson);
                json.Append('}');
            }
            json.Append("]}");
            return json.ToString();
        }

        public static Profile Parse(string text)
        {
            var profile = new Profile();
            if (string.IsNullOrEmpty(text))
                return profile;
            JsonValue root = JsonValue.Parse(text);
            profile.Xp = root.Has("xp") ? root.Require("xp").AsLong() : 0;
            profile.Runs = root.Has("runs") ? root.Require("runs").AsInt() : 0;
            if (root.Has("skills"))
            {
                foreach (KeyValuePair<string, JsonValue> pair in root.Require("skills").Object)
                    profile.Skills[pair.Key] = pair.Value.AsInt();
            }
            Read(root, "exchanges", profile.Exchanges);
            Read(root, "sectors", profile.Sectors);
            Read(root, "researched", profile.Researched);
            Read(root, "news", profile.NewsKinds);
            Read(root, "achievements", profile.Achievements);
            Read(root, "endings", profile.Endings);
            Read(root, "chapters", profile.ChaptersCleared);
            if (root.Has("museum"))
            {
                List<JsonValue> items = root.Require("museum").Array;
                for (int i = 0; i < items.Count; i++)
                {
                    profile.Museum.Add(new MuseumEntry
                    {
                        Kind = items[i].Require("kind").AsString(),
                        GameDate = items[i].Require("game").AsString(),
                        RealDate = items[i].Require("real").AsString(),
                        Peak = items[i].Require("peak").AsString(),
                        Lesson = items[i].Require("lesson").AsString()
                    });
                }
            }
            return profile;
        }

        static void Set(StringBuilder json, string key, HashSet<string> values)
        {
            json.Append(",\"").Append(key).Append("\":[");
            bool first = true;
            foreach (string value in values)
            {
                if (!first)
                    json.Append(',');
                first = false;
                CommandCodec.Str(json, value);
            }
            json.Append(']');
        }

        static void Read(JsonValue root, string key, HashSet<string> into)
        {
            if (!root.Has(key))
                return;
            List<JsonValue> items = root.Require(key).Array;
            for (int i = 0; i < items.Count; i++)
                into.Add(items[i].AsString());
        }
    }
}
