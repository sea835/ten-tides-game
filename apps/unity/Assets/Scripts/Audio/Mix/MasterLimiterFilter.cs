// Chặn đỉnh cuối (B-AUD-13c) chạy trên luồng audio: gắn cạnh AudioListener nên xử lý toàn bộ tiếng đã trộn (sau nhóm Master).
using System.Diagnostics;
using UnityEngine;

namespace TenTides.Audio.Mix
{
    /// <summary>Chặn đỉnh cuối trên AudioListener (trần −1 dBFS).</summary>
    [DisallowMultipleComponent]
    public sealed class MasterLimiterFilter : MonoBehaviour
    {
        private PeakLimiter _limiter;
        private int _sampleRate;
        private volatile bool _channelMismatch;
        private volatile int _seenChannels;

        public readonly DspTiming Timing = new DspTiming();

        /// <summary>Bỏ qua (nghe so sánh A/B trong AudioLab). Vẫn kẹp cứng ở 0 dBFS cho an toàn tai nghe.</summary>
        public bool Bypass;

        public PeakLimiter Limiter => _limiter;
        public int SampleRate => _sampleRate;

        /// <summary>Bộ lọc của listener đang bật gần nhất (AudioLab hiển thị số đo).</summary>
        public static MasterLimiterFilter Active { get; private set; }

        private void Awake()
        {
            _sampleRate = AudioSettings.outputSampleRate;
            _limiter = new PeakLimiter(_sampleRate, ChannelsOf(AudioSettings.speakerMode));
        }

        private void OnEnable()
        {
            Active = this;
        }

        private void OnDisable()
        {
            if (Active == this) Active = null;
        }

        private void Update()
        {
            AudioListener l = null;
            if (Active != this && TryGetComponent(out l) && l.enabled) Active = this;
            if (_channelMismatch && _seenChannels > 0)
            {
                _limiter = new PeakLimiter(_sampleRate, _seenChannels);
                _channelMismatch = false;
            }
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            PeakLimiter lim = _limiter;
            if (lim == null) return;
            long t0 = Stopwatch.GetTimestamp();
            if (channels != lim.Channels)
            {
                _seenChannels = channels;
                _channelMismatch = true;
            }
            if (Bypass)
            {
                for (int i = 0; i < data.Length; i++)
                {
                    if (data[i] > 1f) data[i] = 1f;
                    else if (data[i] < -1f) data[i] = -1f;
                }
            }
            else
            {
                lim.Process(data, channels);
            }
            Timing.Add(Stopwatch.GetTimestamp() - t0, channels > 0 ? data.Length / channels : 0);
        }

        public static int ChannelsOf(AudioSpeakerMode mode)
        {
            switch (mode)
            {
                case AudioSpeakerMode.Mono: return 1;
                case AudioSpeakerMode.Quad: return 4;
                case AudioSpeakerMode.Surround: return 5;
                case AudioSpeakerMode.Mode5point1: return 6;
                case AudioSpeakerMode.Mode7point1: return 8;
                case AudioSpeakerMode.Prologic: return 2;
                default: return 2;
            }
        }
    }
}
