using UnityEngine;

namespace TenTides.Voice.WebRtc
{
    /// <summary>Đối tượng ẩn chạy coroutine của các kết nối WebRTC và chứa các AudioSource phát tiếng người khác.</summary>
    [AddComponentMenu("")]
    internal sealed class WebRtcRunner : MonoBehaviour
    {
        private static WebRtcRunner s_instance;

        public static bool HasInstance => s_instance != null;

        public static WebRtcRunner Instance
        {
            get
            {
                if (s_instance == null)
                {
                    var go = new GameObject("VoiceWebRtc");
                    go.hideFlags = HideFlags.DontSave;
                    if (Application.isPlaying) DontDestroyOnLoad(go);
                    s_instance = go.AddComponent<WebRtcRunner>();
                }
                return s_instance;
            }
        }
    }
}
