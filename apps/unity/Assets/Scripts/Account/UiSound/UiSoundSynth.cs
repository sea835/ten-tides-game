// Tổng hợp âm thanh giao diện (rê chuột, bấm nút, chọn trang bị, nhịp dồn và lật thẻ gacha) thành mảng mẫu float.
// Port công thức Web Audio của bản web sang dựng sẵn (offline) để phát bằng AudioSource: dao động + tiếng ồn qua bộ lọc
// biquad, đường bao mũ lên nhanh rồi tắt dần. Không dùng thành phần Unity nào nên test được trong EditMode.
// TS: apps/client/src/game/sound/ui.ts dòng 10–76 (RECIPES), engine.ts dòng 316–366 (envelope, noiseBurst, tone)
using System;

namespace TenTides.Account.UiSound
{
    /// <summary>Các tiếng giao diện của bản web (khoá của RECIPES).</summary>
    public enum UiSoundKind
    {
        /// <summary>Rê chuột qua nút: tích cơ khí siêu nhẹ.</summary>
        Tick,

        /// <summary>Bấm nút thường: tiếng tách nhỏ.</summary>
        Click,

        /// <summary>Chọn trang bị, lắp phụ kiện: chốt kim loại sập vào.</summary>
        Clack,

        /// <summary>Một nhịp bass của đoạn dồn trước khi mở hòm gacha.</summary>
        Pulse,

        /// <summary>Lật thẻ thường.</summary>
        Flip,

        /// <summary>Ra Sử thi: hợp âm sáng.</summary>
        Epic,

        /// <summary>Ra Huyền thoại: cú nổ trầm, hợp âm trải rộng, lấp lánh.</summary>
        Legendary,

        /// <summary>Số đếm nhảy (bảng tổng kết).</summary>
        Count,

        /// <summary>Huân chương mở khoá.</summary>
        Medal,
    }

    public static class UiSoundSynth
    {
        public const int SampleRate = 44100;

        /// <summary>Đỉnh biên độ sau chuẩn hoá; mức nghe thật do bus UI của mixer và âm lượng cài đặt quyết định.</summary>
        public const float PeakLimit = 0.9f;

        private enum Wave { Sine, Triangle, Square }

        private enum FilterType { Lowpass, Highpass, Bandpass }

        /// <summary>
        /// Dựng một tiếng. k chỉ dùng cho Pulse (0 đến 1: càng về sau càng cao, càng mạnh). Kết quả cố định theo (kind, k).
        /// </summary>
        public static float[] Render(UiSoundKind kind, float k = 0f)
        {
            var m = new Mixer(1000 + (int)kind);
            switch (kind)
            {
                case UiSoundKind.Tick:
                    m.Tone(Wave.Triangle, 0, 4200, 3600, 0.005f, 0.07f, 0.014f);
                    m.Noise(false, FilterType.Highpass, 0, 6500, 0, 1, 0.005f, 0.05f, 0.008f);
                    break;
                case UiSoundKind.Click:
                    m.Tone(Wave.Triangle, 0, 1500, 1150, 0.005f, 0.26f, 0.04f);
                    m.Noise(false, FilterType.Bandpass, 0, 3200, 0, 2, 0.005f, 0.12f, 0.018f);
                    break;
                case UiSoundKind.Clack:
                    m.Noise(false, FilterType.Highpass, 0, 3000, 0, 1, 0.005f, 0.35f, 0.025f);
                    m.Tone(Wave.Triangle, 0, 2350, 0, 0.005f, 0.12f, 0.07f);
                    m.Tone(Wave.Triangle, 0, 3530, 0, 0.005f, 0.07f, 0.05f);
                    m.Noise(false, FilterType.Bandpass, 0.045f, 950, 0, 1.6f, 0.005f, 0.45f, 0.06f);
                    m.Tone(Wave.Sine, 0.045f, 190, 95, 0.005f, 0.55f, 0.1f);
                    break;
                case UiSoundKind.Pulse:
                    m.Tone(Wave.Sine, 0, 48 + k * 26, 38 + k * 18, 0.005f, 0.55f + k * 0.35f, 0.32f);
                    m.Tone(Wave.Triangle, 0, 96 + k * 52, 70 + k * 30, 0.005f, 0.18f, 0.12f);
                    m.Noise(false, FilterType.Lowpass, 0, 260 + k * 200, 0, 1, 0.005f, 0.35f, 0.08f);
                    break;
                case UiSoundKind.Flip:
                    m.Noise(false, FilterType.Bandpass, 0, 1400, 3200, 1.2f, 0.01f, 0.25f, 0.07f);
                    m.Tone(Wave.Sine, 0.02f, 880, 0, 0.005f, 0.12f, 0.12f);
                    break;
                case UiSoundKind.Epic:
                    float[] epic = { 523.25f, 659.25f, 783.99f, 1046.5f };
                    for (int i = 0; i < epic.Length; i++) m.Tone(Wave.Triangle, i * 0.035f, epic[i], 0, 0.01f, 0.16f, 1.1f);
                    m.Noise(false, FilterType.Highpass, 0, 5000, 0, 1, 0.02f, 0.06f, 0.6f);
                    break;
                case UiSoundKind.Legendary:
                    RenderLegendary(m);
                    break;
                case UiSoundKind.Count:
                    m.Tone(Wave.Square, 0, 2600, 0, 0.005f, 0.035f, 0.012f);
                    break;
                case UiSoundKind.Medal:
                    m.Tone(Wave.Triangle, 0, 1318.5f, 0, 0.005f, 0.16f, 0.9f);
                    m.Tone(Wave.Triangle, 0.06f, 1975.5f, 0, 0.005f, 0.1f, 0.7f);
                    m.Tone(Wave.Sine, 0, 160, 80, 0.005f, 0.4f, 0.15f);
                    m.Noise(false, FilterType.Highpass, 0.03f, 5500, 0, 1, 0.005f, 0.08f, 0.4f);
                    break;
            }

            return m.Finish();
        }

