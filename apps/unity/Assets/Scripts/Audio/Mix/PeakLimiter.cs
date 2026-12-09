// Chặn đỉnh cuối (B-AUD-13c): limiter nhìn trước 1,5 ms, liên kết mọi kênh, trần −1 dBFS, nhả 80 ms; sau cùng kẹp cứng ở trần
// để không mẫu nào vượt (đề: đỉnh ≤ −1 dBFS, không clip). Thuần C#, chạy trên luồng audio (OnAudioFilterRead) — không cấp phát
// sau khi dựng, không gọi API Unity.
using System;

namespace TenTides.Audio.Mix
{
    public sealed class PeakLimiter
    {
        public const float DefaultCeilingDb = -1f;
        public const int MaxLookahead = 512;
        /// <summary>Mức nhắm so với trần (−0,18 dB).</summary>
        public const float TargetMargin = 0.98f;

        private readonly int _lookahead;
        private readonly float[] _delay;      // vòng trễ: _lookahead khung × MaxChannels
        // Hàng đợi đơn điệu (cực tiểu trượt của `need` trên cửa sổ _window khung), vòng tròn dung lượng _window + 1.
        private readonly long[] _dqIdx;
        private readonly float[] _dqVal;
        private readonly int _window;
        private int _dqStart, _dqCount;
        private long _frame;
        private readonly int _channels;
        private readonly float _attack;
        private readonly float _release;
        private float _gain = 1f;

        public float Ceiling { get; }
        public int Channels => _channels;
        public int LookaheadFrames => _lookahead;

        // Số đo (luồng chính đọc; sai lệch do đua luồng chấp nhận được, chỉ để hiển thị).
        /// <summary>Đỉnh đầu vào lớn nhất kể từ ResetStats (tuyến tính).</summary>
        public float PeakIn;
        /// <summary>Đỉnh đầu ra lớn nhất kể từ ResetStats (tuyến tính, ≤ Ceiling).</summary>
        public float PeakOut;
        /// <summary>Hệ số nhỏ nhất đã áp (1 = không giảm).</summary>
        public float MinGain = 1f;
        /// <summary>Số mẫu đầu vào vượt 0 dBFS (sẽ vỡ nếu không có limiter).</summary>
        public long OverInput;
        /// <summary>Số mẫu phải kẹp cứng ở trần sau limiter (nên ≈ 0).</summary>
        public long HardClipped;
        public long FramesProcessed;

        public float GainNow => _gain;

        public PeakLimiter(int sampleRate, int channels, float ceilingDb = DefaultCeilingDb, float lookaheadMs = 1.5f, float releaseMs = 80f)
        {
            if (sampleRate <= 0) sampleRate = 48000;
            _channels = Math.Max(1, Math.Min(8, channels));
            Ceiling = (float)Math.Pow(10.0, ceilingDb / 20.0);
            _lookahead = Math.Max(1, Math.Min(MaxLookahead, (int)Math.Round(sampleRate * lookaheadMs / 1000f)));
            _delay = new float[_lookahead * _channels];
            // Khung ra ở thời điểm t là khung vào ở t − lookahead: cửa sổ phải phủ cả nó (lookahead + 1 khung).
            _window = _lookahead + 1;
            _dqIdx = new long[_window + 1];
            _dqVal = new float[_window + 1];
            // Hạ hệ số đủ nhanh để tới đích trong khoảng nhìn trước (8 hằng số thời gian: còn sai 0,03%).
            _attack = 1f - (float)Math.Exp(-8.0 / _lookahead);
            _release = 1f - (float)Math.Exp(-1.0 / (sampleRate * releaseMs / 1000.0));
        }

        /// <summary>Xử lý tại chỗ bộ đệm xen kênh (`channels` phải bằng số kênh lúc dựng; khác thì chỉ kẹp cứng).</summary>
        public void Process(float[] data, int channels)
        {
            if (data == null) return;
            if (channels != _channels)
            {
                HardClamp(data);
                return;
            }

            int frames = data.Length / channels;
            int la = _lookahead;
            float ceiling = Ceiling;
            for (int f = 0; f < frames; f++)
            {
                int o = f * channels;
                float peak = 0f;
                for (int c = 0; c < channels; c++)
                {
                    float a = Math.Abs(data[o + c]);
                    if (a > peak) peak = a;
                    if (a > 1f) OverInput++;
                }
                if (peak > PeakIn) PeakIn = peak;
                // Nhắm thấp hơn trần 0,18 dB để phần sai còn lại của attack không chạm trần (khỏi kẹp cứng).
                float aim = ceiling * TargetMargin;
                float need = peak > aim ? aim / peak : 1f;

                // Cực tiểu trượt của `need` trên _window khung gần nhất (gồm khung vừa vào).
                long abs = _frame;
                int cap = _window + 1;
                while (_dqCount > 0 && _dqIdx[_dqStart] <= abs - _window)
                {
                    _dqStart = (_dqStart + 1) % cap;
                    _dqCount--;
                }
                while (_dqCount > 0 && _dqVal[(_dqStart + _dqCount - 1) % cap] >= need) _dqCount--;
                int tail = (_dqStart + _dqCount) % cap;
                _dqIdx[tail] = abs;
                _dqVal[tail] = need;
                _dqCount++;
                float target = _dqVal[_dqStart];

                _gain += (target - _gain) * (target < _gain ? _attack : _release);
                if (_gain < MinGain) MinGain = _gain;

                // Đẩy khung vào vòng trễ, lấy khung cũ nhất ra.
                int slot = (int)(abs % la) * channels;
                for (int c = 0; c < channels; c++)
                {
                    float delayed = _delay[slot + c];
                    _delay[slot + c] = data[o + c];
                    float y = delayed * _gain;
                    if (y > ceiling) { y = ceiling; HardClipped++; }
                    else if (y < -ceiling) { y = -ceiling; HardClipped++; }
                    float ay = Math.Abs(y);
                    if (ay > PeakOut) PeakOut = ay;
                    data[o + c] = y;
                }
                _frame++;
            }
            FramesProcessed += frames;
        }

        private void HardClamp(float[] data)
        {
            float ceiling = Ceiling;
            for (int i = 0; i < data.Length; i++)
            {
                float x = data[i];
                if (x > ceiling) { data[i] = ceiling; HardClipped++; }
                else if (x < -ceiling) { data[i] = -ceiling; HardClipped++; }
            }
        }

        public void ResetStats()
        {
            PeakIn = 0f;
            PeakOut = 0f;
            MinGain = 1f;
            OverInput = 0;
            HardClipped = 0;
            FramesProcessed = 0;
        }

        public static float ToDb(float linear) => linear <= 1e-6f ? -120f : 20f * (float)Math.Log10(linear);
    }
}
