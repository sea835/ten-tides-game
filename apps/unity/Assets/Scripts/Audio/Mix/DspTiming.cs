// Thống kê thời gian xử lý của bộ lọc chạy trên luồng audio (OnAudioFilterRead), để báo cáo ngân sách luồng audio (B-PERF-3).
using System.Diagnostics;

namespace TenTides.Audio.Mix
{
    /// <summary>Thống kê thời gian xử lý của một bộ lọc trên luồng audio.</summary>
    public sealed class DspTiming
    {
        private static readonly double TickToMicros = 1_000_000.0 / Stopwatch.Frequency;

        private long _ticks;
        private long _calls;
        private long _maxTicks;
        private long _frames;

        public long Calls => _calls;
        public double AvgMicros => _calls > 0 ? _ticks * TickToMicros / _calls : 0;
        public double MaxMicros => _maxTicks * TickToMicros;
        /// <summary>Phần trăm thời gian thực đã dùng (thời gian xử lý / thời lượng âm thanh đã xử lý).</summary>
        public double LoadPercent(int sampleRate)
        {
            if (_frames <= 0 || sampleRate <= 0) return 0;
            double audioSeconds = _frames / (double)sampleRate;
            return _ticks * TickToMicros / 1_000_000.0 / audioSeconds * 100.0;
        }

        public void Add(long ticks, int frames)
        {
            _ticks += ticks;
            _calls++;
            _frames += frames;
            if (ticks > _maxTicks) _maxTicks = ticks;
        }

        public void Reset()
        {
            _ticks = 0; _calls = 0; _maxTicks = 0; _frames = 0;
        }
    }
}
