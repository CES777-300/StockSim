using UnityEngine;
using StockSim.Core;

namespace StockSim.Unity
{
    public sealed class TerminalPrefs
    {
        public const string Prefix = "stocksim.";
        public static bool PersistenceEnabled = true;

        public bool RedUp = true;
        public int FontSize = 15;
        public int SectorColumns = 2;
        public int PreviewCount = 4;
        public bool DefaultMinute = true;
        public int DailyWindow = 90;
        public bool ShowPrevClose = true;
        public bool DefaultMarket = true;
        public int DefaultLots = 1;
        public int CustomFractionBps = 2500;
        public bool ForceEventSpeed = true;
        // 下单前弹确认窗。误触一次 B 键就是几万市值，默认开着。
        public bool ConfirmOrders = true;
        // 简洁交易布局：聚焦大价格、图表和下单卡片，盘口/持仓等高级数据收进折叠条。
        public bool SimpleLayout = true;
        public bool MuteNews, PauseOnFill, PauseOnNews;
        public bool AutoResume = true;
        public int DefaultSpeed = 1;
        public long AlertAboveUnits;
        public long AlertBelowUnits;
        public KeyCode BuyKey = KeyCode.B;
        public KeyCode SellKey = KeyCode.S;
        public KeyCode CancelKey = KeyCode.X;
        public KeyCode PauseKey = KeyCode.Space;
        public KeyCode NextEventKey = KeyCode.N;
        public KeyCode NextOpenKey = KeyCode.O;
        public string Watch = "";
        public string WatchGroup = DefaultGroup;
        public bool ShowAttention = true;
        public bool SoundEnabled = true;
        public int SoundVolume = 65;
        public string Difficulty = DifficultyPreset.Standard;

        public const string DefaultGroup = "默认";

        public static TerminalPrefs Load()
        {
            var prefs = new TerminalPrefs();
            if (!PersistenceEnabled)
                return prefs;
            prefs.RedUp = PlayerPrefs.GetInt(Prefix + "redUp", 1) == 1;
            prefs.FontSize = PlayerPrefs.GetInt(Prefix + "font", 15);
            prefs.SectorColumns = Clamp(PlayerPrefs.GetInt(Prefix + "cols", 2), 2, 4);
            prefs.PreviewCount = Clamp(PlayerPrefs.GetInt(Prefix + "preview", 4), 2, 8);
            prefs.DefaultMinute = PlayerPrefs.GetInt(Prefix + "minute", 1) == 1;
            prefs.DailyWindow = SnapWindow(PlayerPrefs.GetInt(Prefix + "daily", 90));
            prefs.ShowPrevClose = PlayerPrefs.GetInt(Prefix + "prev", 1) == 1;
            prefs.DefaultMarket = PlayerPrefs.GetInt(Prefix + "mkt", 1) == 1;
            prefs.DefaultLots = Clamp(PlayerPrefs.GetInt(Prefix + "lots", 1), 1, 20);
            prefs.CustomFractionBps = Clamp(PlayerPrefs.GetInt(Prefix + "frac", 2500), 100, 10000);
            prefs.ForceEventSpeed = PlayerPrefs.GetInt(Prefix + "force1", 1) == 1;
            prefs.ConfirmOrders = PlayerPrefs.GetInt(Prefix + "confirmOrder", 1) == 1;
            prefs.SimpleLayout = PlayerPrefs.GetInt(Prefix + "simpleLayout", 1) == 1;
            prefs.PauseOnFill = PlayerPrefs.GetInt(Prefix + "pauseFill", 0) == 1;
            prefs.PauseOnNews = PlayerPrefs.GetInt(Prefix + "pauseNews", 0) == 1;
            prefs.MuteNews = PlayerPrefs.GetInt(Prefix + "muteNews", 0) == 1;
            prefs.AutoResume = PlayerPrefs.GetInt(Prefix + "autoResume", 1) == 1;
            prefs.DefaultSpeed = PlayerPrefs.GetInt(Prefix + "speed", 1);
            prefs.AlertAboveUnits = Long(PlayerPrefs.GetString(Prefix + "alertUp", "0"));
            prefs.AlertBelowUnits = Long(PlayerPrefs.GetString(Prefix + "alertDown", "0"));
            prefs.BuyKey = ReadKey("buy", KeyCode.B);
            prefs.SellKey = ReadKey("sell", KeyCode.S);
            prefs.CancelKey = ReadKey("cancel", KeyCode.X);
            prefs.PauseKey = ReadKey("pause", KeyCode.Space);
            prefs.NextEventKey = ReadKey("event", KeyCode.N);
            prefs.NextOpenKey = ReadKey("open", KeyCode.O);
            prefs.Watch = PlayerPrefs.GetString(Prefix + "watch", "");
            prefs.WatchGroup = PlayerPrefs.GetString(Prefix + "watchGroup", DefaultGroup);
            prefs.ShowAttention = PlayerPrefs.GetInt(Prefix + "attention", 1) == 1;
            prefs.SoundEnabled = PlayerPrefs.GetInt(Prefix + "sound", 1) == 1;
            prefs.SoundVolume = Clamp(PlayerPrefs.GetInt(Prefix + "volume", 65), 0, 100);
            prefs.Difficulty = DifficultyPreset.Normalize(PlayerPrefs.GetString(Prefix + "difficulty", DifficultyPreset.Standard));
            prefs.MigrateWatch();
            if (string.IsNullOrEmpty(prefs.WatchGroup))
                prefs.WatchGroup = DefaultGroup;
            return prefs;
        }

