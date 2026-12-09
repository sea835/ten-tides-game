// Tiếng bộ đàm / bíp đánh dấu tổng hợp bằng code (dự phòng khi thiếu mẫu radio_squelch_*, ping_*), port bản Web Audio:
// tone() và noiseBurst() với đường bao mũ 0,0001 → đỉnh → 0,0001 như envelope() của engine.ts.
// TS: apps/client/src/game/sound/radio.ts dòng 8–24 (playPing), 30–50 (playRadio); engine.ts dòng 316–366.
using System;

namespace TenTides.Audio.Mix
{
    public enum Wave { Sine, Square, Triangle, Sawtooth }

    public static class RadioSynth
    {
        public const int DefaultRate = 48000;

        /// <summary>Độ dài (giây) của cả câu bộ đàm tổng hợp với thời gian nói `talk`.</summary>
        public static float TransmissionSeconds(float talk) => talk + 0.08f + 0.12f + 0.06f;

        /// <summary>Bíp đánh dấu: spot (hai nốt đi lên), enemy (nốt cao gắt ×2), danger (ba nốt dồn), order (hai nốt tam giác).</summary>
        public static float[] Ping(string kind, int sr = DefaultRate)
        {
            // TS: radio.ts dòng 8–24.
            var buf = new float[(int)(sr * 0.45f)];
            switch (kind)
            {
                case "enemy":
                    Tone(buf, sr, 0f, Wave.Square, 1320, 0, 0.005f, 0.25f, 0.07f);
                    Tone(buf, sr, 0.08f, Wave.Square, 1320, 0, 0.005f, 0.25f, 0.09f);
                    break;
                case "danger":
                    for (int k = 0; k < 3; k++) Tone(buf, sr, k * 0.07f, Wave.Sawtooth, 980, 700, 0.005f, 0.18f, 0.06f);
                    break;
                case "order":
                    Tone(buf, sr, 0f, Wave.Triangle, 520, 0, 0.005f, 0.4f, 0.08f);
                    Tone(buf, sr, 0.07f, Wave.Triangle, 780, 0, 0.005f, 0.4f, 0.12f);
                    break;
                default:
                    Tone(buf, sr, 0f, Wave.Sine, 880, 0, 0.005f, 0.5f, 0.08f);
                    Tone(buf, sr, 0.06f, Wave.Sine, 1320, 0, 0.005f, 0.45f, 0.16f);
                    break;
            }
            return buf;
        }

        /// <summary>Bật máy: tiếng xè ngắn qua lọc băng hẹp + nốt "chíp". TS: radio.ts dòng 38–39.</summary>
        public static float[] SquelchOpen(int sr = DefaultRate, uint seed = 1)
        {
            var buf = new float[(int)(sr * 0.16f)];
            Noise(buf, sr, 0f, 2200, 0, 1.4f, 0.004f, 0.6f, 0.09f, seed);
            Tone(buf, sr, 0.02f, Wave.Square, 1750, 0, 0.005f, 0.12f, 0.05f);
            return buf;
        }

        /// <summary>Nhả nút: hai nốt ngắn (roger beep) rồi xè tắt. TS: radio.ts dòng 43–46.</summary>
        public static float[] SquelchClose(int sr = DefaultRate, uint seed = 2)
        {
            var buf = new float[(int)(sr * 0.26f)];
            Tone(buf, sr, 0f, Wave.Square, 1200, 0, 0.005f, 0.1f, 0.04f);
            Tone(buf, sr, 0.05f, Wave.Square, 900, 0, 0.005f, 0.1f, 0.05f);
            Noise(buf, sr, 0.08f, 2600, 900, 1.2f, 0.005f, 0.5f, 0.12f, seed);
            return buf;
        }

