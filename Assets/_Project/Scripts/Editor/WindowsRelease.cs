using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using StockSim.Core;

namespace StockSim.EditorTools
{
    // Also runs when building manually from Unity's Build Profiles window.
    public sealed class StockSimData : BuildPlayerProcessor
    {
        public override void PrepareForBuild(BuildPlayerContext context)
        {
            const string root = "Assets/_Project/Data";
            var config = SimConfig.Load(root);
            if (config.Listings.Count == 0)
                throw new BuildFailedException("没有可用的市场数据");
            foreach (string path in Directory.GetFiles(root, "*.json", SearchOption.AllDirectories))
            {
                JsonValue.ReadFile(path);
                string relative = path.Substring(root.Length + 1).Replace('\\', '/');
                context.AddAdditionalPathToStreamingAssets(path, "StockSim/" + relative);
            }
        }
    }

    public static class WindowsRelease
    {
        [MenuItem("StockSim/Build Windows x64")]
        public static void Build()
        {
            const string output = "Builds/Windows";
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { EnsureMarketScene.ScenePath },
                locationPathName = output + "/StockSim.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.StrictMode
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException(report.summary.result.ToString());
            string directory = output + "/StockSim_Data/StreamingAssets/StockSim";
            SimConfig.Load(directory);
            // [任务 03] Windows 发行包同时附上等宽字体授权。
            File.Copy("Assets/_Project/UI/Resources/OFL-TerminalMono.txt", output + "/OFL-TerminalMono.txt", true);
            File.Copy("Assets/_Project/UI/Resources/OFL-NotoSansSC.txt", output + "/OFL-NotoSansSC.txt", true);
        }
    }
}
