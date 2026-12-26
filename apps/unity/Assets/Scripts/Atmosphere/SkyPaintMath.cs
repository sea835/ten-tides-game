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
        /// <summary>0–1: vẻ chiều/sớm của vòm trời (rộng hơn Golden: cả lúc nắng còn ~25°).</summary>
        public float Evening;
        /// <summary>Màu cam-vàng đất ở chân trời phía mặt trời (tuyến tính).</summary>
        public Color EveningSun;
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

        // Màu trời nắng: giá trị tuyến tính shader nhận (viết dạng sRGB trước grade). Đỉnh ra màn hình ≈ (90, 150, 205).
        public static readonly Color ClearZenith = AtmosphereMath.Hex("#5792d2");
        public static readonly Color ClearHorizon = AtmosphereMath.Hex("#cdd5da");

        /// <summary>Mức "trời nắng quang" 0–1: ban ngày, ít mây, không mưa/sương.</summary>
        public static float Clear(in AtmosphereSnapshot s)
        {
            return s.Day * (1f - AtmosphereMath.Smooth(0.3f, 0.9f, s.Overcast))
                * (1f - Mathf.Clamp01(s.Weather.Fog)) * (1f - Mathf.Clamp01(s.Weather.Rain));
        }

        /// <summary>
        /// Khí quyển dùng để vẽ trời/sương/ánh môi trường: trời nắng đổi sang bảng xanh trong, chân trời sáng ấm nhẹ.
        /// Không nắng quang thì trả nguyên số của web.
        /// </summary>
        public static AtmosphereSnapshot PaintSky(in AtmosphereSnapshot s)
        {
            AtmosphereSnapshot p = s;
            float k = Clear(in s);
            p.Top = AtmosphereMath.Mix(s.Top, ClearZenith, k);
            p.Horizon = AtmosphereMath.Mix(s.Horizon, ClearHorizon, k);
            p.FogColor = AtmosphereMath.Mix(s.FogColor, ClearHorizon, k);
            return p;
        }

        // Chiều/sớm: chân trời xám ấm, lên cao xám xanh ít bão hoà (không hồng tím); phía nắng cam-vàng đất.
        public static readonly Color DuskZenith = AtmosphereMath.Hex("#566f8a");
        public static readonly Color DuskHorizon = AtmosphereMath.Hex("#a89a8e");
        public static readonly Color EveningDusk = AtmosphereMath.Hex("#d9985a");
        public static readonly Color EveningDawn = AtmosphereMath.Hex("#d9a886");

        /// <summary>Mức vẻ chiều/sớm: 0 lúc nắng cao, đêm, mây kín.</summary>
        public static float Evening(in AtmosphereSnapshot s)
        {
            return Mathf.Clamp01((1f - AtmosphereMath.Smooth(0.6f, 1f, s.Day)) * (1f - s.Night)
                * (1f - 0.7f * s.Overcast) * (1f - 0.6f * s.Weather.Fog));
        }

        /// <summary>Đêm mây kín 0–1: trời và sương phải cùng một độ sáng.</summary>
        public static float WetNight(in AtmosphereSnapshot s) => s.Night * AtmosphereMath.Smooth(0.3f, 0.7f, s.Overcast);

        // Một màu chung (tuyến tính) cho sương, chân trời và mây đêm mưa: ra màn hình ≈ sRGB (26, 31, 40) sau phơi sáng đêm.
        public static readonly Color WetNightSky = new Color(0.009f, 0.0105f, 0.0132f);

        /// <summary>
        /// Trọng số đưa đúng màu tuyến tính vào shader trời (<see cref="SkyInput"/>): mọi lúc trừ đêm quang (giữ vẻ tối đã duyệt).
        /// </summary>
        public static float SkyExact(in AtmosphereSnapshot s) => Mathf.Max(1f - s.Night, WetNight(in s));

        /// <summary>
        /// Màu riêng cho vòm trời và sương (không cho ánh môi trường, để mặt đất giữ độ sáng): chiều bớt bão hoà,
        /// bão/mưa ban ngày tối nặng, đêm mưa trời và sương cùng màu.
        /// </summary>
        public static AtmosphereSnapshot SkyAndFog(in AtmosphereSnapshot p)
        {
            float g = 0.9f * Evening(in p);
            float wet = WetNight(in p);
            float rain = Mathf.Clamp01(p.Weather.Rain), storm = Mathf.Clamp01(p.Weather.Storm);
            float dim = 1f - p.Day * Mathf.Max(0.35f * storm, 0.2f * rain);
            AtmosphereSnapshot q = p;
            q.Top = AtmosphereMath.Mix(AtmosphereMath.Scale(AtmosphereMath.Mix(p.Top, DuskZenith, g), dim), AtmosphereMath.Scale(WetNightSky, 0.85f), wet);
            q.Horizon = AtmosphereMath.Mix(AtmosphereMath.Scale(AtmosphereMath.Mix(p.Horizon, DuskHorizon, g), dim), WetNightSky, wet);
            q.FogColor = AtmosphereMath.Mix(AtmosphereMath.Scale(AtmosphereMath.Mix(p.FogColor, DuskHorizon, g), dim), WetNightSky, wet);
            return q;
        }

        /// <summary>Độ đục giọt/vệt nước trên kính: ngày bớt 1/3, đêm mờ hẳn.</summary>
        public static float GlassOpacity(float night) => Mathf.Lerp(0.67f, 0.2f, Mathf.Clamp01(night));

        /// <summary>Màu mặt sáng và đáy mây (tuyến tính, trước phơi sáng) theo giờ và thời tiết.</summary>
        public static void CloudColors(in AtmosphereSnapshot s, float golden, out Color lit, out Color shade)
        {
            float heavy = AtmosphereMath.Smooth(0f, 0.8f, s.Overcast);
            float rain = Mathf.Clamp01(s.Weather.Rain / 0.65f), storm = Mathf.Clamp01(s.Weather.Storm);
            lit = AtmosphereMath.Mix(new Color(0.95f, 0.93f, 0.90f), new Color(0.66f, 0.69f, 0.74f), heavy);
            shade = AtmosphereMath.Mix(new Color(0.42f, 0.50f, 0.62f), new Color(0.32f, 0.37f, 0.45f), heavy);
            lit = AtmosphereMath.Mix(lit, new Color(0.40f, 0.43f, 0.48f), rain);
            shade = AtmosphereMath.Mix(shade, new Color(0.19f, 0.22f, 0.27f), rain);
            lit = AtmosphereMath.Mix(lit, new Color(0.19f, 0.21f, 0.25f), storm);
            shade = AtmosphereMath.Mix(shade, new Color(0.095f, 0.11f, 0.14f), storm);
            float g = Mathf.Clamp01(golden * 1.4f);
            lit = AtmosphereMath.Mix(lit, new Color(0.70f, 0.34f, 0.17f), g);
            shade = AtmosphereMath.Mix(shade, new Color(0.14f, 0.15f, 0.185f), g);
            float wet = Mathf.Max(rain, heavy);
            lit = AtmosphereMath.Mix(lit, AtmosphereMath.Mix(new Color(0.030f, 0.038f, 0.060f), AtmosphereMath.Scale(WetNightSky, 1.25f), wet), s.Night);
            shade = AtmosphereMath.Mix(shade, AtmosphereMath.Mix(new Color(0.008f, 0.010f, 0.018f), AtmosphereMath.Scale(WetNightSky, 0.8f), wet), s.Night);
        }

        /// <summary>
        /// Giá trị đưa vào Material.SetColor: SetColor đổi sRGB → tuyến tính, nên đưa thẳng màu tuyến tính là tối hai lần
        /// (trời trưa thành xanh navy, lệch với sương). Ban ngày bù lại; hoàng hôn/đêm giữ vẻ tối đã duyệt.
        /// </summary>
        public static Color SkyInput(Color linear, float day) => AtmosphereMath.Mix(linear, linear.gamma, day);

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
                Evening = Evening(in s),
                EveningSun = AtmosphereMath.Mix(EveningDusk, EveningDawn, dawn),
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
