using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace TenTides.Voice.Editor
{
    /// <summary>
    /// Bản build macOS dùng micro cần chuỗi NSMicrophoneUsageDescription trong Info.plist, nếu không hệ điều hành chặn truy cập
    /// micro (hoặc đóng ứng dụng). Trước khi build, nếu ProjectSettings chưa có chuỗi này thì đặt một chuỗi mặc định.
    /// </summary>
    public sealed class VoiceBuildPreprocess : IPreprocessBuildWithReport
    {
        public const string DefaultUsage = "Ten Tides dùng micro để trò chuyện bằng giọng nói với người chơi khác khi bạn giữ phím nói.";

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (string.IsNullOrEmpty(PlayerSettings.macOS.microphoneUsageDescription))
            {
                PlayerSettings.macOS.microphoneUsageDescription = DefaultUsage;
            }
        }
    }
}
