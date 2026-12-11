using UnityEngine;

namespace TenTides.AtmosphereView
{
    /// <summary>
    /// Phần "vẽ thêm" của trời lúc bình minh/hoàng hôn (B-VIS-6), chồng lên khí quyển port từ web mà không đổi số của
    /// AtmosphereMath (còn vector đối chiếu TS): quầng ấm quanh mặt trời, dải hồng phía đối diện, màu nắng đậm dần khi
    /// mặt trời xuống thấp, sương tán xạ ánh nắng ấm và bóng đổ nhạt hơn (ánh trời lấp vào bóng dài).
    /// </summary>
    public struct SkyPaint
    {
        /// <summary>Mức "giờ vàng" 0–1: 1 khi mặt trời sát chân trời, 0 từ ≈ 30° trở lên, đêm hoặc mây kín.</summary>
        public float Golden;
        /// <summary>Màu quầng ấm quanh mặt trời trên trời (tuyến tính): hồng-cam lúc bình minh, cam đỏ lúc hoàng hôn.</summary>
        public Color GlowColor;
        /// <summary>Màu dải trời phía đối diện mặt trời (hồng tím nhạt).</summary>
        public Color AntiColor;
        /// <summary>Màu đèn mặt trời sau khi pha cam sâu.</summary>
        public Color SunColor;
        /// <summary>Độ đậm bóng đổ của mặt trời (0–1).</summary>
        public float ShadowStrength;
    }

    /// <summary>Thuần số (không đụng đối tượng Unity) để test EditMode.</summary>
    public static class SkyPaintMath
    {
        public static readonly Color GlowDawn = AtmosphereMath.Hex("#ff9f86");
        public static readonly Color GlowDusk = AtmosphereMath.Hex("#ff7a3c");
        public static readonly Color Anti = AtmosphereMath.Hex("#b87aa0");
        public static readonly Color DeepSun = AtmosphereMath.Hex("#ff7433");

        /// <summary>Độ đậm bóng ban ngày khi nắng cao (giá trị của đèn mặt trời trong cảnh).</summary>
        public const float ShadowDay = 0.85f;
        /// <summary>Độ đậm bóng khi nắng thấp nhất: ánh trời lấp vào làm bóng dài mềm, nhạt hơn.</summary>
        public const float ShadowLow = 0.62f;
        /// <summary>
        /// Phần pha cam sâu vào màu nắng khi nắng sát chân trời (trước 0,5: nắng gần như đỏ thuần ≈ 1600 K làm cả cảnh một màu
        /// nâu-đỏ; 0,22 giữ nắng chiều ấm ≈ 2200–2500 K). wave-l perf-gfx.
        /// </summary>
        public const float DeepSunMix = 0.22f;

        /// <summary>Mức giờ vàng từ độ cao y của hướng mặt trời (đã chuẩn hoá), độ tối và mây phủ.</summary>
        public static float Golden(float sunDirY, float night, float overcast, float fog)
        {
            float low = 1f - AtmosphereMath.Smooth(0.12f, 0.5f, sunDirY);
            return Mathf.Clamp01(low * (1f - night) * (1f - 0.7f * overcast) * (1f - 0.6f * fog));
        }

        public static SkyPaint Compute(in AtmosphereSnapshot s)
        {
            float golden = Golden(s.SunDir.y, s.Night, s.Overcast, s.Weather.Fog);
            // Mặt trời mọc ở x web dương (buổi sáng), lặn ở x web âm.
            float dawn = AtmosphereMath.Smooth(-0.15f, 0.15f, s.SunDir.x / Mathf.Max(1e-3f, new Vector2(s.SunDir.x, s.SunDir.z).magnitude));
            // Bóng nhạt dần khi nắng thấp, tắt hẳn sát chân trời (tránh bóng vô tận và răng cưa ở góc quá thấp); đêm giữ như cũ.
            float shadowDay = Mathf.Lerp(ShadowDay, ShadowLow, golden) * AtmosphereMath.Smooth(0.02f, 0.1f, s.SunDir.y);
            float shadow = Mathf.Lerp(shadowDay, ShadowDay, s.Night);
            return new SkyPaint
            {
                Golden = golden,
                GlowColor = AtmosphereMath.Mix(GlowDusk, GlowDawn, dawn),
                AntiColor = Anti,
                SunColor = AtmosphereMath.Mix(s.SunColor, DeepSun, golden * golden * DeepSunMix),
                ShadowStrength = shadow,
            };
        }

        /// <summary>
        /// Ánh nắng tán xạ trong sương (hướng nhìn về mặt trời): cộng thêm màu ấm khi giờ vàng, yếu đi khi mưa/sương dày.
        /// </summary>
        public static Color FogSunScatter(Color baseScatter, in SkyPaint paint, in WeatherLevels w)
        {
            float k = paint.Golden * 0.22f * (1f - Mathf.Clamp01(w.Fog)) * (1f - 0.7f * Mathf.Clamp01(w.Rain));
            return new Color(baseScatter.r + paint.GlowColor.r * k, baseScatter.g + paint.GlowColor.g * k, baseScatter.b + paint.GlowColor.b * k, 1f);
        }
    }
}
