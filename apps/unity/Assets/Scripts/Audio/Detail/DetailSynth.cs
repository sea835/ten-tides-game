using System;
using UnityEngine;

namespace TenTides.Audio.Detail
{
    /// <summary>
    /// Tiếng chi tiết tổng hợp bằng code (cùng bộ dựng với <see cref="HitSynth"/>, kết quả cố định theo seed):
    /// kim loại xác xe kêu cọt kẹt và cú rền trầm của nhà sập. Không cần tệp mẫu, không cấp phát lúc trận chạy
    /// (mỗi tiếng dựng một lần rồi giữ trong <see cref="DetailClipBank"/>).
    /// </summary>
    public static class DetailSynth
    {
        /// <summary>Số biến thể tiếng kêu của xác xe (đủ để tai không nhận ra lặp).</summary>
        public const int WreckCreakVariants = 4;

        private const int SampleRate = HitSynth.SampleRate;

        /// <summary>
        /// Xác xe kim loại kêu cọt kẹt: tiếng rên trầm trượt cao độ (kim loại nguội co lại), chuỗi cú "cọt" thưa dần
        /// (ma sát dính-trượt), thêm một hai tiếng "tinh" của mảnh nhỏ rơi. Mới, bản web không có tiếng này.
        /// </summary>
        public static float[] RenderWreckCreak(int variant)
        {
            int v = ((variant % WreckCreakVariants) + WreckCreakVariants) % WreckCreakVariants;
            var rng = new System.Random(9100 + v * 31);
            float[] buf = new float[(int)(SampleRate * 2.2f)];
            int used = 0;

            // Rên: tam giác trượt lên rồi lùi, hơi méo bằng một họa âm 2,01 lệch.
            float f0 = 120f + 70f * (float)rng.NextDouble();
            float glide = 1.25f + 0.35f * (float)rng.NextDouble();
            float dur = 0.7f + 0.35f * (float)rng.NextDouble();
            used = Math.Max(used, HitSynth.Osc(buf, 0.02f, HitSynth.Wave.Triangle, f0, f0 * glide, 0.12f, dur, 0.4f));
            used = Math.Max(used, HitSynth.Osc(buf, 0.02f, HitSynth.Wave.Sine, f0 * 2.01f, f0 * 2.01f * glide, 0.15f, dur * 0.9f, 0.18f));

            // Dải giữa quét chậm: tiếng gió luồn qua vỏ thép rách.
            used = Math.Max(used, HitSynth.Noise(buf, rng, 0.05f, HitSynth.FilterType.BandPass, 520f + 160f * (float)rng.NextDouble(), 980f, 5f, false, 0.14f, dur, 0.3f));

            // Ma sát dính-trượt: chuỗi cú nhỏ thưa dần, mỗi cú một dải tần.
            float t = 0.06f;
            float gap = 0.022f;
            int clicks = 14 + (int)(rng.NextDouble() * 8);
            for (int k = 0; k < clicks; k++)
            {
                float freq = 700f + 1100f * (float)rng.NextDouble();
                float peak = 0.16f + 0.3f * (float)rng.NextDouble();
                used = Math.Max(used, HitSynth.Noise(buf, rng, t, HitSynth.FilterType.BandPass, freq, 0f, 3f, false, 0.001f, 0.014f, peak));
                t += gap * (0.7f + 0.9f * (float)rng.NextDouble());
                gap *= 1.07f;
            }

            // Mảnh nhỏ nguội, rơi: một hai tiếng "tinh" cao, không hoà âm.
            int tinks = 1 + (int)(rng.NextDouble() * 2.0);
            for (int k = 0; k < tinks; k++)
            {
                float at = 0.25f + 0.9f * (float)rng.NextDouble();
                float f = 1900f + 1400f * (float)rng.NextDouble();
                used = Math.Max(used, HitSynth.Osc(buf, at, HitSynth.Wave.Triangle, f, 0f, 0.001f, 0.11f, 0.12f));
                used = Math.Max(used, HitSynth.Osc(buf, at, HitSynth.Wave.Sine, f * 2.41f, 0f, 0.001f, 0.06f, 0.05f));
            }

            return Finish(buf, used, 0.85f, true);
        }

        /// <summary>
        /// Cú rền trầm của cả nhà đổ, lớp dưới của mẫu "crumble": sin 48 → 24 Hz và nhiễu nâu lọc thấp 300 Hz kéo dài 2,5 s.
        /// TS: apps/client/src/game/sound/guns.ts dòng 1363–1367 (big: v.osc 48→24, v.noise brown 300)
        /// </summary>
        public static float[] RenderCrumbleRumble()
        {
            var rng = new System.Random(9200);
            float[] buf = new float[(int)(SampleRate * 3.2f)];
            int used = 0;
            used = Math.Max(used, HitSynth.Osc(buf, 0f, HitSynth.Wave.Sine, 48f, 24f, 0.05f, 2.2f, 0.9f));
            used = Math.Max(used, HitSynth.Noise(buf, rng, 0.1f, HitSynth.FilterType.LowPass, 300f, 0f, 0.7f, true, 0.2f, 2.5f, 1f));
            return Finish(buf, used, 0.9f, true);
        }

        // Cắt đuôi; chuẩn hoá đỉnh về `peak`; bó tròn 15 ms đầu và cuối (không tạch khi bắt đầu/ngừng).
        private static float[] Finish(float[] buf, int used, float peak, bool fade)
        {
            int n = Math.Max(1, Math.Min(buf.Length, used));
            var o = new float[n];
            float max = 0f;
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.Abs(buf[i]);
                if (a > max) max = a;
            }

            float k = max > 1e-6f ? peak / max : 0f;
            int ramp = Math.Min(n / 2, SampleRate * 15 / 1000);
            for (int i = 0; i < n; i++)
            {
                float g = k;
                if (fade && ramp > 0)
                {
                    if (i < ramp) g *= i / (float)ramp;
                    else if (i >= n - ramp) g *= (n - i) / (float)ramp;
                }

                o[i] = buf[i] * g;
            }

            return o;
        }
    }

    /// <summary>Kho clip tổng hợp chi tiết: dựng một lần khi cần rồi giữ (cấp phát chỉ ở lần đầu).</summary>
    public sealed class DetailClipBank
    {
        private readonly AudioClip[] _creak = new AudioClip[DetailSynth.WreckCreakVariants];
        private AudioClip _rumble;

        public AudioClip GetCreak(int variant)
        {
            int v = ((variant % DetailSynth.WreckCreakVariants) + DetailSynth.WreckCreakVariants) % DetailSynth.WreckCreakVariants;
            if (_creak[v] == null)
            {
                _creak[v] = Make("WreckCreak_" + v, DetailSynth.RenderWreckCreak(v));
            }

            return _creak[v];
        }

        public AudioClip GetRumble()
        {
            if (_rumble == null)
            {
                _rumble = Make("CrumbleRumble", DetailSynth.RenderCrumbleRumble());
            }

            return _rumble;
        }

        /// <summary>Huỷ mọi clip đã dựng (test, hoặc khi engine bị huỷ).</summary>
        public void Clear()
        {
            for (int i = 0; i < _creak.Length; i++)
            {
                if (_creak[i] != null) UnityEngine.Object.DestroyImmediate(_creak[i]);
                _creak[i] = null;
            }

            if (_rumble != null) UnityEngine.Object.DestroyImmediate(_rumble);
            _rumble = null;
        }

        private static AudioClip Make(string name, float[] data)
        {
            AudioClip clip = AudioClip.Create(name, data.Length, 1, HitSynth.SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
