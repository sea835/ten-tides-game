using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace TenTides.EditorTools
{
    /// <summary>
    /// Build bản chơi Windows x64 từ macOS (B-REL-1). Dùng Mono vì IL2CPP Windows chỉ build được trên máy Windows.
    /// Xuất ra apps/unity/Builds/Windows/TenTides.exe (Builds/ đã nằm trong .gitignore). Chạy nền:
    /// <c>unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.BuildWindows.BuildMenu</c>.
    /// Backend chỉ đổi trong lúc build rồi trả lại, nên không làm bẩn ProjectSettings.
    /// shortcut: Mono chậm hơn IL2CPP; muốn bản phát hành thì build IL2CPP trên máy Windows.
    /// </summary>
    public static class BuildWindows
    {
        public const string OutputRelative = "Builds/Windows/TenTides.exe";

        public static string OutputPath =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", OutputRelative));

        [MenuItem("TenTides/Build Windows (Mono, x64)")]
        public static void BuildMenu()
        {
            string result = Build();
            if (Application.isBatchMode) EditorApplication.Exit(result.StartsWith("Succeeded", StringComparison.Ordinal) ? 0 : 1);
        }

        public static string Build(bool development = false)
        {
            string output = OutputPath;
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            NamedBuildTarget target = NamedBuildTarget.Standalone;
            string oldProduct = PlayerSettings.productName;
            string oldCompany = PlayerSettings.companyName;
            ScriptingImplementation oldBackend = PlayerSettings.GetScriptingBackend(target);
            string result;
            try
            {
                PlayerSettings.productName = BuildMac.ProductName;
                PlayerSettings.companyName = BuildMac.CompanyName;
                PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.Mono2x);
                BuildMac.EnsureBuildScenes();
                var options = new BuildPlayerOptions
                {
                    scenes = new[] { BuildMac.GameScene },
                    locationPathName = output,
                    target = BuildTarget.StandaloneWindows64,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = development ? BuildOptions.Development : BuildOptions.None
                };
                Debug.Log("[BuildWindows] Bắt đầu build Mono x64 -> " + output);
                BuildReport report = BuildPipeline.BuildPlayer(options);
                BuildSummary s = report.summary;
                result = $"{s.result} time={s.totalTime.TotalSeconds:F0}s size={s.totalSize / (1024.0 * 1024.0):F0}MB errors={s.totalErrors} warnings={s.totalWarnings}";
                if (s.result != BuildResult.Succeeded)
                {
                    foreach (BuildStep step in report.steps)
                        foreach (BuildStepMessage m in step.messages)
                            if (m.type == LogType.Error || m.type == LogType.Exception) result += "\n  [" + step.name + "] " + m.content;
                }
            }
            catch (Exception ex)
            {
                result = "EXCEPTION " + ex;
            }
            finally
            {
                PlayerSettings.productName = oldProduct;
                PlayerSettings.companyName = oldCompany;
                PlayerSettings.SetScriptingBackend(target, oldBackend);
            }
            Debug.Log("[BuildWindows] " + result);
            return result;
        }
    }
}
