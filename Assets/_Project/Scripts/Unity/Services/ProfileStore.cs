using System;
using System.IO;
using System.Text;
using UnityEngine;
using StockSim.Core;

namespace StockSim.Unity
{
    /// <summary>成就服务。先做本地版；以后接 Steam 只要换一个实现。</summary>
    public interface IAchievementService
    {
        void Unlock(string id);
    }

    public sealed class LocalAchievementService : IAchievementService
    {
        readonly Profile _profile;

        public LocalAchievementService(Profile profile)
        {
            _profile = profile;
        }

        public void Unlock(string id)
        {
            _profile.Achievements.Add(id);
        }
    }

    /// <summary>跨局档案 profile.json，写法和存档一样：先写临时文件，旧文件留作 .bak。</summary>
    public static class ProfileStore
    {
        public static string FilePath => Path.Combine(Application.persistentDataPath, "profile.json");

        /// <summary>测试时关掉，免得把开发者自己的档案写乱。</summary>
        public static bool Enabled = true;

        public static Profile Load()
        {
            if (!Enabled)
                return new Profile();
            Profile profile = TryRead(FilePath) ?? TryRead(FilePath + ".bak");
            return profile ?? new Profile();
        }

        public static void Save(Profile profile)
        {
            if (!Enabled || profile == null)
                return;
            try
            {
                string path = FilePath;
                SaveGame.WriteAtomic(path, profile.ToJson(), TryRead(path) != null);
            }
            catch (Exception error)
            {
                Debug.LogWarning("成长档案保存失败：" + error.Message);
            }
        }

        static Profile TryRead(string path)
        {
            if (!File.Exists(path))
                return null;
            try
            {
                return Profile.Parse(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception error)
            {
                Debug.LogWarning("成长档案 " + path + " 损坏：" + error.Message);
                return null;
            }
        }
    }
}