        public void Save()
        {
            if (!PersistenceEnabled)
                return;
            PlayerPrefs.SetInt(Prefix + "redUp", RedUp ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "font", FontSize);
            PlayerPrefs.SetInt(Prefix + "cols", SectorColumns);
            PlayerPrefs.SetInt(Prefix + "preview", PreviewCount);
            PlayerPrefs.SetInt(Prefix + "minute", DefaultMinute ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "daily", DailyWindow);
            PlayerPrefs.SetInt(Prefix + "prev", ShowPrevClose ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "mkt", DefaultMarket ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "lots", DefaultLots);
            PlayerPrefs.SetInt(Prefix + "frac", CustomFractionBps);
            PlayerPrefs.SetInt(Prefix + "force1", ForceEventSpeed ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "confirmOrder", ConfirmOrders ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "simpleLayout", SimpleLayout ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "pauseFill", PauseOnFill ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "pauseNews", PauseOnNews ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "muteNews", MuteNews ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "autoResume", AutoResume ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "speed", DefaultSpeed);
            PlayerPrefs.SetString(Prefix + "alertUp", AlertAboveUnits.ToString());
            PlayerPrefs.SetString(Prefix + "alertDown", AlertBelowUnits.ToString());
            WriteKey("buy", BuyKey);
            WriteKey("sell", SellKey);
            WriteKey("cancel", CancelKey);
            WriteKey("pause", PauseKey);
            WriteKey("event", NextEventKey);
            WriteKey("open", NextOpenKey);
            PlayerPrefs.SetString(Prefix + "watch", Watch ?? "");
            PlayerPrefs.SetString(Prefix + "watchGroup", WatchGroup ?? DefaultGroup);
            PlayerPrefs.SetInt(Prefix + "attention", ShowAttention ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "sound", SoundEnabled ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "volume", SoundVolume);
            PlayerPrefs.SetString(Prefix + "difficulty", DifficultyPreset.Normalize(Difficulty));
            PlayerPrefs.Save();
        }

        public bool Watching(string ticker)
        {
            return ContainsTicker(TickersIn(WatchGroup), ticker);
        }

        public void ToggleWatch(string ticker)
        {
            if (string.IsNullOrEmpty(ticker))
                return;
            MigrateWatch();
            string group = string.IsNullOrEmpty(WatchGroup) ? DefaultGroup : WatchGroup;
            var list = SplitTickers(TickersIn(group));
            if (ContainsTicker(string.Join(",", list.ToArray()), ticker))
                list.Remove(ticker);
            else
                list.Add(ticker);
            WriteGroup(group, list);
        }

