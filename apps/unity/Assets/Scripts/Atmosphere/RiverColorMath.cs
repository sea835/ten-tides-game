using UnityEngine;

namespace TenTides.AtmosphereView
{
    /// <summary>
    /// Bản C# của màu thân nước sông trong Shaders/Water/TenTidesWaterCommon.hlsl (TT_RiverBody, wave M vis-wet-terrain):
    /// hấp thụ theo kênh (đỏ nhanh nhất, lam chậm nhất) + độ đục + tán xạ nông nâu cát → sâu lục-lam tối. Để test EditMode
    /// đo màu nước nông/sâu mà không cần dựng cảnh. Mọi số hạng nhân ánh sáng tới: đêm tối, không tự sáng.
    /// </summary>
    public static class RiverColorMath
    {
        public static readonly Vector3 Absorb = new Vector3(0.62f, 0.20f, 0.14f);
        public const float Turbidity = 0.30f;
        public const float ScatterDensity = 0.30f;
        public static readonly Color ScatterShallow = new Color(0.075f, 0.062f, 0.040f, 1f);
        public static readonly Color ScatterDeep = new Color(0.006f, 0.024f, 0.032f, 1f);
        public const float DepthRange = 4.0f;

        /// <summary>Màu tuyến tính của thân nước: bed = màu đáy, pathLen = quãng tia trong nước (m), depth = độ sâu đứng (m), light = ánh sáng tới.</summary>
        public static Color Body(Color bed, float pathLen, float depth, Color light, float clarity = 1f)
        {
            float c = Mathf.Max(clarity, 0.05f);
            float tr = Mathf.Exp(-(Absorb.x + Turbidity) * pathLen / c);
            float tg = Mathf.Exp(-(Absorb.y + Turbidity) * pathLen / c);
            float tb = Mathf.Exp(-(Absorb.z + Turbidity) * pathLen / c);
            float scatter = 1f - Mathf.Exp(-pathLen * ScatterDensity / c);
            float k = Mathf.Clamp01(depth / DepthRange);
            Color sc = new Color(Mathf.Lerp(ScatterShallow.r, ScatterDeep.r, k), Mathf.Lerp(ScatterShallow.g, ScatterDeep.g, k), Mathf.Lerp(ScatterShallow.b, ScatterDeep.b, k), 1f);
            return new Color(
                bed.r * tr + sc.r * light.r * scatter,
                bed.g * tg + sc.g * light.g * scatter,
                bed.b * tb + sc.b * light.b * scatter, 1f);
        }

        /// <summary>Fresnel Schlick F0 = 0,02 (nhìn xiên thấy trời, nhìn thẳng thấy đáy).</summary>
        public static float Fresnel(float cosTheta)
        {
            return 0.02f + 0.98f * Mathf.Pow(1f - Mathf.Clamp01(cosTheta), 5f);
        }
    }
}