        /// <summary>
        /// Nhịp bass dồn dập trước khi lật thẻ: các nhịp sát dần và mạnh dần, best (0 đến 3) là độ hiếm cao nhất nên càng hiếm càng nhiều nhịp.
        /// Trả về một clip dài seconds giây cộng đuôi nhịp cuối.
        /// </summary>
        // TS: apps/client/src/game/sound/ui.ts dòng 79–89 (gachaBuildUp)
        public static float[] RenderBuildUp(float seconds, int best)
        {
            int n = 3 + Math.Max(0, Math.Min(3, best));
            var m = new Mixer(2000 + n);
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)Math.Max(1, n - 1);
                // Khoảng cách co dần: nhịp đầu thưa, cuối dồn.
                float t = seconds * (1f - (float)Math.Pow(1f - u, 1.6f)) * 0.92f;
                m.Tone(Wave.Sine, t, 48 + u * 26, 38 + u * 18, 0.005f, 0.55f + u * 0.35f, 0.32f);
                m.Tone(Wave.Triangle, t, 96 + u * 52, 70 + u * 30, 0.005f, 0.18f, 0.12f);
                m.Noise(false, FilterType.Lowpass, t, 260 + u * 200, 0, 1, 0.005f, 0.35f, 0.08f);
            }

            return m.Finish();
        }

        private static void RenderLegendary(Mixer m)
        {
            m.Tone(Wave.Sine, 0, 70, 34, 0.005f, 0.9f, 0.9f);
            m.Noise(true, FilterType.Lowpass, 0, 700, 0, 1, 0.005f, 0.5f, 0.6f);
            float[] chord = { 220f, 277.18f, 329.63f, 440f, 493.88f, 554.37f, 659.25f, 880f, 1108.73f, 1318.5f };
            for (int i = 0; i < chord.Length; i++)
            {
                m.Tone(Wave.Triangle, 0.02f + i * 0.03f, chord[i], 0, 0.03f, 0.12f, 2.4f);
                m.Tone(Wave.Sine, 0.02f + i * 0.03f, chord[i] * 2f, 0, 0.05f, 0.04f, 1.6f, 7f);
            }

            // Chuông lấp lánh rắc lên cao.
            for (int i = 0; i < 8; i++)
                m.Tone(Wave.Sine, 0.25f + i * 0.09f, 1760f * (float)Math.Pow(2, (i % 5) / 5.0), 0, 0.005f, 0.05f, 0.5f);
            m.Noise(false, FilterType.Highpass, 0.05f, 6000, 0, 1, 0.08f, 0.1f, 1.6f);
        }

        // ------------------------------------------------------------------ bộ trộn

        private sealed class Mixer
        {
            private float[] _buf = new float[SampleRate / 4];
            private int _length;
            private readonly Random _rng;
            private double _brown;

            public Mixer(int seed)
            {
                _rng = new Random(seed);
            }

            private void Reserve(int samples)
            {
                if (samples > _buf.Length) Array.Resize(ref _buf, Math.Max(samples, _buf.Length * 2));
                if (samples > _length) _length = samples;
            }

            // Đường bao mũ: 0,0001 lên peak trong attack, rồi xuống 0,0001 trong decay (envelope trong engine.ts).
            private static float Envelope(float x, float attack, float peak, float decay)
            {
                const float floor = 0.0001f;
                peak = Math.Max(0.0002f, peak);
                if (x < 0) return 0;
                if (x < attack) return floor * (float)Math.Pow(peak / floor, x / attack);
                float d = x - attack;
                if (d >= decay) return 0;
                return peak * (float)Math.Pow(floor / peak, d / decay);
            }

            private static float Glide(float f0, float f1, float x, float span)
            {
                if (f1 <= 0 || span <= 0) return f0;
                return f0 * (float)Math.Pow(f1 / f0, Math.Min(1f, x / span));
            }

            public void Tone(Wave wave, float t, float freq, float freqEnd, float attack, float peak, float decay, float detuneCents = 0)
            {
                float span = attack + decay;
                int start = (int)(t * SampleRate);
                int count = (int)((span + 0.05f) * SampleRate);
                Reserve(start + count);
                float detune = (float)Math.Pow(2, detuneCents / 1200.0);
                double phase = 0;
                for (int i = 0; i < count; i++)
                {
                    float x = i / (float)SampleRate;
                    float f = Glide(freq, freqEnd, x, span) * detune;
                    phase += f / SampleRate;
                    phase -= Math.Floor(phase);
                    float s;
                    switch (wave)
                    {
                        case Wave.Triangle: s = (float)(phase < 0.5 ? 4 * phase - 1 : 3 - 4 * phase); break;
                        case Wave.Square: s = phase < 0.5 ? 1f : -1f; break;
                        default: s = (float)Math.Sin(2 * Math.PI * phase); break;
                    }

                    _buf[start + i] += s * Envelope(x, attack, peak, decay);
                }
            }

            public void Noise(bool brown, FilterType type, float t, float freq, float freqEnd, float q, float attack, float peak, float decay)
            {
                float span = attack + decay;
                int start = (int)(t * SampleRate);
                int count = (int)((span + 0.05f) * SampleRate);
                Reserve(start + count);
                double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
                double b0 = 0, b1 = 0, b2 = 0, a1 = 0, a2 = 0;
                for (int i = 0; i < count; i++)
                {
                    float x = i / (float)SampleRate;
                    if ((i & 31) == 0) Coefficients(type, Glide(freq, freqEnd, x, span), q, out b0, out b1, out b2, out a1, out a2);

                    double w = _rng.NextDouble() * 2 - 1;
                    if (brown)
                    {
                        _brown = (_brown + 0.02 * w) / 1.02;
                        w = _brown * 3.5;
                    }

                    double y = b0 * w + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                    x2 = x1; x1 = w; y2 = y1; y1 = y;
                    _buf[start + i] += (float)y * Envelope(x, attack, peak, decay);
                }
            }

            // Biquad theo "Audio EQ Cookbook" (cùng công thức với BiquadFilterNode của Web Audio; băng thông qua Q, đỉnh 0 dB).
            private static void Coefficients(FilterType type, float freq, float q, out double b0, out double b1, out double b2, out double a1, out double a2)
            {
                double f = Math.Max(10.0, Math.Min(freq, SampleRate * 0.45));
                double w0 = 2 * Math.PI * f / SampleRate;
                double cos = Math.Cos(w0);
                double alpha = Math.Sin(w0) / (2 * Math.Max(0.01, q));
                double a0 = 1 + alpha;
                switch (type)
                {
                    case FilterType.Lowpass:
                        b0 = (1 - cos) / 2; b1 = 1 - cos; b2 = (1 - cos) / 2; break;
                    case FilterType.Highpass:
                        b0 = (1 + cos) / 2; b1 = -(1 + cos); b2 = (1 + cos) / 2; break;
                    default:
                        b0 = alpha; b1 = 0; b2 = -alpha; break;
                }

                a1 = -2 * cos / a0;
                a2 = (1 - alpha) / a0;
                b0 /= a0; b1 /= a0; b2 /= a0;
            }

            /// <summary>Cắt đuôi, giữ đỉnh dưới PeakLimit (không nén khi đã nhỏ hơn).</summary>
            public float[] Finish()
            {
                var outBuf = new float[_length];
                Array.Copy(_buf, outBuf, _length);
                float peak = 0;
                for (int i = 0; i < outBuf.Length; i++) peak = Math.Max(peak, Math.Abs(outBuf[i]));
                if (peak > PeakLimit)
                {
                    float g = PeakLimit / peak;
                    for (int i = 0; i < outBuf.Length; i++) outBuf[i] *= g;
                }

                return outBuf;
            }
        }
    }
}