        public string[] GroupNames()
        {
            MigrateWatch();
            var names = new System.Collections.Generic.List<string>();
            names.Add(DefaultGroup);
            if (string.IsNullOrEmpty(Watch))
                return names.ToArray();
            string[] blocks = Watch.Split('|');
            for (int i = 0; i < blocks.Length; i++)
            {
                string name = BlockName(blocks[i]);
                if (name.Length > 0 && !names.Contains(name))
                    names.Add(name);
            }
            return names.ToArray();
        }

        public string TickersIn(string group)
        {
            MigrateWatch();
            if (string.IsNullOrEmpty(group))
                group = DefaultGroup;
            if (string.IsNullOrEmpty(Watch))
                return "";
            string[] blocks = Watch.Split('|');
            for (int i = 0; i < blocks.Length; i++)
            {
                if (BlockName(blocks[i]) != group)
                    continue;
                int colon = blocks[i].IndexOf(':');
                return colon < 0 ? "" : blocks[i].Substring(colon + 1);
            }
            return "";
        }

        public void AddGroup(string name)
        {
            if (string.IsNullOrEmpty(name))
                return;
            MigrateWatch();
            string[] existing = GroupNames();
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i] == name)
                {
                    WatchGroup = name;
                    return;
                }
            }
            if (string.IsNullOrEmpty(Watch))
                Watch = DefaultGroup + ":";
            Watch += "|" + name + ":";
            WatchGroup = name;
        }

        public string NextGroupName()
        {
            int n = GroupNames().Length + 1;
            return "分组" + n;
        }

        void MigrateWatch()
        {
            if (string.IsNullOrEmpty(Watch))
            {
                Watch = DefaultGroup + ":";
                return;
            }
            if (Watch.IndexOf(':') >= 0)
                return;
            Watch = DefaultGroup + ":" + Watch;
        }

        void WriteGroup(string group, System.Collections.Generic.List<string> tickers)
        {
            string[] names = GroupNames();
            bool found = false;
            var blocks = new System.Collections.Generic.List<string>();
            for (int i = 0; i < names.Length; i++)
            {
                string body = names[i] == group ? string.Join(",", tickers.ToArray()) : TickersIn(names[i]);
                if (names[i] == group)
                    found = true;
                blocks.Add(names[i] + ":" + body);
            }
            if (!found)
                blocks.Add(group + ":" + string.Join(",", tickers.ToArray()));
            Watch = string.Join("|", blocks.ToArray());
        }

        static System.Collections.Generic.List<string> SplitTickers(string text)
        {
            var list = new System.Collections.Generic.List<string>();
            if (string.IsNullOrEmpty(text))
                return list;
            string[] parts = text.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length > 0 && !list.Contains(parts[i]))
                    list.Add(parts[i]);
            }
            return list;
        }

        static bool ContainsTicker(string csv, string ticker)
        {
            if (string.IsNullOrEmpty(csv) || string.IsNullOrEmpty(ticker))
                return false;
            string[] parts = csv.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == ticker)
                    return true;
            }
            return false;
        }

        static string BlockName(string block)
        {
            if (string.IsNullOrEmpty(block))
                return DefaultGroup;
            int colon = block.IndexOf(':');
            if (colon <= 0)
                return DefaultGroup;
            return block.Substring(0, colon);
        }

        static long Long(string text)
        {
            long value;
            if (long.TryParse(text, out value))
                return value;
            return 0;
        }

        static int Clamp(int value, int min, int max)
        {
            if (value < min)
                return min;
            if (value > max)
                return max;
            return value;
        }

        static int SnapWindow(int value)
        {
            if (value <= 60)
                return 60;
            if (value <= 90)
                return 90;
            return 120;
        }

        static KeyCode ReadKey(string name, KeyCode fallback)
        {
            int raw = PlayerPrefs.GetInt(Prefix + name, (int)fallback);
            if (!System.Enum.IsDefined(typeof(KeyCode), raw))
                return fallback;
            return (KeyCode)raw;
        }

        void WriteKey(string name, KeyCode code)
        {
            PlayerPrefs.SetInt(Prefix + name, (int)code);
        }
    }
}
