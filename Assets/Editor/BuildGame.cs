using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PlanetX.Editor
{
    /// <summary>One-click Windows build. Also callable from the command line with -executeMethod.</summary>
    public static class BuildGame
    {
        private const string Output = "Builds/Windows/EscapeFromPlanetX.exe";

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
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ProjectSetup.ScenePath },
                locationPathName = Output,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });
            if (report.summary.result == BuildResult.Succeeded) Debug.Log("Built " + Output);
            else Debug.LogError($"Build failed with {report.summary.totalErrors} error(s). See the messages above.");
            return report.summary;
        }
    }
}
