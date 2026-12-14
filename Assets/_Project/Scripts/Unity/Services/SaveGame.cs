using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using StockSim.Core;

namespace StockSim.Unity
{
    /// <summary>
    /// 存档槽：一个自动存档和三个手动槽，放在 persistentDataPath/saves 下。
    /// 每次写入先写临时文件再替换，旧文件留作 .bak；主文件读不出来时自动退回 .bak。
    /// </summary>
    public static class SaveGame
    {
        public const string Auto = "auto";
        public static readonly string[] Manual = { "1", "2", "3" };

        public static string Directory => Path.Combine(Application.persistentDataPath, "saves");

        public static string PathFor(string slot)
        {
            return Path.Combine(Directory, "slot-" + slot + ".json");
        }

        public static string Label(string slot)
        {
            return slot == Auto ? "自动存档" : "存档 " + slot;
        }

        public static void Write(string slot, SaveData save)
        {
            string path = PathFor(slot);
            WriteAtomic(path, save.ToJson(), TryRead(path) != null);
        }

        internal static void WriteAtomic(string path, string json, bool validPrevious)
        {
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            // Never rotate a broken primary over the last good backup.
            if (File.Exists(path))
                File.Replace(temp, path, validPrevious ? path + ".bak" : null);
            else
                File.Move(temp, path);
        }

        public static SaveData Read(string slot)
        {
            string path = PathFor(slot);
            SaveData save = TryRead(path);
            if (save != null)
                return save;
            save = TryRead(path + ".bak");
            if (save != null)
                Debug.LogWarning(Label(slot) + "读不出来，已退回上一份备份。");
            return save;
        }

        /// <summary>最近写入的一份存档的槽名；一份都没有时是 null。</summary>
        public static string Latest()
        {
            string best = null;
            DateTime newest = DateTime.MinValue;
            foreach (string slot in AllSlots())
            {
                string path = PathFor(slot);
                if (TryRead(path) == null)
                {
                    path += ".bak";
                    if (TryRead(path) == null)
                        continue;
                }
                DateTime when = File.GetLastWriteTimeUtc(path);
                if (when > newest)
                {
                    newest = when;
                    best = slot;
                }
            }
            return best;
        }

        public static string[] AllSlots()
        {
            var all = new string[Manual.Length + 1];
            all[0] = Auto;
            Array.Copy(Manual, 0, all, 1, Manual.Length);
            return all;
        }

        public static string Now()
        {
            return DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        static SaveData TryRead(string path)
        {
            if (!File.Exists(path))
                return null;
            try
            {
                return SaveData.Parse(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception error)
            {
                Debug.LogWarning("存档 " + path + " 损坏：" + error.Message);
                return null;
            }
        }
    }
}
