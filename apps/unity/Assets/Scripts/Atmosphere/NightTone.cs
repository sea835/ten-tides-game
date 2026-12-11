using UnityEngine;

namespace TenTides.AtmosphereView
{
    /// <summary>
    /// Trung hoà màu xanh lam của ánh sáng ban đêm/bão (wave M vis-wet-terrain). Bảng màu đêm của web (trăng #8fb3ff, trời
    /// #4a6aa8, sương #13253f) nhân với albedo ấm của đất làm mặt đất đêm xanh lam đậm (đo: độ bão hoà xanh 0,50, 74 % pixel
    /// nửa dưới có B &gt; R + 0,15), như ngập nước. Mây dày và mưa tán xạ ánh trăng nên ánh sáng đêm bão gần xám lạnh hơn
    /// đêm quang. Lớp này kéo màu ánh sáng (đèn trăng, ánh trời môi trường, sương, bộ lọc màu hậu kỳ) về xám cùng độ sáng
    /// theo <see cref="Amount"/>, không đổi số của AtmosphereMath (còn vector đối chiếu TS) và không đổi độ sáng.
    /// </summary>
    public static class NightTone
    {
        /// <summary>Mức trung hoà ban đêm trời quang (0 = giữ màu web, 1 = xám hẳn).</summary>
        public const float Base = 0.62f;
        /// <summary>Mức cộng thêm khi mây phủ kín (Overcast = 1): đêm bão gần xám.</summary>
        public const float Overcast = 0.30f;

        /// <summary>Mức trung hoà 0–1 của giờ/thời tiết hiện tại: 0 ban ngày, <see cref="Base"/> đêm quang, tới 0,92 đêm bão.</summary>
        public static float Amount(in AtmosphereSnapshot s)
        {
            return Amount(s.Night, s.Overcast);
        }

        public static float Amount(float night, float overcast)
        {
            return Mathf.Clamp01(Mathf.Clamp01(night) * (Base + Overcast * Mathf.Clamp01(overcast)));
        }

        /// <summary>Kéo màu về xám cùng độ sáng (hơi lạnh nhẹ để không ngả vàng) theo k; k = 0 trả nguyên.</summary>
        public static Color Neutralize(Color c, float k)
        {
            k = Mathf.Clamp01(k);
            if (k <= 0f) return c;
            float lum = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
            var grey = new Color(lum * 0.97f, lum, lum * 1.04f, c.a);
            return new Color(c.r + (grey.r - c.r) * k, c.g + (grey.g - c.g) * k, c.b + (grey.b - c.b) * k, c.a);
        }
    }
}
