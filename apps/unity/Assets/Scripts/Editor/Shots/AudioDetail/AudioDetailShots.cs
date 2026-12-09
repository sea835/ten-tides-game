using System;
using System.IO;
using TenTides.Audio;
using TenTides.Audio.Detail;
using UnityEditor;
using UnityEngine;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Công cụ kiểm thử âm thanh chi tiết (AUD-DETAIL): xuất WAV 16-bit và ảnh dạng sóng + phổ của các tiếng tổng hợp
    /// (xác nhận hạ có hồi âm, chuỗi hạ bậc 1–5, xác xe cọt kẹt, rền nhà sập) ra thư mục trong biến môi trường
    /// TT_AUDIO_OUT (mặc định `.unity-test/audio-detail` cạnh thư mục dự án). Chạy:
    /// <c>TT_AUDIO_OUT=/đường/dẫn unity_exec.sh $PWD TenTides.EditorTools.Shots.AudioDetailShots.Export</c>
    /// </summary>
    public static class AudioDetailShots
    {
        private const int Width = 1200;
        private const int WaveH = 120;
        private const int SpecH = 160;

        public static void Export()
        {
            string dir = Environment.GetEnvironmentVariable("TT_AUDIO_OUT");
            if (string.IsNullOrEmpty(dir))
            {
                dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../.unity-test/audio-detail"));
            }

            Directory.CreateDirectory(dir);
            var items = new System.Collections.Generic.List<(string name, float[] data)>
            {
                ("kill_body", HitSynth.Render(HitSoundKind.Kill)),
                ("kill_head", HitSynth.Render(HitSoundKind.KillHead)),
                ("hit_head_no_reverb", HitSynth.Render(HitSoundKind.Head))
            };
            for (int t = 1; t <= HitSynth.StreakTierCount; t++) items.Add(("streak_tier" + t, HitSynth.RenderStreak(t)));
            for (int v = 0; v < DetailSynth.WreckCreakVariants; v++) items.Add(("wreck_creak_" + v, DetailSynth.RenderWreckCreak(v)));
            items.Add(("crumble_rumble", DetailSynth.RenderCrumbleRumble()));

            foreach ((string name, float[] data) in items)
            {
                WriteWav(Path.Combine(dir, name + ".wav"), data);
                WritePng(Path.Combine(dir, name + ".png"), data, name);
                Debug.Log($"[AudioDetailShots] {name}: {data.Length / (double)HitSynth.SampleRate:F2} s");
            }

            Debug.Log("[AudioDetailShots] xong: " + dir);
        }

        private static void WriteWav(string path, float[] data)
        {
            using (var fs = new FileStream(path, FileMode.Create))
            using (var w = new BinaryWriter(fs))
            {
                int bytes = data.Length * 2;
                w.Write(new[] { 'R', 'I', 'F', 'F' });
                w.Write(36 + bytes);
                w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                w.Write(16);
                w.Write((short)1);
                w.Write((short)1);
                w.Write(HitSynth.SampleRate);
                w.Write(HitSynth.SampleRate * 2);
                w.Write((short)2);
                w.Write((short)16);
                w.Write(new[] { 'd', 'a', 't', 'a' });
                w.Write(bytes);
                for (int i = 0; i < data.Length; i++)
                {
                    w.Write((short)Mathf.Clamp(Mathf.RoundToInt(data[i] * 32767f), -32768, 32767));
                }
            }
        }

        private static void WritePng(string path, float[] data, string title)
        {
            int h = WaveH + SpecH;
            var tex = new Texture2D(Width, h, TextureFormat.RGBA32, false);
            var px = new Color32[Width * h];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(14, 16, 20, 255);

            // Dạng sóng: cực đại / cực tiểu mỗi cột.
            for (int x = 0; x < Width; x++)
            {
                int a = (int)((long)x * data.Length / Width);
                int b = Math.Max(a + 1, (int)((long)(x + 1) * data.Length / Width));
                float lo = 0f, hi = 0f;
                for (int i = a; i < b && i < data.Length; i++)
                {
                    lo = Mathf.Min(lo, data[i]);
                    hi = Mathf.Max(hi, data[i]);
                }

                int y0 = SpecH + (int)((0.5f + lo * 0.5f) * (WaveH - 1));
                int y1 = SpecH + (int)((0.5f + hi * 0.5f) * (WaveH - 1));
                for (int y = y0; y <= y1; y++) px[y * Width + x] = new Color32(120, 220, 140, 255);
            }

            // Phổ (FFT 512, bước theo cột); trục dọc log từ 60 Hz đến 16 kHz; độ sáng theo dB (−90..0).
            const int n = 512;
            var re = new float[n];
            var im = new float[n];
            for (int x = 0; x < Width; x++)
            {
                int start = (int)((long)x * data.Length / Width) - n / 2;
                for (int i = 0; i < n; i++)
                {
                    int s = start + i;
                    float v = s >= 0 && s < data.Length ? data[s] : 0f;
                    re[i] = v * (0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * i / (n - 1)));
                    im[i] = 0f;
                }

                Fft(re, im);
                for (int y = 0; y < SpecH; y++)
                {
                    float f = 60f * Mathf.Pow(16000f / 60f, y / (float)(SpecH - 1));
                    int bin = Mathf.Clamp(Mathf.RoundToInt(f / HitSynth.SampleRate * n), 1, n / 2 - 1);
                    float mag = Mathf.Sqrt(re[bin] * re[bin] + im[bin] * im[bin]) / (n * 0.25f);
                    float db = 20f * Mathf.Log10(Mathf.Max(mag, 1e-6f));
                    float k = Mathf.Clamp01((db + 90f) / 90f);
                    px[y * Width + x] = new Color32((byte)(255 * k), (byte)(200 * k * k), (byte)(255 * (1f - k) * k * 2f), 255);
                }
            }

            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        // FFT cơ số 2 tại chỗ (độ dài là luỹ thừa của 2).
        private static void Fft(float[] re, float[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    float tr = re[i]; re[i] = re[j]; re[j] = tr;
                    float ti = im[i]; im[i] = im[j]; im[j] = ti;
                }
            }

            for (int len = 2; len <= n; len <<= 1)
            {
                float ang = -2f * Mathf.PI / len;
                float wr = Mathf.Cos(ang), wi = Mathf.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    float cr = 1f, ci = 0f;
                    for (int k = 0; k < len / 2; k++)
                    {
                        int a = i + k, b = i + k + len / 2;
                        float xr = re[b] * cr - im[b] * ci;
                        float xi = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - xr; im[b] = im[a] - xi;
                        re[a] += xr; im[a] += xi;
                        float ncr = cr * wr - ci * wi;
                        ci = cr * wi + ci * wr;
                        cr = ncr;
                    }
                }
            }
        }
    }
}
