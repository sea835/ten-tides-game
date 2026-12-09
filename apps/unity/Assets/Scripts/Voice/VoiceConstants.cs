namespace TenTides.Voice
{
    /// <summary>Hằng số giọng nói, khớp bản web (packages/protocol/src/voice.ts và client voiceChat.ts).</summary>
    public static class VoiceConstants
    {
        // TS: packages/protocol/src/voice.ts dòng 14–19
        /// <summary>Nghe được tiếng nói thường trong chừng này mét, xa hơn thì im hẳn.</summary>
        public const float Range = 40f;
        /// <summary>Mỗi người nối giọng nói với nhiều nhất chừng này người (đồng đội trước, rồi người gần nhất).</summary>
        public const int MaxPeers = 8;
        /// <summary>Độ dài tối đa SDP (ký tự); server bỏ gói dài hơn.</summary>
        public const int SdpMax = 16000;
        /// <summary>Độ dài tối đa dòng candidate ICE.</summary>
        public const int CandidateMax = 1024;

        // TS: apps/client/src/game/voice/voiceChat.ts dòng 28–34
        /// <summary>Không còn muốn nối (xa quá, đủ người) chừng này ms thì mới ngắt, khỏi nối/ngắt liên tục ở ranh giới.</summary>
        public const double LingerMs = 5000;
        /// <summary>Nối hỏng thì chờ chừng này ms rồi mới thử lại.</summary>
        public const double RetryMs = 5000;
        /// <summary>Bên kia nói "bye" (đủ người, tắt giọng nói) thì chờ lâu hơn.</summary>
        public const double ByeBackoffMs = 25000;
        /// <summary>Mức âm micro (RMS) coi là đang nói khi mở micro luôn.</summary>
        public const float VadLevel = 0.025f;
        /// <summary>Giữ thêm chừng này ms sau khi im (mở micro luôn).</summary>
        public const double VadHangMs = 450;
        /// <summary>Hàng đợi ICE tối đa trước khi có remote description.</summary>
        public const int PendingIceMax = 64;
        /// <summary>Số kết nối tối đa chấp nhận thêm khi người khác gọi đến (MaxPeers + 4).</summary>
        public const int AcceptSlack = 4;

        // TS: apps/client/src/game/voice/VoiceHeads.tsx dòng 11–12
        /// <summary>Số biểu tượng micro tối đa trên đầu.</summary>
        public const int HeadPool = 8;
        /// <summary>Độ cao biểu tượng so với chân khi đứng.</summary>
        public const float HeadHeight = 2.6f;

        // TS: apps/client/src/game/voice/voiceSettings.ts dòng 24
        public const string DefaultPttKey = "KeyL";
        public const string DefaultRadioKey = "KeyU";
        public const float MaxVolume = 1.5f;
        public const int MaxMuted = 200;

        /// <summary>STP mặc định khi không cấu hình (TS: voiceChat.ts dòng 14–26).</summary>
        public const string DefaultStun = "stun:stun.l.google.com:19302";
        /// <summary>Biến môi trường cấu hình ICE: cùng định dạng VITE_VOICE_ICE_SERVERS của bản web.</summary>
        public const string IceEnvVar = "TENTIDES_VOICE_ICE_SERVERS";
        public const string IceEnvVarWeb = "VITE_VOICE_ICE_SERVERS";
    }
}
