using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace TenTides.EditorTools
{
    /// <summary>
    /// Build bản chơi cho macOS Apple Silicon bằng IL2CPP (P6.1). Xuất ra apps/unity/Builds/Mac/TenTides.app (đã nằm trong .gitignore).
    /// Hàm tĩnh gọi được từ execute_code: <see cref="Build"/> (chặn đến khi xong) hoặc <see cref="BuildLater"/> (hẹn ở tick sau,
    /// trả về ngay; kết quả ghi vào Builds/Mac/last_build.txt để theo dõi từ shell).
    /// Cài đặt Player (backend, kiến trúc, tên sản phẩm) chỉ đặt trong lúc build rồi trả về giá trị cũ, nên không làm bẩn ProjectSettings
    /// và không đụng BenchBuilder (build Bench dùng Mono).
    /// </summary>
    public static class BuildMac
    {
        /// <summary>Cảnh vào game. Sảnh (tạo/vào phòng) và trận cùng nằm trong P2_Battle; LobbyView tự ẩn khi trận bắt đầu.</summary>
        public const string GameScene = "Assets/Scenes/P2_Battle.unity";

        public const string OutputRelative = "Builds/Mac/TenTides.app";
        public const string StatusRelative = "Builds/Mac/last_build.txt";
        public const string ProductName = "TenTides";
        public const string CompanyName = "TenTides";
        public const string BundleId = "com.tentides.game";

        /// <summary>Đường dẫn tuyệt đối của app xuất ra.</summary>
        public static string OutputPath => Path.GetFullPath(Path.Combine(ProjectRoot, OutputRelative));

        private static string ProjectRoot => Path.GetDirectoryName(Application.dataPath) ?? ".";

        [MenuItem("TenTides/Build Mac (IL2CPP, Apple Silicon)")]
        public static void BuildMenu()
        {
            Build();
        }

        /// <summary>Bản Development để ghi Profiler (chẩn đoán khung khựng), ra thư mục riêng.</summary>
        public const string ProfileOutputRelative = "Builds/MacDev/TenTides.app";

        /// <summary>Gọi được bằng -executeMethod. TT_DEEP=1: thêm deep profiling (lấy tên hàm; số ms bị phóng to, đừng dùng để đo).</summary>
        [MenuItem("TenTides/Build Mac Development (Profiler)")]
        public static void BuildProfile()
        {
            string result = Build(true, ProfileOutputRelative);
            if (Application.isBatchMode && !result.StartsWith("Succeeded", StringComparison.Ordinal)) EditorApplication.Exit(1);
        }

        /// <summary>
        /// Hẹn build ở tick Editor kế tiếp rồi trả về ngay (build IL2CPP chặn luồng chính hàng chục phút).
        /// Dùng EditorApplication.update chứ không dùng delayCall: khi Editor chạy nền, delayCall không được gọi.
        /// </summary>
        public static string BuildLater(bool development = false)
        {
            WriteStatus("scheduled " + DateTime.Now.ToString("s"));
            EditorApplication.CallbackFunction run = null;
            run = () =>
            {
                EditorApplication.update -= run;
                Build(development);
            };
            EditorApplication.update += run;
            return "scheduled; theo dõi " + Path.Combine(ProjectRoot, StatusRelative);
        }

        /// <summary>Build và trả về một dòng kết quả. Chặn đến khi xong.</summary>
        public static string Build(bool development = false, string outputRelative = OutputRelative)
        {
            string output = Path.GetFullPath(Path.Combine(ProjectRoot, outputRelative));
            Directory.CreateDirectory(Path.GetDirectoryName(output));

            NamedBuildTarget target = NamedBuildTarget.Standalone;
            string oldProduct = PlayerSettings.productName;
            string oldCompany = PlayerSettings.companyName;
            string oldBundle = PlayerSettings.GetApplicationIdentifier(target);
            ScriptingImplementation oldBackend = PlayerSettings.GetScriptingBackend(target);
            Il2CppCompilerConfiguration oldCompiler = PlayerSettings.GetIl2CppCompilerConfiguration(target);
            string oldArch = EditorUserBuildSettings.GetPlatformSettings("Standalone", "Architecture");
            BuildTarget oldTarget = EditorUserBuildSettings.activeBuildTarget;
            string result;
            try
            {
                PlayerSettings.productName = ProductName;
                PlayerSettings.companyName = CompanyName;
                PlayerSettings.SetApplicationIdentifier(target, BundleId);
                PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.IL2CPP);
                PlayerSettings.SetIl2CppCompilerConfiguration(target, Il2CppCompilerConfiguration.Release);
                EditorUserBuildSettings.SetPlatformSettings("Standalone", "Architecture", "arm64");
                EnsureBuildScenes();

                var options = new BuildPlayerOptions
                {
                    scenes = new[] { GameScene },
                    locationPathName = output,
                    target = BuildTarget.StandaloneOSX,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = development ? BuildOptions.Development : BuildOptions.None
                };

                if (development && Environment.GetEnvironmentVariable("TT_DEEP") == "1") options.options |= BuildOptions.EnableDeepProfilingSupport;

                WriteStatus("running " + DateTime.Now.ToString("s"));
                Debug.Log("[BuildMac] Bắt đầu build IL2CPP arm64 -> " + output);
                BuildReport report = BuildPipeline.BuildPlayer(options);
                result = Summarize(report, output);
            }
            catch (Exception ex)
            {
                result = "EXCEPTION " + ex;
                Debug.LogError("[BuildMac] " + ex);
            }
            finally
            {
                PlayerSettings.productName = oldProduct;
                PlayerSettings.companyName = oldCompany;
                PlayerSettings.SetApplicationIdentifier(target, oldBundle);
                PlayerSettings.SetScriptingBackend(target, oldBackend);
                PlayerSettings.SetIl2CppCompilerConfiguration(target, oldCompiler);
                if (!string.IsNullOrEmpty(oldArch))
                {
                    EditorUserBuildSettings.SetPlatformSettings("Standalone", "Architecture", oldArch);
                }
                if (EditorUserBuildSettings.activeBuildTarget != oldTarget)
                {
                    Debug.LogWarning("[BuildMac] Build target đã đổi: " + EditorUserBuildSettings.activeBuildTarget);
                }
            }

            WriteStatus(result);
            Debug.Log("[BuildMac] " + result);
            return result;
        }

        /// <summary>Danh sách cảnh trong Build Settings chỉ gồm cảnh vào game (bỏ SampleScene mẫu).</summary>
        public static void EnsureBuildScenes()
        {
            var wanted = new[] { new EditorBuildSettingsScene(GameScene, true) };
            EditorBuildSettings.scenes = wanted;
        }

        private static string Summarize(BuildReport report, string output)
        {
            BuildSummary s = report.summary;
            var sb = new StringBuilder();
            sb.Append(s.result).Append(" time=").Append(s.totalTime.TotalSeconds.ToString("F0")).Append("s");
            sb.Append(" size=").Append((s.totalSize / (1024.0 * 1024.0)).ToString("F0")).Append("MB");
            sb.Append(" errors=").Append(s.totalErrors).Append(" warnings=").Append(s.totalWarnings);
            if (s.result != BuildResult.Succeeded)
            {
                foreach (BuildStep step in report.steps)
                {
                    foreach (BuildStepMessage m in step.messages)
                    {
                        if (m.type == LogType.Error || m.type == LogType.Exception)
                        {
                            sb.Append("\n  [").Append(step.name).Append("] ").Append(m.content);
                        }
                    }
                }
            }
            else if (Directory.Exists(output))
            {
                sb.Append(" app=").Append(output);
            }
            return sb.ToString();
        }

        private static void WriteStatus(string text)
        {
            try
            {
                string path = Path.Combine(ProjectRoot, StatusRelative);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, text + "\n");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[BuildMac] Không ghi được trạng thái: " + ex.Message);
            }
        }

        /// <summary>Mở app đã build (chạy ngoài Editor). Thêm tham số dòng lệnh nếu cần (vd -screen-width 1280).</summary>
        public static string Launch(string args = "")
        {
            string exe = Path.Combine(OutputPath, "Contents/MacOS", ProductName);
            if (!File.Exists(exe))
            {
                return "không thấy " + exe;
            }
            Process p = Process.Start(new ProcessStartInfo { FileName = exe, Arguments = args, UseShellExecute = false });
            return "pid=" + p.Id;
        }
    }
}
