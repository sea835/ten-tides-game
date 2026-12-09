// Lớp phản xạ theo môi trường chỗ bắn (B-AUD-12, "gửi vang theo môi trường của nguồn"): trong nhà có phản xạ sớm dày "ùng",
// phố có tiếng dội rời "đét… đét" từ các vách, rừng có dội khuếch tán nhẹ. Port phần 6b–6c của playGunshot.
// TS: apps/client/src/game/sound/guns.ts dòng 853–854, 899–922 (dùng Acoustics.EnvShapeOf, Acoustics.EchoTaps của Core K6).
using System;
using System.Collections.Generic;
using TenTides.Core.Audio;

namespace TenTides.Audio.Mix
{
    /// <summary>Một lớp phản xạ: bản sao tiếng khô phát trễ, nhỏ hơn, lọc thấp.</summary>
    public struct ReflectionLayer
    {
        /// <summary>Trễ so với tiếng thẳng (giây).</summary>
        public float Delay;
        /// <summary>Độ to so với tiếng thẳng (0–1).</summary>
        public float Gain;
        /// <summary>Nhân tốc độ phát (bản sao hơi trầm hơn).</summary>
        public float RateMul;
        /// <summary>Tần số cắt lọc thấp (Hz).</summary>
        public float CutoffHz;
        /// <summary>Lệch trái phải −0,8…0,8 (chỉ có ý nghĩa với tiếng dội vách).</summary>
        public float Pan;
        /// <summary>true: phản xạ sớm trong phòng ("ùng"); false: tiếng dội rời từ vách.</summary>
        public bool Boom;
    }

    public static class ReflectionPlanner
    {
        /// <summary>Số lớp tối đa cho một phát (giới hạn voice của Unity; web gộp mọi lớp vào một voice).</summary>
        public const int MaxLayersPerShot = 3;

        /// <summary>
        /// Lập các lớp phản xạ cho một phát súng. `walls` là khoảng cách vách 8 hướng của ô chỗ bắn (null: không có tiếng dội),
        /// `yaw` là góc người nghe theo quy ước EchoTaps (vector phải = (cos yaw, −sin yaw) trên x–z), `distance` là khoảng cách
        /// người bắn → tai. Ghi vào `output` (xoá trước), trả về số lớp.
        /// </summary>
        public static int Plan(Acoustic kind, IReadOnlyList<double> walls, double yaw, bool local, float distance, bool suppressed, List<ReflectionLayer> output)
        {
            output.Clear();
            EnvShape e = Acoustics.EnvShapeOf(kind);
            float d = Math.Max(0f, distance);
            // TS: guns.ts dòng 899 (tailCut).
            float tailCut = (float)Math.Min(e.Cut, local ? 20000.0 : Clamp(9000.0 * Math.Exp(-d / 150.0), 450.0, 20000.0));
            // TS: guns.ts dòng 908: roomLevel = dryLevel * (suppressed ? 0.4 : 1); ở đây tính so với tiếng thẳng.
            float room = suppressed ? 0.4f : 1f;

            if (e.Boom > 0)
            {
                // TS: guns.ts dòng 909–914: phản xạ sớm 7/16/27 ms qua lọc thấp 1100 Hz (mình) / 800 Hz (người khác).
                float cut = local ? 1100f : 800f;
                Add(output, 0.007f, room * 0.5f * (float)e.Boom, 0.97f, cut, 0f, true);
                Add(output, 0.016f, room * 0.35f * (float)e.Boom, 0.94f, cut, 0f, true);
                Add(output, 0.027f, room * 0.22f * (float)e.Boom, 0.90f, cut, 0f, true);
            }

            if (walls != null && e.Slap > 0)
            {
                // TS: guns.ts dòng 916–922.
                List<EchoTap> taps = Acoustics.EchoTaps(walls, yaw, e.Slap, e.Boom > 0 ? 2 : 3);
                float cut = Math.Min(tailCut, e.Boom > 0 ? 2400f : 4200f);
                float far = local ? 1f : Math.Min(1f, 0.4f + d / 60f);
                for (int i = 0; i < taps.Count; i++)
                {
                    EchoTap t = taps[i];
                    Add(output, (float)t.Delay, room * (float)t.Gain * far, 0.96f, cut, (float)t.Pan, false);
                }
            }

            Trim(output, MaxLayersPerShot);
            return output.Count;
        }

        /// <summary>Góc yaw theo quy ước EchoTaps từ vector phải của người nghe (Unity x–z).</summary>
        public static double YawFromRight(float rightX, float rightZ) => Math.Atan2(-rightZ, rightX);

        /// <summary>Giữ `max` lớp to nhất (giữ thứ tự trễ tăng dần).</summary>
        private static void Trim(List<ReflectionLayer> layers, int max)
        {
            while (layers.Count > max)
            {
                int weakest = 0;
                for (int i = 1; i < layers.Count; i++)
                {
                    if (layers[i].Gain < layers[weakest].Gain) weakest = i;
                }
                layers.RemoveAt(weakest);
            }
            // Sắp theo trễ (chèn tay, ít phần tử, khỏi cấp phát bộ so sánh).
            for (int i = 1; i < layers.Count; i++)
            {
                ReflectionLayer x = layers[i];
                int j = i - 1;
                while (j >= 0 && layers[j].Delay > x.Delay)
                {
                    layers[j + 1] = layers[j];
                    j--;
                }
                layers[j + 1] = x;
            }
        }

        private static void Add(List<ReflectionLayer> output, float delay, float gain, float rate, float cutoff, float pan, bool boom)
        {
            if (gain < 0.01f) return;
            output.Add(new ReflectionLayer { Delay = delay, Gain = gain, RateMul = rate, CutoffHz = cutoff, Pan = pan, Boom = boom });
        }

        private static double Clamp(double v, double a, double b) => Math.Max(a, Math.Min(b, v));
    }
}
