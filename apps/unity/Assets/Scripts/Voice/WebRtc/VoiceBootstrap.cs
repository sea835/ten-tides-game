using TenTides.Net;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TenTides.Voice.WebRtc
{
    /// <summary>
    /// Gắn giọng nói vào mọi cảnh có NetClient lúc chạy (không sửa cảnh .unity): tạo <see cref="VoiceController"/> với lớp truyền tải
    /// WebRTC. Bỏ qua khi chạy batchmode (bot / máy chủ thử) hoặc đặt biến môi trường TENTIDES_VOICE=0.
    /// </summary>
    public static class VoiceBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Ensure();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Ensure();

        /// <summary>Tạo bộ điều khiển giọng nói nếu cảnh có NetClient. Trả true nếu vừa tạo.</summary>
        public static bool Ensure()
        {
            if (!Application.isPlaying || Application.isBatchMode) return false;
            if (System.Environment.GetEnvironmentVariable("TENTIDES_VOICE") == "0") return false;
            if (VoiceController.Instance != null) return false;
            if (Object.FindFirstObjectByType<NetClient>() == null) return false;
            VoiceController.Ensure(() => new WebRtcVoiceTransport());
            return true;
        }
    }
}
