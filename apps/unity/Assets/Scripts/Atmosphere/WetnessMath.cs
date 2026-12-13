using UnityEngine;

namespace TenTides.AtmosphereView
{
    /// <summary>
    /// Độ ướt bề mặt khi mưa (B-VIS-4): đích theo cường độ mưa, ướt nhanh khi mưa và khô chậm khi tạnh, cùng công thức
    /// đổi màu/độ bóng cho vật liệu URP Lit. Thuần số để test EditMode. Web không có mặt ướt nên đây là thiết kế mới.
    /// </summary>
    public static class WetnessMath
    {
        /// <summary>Hằng số thời gian ướt (s): khoảng 25 s mưa là mặt đất ướt gần hết.</summary>
        public const float WetTime = 25f;
        /// <summary>Hằng số thời gian khô (s): tạnh mưa thì mất khoảng 2 phút mới khô.</summary>
        public const float DryTime = 120f;
        /// <summary>
        /// Độ bóng tối đa của mặt ướt (nước phủ mỏng). Wave L: 0,86 → 0,72; wave M: → 0,50 (đo ngoài ảnh phản chiếu trời bù hết phần tối đi; mặt ướt ngoài vũng chỉ bóng nhẹ, không thành
        /// gương; vũng thật lấy độ bóng riêng PuddleMath.PuddleSmoothness).
        /// </summary>
        public const float WetSmoothness = 0.50f;
        /// <summary>
        /// Phần albedo mất đi khi ướt hẳn, mặt nhẵn nhất (wave M: trước 16–46 %, đo ngoài ảnh chỉ 10–26 % vì phản chiếu
        /// bù lại; nay 24–32 %: đất khô → ướt tối 20–35 % như đất thật).
        /// </summary>
        public const float DarkenBase = 0.24f;
        /// <summary>Phần tối thêm cho mặt xốp nhất (độ bóng 0): 24 % → 32 %.</summary>
        public const float DarkenPorous = 0.08f;
        /// <summary>Phần giảm độ nổi pháp tuyến khi ướt hẳn (nước lấp rãnh vân, mặt phẳng dần).</summary>
        public const float NormalFlatten = 0.35f;

        /// <summary>
        /// Độ ướt đích 0–1: tỉ lệ với mưa (mưa 0,65 → 0,75; bão → 1), sương chỉ làm ẩm nhẹ, tuyết không ướt (tuyết phủ).
        /// </summary>
        public static float Target(in WeatherLevels w)
        {
            float wet = 1.15f * Mathf.Clamp01(w.Rain) + 0.15f * Mathf.Clamp01(w.Fog);
            return Mathf.Clamp01(wet) * (1f - Mathf.Clamp01(w.Snow));
        }

        /// <summary>Đuổi độ ướt về đích sau dt giây: lên theo WetTime, xuống theo DryTime (hàm mũ, không vượt đích).</summary>
        public static float Step(float current, float target, float dt)
        {
            dt = Mathf.Max(0f, dt);
            float tau = target > current ? WetTime : DryTime;
            float k = 1f - Mathf.Exp(-dt / tau);
            return Mathf.Clamp01(current + (target - current) * k);
        }

        /// <summary>
        /// Màu gốc nhân hệ số này khi ướt: mặt nhám (độ bóng thấp, hút nước) tối đi nhiều hơn mặt nhẵn; kim loại hầu như
        /// không đổi màu.
        /// </summary>
        public static float Darkening(float wet, float smoothness, float metallic)
        {
            float porosity = 1f - Mathf.Clamp01(smoothness);
            float amount = (DarkenBase + DarkenPorous * porosity) * (1f - 0.8f * Mathf.Clamp01(metallic));
            return 1f - Mathf.Clamp01(wet) * amount;
        }

        /// <summary>Hệ số nhân độ nổi pháp tuyến (_BumpScale) khi ướt: 1 lúc khô, 1 − NormalFlatten lúc ướt hẳn.</summary>
        public static float NormalScale(float wet)
        {
            return 1f - NormalFlatten * Mathf.Clamp01(wet);
        }

        /// <summary>Độ bóng khi ướt: tiến về WetSmoothness (giữ nguyên nếu vật liệu vốn bóng hơn).</summary>
        public static float Smoothness(float wet, float smoothness)
        {
            float s = Mathf.Clamp01(smoothness);
            float target = Mathf.Max(s, WetSmoothness);
            return s + (target - s) * Mathf.Clamp01(wet) * 0.85f;
        }

        /// <summary>Màu gốc đã tối theo độ ướt (giữ alpha).</summary>
        public static Color WetColor(Color baseColor, float wet, float smoothness, float metallic)
        {
            float d = Darkening(wet, smoothness, metallic);
            return new Color(baseColor.r * d, baseColor.g * d, baseColor.b * d, baseColor.a);
        }
    }
}
