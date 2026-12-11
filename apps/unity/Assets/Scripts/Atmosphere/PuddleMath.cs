using TenTides.Settings;
using UnityEngine;

namespace TenTides.AtmosphereView
{
    /// <summary>Mức hiển thị vũng nước theo chất lượng đồ hoạ.</summary>
    public enum PuddleTier
    {
        /// <summary>Không vũng, không gợn (mức "Rất thấp").</summary>
        Off = 0,
        /// <summary>Chỉ vũng tĩnh, không gợn mưa (Thấp).</summary>
        Static = 1,
        /// <summary>Vũng + gợn mưa hoạt hình (Trung bình, Cao).</summary>
        Full = 2,
    }

    /// <summary>
    /// Vũng nước và gợn mưa (B-VIS-4): mức đầy vũng theo thời gian mưa (tuyến tính: đầy sau 60 s mưa to, khô hết sau
    /// 120 s tạnh), độ mạnh gợn, mức chất lượng, và bản C# của mặt nạ vũng trong Shaders/Weather/TenTidesWet.hlsl
    /// (cùng hằng số, cùng hàm băm) để test EditMode đo được. Web không có vũng nước nên đây là thiết kế mới.
    /// </summary>
    public static class PuddleMath
    {
        /// <summary>Số giây mưa to (Rain = 1) để vũng đầy từ khô.</summary>
        public const float FillTime = 60f;
        /// <summary>Số giây tạnh để vũng đầy khô hết.</summary>
        public const float DryTime = 120f;
        /// <summary>Mưa dưới mức này coi như tạnh (vũng khô dần).</summary>
        public const float RainMin = 0.02f;
        /// <summary>Gợn tắt khi độ mạnh dưới mức này (khớp nhánh trong TT_RainRipples).</summary>
        public const float RippleMin = 0.01f;

        /// <summary>Pháp tuyến y từ mức này trở lên mới có vũng (≈ 23°).</summary>
        public const float NormalMinY = 0.92f;
        /// <summary>Pháp tuyến y từ mức này vũng đủ đậm.</summary>
        public const float NormalFullY = 0.975f;
        /// <summary>Kích thước ô nhiễu chính (m): vệt vũng lớn, không lặp rõ.</summary>
        public const float CellMeters = 8f;
        /// <summary>Kích thước ô nhiễu chi tiết (m): mép vũng gồ ghề.</summary>
        public const float DetailMeters = 2.9f;
        /// <summary>Ngưỡng nhiễu khi vũng mới đọng (chỉ đỉnh nhiễu: vài % mặt phẳng).</summary>
        public const float ThresholdLow = 0.78f;
        /// <summary>Ngưỡng nhiễu khi vũng đầy (≈ 22 % mặt phẳng, mảng 20 m ~34 % ở phân vị 90, tệ nhất ~56 %; wave L, trước là 0,62 không có trường trũng; wave M: 0,56 → 0,59: độ phủ trung bình mặt phẳng ≈ 22 % → ≈ 16 % (đường Normandy phẳng đo ngoài ảnh 33–38 %, mục tiêu ≤ 20 %; 0,65 chỉ còn 7,6 % nên bỏ)).</summary>
        public const float ThresholdFull = 0.59f;
        /// <summary>Độ rộng mép vũng (theo giá trị nhiễu): mép mềm, nhám dần ra ngoài (wave L: 0,04 → 0,12).</summary>
        public const float Edge = 0.12f;
        /// <summary>Kích thước ô trường "trũng" (m): vũng gom về vệt lớn thay vì rải đều.</summary>
        public const float BasinMeters = 21f;
        /// <summary>Trọng số trường trũng trong nhiễu vũng.</summary>
        public const float BasinWeight = 0.15f;
        /// <summary>Trọng số ô nhiễu chính 8 m (phần còn lại là chi tiết 2,9 m). Wave L: 0,7 → 0,3 để vũng không gộp kín đoạn đường.</summary>
        public const float MainWeight = 0.3f;
        /// <summary>Độ rộng vành ẩm quanh vũng (theo giá trị nhiễu).</summary>
        public const float Rim = 0.05f;
        /// <summary>Độ bóng tối đa của mặt ướt NGOÀI vũng khi đang có vũng (lớp nước mỏng chỉ bóng nhẹ).</summary>
        public const float WetSmoothMax = 0.5f;
        /// <summary>Phản chiếu môi trường không sáng quá chừng này lần ánh sáng nền SH cùng hướng.</summary>
        public const float SkyBound = 1.6f;
        /// <summary>Biên độ rung toạ độ (ô) khi lấy mẫu lưới mái che.</summary>
        public const float OcclusionJitter = 0.45f;
        /// <summary>Độ bóng trong vũng (gần gương, vẫn còn chút nhám của bụi trên mặt nước).</summary>
        public const float PuddleSmoothness = 0.95f;
        /// <summary>Phần màu nền mất đi trong vũng (đất chìm dưới nước tối hơn).</summary>
        public const float PuddleDarken = 0.45f;

