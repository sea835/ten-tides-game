using System;

namespace TenTides.Voice
{
    /// <summary>Bộ lọc biquad (công thức RBJ). Mỗi kênh một trạng thái riêng.</summary>
    public sealed class VoiceBiquad
    {
        private double _b0, _b1, _b2, _a1, _a2, _z1, _z2;

        public static VoiceBiquad HighPass(double fs, double freq, double qDb) => Make(fs, freq, qDb, 0);
        public static VoiceBiquad LowPass(double fs, double freq, double qDb) => Make(fs, freq, qDb, 1);

        /// <summary>Peaking: Q tuyến tính, gain tính bằng dB.</summary>
        public static VoiceBiquad Peaking(double fs, double freq, double q, double gainDb)
        {
            double a = Math.Pow(10, gainDb / 40);
            double w0 = 2 * Math.PI * freq / fs;
            double alpha = Math.Sin(w0) / (2 * q);
            double cos = Math.Cos(w0);
            var f = new VoiceBiquad();
            f.Set(1 + alpha * a, -2 * cos, 1 - alpha * a, 1 + alpha / a, -2 * cos, 1 - alpha / a);
            return f;
        }

        /// <summary>
        /// Lọc thông cao/thấp. Như Web Audio, Q của highpass/lowpass tính bằng dB (độ nhô tại tần số cắt): Q tuyến tính = 10^(dB/20).
        /// </summary>
        private static VoiceBiquad Make(double fs, double freq, double qDb, int kind)
        {
            double q = Math.Pow(10, qDb / 20);
            double w0 = 2 * Math.PI * freq / fs;
            double alpha = Math.Sin(w0) / (2 * q);
            double cos = Math.Cos(w0);
            var f = new VoiceBiquad();
            if (kind == 0) f.Set((1 + cos) / 2, -(1 + cos), (1 + cos) / 2, 1 + alpha, -2 * cos, 1 - alpha);
            else f.Set((1 - cos) / 2, 1 - cos, (1 - cos) / 2, 1 + alpha, -2 * cos, 1 - alpha);
            return f;
        }

        /// <summary>Thông dải (đỉnh 0 dB), dùng cho tiếng xì của squelch.</summary>
        public static VoiceBiquad BandPass(double fs, double freq, double q)
        {
            double w0 = 2 * Math.PI * freq / fs;
            double alpha = Math.Sin(w0) / (2 * q);
            var f = new VoiceBiquad();
            f.Set(alpha, 0, -alpha, 1 + alpha, -2 * Math.Cos(w0), 1 - alpha);
            return f;
        }

        private void Set(double b0, double b1, double b2, double a0, double a1, double a2)
        {
            _b0 = b0 / a0;
            _b1 = b1 / a0;
            _b2 = b2 / a0;
            _a1 = a1 / a0;
            _a2 = a2 / a0;
        }

        public float Process(float x)
        {
            double y = _b0 * x + _z1;
            _z1 = _b1 * x - _a1 * y + _z2;
            _z2 = _b2 * x - _a2 * y;
            return (float)y;
        }
    }

    /// <summary>
    /// Bộ lọc "bộ đàm quân sự" cho giọng đồng đội: cắt trầm (400 Hz), cắt bổng (2800 Hz), nhấn 1500 Hz, méo nhẹ bằng hàm tanh,
    /// nén chặt cho đều tiếng, rồi nhân 0.85. Port từ chuỗi node Web Audio của bản web (không oversample 2x cho bộ méo; bộ nén dùng
    /// bộ dò đỉnh lên tức thì thay cho pre-delay của Chrome).
    /// </summary>
    // TS: apps/client/src/game/voice/voiceChat.ts dòng 460–498 (buildGraph)
    public sealed class VoiceRadioDsp
    {
        public const double HighPassHz = 400, LowPassHz = 2800, MidHz = 1500, MidGainDb = 5;
        public const double ShaperDrive = 3.2;
        public const double ThresholdDb = -28, Ratio = 8, KneeDb = 30, ReleaseS = 0.25;
        public const float OutGain = 0.85f;

        private readonly int _channels;
        private readonly VoiceBiquad[] _hp, _lp, _mid;
        private readonly double _release, _makeup;
        private readonly double[] _env;
        private readonly double _shaperNorm = Math.Tanh(ShaperDrive);

