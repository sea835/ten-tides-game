// Xử lý tiếng bộ đàm (B-AUD-15): gộp mono, lọc dải 300–3400 Hz (hai tầng thông cao + hai tầng thông thấp, Butterworth bậc 2),
// méo mềm (tanh) như loa bộ đàm nhỏ, cộng nhiễu xè nền khi đang bấm nút. Thuần C#, chạy trên luồng audio, không cấp phát.
using System;

namespace TenTides.Audio.Mix
{
    /// <summary>Bộ lọc biquad RBJ (dạng trực tiếp I), một kênh.</summary>
    public struct Biquad
    {
        private float _b0, _b1, _b2, _a1, _a2;
        private float _x1, _x2, _y1, _y2;

        public static Biquad LowPass(float sampleRate, float freq, float q)
        {
            var b = new Biquad();
            b.SetLowPass(sampleRate, freq, q);
            return b;
        }

        public static Biquad HighPass(float sampleRate, float freq, float q)
        {
            var b = new Biquad();
            b.SetHighPass(sampleRate, freq, q);
            return b;
        }

        public static Biquad BandPass(float sampleRate, float freq, float q)
        {
            var b = new Biquad();
            b.SetBandPass(sampleRate, freq, q);
            return b;
        }

        public void SetLowPass(float sr, float freq, float q)
        {
            Prepare(sr, freq, q, out double cos, out double alpha);
            double a0 = 1 + alpha;
            Set((1 - cos) / 2 / a0, (1 - cos) / a0, (1 - cos) / 2 / a0, -2 * cos / a0, (1 - alpha) / a0);
        }

        public void SetHighPass(float sr, float freq, float q)
        {
            Prepare(sr, freq, q, out double cos, out double alpha);
            double a0 = 1 + alpha;
            Set((1 + cos) / 2 / a0, -(1 + cos) / a0, (1 + cos) / 2 / a0, -2 * cos / a0, (1 - alpha) / a0);
        }

        /// <summary>Thông dải, đỉnh 0 dB (như BiquadFilterNode "bandpass" của Web Audio).</summary>
        public void SetBandPass(float sr, float freq, float q)
        {
            Prepare(sr, freq, q, out double cos, out double alpha);
            double a0 = 1 + alpha;
            Set(alpha / a0, 0, -alpha / a0, -2 * cos / a0, (1 - alpha) / a0);
        }

        private static void Prepare(float sr, float freq, float q, out double cos, out double alpha)
        {
            double f = Math.Max(10.0, Math.Min(freq, sr * 0.49));
            double w = 2 * Math.PI * f / Math.Max(1f, sr);
            cos = Math.Cos(w);
            alpha = Math.Sin(w) / (2 * Math.Max(0.05, q));
        }

        private void Set(double b0, double b1, double b2, double a1, double a2)
        {
            _b0 = (float)b0; _b1 = (float)b1; _b2 = (float)b2; _a1 = (float)a1; _a2 = (float)a2;
        }

        public float Process(float x)
        {
            float y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
            _x2 = _x1; _x1 = x;
            _y2 = _y1; _y1 = y;
            // Tránh số dưới chuẩn (denormal) làm chậm CPU khi lặng.
            if (Math.Abs(_y1) < 1e-20f) _y1 = 0f;
            return y;
        }

        public void Reset()
        {
            _x1 = _x2 = _y1 = _y2 = 0f;
        }
    }

    /// <summary>Chuỗi xử lý bộ đàm.</summary>
    public sealed class RadioDsp
    {
        public const float LowCutHz = 300f;
        public const float HighCutHz = 3400f;

        private Biquad _hp1, _hp2, _lp1, _lp2;
        private uint _rng = 0x9E3779B9u;
        private float _hiss;

        /// <summary>Độ méo (1 = gần như sạch, 4 = vỡ rõ). Mặc định méo nhẹ.</summary>
        public float Drive = 2.2f;
        /// <summary>Mức nhiễu xè nền đích (0 = tắt); đổi từ luồng chính, trượt mượt trên luồng audio.</summary>
        public volatile float HissTarget;
        /// <summary>Độ lợi đầu ra.</summary>
        public float Output = 1f;

        public int SampleRate { get; }

        public RadioDsp(int sampleRate)
        {
            SampleRate = sampleRate > 0 ? sampleRate : 48000;
            float sr = SampleRate;
            const float butterworth = 0.7071f;
            _hp1 = Biquad.HighPass(sr, LowCutHz, butterworth);
            _hp2 = Biquad.HighPass(sr, LowCutHz, butterworth);
            _lp1 = Biquad.LowPass(sr, HighCutHz, butterworth);
            _lp2 = Biquad.LowPass(sr, HighCutHz, butterworth);
        }

        /// <summary>Xử lý một mẫu mono.</summary>
        public float ProcessSample(float x)
        {
            _hiss += (HissTarget - _hiss) * 0.0015f;
            if (_hiss > 1e-5f) x += NextNoise() * _hiss;
            float y = _lp2.Process(_lp1.Process(_hp2.Process(_hp1.Process(x))));
            float d = Math.Max(0.5f, Drive);
            // Méo mềm: gần 0 thì giữ nguyên độ lợi, to thì bão hoà (tanh(d·x)/d), bù lại một phần độ to đã mất.
            y = (float)Math.Tanh(d * y) / d * (1f + 0.35f * (d - 1f));
            return y * Output;
        }

        /// <summary>Xử lý tại chỗ bộ đệm xen kênh: gộp mono, xử lý, ghi lại mọi kênh.</summary>
        public void Process(float[] data, int channels)
        {
            if (data == null || channels <= 0) return;
            int frames = data.Length / channels;
            float inv = 1f / channels;
            for (int f = 0; f < frames; f++)
            {
                int o = f * channels;
                float m = 0f;
                for (int c = 0; c < channels; c++) m += data[o + c];
                float y = ProcessSample(m * inv);
                for (int c = 0; c < channels; c++) data[o + c] = y;
            }
        }

        public void Reset()
        {
            _hp1.Reset(); _hp2.Reset(); _lp1.Reset(); _lp2.Reset();
            _hiss = 0f;
        }

        private float NextNoise()
        {
            // xorshift32: đủ cho nhiễu, không cấp phát, an toàn trên luồng audio.
            uint x = _rng;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _rng = x;
            return (x / 2147483648f) - 1f;
        }

        /// <summary>Đáp ứng biên độ (0–1+) của chuỗi lọc ở tần số `freq` với tín hiệu nhỏ (đo bằng sóng sin, cho test).</summary>
        public static float MeasureGain(int sampleRate, float freq, float drive = 1f)
        {
            var dsp = new RadioDsp(sampleRate) { Drive = drive };
            int n = sampleRate / 4;
            float amp = 0.05f;
            double peak = 0;
            for (int i = 0; i < n; i++)
            {
                float x = amp * (float)Math.Sin(2 * Math.PI * freq * i / sampleRate);
                float y = dsp.ProcessSample(x);
                if (i > n / 2) peak = Math.Max(peak, Math.Abs(y));
            }
            return (float)(peak / amp);
        }
    }
}