        /// <summary>Lượng mưa làm đọng vũng (tuyết rơi thì không có vũng).</summary>
        public static float RainFor(in WeatherLevels w)
        {
            return Mathf.Clamp01(w.Rain) * (1f - Mathf.Clamp01(w.Snow));
        }

        /// <summary>Mức đầy tối đa theo cường độ mưa: mưa vừa (0,65) ≈ 0,8, mưa to/bão (≥ 0,8) đầy hẳn.</summary>
        public static float Cap(float rain)
        {
            return rain < RainMin ? 0f : Mathf.Clamp01(rain * 1.25f);
        }

        /// <summary>
        /// Mức đầy vũng sau dt giây: mưa thì dâng với tốc độ rain/FillTime tới Cap(rain) (mưa to: 0 → 1 trong 60 s),
        /// trên Cap (tạnh hoặc mưa nhỏ lại) thì rút 1/DryTime mỗi giây (đầy → khô trong 120 s).
        /// </summary>
        public static float Step(float fill, float rain, float dt)
        {
            dt = Mathf.Max(0f, dt);
            fill = Mathf.Clamp01(fill);
            rain = Mathf.Clamp01(rain);
            float cap = Cap(rain);
            if (fill < cap) return Mathf.Min(cap, fill + dt * rain / FillTime);
            if (fill > cap) return Mathf.Max(cap, fill - dt / DryTime);
            return fill;
        }

        /// <summary>
        /// Mức vũng theo chất lượng (GameSettings, chỉ đọc): Cao/Trung bình đủ, Thấp chỉ vũng tĩnh, dưới Thấp ("Rất
        /// thấp", nếu GraphicsQuality có thêm mức dưới Low) tắt cả hai.
        /// </summary>
        public static PuddleTier TierFor(GraphicsQuality quality)
        {
            if ((int)quality < (int)GraphicsQuality.Low) return PuddleTier.Off;
            return quality == GraphicsQuality.Low ? PuddleTier.Static : PuddleTier.Full;
        }

        /// <summary>Giá trị đẩy vào _TT_Puddle: mức đầy, 0 khi tắt.</summary>
        public static float PuddleGlobal(float fill, PuddleTier tier)
        {
            return tier == PuddleTier.Off ? 0f : Mathf.Clamp01(fill);
        }

        /// <summary>
        /// Giá trị đẩy vào _TT_RippleRain: theo cường độ mưa (mưa vừa 0,65 → 0,91), 0 khi không mưa, khi người chơi
        /// trong nhà (RainGlassInputs.Indoor, 0–1 đã làm mượt) hoặc chất lượng dưới Full.
        /// </summary>
        public static float RippleStrength(float rain, float indoor, PuddleTier tier)
        {
            if (tier != PuddleTier.Full || rain < RainMin) return 0f;
            float s = Mathf.Clamp01(rain * 1.4f) * (1f - Mathf.Clamp01(indoor));
            return s < RippleMin ? 0f : s;
        }