        public VoiceRadioDsp(int sampleRate, int channels)
        {
            _channels = Math.Max(1, channels);
            _hp = new VoiceBiquad[_channels];
            _lp = new VoiceBiquad[_channels];
            _mid = new VoiceBiquad[_channels];
            _env = new double[_channels];
            for (int c = 0; c < _channels; c++)
            {
                _hp[c] = VoiceBiquad.HighPass(sampleRate, HighPassHz, 0.9);
                _lp[c] = VoiceBiquad.LowPass(sampleRate, LowPassHz, 0.9);
                _mid[c] = VoiceBiquad.Peaking(sampleRate, MidHz, 1, MidGainDb);
            }
            _release = Math.Exp(-1.0 / (ReleaseS * sampleRate));
            _makeup = Math.Pow(1.0 / StaticGain(1.0), 0.6);
        }

        /// <summary>Hệ số nén tĩnh (≤ 1) cho mức vào tuyến tính <paramref name="x"/>, có đầu gối mềm.</summary>
        public static double StaticGain(double x)
        {
            if (x < 1e-9) return 1;
            double db = 20 * Math.Log10(x);
            double over = db - ThresholdDb;
            double outDb;
            if (over <= -KneeDb / 2) outDb = db;
            else if (over >= KneeDb / 2) outDb = ThresholdDb + over / Ratio;
            else
            {
                double t = over + KneeDb / 2;
                outDb = db + (1 / Ratio - 1) * t * t / (2 * KneeDb);
            }
            return Math.Pow(10, (outDb - db) / 20);
        }

        /// <summary>Xử lý mẫu xen kẽ kênh tại chỗ; <paramref name="volume"/> là âm lượng sau bộ lọc.</summary>
        public void Process(float[] data, int length, float volume)
        {
            for (int i = 0; i < length; i++)
            {
                int c = i % _channels;
                float x = _mid[c].Process(_lp[c].Process(_hp[c].Process(data[i])));
                x = (float)(Math.Tanh(x * ShaperDrive) / _shaperNorm);
                // Bộ dò đỉnh: lên tức thì (không vọt tiếng ở đầu câu), xuống theo hàm mũ (release 250 ms).
                double level = Math.Abs(x);
                _env[c] = level > _env[c] ? level : level + _release * (_env[c] - level);
                double g = StaticGain(_env[c]) * _makeup;
                data[i] = (float)(x * g) * OutGain * volume;
            }
        }
    }

    /// <summary>Tiếng "tách" và xì ngắn của bộ đàm khi bắt đầu / thôi nói, sinh bằng mã (không cần tệp âm thanh).</summary>
    // TS: apps/client/src/game/voice/voiceChat.ts dòng 559–566 (squelch)
    public static class VoiceSquelch
    {
        /// <summary>Tạo mẫu mono. <paramref name="open"/>: bắt đầu nói (tone 1900 Hz, xì ngắn); thôi nói: tone 1500 Hz, xì dài hơn.</summary>
        public static float[] Render(bool open, int sampleRate)
        {
            double toneFreq = open ? 1900 : 1500;
            double tonePeak = 0.06, toneDecay = 0.035;
            double noisePeak = open ? 0.12 : 0.2, noiseDecay = open ? 0.06 : 0.16, noiseStart = 0.01;
            double total = Math.Max(noiseStart + noiseDecay, toneDecay) + 0.03;
            var data = new float[(int)(total * sampleRate)];
            VoiceBiquad band = VoiceBiquad.BandPass(sampleRate, 2200, 0.8);
            uint seed = open ? 0x9E3779B9u : 0x85EBCA6Bu;
            for (int i = 0; i < data.Length; i++)
            {
                double t = (double)i / sampleRate;
                double v = 0;
                if (t < toneDecay + 0.002)
                {
                    double phase = (t * toneFreq) % 1.0;
                    double sq = phase < 0.5 ? 1 : -1;
                    v += sq * tonePeak * Envelope(t, 0.002, toneDecay);
                }
                seed = seed * 1664525u + 1013904223u;
                double noise = ((seed >> 8) / (double)(1 << 24)) * 2 - 1;
                double nt = t - noiseStart;
                double shaped = band.Process((float)noise);
                if (nt >= 0 && nt < noiseDecay + 0.003) v += shaped * noisePeak * Envelope(nt, 0.003, noiseDecay);
                data[i] = (float)v;
            }
            return data;
        }

        /// <summary>Lên nhanh trong <paramref name="attack"/> giây rồi tắt dần theo hàm mũ về 0 sau <paramref name="decay"/> giây.</summary>
        private static double Envelope(double t, double attack, double decay)
        {
            if (t < 0) return 0;
            if (t < attack) return t / attack;
            double d = (t - attack) / Math.Max(1e-6, decay);
            return d >= 1 ? 0 : Math.Pow(0.001, d);
        }
    }
}
