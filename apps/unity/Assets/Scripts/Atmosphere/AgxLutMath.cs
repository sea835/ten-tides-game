using UnityEngine;

namespace TenTides.AtmosphereView
{
    /// <summary>
    /// Toán học dựng LUT 32³ (đóng gói dải 1024×32 cho URP ColorLookup) xấp xỉ đường cong AgX của Blender/Three.js.
    /// Vì URP LDR/HDR luôn chạy Tonemapping (Neutral) trước _UserLut trong không gian sRGB, mỗi ô LUT nghịch đảo
    /// NeutralTonemap để khôi phục HDR tuyến tính [0..5.3], áp AgX (Rec2020 + AgXInset + đa thức bậc 6 + AgXOutset)
    /// với độ đậm vừa phải, rồi mã hoá lại về sRGB. Không phụ thuộc UnityEditor nên chạy được trong test EditMode.
    /// </summary>
    public static class AgxLutMath
    {
        public const int LutSize = 32;
        public const float NeutralWhiteLevel = 5.3f;

        private const float AgxMinEv = -12.47393f;
        private const float AgxMaxEv = 4.026069f;

        // Hàng 0..2 của ma trận Linear sRGB -> Linear Rec.2020 (Three.js ToneMappingFunctions.js).
        private static readonly Vector3 SrgbToRec2020Row0 = new Vector3(0.6274f, 0.3293f, 0.0433f);
        private static readonly Vector3 SrgbToRec2020Row1 = new Vector3(0.0691f, 0.9195f, 0.0113f);
        private static readonly Vector3 SrgbToRec2020Row2 = new Vector3(0.0164f, 0.0880f, 0.8956f);

        // Hàng 0..2 của ma trận Linear Rec.2020 -> Linear sRGB.
        private static readonly Vector3 Rec2020ToSrgbRow0 = new Vector3(1.6605f, -0.5876f, -0.0728f);
        private static readonly Vector3 Rec2020ToSrgbRow1 = new Vector3(-0.1246f, 1.1329f, -0.0083f);
        private static readonly Vector3 Rec2020ToSrgbRow2 = new Vector3(-0.0182f, -0.1006f, 1.1187f);

        // Hàng 0..2 của AgXInsetMatrix (nén màu sáng về trung tâm để không cháy màu).
        private static readonly Vector3 InsetRow0 = new Vector3(0.8566271533f, 0.0951212405f, 0.0482516061f);
        private static readonly Vector3 InsetRow1 = new Vector3(0.1373189729f, 0.7612419906f, 0.1014390365f);
        private static readonly Vector3 InsetRow2 = new Vector3(0.1118982130f, 0.0767994186f, 0.8113023684f);

        // Hàng 0..2 của AgXOutsetMatrix (khôi phục độ bão hoà sau đường cong).
        private static readonly Vector3 OutsetRow0 = new Vector3(1.1271005818f, -0.1106066431f, -0.0164939387f);
        private static readonly Vector3 OutsetRow1 = new Vector3(-0.1413297635f, 1.1578237022f, -0.0164939387f);
        private static readonly Vector3 OutsetRow2 = new Vector3(-0.1413297635f, -0.1106066431f, 1.2519364066f);

        private static readonly float NeutralWhiteScale = 1f / NeutralCurve(NeutralWhiteLevel);
        // URP NeutralTonemap nhân x với whiteScale rồi mới qua NeutralCurve, nên y = 1.0 đạt tại whiteLevel / whiteScale (~4.035).
        public static readonly float NeutralMaxInput = NeutralWhiteLevel / NeutralWhiteScale;

        private static float NeutralCurve(float x)
        {
            const float a = 0.2f;
            const float b = 0.29f;
            const float c = 0.24f;
            const float d = 0.272f;
            const float e = 0.02f;
            const float f = 0.3f;
            return ((x * (a * x + c * b) + d * e) / (x * (a * x + b) + d * f)) - e / f;
        }

        /// <summary>Đường cong NeutralTonemap của URP Core Color.hlsl trên một kênh.</summary>
        public static float NeutralTonemapScalar(float x)
        {
            x = Mathf.Max(0f, x);
            return Mathf.Clamp01(NeutralCurve(x * NeutralWhiteScale) * NeutralWhiteScale);
        }

        /// <summary>Nghịch đảo NeutralTonemap bằng tìm kiếm nhị phân trên [0, NeutralMaxInput] (sai số < 4e-7).</summary>
        public static float InverseNeutralTonemapScalar(float y)
        {
            y = Mathf.Clamp01(y);
            if (y <= 0f) return 0f;
            if (y >= 1f) return NeutralMaxInput;

            float lo = 0f;
            float hi = NeutralMaxInput;
            for (int i = 0; i < 24; i++)
            {
                float mid = 0.5f * (lo + hi);
                if (NeutralTonemapScalar(mid) < y) lo = mid;
                else hi = mid;
            }
            return 0.5f * (lo + hi);
        }

        public static float SrgbToLinear(float c)
        {
            c = Mathf.Clamp01(c);
            return c <= 0.04045f ? c / 12.92f : Mathf.Pow((c + 0.055f) / 1.055f, 2.4f);
        }

        public static float LinearToSrgb(float c)
        {
            c = Mathf.Clamp01(c);
            return c <= 0.0031308f ? c * 12.92f : 1.055f * Mathf.Pow(c, 1f / 2.4f) - 0.055f;
        }

        private static Vector3 MulMat(in Vector3 r0, in Vector3 r1, in Vector3 r2, in Vector3 v)
        {
            return new Vector3(Vector3.Dot(r0, v), Vector3.Dot(r1, v), Vector3.Dot(r2, v));
        }

