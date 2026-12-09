using System;
using Unity.WebRTC;

namespace TenTides.Voice.WebRtc
{
    /// <summary>
    /// Lớp truyền tải giọng nói bằng com.unity.webrtc. Giữ MỘT track âm thanh gửi chung cho mọi kết nối (như bản web dùng chung
    /// một MediaStream micro): đẩy mẫu micro vào đây, mỗi kết nối chỉ gắn track đó vào transceiver của mình.
    /// Track tắt (<c>Enabled = false</c>) và không có mẫu nào đi vào khi người chơi không bấm nói.
    /// </summary>
    // TS: apps/client/src/game/voice/voiceChat.ts dòng 226–245 (attachMic, track.enabled)
    public sealed class WebRtcVoiceTransport : IVoiceTransport
    {
        private AudioStreamTrack _track;
        private bool _sending;
        private bool _disposed;

        public WebRtcVoiceTransport()
        {
            _track = new AudioStreamTrack();
            _track.Enabled = false;
        }

        internal AudioStreamTrack SendTrack => _track;

        public bool Sending => _sending;

        public IVoiceLink CreateLink(string peerId, bool initiator)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(WebRtcVoiceTransport));
            return new WebRtcVoiceLink(peerId, initiator, _track, VoiceIceConfig.FromEnvironment());
        }

        public void SetSending(bool on)
        {
            if (_disposed || _sending == on) return;
            _sending = on;
            if (_track != null) _track.Enabled = on;
        }

        public void PushMic(float[] samples, int count, int sampleRate)
        {
            if (_disposed || !_sending || _track == null || count <= 0) return;
            _track.SetData(new ReadOnlySpan<float>(samples, 0, count), 1, sampleRate);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _track?.Dispose();
            _track = null;
        }
    }
}
