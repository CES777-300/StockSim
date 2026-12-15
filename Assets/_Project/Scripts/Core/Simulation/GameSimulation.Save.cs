using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace StockSim.Core
{
    /// <summary>
    /// 一份存档：开局参数 + 命令日志 + 存档时刻。读档时用同一种子开局，重放日志，再走到存档时刻。
    /// 摘要字段（日期、总资产）只给菜单显示，不参与还原。
    /// </summary>
    public sealed class SaveData
    {
        public const int Version = 1;

        public ulong Seed;
        public string ChapterId = "";
        public bool Investigation;
        public bool UpdatedModel = true;
        public int MarketModel;
        public bool CampaignV3;
        public string Difficulty = DifficultyPreset.Standard;
        public bool Resident;
        public int Day;
        public int Minute;
        public bool Completed;
        public string SavedAt = "";
        public string DateText = "";
        public string EquityText = "";
        public readonly List<RecordedCommand> Log = new List<RecordedCommand>();
        public readonly Dictionary<string, OutlookNote> Outlook = new Dictionary<string, OutlookNote>();
        /// <summary>开局时的技能等级。技能影响调研费，所以重放也要用同一套。</summary>
        public readonly Dictionary<string, int> Skills = new Dictionary<string, int>();
        /// <summary>沙盒局的开局设置；普通局为 null。</summary>
        public SandboxSettings Sandbox;
        public RunStats Stats;
        public readonly HashSet<string> Endings = new HashSet<string>();

        static void WriteSet(StringBuilder json, HashSet<string> values)
        {
            json.Append('[');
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

        public string ToJson()
        {
            var json = new StringBuilder();
            json.Append("{\"version\":").Append(Version.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"chapter\":");
            CommandCodec.Str(json, ChapterId);
            json.Append(",\"case\":").Append(Investigation ? "true" : "false");
            json.Append(",\"updatedModel\":").Append(UpdatedModel ? "true" : "false");
            json.Append(",\"marketModel\":").Append(MarketModel);
            json.Append(",\"campaignV3\":").Append(CampaignV3 ? "true" : "false");
            json.Append(",\"seed\":");
            CommandCodec.Str(json, Seed.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"difficulty\":");
            CommandCodec.Str(json, Difficulty);
            json.Append(",\"resident\":").Append(Resident ? "true" : "false");
            json.Append(",\"day\":").Append(Day.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"minute\":").Append(Minute.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"completed\":").Append(Completed ? "true" : "false");
            json.Append(",\"savedAt\":");
            CommandCodec.Str(json, SavedAt);
            json.Append(",\"date\":");
            CommandCodec.Str(json, DateText);
            json.Append(",\"equity\":");
            CommandCodec.Str(json, EquityText);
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
            if (Stats != null)
            {
                json.Append(",\"run\":{");
                json.Append("\"start\":").Append(Stats.StartDay);
                json.Append(",\"peak\":").Append(Stats.PeakEquity.Units);
                json.Append(",\"fills\":").Append(Stats.Fills);
                json.Append(",\"research\":").Append(Stats.Researches);
                json.Append(",\"bankrupt\":").Append(Stats.EverBankrupt ? "true" : "false");
                json.Append(",\"jailed\":").Append(Stats.EverJailed ? "true" : "false");
                json.Append(",\"liquidated\":").Append(Stats.EverLiquidated ? "true" : "false");
                json.Append(",\"profit\":").Append(Stats.ProfitableDay ? "true" : "false");
                json.Append(",\"exchanges\":");
                WriteSet(json, Stats.TradedExchanges);
                json.Append(",\"endings\":");
                WriteSet(json, Endings);
                json.Append('}');
            }
            if (Sandbox != null)
                json.Append(",\"sandbox\":").Append(Sandbox.ToJson());
            OutlookNote.Write(json, Outlook);
            json.Append(",\"log\":[");
            for (int i = 0; i < Log.Count; i++)
            {
                if (i > 0)
                    json.Append(',');
                json.Append('\n').Append(CommandCodec.Encode(Log[i]));
            }
            json.Append("]}");
            return json.ToString();
        }

        public static SaveData Parse(string text)
        {
            JsonValue root = JsonValue.Parse(text);
            if (root.Has("version") && root.Require("version").AsInt() != Version)
                throw new System.FormatException("无法识别的存档版本");
            var save = new SaveData
            {
                ChapterId = root.Has("chapter") ? root.Require("chapter").AsString() : "",
                Investigation = root.Has("case") && root.Require("case").AsBool(),
                UpdatedModel = root.Has("updatedModel") && root.Require("updatedModel").AsBool(),
                CampaignV3 = root.Has("campaignV3") && root.Require("campaignV3").AsBool(),
                MarketModel = root.Has("marketModel") ? root.Require("marketModel").AsInt() : 0,
                Seed = ulong.Parse(root.Require("seed").AsString(), CultureInfo.InvariantCulture),
                Difficulty = root.Require("difficulty").AsString(),
                Resident = root.Require("resident").AsBool(),
                Day = root.Require("day").AsInt(),
                Minute = root.Require("minute").AsInt(),
                Completed = root.Has("completed") && root.Require("completed").AsBool(),
                SavedAt = root.Has("savedAt") ? root.Require("savedAt").AsString() : "",
                DateText = root.Has("date") ? root.Require("date").AsString() : "",
                EquityText = root.Has("equity") ? root.Require("equity").AsString() : ""
            };
            if (save.Day < 0 || save.Minute < 0 || save.Minute > 1440)
                throw new System.FormatException("存档时间无效");
            if (root.Has("skills"))
            {
                foreach (KeyValuePair<string, JsonValue> pair in root.Require("skills").Object)
                    save.Skills[pair.Key] = pair.Value.AsInt();
            }
            if (root.Has("run"))
            {
                JsonValue run = root.Require("run");
                save.Stats = new RunStats
                {
                    StartDay = run.Require("start").AsInt(),
                    PeakEquity = Money.FromUnits(run.Require("peak").AsLong()),
                    Fills = run.Require("fills").AsInt(),
                    Researches = run.Require("research").AsInt(),
                    EverBankrupt = run.Require("bankrupt").AsBool(),
                    EverJailed = run.Require("jailed").AsBool(),
                    EverLiquidated = run.Require("liquidated").AsBool(),
                    ProfitableDay = run.Require("profit").AsBool()
                };
                foreach (JsonValue item in run.Require("exchanges").Array)
                    save.Stats.TradedExchanges.Add(item.AsString());
                foreach (JsonValue item in run.Require("endings").Array)
                    save.Endings.Add(item.AsString());
            }
            if (root.Has("sandbox"))
                save.Sandbox = SandboxSettings.Read(root.Require("sandbox"));
            if (root.Has("outlook"))
                OutlookNote.Read(root.Require("outlook"), save.Outlook);
            List<JsonValue> log = root.Require("log").Array;
            for (int i = 0; i < log.Count; i++)
                save.Log.Add(CommandCodec.Decode(log[i]));
            return save;
        }
    }

    public sealed partial class GameSimulation
    {
        public SaveData Capture(string difficulty, bool resident, string savedAt)
        {
            var save = new SaveData
            {
                Seed = Seed,
                ChapterId = Chapter?.Id ?? "",
                Investigation = Investigation,
                UpdatedModel = _updatedModel,
                MarketModel = _books.ModelVersion,
                CampaignV3 = CampaignV3,
                Difficulty = DifficultyPreset.Normalize(difficulty),
                Resident = resident,
                Day = _day,
                Minute = _minute,
                Completed = _minuteCompleted,
                SavedAt = savedAt ?? "",
                DateText = _date + " " + Clock.TimeText,
                EquityText = EarningsCalendar.Big(Equity())
            };
            save.Log.AddRange(_commandLog);
            foreach (var pair in _outlookNotes)
                save.Outlook.Add(pair.Key, pair.Value);
            foreach (KeyValuePair<string, int> pair in _skills)
                save.Skills[pair.Key] = pair.Value;
            return save;
        }

        /// <summary>
        /// 按存档重开一局。config 要先按存档的种子和难度准备好（见 <see cref="PrepareConfig"/>）。
        /// </summary>
        public static GameSimulation Restore(SimConfig config, SaveData save)
        {
            GameSimulation sim = Start(config, save.Resident);
            sim.PlayLog(save.Log);
            sim._commandLog.AddRange(save.Log);
            sim.CatchUp(new GameClock(save.Day, sim._date, save.Minute));
            if (save.Completed && sim.Phase == SessionPhase.Trading && !sim._minuteCompleted)
                sim.CompleteMinute();
            foreach (var pair in save.Outlook)
                sim._outlookNotes.Add(pair.Key, pair.Value);
            return sim;
        }

        public static void PrepareConfig(SimConfig config, SaveData save)
        {
            config.Seed = save.Seed;
            config.UpdatedModel = save.UpdatedModel;
            config.MarketModel = save.MarketModel;
            config.CampaignV3 = save.CampaignV3;
            config.Investigation = save.Investigation;
            if (!string.IsNullOrEmpty(save.ChapterId))
            {
                var chapter = config.Chapters.Find(c => c.Id == save.ChapterId);
                if (chapter == null) throw new System.FormatException("找不到存档对应的专题");
                chapter.Apply(config);
            }
            config.Skills.Clear();
            foreach (KeyValuePair<string, int> pair in save.Skills)
                config.Skills[pair.Key] = pair.Value;
            DifficultyPreset.Apply(config, save.Difficulty);
            if (save.Sandbox != null)
                save.Sandbox.Apply(config);
            config.Seed = save.Seed;
        }
    }
}
