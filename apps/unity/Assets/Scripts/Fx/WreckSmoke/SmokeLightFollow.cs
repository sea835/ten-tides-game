using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.WreckSmoke
{
    /// <summary>
    /// Độ sáng khói theo ambient của cảnh. Khói lit có albedo gần trắng nên ban đêm (ambient SH L0 ≈ 0,33) nó sáng hơn trời đen
    /// (đo ở 45 m, đêm: khói 0,37 / trời 0,08). Hệ số được nhân vào màu hạt lúc phát (startColor), không ghi vào vật liệu dùng chung;
    /// hạt đã phát giữ màu cũ tới khi hết đời (vài giây), đủ nhanh cho chuyển giờ.
    /// </summary>
    public static class SmokeLightFollow
    {
        /// <summary>Albedo ban đêm (ở ambient đêm tối nhất). Ban ngày albedo = 1 (không đổi).</summary>
        public const float NightAlbedo = 0.55f;
        /// <summary>Tổng L0 ambient SH (ba kênh) lúc ban ngày đầy: albedo đạt 1 ở mức này.</summary>
        public const float DayAmbientL0 = 2f;

        public static float AmbientL0(SphericalHarmonicsL2 sh) => sh[0, 0] + sh[1, 0] + sh[2, 0];

        public static float Albedo(float ambientL0) => Mathf.Lerp(NightAlbedo, 1f, Mathf.Clamp01(ambientL0 / DayAmbientL0));

        /// <summary>Nhân phần RGB của màu phát hạt theo ambient hiện tại; alpha giữ nguyên (độ che khuất không đổi).</summary>
        public static Color Scale(Color c)
        {
            float a = Albedo(AmbientL0(RenderSettings.ambientProbe));
            return new Color(c.r * a, c.g * a, c.b * a, c.a);
        }
    }
}
