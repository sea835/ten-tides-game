using System;
using System.Collections.Generic;

namespace TenTides.Core.Water
{
    public enum CameraWater { Above, Straddle, Under }

    /// <summary>Phần số của mặt nước. Sóng và hằng số phải khớp Shaders/Water/TenTidesWaterSurface.hlsl.</summary>
    public static class WaterMath
    {
        /// <summary>Camera chính đang chìm hẳn (sương trên cạn tắt phần phủ lên cảnh).</summary>
        public static bool CameraSubmerged;

        // Biên độ (m): sông 2–8 cm, hồ/bờ biển 5–20 cm, nội suy theo gió rồi theo độ "thoáng".
        public const float RiverAmpCalm = 0.02f, RiverAmpStorm = 0.08f, SeaAmpCalm = 0.05f, SeaAmpStorm = 0.20f;
        public const float ShoreFadeFrom = 0.1f, ShoreFadeTo = 1.2f;

        // Mô phỏng gợn: k = (c·dt/dx)² ≤ 0,5 mới ổn định; damping mỗi bước.
        public const float RippleK = 0.25f, RippleDamping = 0.985f;

        public static float SmoothStep(float a, float b, float x)
        {
            float t = Math.Max(0f, Math.Min(1f, (x - a) / (b - a)));
            return t * t * (3f - 2f * t);
        }

        private static float Lerp(float a, float b, float t) => a + (b - a) * Math.Max(0f, Math.Min(1f, t));

        /// <summary>Gió 0–1 từ biên độ cỏ (_GrassWind.z: 0,22 trời quang … 1,1 bão).</summary>
        public static float WindFactor(float grassAmplitude) => Math.Max(0f, Math.Min(1f, (grassAmplitude - 0.22f) / 0.88f));

        public static float Amplitude(float wind01, float openness) =>
            Lerp(Lerp(RiverAmpCalm, RiverAmpStorm, wind01), Lerp(SeaAmpCalm, SeaAmpStorm, wind01), openness);

        public static float ShoreFade(float depth) => SmoothStep(ShoreFadeFrom, ShoreFadeTo, depth);

        public static float WaveHeight(float x, float z, float t, float amp, float windX, float windZ)
        {
            return amp * (0.5f * Wave(x, z, t, windX, windZ, 0f, 6.5f)
                        + 0.3f * Wave(x, z, t, windX, windZ, 0.7f, 3.7f)
                        + 0.2f * Wave(x, z, t, windX, windZ, -1.1f, 2.4f));
        }

        private static float Wave(float x, float z, float t, float dx, float dz, float turn, float length)
        {
            double s = Math.Sin(turn), c = Math.Cos(turn);
            double rx = dx * c - dz * s, rz = dx * s + dz * c;
            double k = 2.0 * Math.PI / length;
            return (float)Math.Sin((x * rx + z * rz) * k - t * Math.Sqrt(9.81 * k));
        }

        public static CameraWater Classify(float cameraY, float surfaceY, float margin)
        {
            if (cameraY > surfaceY + margin) return CameraWater.Above;
            return cameraY < surfaceY - margin ? CameraWater.Under : CameraWater.Straddle;
        }

        /// <summary>Góc tới tới hạn (độ) nhìn từ dưới nước lên (cửa sổ Snell).</summary>
        public static float SnellCriticalDegrees => (float)(Math.Asin(1.0 / 1.333) * 180.0 / Math.PI);

        /// <summary>Tầm nhìn dưới nước (m): sông phù sa 6, biển 16 (shader: extinction kênh lục × tầm ≈ 2).</summary>
        public static float Visibility(float openness) => Lerp(6f, 16f, openness);

        /// <summary>Ánh sáng tới (độ chói) như shader: nền trời + nắng/trăng theo độ cao. Đêm phải tối.</summary>
        public static float LightIn(float ambient, float sun, float sunY)
        {
            float l = ambient + sun * Math.Max(0f, Math.Min(1f, sunY)) * 0.55f;
            return l * Math.Max(0f, Math.Min(1f, l / 0.8f));
        }

        public static float RippleNext(float height, float previous, float neighbourSum) =>
            (2f * height - previous + RippleK * (neighbourSum - 4f * height)) * RippleDamping;

        /// <summary>Toạ độ 1 trục của lưới mặt nước: đều <paramref name="step"/> trong ±inner rồi giãn dần tới ±outer.</summary>
        public static float[] GridAxis(float step, float inner, float outer)
        {
            var positive = new List<float>();
            float x = 0f, d = step;
            while (x < outer)
            {
                if (x >= inner) d *= 1.35f;
                x += d;
                positive.Add(x);
            }
            var axis = new float[positive.Count * 2 + 1];
            for (int i = 0; i < positive.Count; i++)
            {
                axis[positive.Count + 1 + i] = positive[i];
                axis[positive.Count - 1 - i] = -positive[i];
            }
            return axis;
        }

        public static bool HasWater(float[] depth)
        {
            for (int i = 0; i < depth.Length; i++) if (depth[i] > 0.15f) return true;
            return false;
        }

        /// <summary>Độ "thoáng" 0–1 mỗi ô = tỉ lệ nước trong cửa sổ (2r+1)²: lòng sông hẹp gần 0, biển/hồ rộng gần 1.</summary>
        public static float[] Openness(float[] depth, int res, int radius)
        {
            var sum = new int[(res + 1) * (res + 1)];
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                    sum[(z + 1) * (res + 1) + x + 1] = (depth[z * res + x] > 0.05f ? 1 : 0)
                        + sum[z * (res + 1) + x + 1] + sum[(z + 1) * (res + 1) + x] - sum[z * (res + 1) + x];
            var open = new float[res * res];
            for (int z = 0; z < res; z++)
            {
                int z0 = Math.Max(0, z - radius), z1 = Math.Min(res, z + radius + 1);
                for (int x = 0; x < res; x++)
                {
                    int x0 = Math.Max(0, x - radius), x1 = Math.Min(res, x + radius + 1);
                    int wet = sum[z1 * (res + 1) + x1] - sum[z0 * (res + 1) + x1] - sum[z1 * (res + 1) + x0] + sum[z0 * (res + 1) + x0];
                    open[z * res + x] = SmoothStep(0.35f, 0.75f, wet / (float)((z1 - z0) * (x1 - x0)));
                }
            }
            return open;
        }
    }
}
