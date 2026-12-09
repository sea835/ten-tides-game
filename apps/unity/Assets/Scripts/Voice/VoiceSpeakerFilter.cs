using UnityEngine;

namespace TenTides.Voice
{
    /// <summary>
    /// Gắn vào AudioSource phát tiếng của một người chơi khác, SAU bộ lọc nhận âm thanh của WebRTC: nhân âm lượng và, khi đồng
    /// đội nói qua bộ đàm, cho qua bộ lọc "bộ đàm" (<see cref="VoiceRadioDsp"/>). Chạy trên luồng âm thanh nên chỉ dùng trường
    /// đơn giản; chủ yếu được chỉnh từ luồng chính.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class VoiceSpeakerFilter : MonoBehaviour
    {
        private volatile float _volume = 1f;
        private volatile bool _radio;
        private VoiceRadioDsp _dsp;
        private int _dspRate;
        private int _dspChannels;
        private int _outRate;

        public float Volume { get => _volume; set => _volume = value; }
        public bool Radio { get => _radio; set => _radio = value; }

        private void Awake()
        {
            _outRate = AudioSettings.outputSampleRate;
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            float vol = _volume;
            if (_radio)
            {
                if (_dsp == null || _dspChannels != channels || _dspRate != _outRate)
                {
                    _dsp = new VoiceRadioDsp(_outRate, channels);
                    _dspChannels = channels;
                    _dspRate = _outRate;
                }
                _dsp.Process(data, data.Length, vol);
                return;
            }
            if (Mathf.Abs(vol - 1f) < 0.0001f) return;
            for (int i = 0; i < data.Length; i++) data[i] *= vol;
        }
    }
}