        // ---------------------------------------------------------------- bản C# của mặt nạ (TenTidesWet.hlsl)

        private static float Frac(float x) => x - Mathf.Floor(x);

        /// <summary>Băm 2D → 0–1 (TT_WetHash21).</summary>
        public static float Hash21(float x, float y)
        {
            float px = Frac(x * 0.1031f);
            float py = Frac(y * 0.1031f);
            float pz = px;
            float d = px * (py + 33.33f) + py * (pz + 33.33f) + pz * (px + 33.33f);
            px += d;
            py += d;
            pz += d;
            return Frac((px + py) * pz);
        }

        /// <summary>Nhiễu giá trị trơn (TT_WetNoise).</summary>
        public static float ValueNoise(float x, float y)
        {
            float ix = Mathf.Floor(x);
            float iy = Mathf.Floor(y);
            float fx = x - ix;
            float fy = y - iy;
            float ux = fx * fx * (3f - 2f * fx);
            float uy = fy * fy * (3f - 2f * fy);
            float a = Hash21(ix, iy);
            float b = Hash21(ix + 1f, iy);
            float c = Hash21(ix, iy + 1f);
            float d = Hash21(ix + 1f, iy + 1f);
            float ab = a + (b - a) * ux;
            float cd = c + (d - c) * ux;
            return ab + (cd - ab) * uy;
        }

        /// <summary>Nhiễu vũng theo toạ độ thế giới (TT_PuddleNoise): lưới xoay 31°, ô 8 m (MainWeight) + 2,9 m, trộn trường trũng 21 m.</summary>
        public static float Noise(float x, float z)
        {
            float px = x * 0.857f - z * 0.515f;
            float pz = x * 0.515f + z * 0.857f;
            float n = ValueNoise(px / CellMeters, pz / CellMeters) * MainWeight
                    + ValueNoise(px / DetailMeters + 7.3f, pz / DetailMeters + 7.3f) * (1f - MainWeight);
            float basin = ValueNoise(px / BasinMeters + 19.1f, pz / BasinMeters - 4.7f);
            return n * (1f - BasinWeight) + basin * BasinWeight;
        }

        /// <summary>Hệ số mặt phẳng 0–1 theo pháp tuyến y (0 dưới NormalMinY).</summary>
        public static float Flatness(float normalY)
        {
            return Smoothstep(NormalMinY, NormalFullY, normalY);
        }

        /// <summary>Ngưỡng nhiễu theo mức đầy: đầy hơn thì vũng loang rộng hơn.</summary>
        public static float Threshold(float fill)
        {
            return Mathf.Lerp(ThresholdLow, ThresholdFull, Mathf.Clamp01(fill));
        }

        /// <summary>Mặt nạ vũng 0–1 tại điểm (TT_PuddleMask).</summary>
        public static float Mask(float x, float z, float normalY, float fill)
        {
            if (fill <= 0.001f) return 0f;
            float flat = Flatness(normalY);
            if (flat <= 0f) return 0f;
            float th = Threshold(fill);
            return flat * Smoothstep(th, th + Edge, Noise(x, z)) * Mathf.Clamp01(fill * 4f);
        }

        /// <summary>
        /// Hệ số chặn phản chiếu môi trường (TT_SkyBoundScale): độ sáng probe không vượt SkyBound × độ sáng SH (+0,002).
        /// </summary>
        public static float SkyBoundScale(float probeLuma, float shLuma)
        {
            float ls = Mathf.Max(0f, shLuma) + 0.002f;
            return Mathf.Min(1f, SkyBound * ls / Mathf.Max(probeLuma, 1e-4f));
        }

        /// <summary>Độ sáng (Rec.709) của màu tuyến tính.</summary>
        public static float Luma(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        /// <summary>smoothstep của HLSL.</summary>
        public static float Smoothstep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }
    }
}
