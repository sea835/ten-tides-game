using UnityEngine;

namespace TenTides.AtmosphereView
{
    /// <summary>
    /// Tia nắng (god rays, B-VIS-6/A18): phần số của hiệu ứng. Độ mạnh theo giờ/thời tiết/hướng nhìn và màu tia, khớp
    /// GodRays.tsx (update). Thuần số, không đụng đối tượng Unity nên test EditMode. Phần vẽ ở GodRaysHook.
    /// </summary>
    public static class GodRaysMath
    {
        /// <summary>Hệ số nhân cuối cùng của độ mạnh (uStrength × 0,55 của web).</summary>
        // TS: apps/client/src/game/GodRays.tsx dòng 86
        public const float Gain = 0.55f;

        /// <summary>
        /// Hệ số chỉnh riêng của Unity: cảnh URP sáng hơn bản web sau tone map AgX nên tia (cộng thẳng vào HDR) phải nhẹ hơn
        /// để không phủ sương lên cả tán cây. Ảnh kiểm: apps/unity SkyShots.
        /// </summary>
        public const float UnityGain = 0.55f;

        /// <summary>Số mẫu mỗi tia: mức Cao 32, Trung bình 20 (postFx.ts:118); mức Thấp không có hậu kỳ nên không có tia.</summary>
        public const int SamplesHigh = 32;
        public const int SamplesMedium = 20;

        /// <summary>Chỉ dùng tia khi mặt trời hướng vào khung nhìn (cos góc giữa hướng nhìn và hướng mặt trời &gt; ngưỡng này).</summary>
        public const float FacingMin = 0.05f;

        /// <summary>Màu ấm pha vào tia khi nắng thấp (#ffb46a, tuyến tính).</summary>
        public static readonly Color Warm = AtmosphereMath.Hex("#ffb46a");

        /// <summary>
        /// Mức "nắng thấp" 0–1 từ độ cao y của hướng mặt trời (đã chuẩn hoá): 1 ở chân trời, 0 từ ≈ 38° trở lên.
        /// </summary>
        // TS: apps/client/src/game/GodRays.tsx dòng 72
        public static float LowSun(float sunDirY)
        {
            return 1f - AtmosphereMath.Smooth(0.18f, 0.62f, sunDirY);
        }

        /// <summary>
        /// Độ mạnh nền (chưa tính hướng nhìn/mép khung): ban ngày, nắng thấp rõ nhất (trưa vẫn còn 25 %), mây kín và sương
        /// làm tắt. Đêm (mặt trời đã lặn) về 0.
        /// </summary>
        // TS: apps/client/src/game/GodRays.tsx dòng 71–75
        public static float BaseStrength(in AtmosphereSnapshot s, in WeatherLevels w)
        {
            float low = LowSun(s.SunDir.y);
            float day = (1f - s.Night) * AtmosphereMath.Smooth(0f, 0.05f, s.Elevation);
            float clear = 1f - AtmosphereMath.Smooth(0.55f, 0.95f, w.Cloud) * 0.9f - w.Fog * 0.6f;
            return day * (0.25f + 0.75f * low) * Mathf.Max(0f, clear);
        }

        /// <summary>
        /// Hệ số khi mặt trời ra ngoài mép khung hình (toạ độ khung 0–1, gốc bất kỳ): trong khung = 1, ra xa 0,35 khung = 0.
        /// </summary>
        // TS: apps/client/src/game/GodRays.tsx dòng 80–83
        public static float EdgeFade(Vector2 viewport)
        {
            float outside = Mathf.Max(Mathf.Max(-viewport.x, viewport.x - 1f), Mathf.Max(-viewport.y, viewport.y - 1f));
            return 1f - AtmosphereMath.Smooth(0f, 0.35f, outside);
        }

        /// <summary>
        /// Độ mạnh cuối cùng của một camera: nền × hướng nhìn (mặt trời phía sau lưng thì 0) × mép khung × <see cref="Gain"/>.
        /// </summary>
        /// <param name="baseStrength"><see cref="BaseStrength"/>.</param>
        /// <param name="facing">Tích vô hướng giữa hướng nhìn của camera và hướng tới mặt trời.</param>
        /// <param name="viewport">Vị trí mặt trời trên khung hình (0–1).</param>
        public static float Strength(float baseStrength, float facing, Vector2 viewport)
        {
            if (facing <= FacingMin || baseStrength <= 0f) return 0f;
            return baseStrength * EdgeFade(viewport) * Gain;
        }

        /// <summary>Màu tia: màu mặt trời pha dần sang cam ấm khi nắng thấp (tối đa 50 %).</summary>
        // TS: apps/client/src/game/GodRays.tsx dòng 87
        public static Color RayColor(Color sunColor, float lowSun)
        {
            return AtmosphereMath.Mix(sunColor, Warm, lowSun * 0.5f);
        }

        /// <summary>Số mẫu theo mức đồ hoạ (0 = tắt).</summary>
        public static int SamplesFor(TenTides.Settings.GraphicsQuality quality)
        {
            switch (quality)
            {
                case TenTides.Settings.GraphicsQuality.High: return SamplesHigh;
                case TenTides.Settings.GraphicsQuality.Medium: return SamplesMedium;
                default: return 0;
            }
        }

        /// <summary>Độ sáng của tia một mẫu bầu trời ở khoảng cách d (khung hình vuông) tới mặt trời: 0,1 + 0,9·e^(−2,2 d) (tương phản hơn web).</summary>
        public static float SkyWeight(float distanceToSun)
        {
            return 0.1f + 0.9f * Mathf.Exp(-2.2f * distanceToSun);
        }

        /// <summary>Độ tắt dần của tia theo khoảng cách d tới mặt trời (khung hình vuông): e^(−2,4 d) (web 1,6, Unity gọn hơn).</summary>
        // TS: apps/client/src/game/GodRays.tsx dòng 62
        public static float Falloff(float distanceToSun)
        {
            return Mathf.Exp(-2.4f * distanceToSun);
        }
    }
}
