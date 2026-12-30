using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PlanetX.Editor
{
    /// <summary>One-click Windows build. Also callable from the command line with -executeMethod.</summary>
    public static class BuildGame
    {
        private const string Output = "Builds/Windows/EscapeFromPlanetX.exe";
        /// <summary>Holds the version of the last good build. The installer project uses it to refuse missing or old builds.</summary>
        private const string Stamp = "Builds/last-build.txt";

        [MenuItem("Planet X/Build Windows Game")]
        public static void Windows()
        {
            BuildSummary summary = Build();
            if (summary.result == BuildResult.Succeeded) EditorUtility.RevealInFinder(Output);
        }

        /// <summary>Unity.exe -batchmode -quit -projectPath . -executeMethod PlanetX.Editor.BuildGame.CommandLine</summary>
        public static void CommandLine()
        {
            if (Build().result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        private static BuildSummary Build()
        {
            ProjectSetup.Ensure();
            if (File.Exists(Stamp)) File.Delete(Stamp);
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ProjectSetup.ScenePath },
                locationPathName = Output,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });
            if (report.summary.result == BuildResult.Succeeded)
            {
                File.WriteAllText(Stamp, PlayerSettings.bundleVersion);
                Debug.Log("Built " + Output);
            }
            else Debug.LogError($"Build failed with {report.summary.totalErrors} error(s). See the messages above.");
            return report.summary;
        }
    }
}
