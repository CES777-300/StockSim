// Standalone runner for the project's parameterless EditMode tests.
// Unity's runtime, lifecycle and actual preferences are outside this check.
using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;

namespace UnityEngine
{
    public enum KeyCode { B, S, X, Space, N, O }

    public static class Application
    {
        public static string dataPath = Path.GetFullPath("Assets");
        public static string persistentDataPath = Path.GetFullPath("Logs/CoreCheck/temporary");
    }

    public static class Debug
    {
        public static void LogWarning(string message) => Console.WriteLine(message);
    }

    public static class PlayerPrefs
    {
        public static int GetInt(string key, int fallback) => fallback;
        public static string GetString(string key, string fallback) => fallback;
        public static void SetInt(string key, int value) { }
        public static void SetString(string key, string value) { }
        public static void Save() { }
    }
}

class CoreCheck
{
    static int Main()
    {
        int passed = 0, failed = 0;
        foreach (Type type in Assembly.GetExecutingAssembly().GetTypes())
        foreach (MethodInfo method in type.GetMethods())
        {
            if (!method.IsDefined(typeof(TestAttribute), true))
                continue;
            try
            {
                if (method.ReturnType != typeof(void))
                    throw new NotSupportedException("Use Unity Test Runner for non-void tests");
                method.Invoke(Activator.CreateInstance(type), null);
                passed++;
            }
            catch (Exception error)
            {
                Console.WriteLine(type.Name + "." + method.Name + " " + error.GetBaseException());
                failed++;
            }
        }
        Console.WriteLine("Passed " + passed + " Failed " + failed);
        return failed == 0 && passed > 0 ? 0 : 1;
    }
}
