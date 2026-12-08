using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace TenTides.EditorTools
{
    public static class BenchBuilder
    {
        private const string BattleScenePath = "Assets/Scenes/P0_Battle.unity";
        private const string OutputAppRelative = "Build/Bench/TenTidesBench.app";
        private const string PsoAssetPath = "Assets/Settings/TenTidesBench.graphicsstate";

        [MenuItem("TenTides/Build Bench (Mac)")]
        public static void BuildBenchMac()
        {
            string projectRoot = Path.GetDirectoryName(Application.dataPath) ?? ".";
            string outputPath = Path.GetFullPath(Path.Combine(projectRoot, OutputAppRelative));
            string outputDir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }

            GraphicsStateCollection pso = AssetDatabase.LoadAssetAtPath<GraphicsStateCollection>(PsoAssetPath);
            if (pso != null && pso.totalGraphicsStateCount > 0)
            {
                Debug.Log($"[BenchBuilder] PSO cache baked: {PsoAssetPath} ({pso.totalGraphicsStateCount} states, {pso.variantCount} variants)");
            }
            else
            {
                Debug.Log($"[BenchBuilder] PSO cache is empty ({PsoAssetPath}). Run the built app once with -bench -recordpso, copy TenTidesBench.graphicsstate into {PsoAssetPath}, and rebuild.");
            }

            PlayerSettings.productName = "TenTidesBench";
            PlayerSettings.enableFrameTimingStats = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { BattleScenePath },
                locationPathName = outputPath,
                target = BuildTarget.StandaloneOSX,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None
            };

            Debug.Log($"[BenchBuilder] Starting macOS Mono Release build -> {outputPath}");
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            if (summary.result == BuildResult.Succeeded)
            {
                double mb = summary.totalSize / (1024.0 * 1024.0);
                Debug.Log($"[BenchBuilder] Build SUCCEEDED: {summary.outputPath} ({mb:F1} MB, {summary.totalTime.TotalSeconds:F1}s, warnings={summary.totalWarnings})");
            }
            else
            {
                Debug.LogError($"[BenchBuilder] Build {summary.result}: errors={summary.totalErrors}, warnings={summary.totalWarnings}");
            }
        }
    }
}