        private static float AgxContrastPoly(float x)
        {
            float x2 = x * x;
            float x4 = x2 * x2;
            return 15.5f * x4 * x2
                - 40.14f * x4 * x
                + 31.96f * x4
                - 6.868f * x2 * x
                + 0.4298f * x2
                + 0.1191f * x
                - 0.00232f;
        }

        /// <summary>
        /// Tone map AgX từ tuyến tính sRGB sang hiển thị tuyến tính [0, 1], kèm tăng nhẹ độ sâu &amp; sắc (AgX Punchy)
        /// để màu chiến trường đậm đà hơn Neutral mà vẫn giữ cát/nắng không cháy.
        /// </summary>
        public static Vector3 EvaluateAgx(Vector3 linearSrgb, float contrastPower = 1.07f, float chromaBoost = 1.12f)
        {
            Vector3 c = new Vector3(
                Mathf.Max(0f, linearSrgb.x),
                Mathf.Max(0f, linearSrgb.y),
                Mathf.Max(0f, linearSrgb.z)
            );

            c = MulMat(SrgbToRec2020Row0, SrgbToRec2020Row1, SrgbToRec2020Row2, c);
            c = MulMat(InsetRow0, InsetRow1, InsetRow2, c);

            float invRange = 1f / (AgxMaxEv - AgxMinEv);
            c.x = AgxContrastPoly(Mathf.Clamp01((Mathf.Log(Mathf.Max(c.x, 1e-10f), 2f) - AgxMinEv) * invRange));
            c.y = AgxContrastPoly(Mathf.Clamp01((Mathf.Log(Mathf.Max(c.y, 1e-10f), 2f) - AgxMinEv) * invRange));
            c.z = AgxContrastPoly(Mathf.Clamp01((Mathf.Log(Mathf.Max(c.z, 1e-10f), 2f) - AgxMinEv) * invRange));

            c = MulMat(OutsetRow0, OutsetRow1, OutsetRow2, c);
            c.x = Mathf.Pow(Mathf.Max(0f, c.x), 2.2f);
            c.y = Mathf.Pow(Mathf.Max(0f, c.y), 2.2f);
            c.z = Mathf.Pow(Mathf.Max(0f, c.z), 2.2f);

            c = MulMat(Rec2020ToSrgbRow0, Rec2020ToSrgbRow1, Rec2020ToSrgbRow2, c);
            c.x = Mathf.Clamp01(c.x);
            c.y = Mathf.Clamp01(c.y);
            c.z = Mathf.Clamp01(c.z);

            // Look Punchy nhẹ (tăng tương phản vùng giữa và giữ màu đậm hơn Neutral).
            if (!Mathf.Approximately(contrastPower, 1f))
            {
                c.x = Mathf.Pow(c.x, contrastPower);
                c.y = Mathf.Pow(c.y, contrastPower);
                c.z = Mathf.Pow(c.z, contrastPower);
            }
            if (!Mathf.Approximately(chromaBoost, 1f))
            {
                float luma = 0.2126f * c.x + 0.7152f * c.y + 0.0722f * c.z;
                c.x = Mathf.Clamp01(luma + (c.x - luma) * chromaBoost);
                c.y = Mathf.Clamp01(luma + (c.y - luma) * chromaBoost);
                c.z = Mathf.Clamp01(luma + (c.z - luma) * chromaBoost);
            }
            return c;
        }

        /// <summary>
        /// Tính một điểm mẫu LUT: nhận sRGB sau NeutralTonemap, nghịch đảo về HDR rồi chấm AgX và trả về sRGB.
        /// </summary>
        public static Color EvaluateLutEntrySrgb(Vector3 neutralSrgb)
        {
            Vector3 hdr = new Vector3(
                InverseNeutralTonemapScalar(SrgbToLinear(neutralSrgb.x)),
                InverseNeutralTonemapScalar(SrgbToLinear(neutralSrgb.y)),
                InverseNeutralTonemapScalar(SrgbToLinear(neutralSrgb.z))
            );
            Vector3 agxLinear = EvaluateAgx(hdr);
            return new Color(
                LinearToSrgb(agxLinear.x),
                LinearToSrgb(agxLinear.y),
                LinearToSrgb(agxLinear.z),
                1f
            );
        }

        /// <summary>Sinh mảng màu 32³ đóng gói theo dải ngang URP (x = b * size + r, y = g).</summary>
        public static Color[] BuildLutStripColors(int size = LutSize)
        {
            int width = size * size;
            var pixels = new Color[width * size];
            float denom = size - 1;
            for (int g = 0; g < size; g++)
            {
                float fg = g / denom;
                for (int b = 0; b < size; b++)
                {
                    float fb = b / denom;
                    for (int r = 0; r < size; r++)
                    {
                        float fr = r / denom;
                        int x = b * size + r;
                        pixels[g * width + x] = EvaluateLutEntrySrgb(new Vector3(fr, fg, fb));
                    }
                }
            }
            return pixels;
        }

        /// <summary>Tạo Texture2D dải LUT (linear/non-sRGB, RGBAHalf) hợp lệ với URP ColorLookup.ValidateLUT.</summary>
        public static Texture2D CreateLutTexture2D(int size = LutSize)
        {
            var tex = new Texture2D(size * size, size, TextureFormat.RGBAHalf, false, true)
            {
                name = "AgxColorLut",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            tex.SetPixels(BuildLutStripColors(size));
            tex.Apply(false, false);
            return tex;
        }
    }
}