        /// <summary>Chỉ hai nốt roger beep (khi đã có mẫu xè tắt thật). TS: radio.ts dòng 44–45.</summary>
        public static float[] RogerBeep(int sr = DefaultRate)
        {
            var buf = new float[(int)(sr * 0.12f)];
            Tone(buf, sr, 0f, Wave.Square, 1200, 0, 0.005f, 0.1f, 0.04f);
            Tone(buf, sr, 0.05f, Wave.Square, 900, 0, 0.005f, 0.1f, 0.05f);
            return buf;
        }

        /// <summary>Nhiễu nền lúc nói: rì rì nhỏ, băng hẹp, dài `talk` giây. TS: radio.ts dòng 41.</summary>
        public static float[] Bed(float talk, int sr = DefaultRate, uint seed = 3)
        {
            var buf = new float[(int)(sr * (talk + 0.1f))];
            Noise(buf, sr, 0f, 1500, 0, 2.5f, 0.05f, 0.12f, talk, seed);
            return buf;
        }

        /// <summary>Đường bao Web Audio: 0,0001 → peak (mũ, `attack` giây) → 0,0001 (mũ, `decay` giây). TS: engine.ts dòng 316–321.</summary>
        public static float Envelope(float t, float attack, float peak, float decay)
        {
            if (t < 0f) return 0f;
            float p = Math.Max(0.0002f, peak);
            if (t < attack) return 0.0001f * (float)Math.Pow(p / 0.0001f, t / Math.Max(1e-5f, attack));
            float s = t - attack;
            if (s >= decay) return 0f;
            return p * (float)Math.Pow(0.0001f / p, s / Math.Max(1e-5f, decay));
        }

        /// <summary>Cộng một nốt dao động vào `buf` (TS: tone, engine.ts dòng 349–366). freqEnd = 0: không trượt.</summary>
        public static void Tone(float[] buf, int sr, float start, Wave type, float freq, float freqEnd, float attack, float peak, float decay)
        {
            int i0 = (int)(start * sr);
            int n = (int)((attack + decay + 0.05f) * sr);
            double phase = 0;
            float total = attack + decay;
            for (int i = 0; i < n && i0 + i < buf.Length; i++)
            {
                float t = i / (float)sr;
                double f = freqEnd > 0 ? freq * Math.Pow(freqEnd / freq, Math.Min(1f, t / Math.Max(1e-4f, total))) : freq;
                phase += f / sr;
                phase -= Math.Floor(phase);
                buf[i0 + i] += Osc(type, phase) * Envelope(t, attack, peak, decay);
            }
        }

        /// <summary>Cộng một đoạn nhiễu trắng qua lọc thông dải vào `buf` (TS: noiseBurst, engine.ts dòng 324–346).</summary>
        public static void Noise(float[] buf, int sr, float start, float freq, float freqEnd, float q, float attack, float peak, float decay, uint seed)
        {
            int i0 = (int)(start * sr);
            int n = (int)((attack + decay + 0.05f) * sr);
            float total = attack + decay;
            Biquad bp = Biquad.BandPass(sr, freq, q);
            uint x = seed == 0 ? 0x1234567u : seed * 2654435761u;
            for (int i = 0; i < n && i0 + i < buf.Length; i++)
            {
                float t = i / (float)sr;
                if (freqEnd > 0 && (i & 31) == 0)
                {
                    float f = freq * (float)Math.Pow(freqEnd / freq, Math.Min(1f, t / Math.Max(1e-4f, total)));
                    bp.SetBandPass(sr, f, q);
                }
                x ^= x << 13; x ^= x >> 17; x ^= x << 5;
                float white = (x / 2147483648f) - 1f;
                buf[i0 + i] += bp.Process(white) * Envelope(t, attack, peak, decay);
            }
        }

        private static float Osc(Wave type, double phase)
        {
            switch (type)
            {
                case Wave.Square: return phase < 0.5 ? 1f : -1f;
                case Wave.Triangle: return (float)(phase < 0.5 ? 4 * phase - 1 : 3 - 4 * phase);
                case Wave.Sawtooth: return (float)(2 * phase - 1);
                default: return (float)Math.Sin(2 * Math.PI * phase);
            }
        }
    }
}
