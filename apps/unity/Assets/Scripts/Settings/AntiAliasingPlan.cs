using UnityEngine.Rendering.Universal;

namespace TenTides.Settings
{
    /// <summary>Kết quả chọn khử răng cưa cho camera: chế độ URP và mức chất lượng (chỉ SMAA dùng mức).</summary>
    public readonly struct AntiAliasingPlan
    {
        public readonly AntialiasingMode Mode;
        public readonly AntialiasingQuality Quality;

        public AntiAliasingPlan(AntialiasingMode mode, AntialiasingQuality quality)
        {
            Mode = mode;
            Quality = quality;
        }

        /// <summary>
        /// Chọn khử răng cưa theo mức đồ hoạ:
        /// - STP bật hoặc người chơi chọn TAA: TAA (URP chỉ dùng STP khi camera bật TAA);
        /// - STP tắt, mức Cao/Trung bình: SMAA chất lượng High;
        /// - STP tắt, mức Thấp: FXAA (rẻ nhất).
        /// </summary>
        public static AntiAliasingPlan Choose(GraphicsQuality quality, bool stpActive, bool taaChoice)
        {
            if (stpActive || taaChoice)
            {
                return new AntiAliasingPlan(AntialiasingMode.TemporalAntiAliasing, AntialiasingQuality.High);
            }

            if (quality == GraphicsQuality.Low)
            {
                return new AntiAliasingPlan(AntialiasingMode.FastApproximateAntialiasing, AntialiasingQuality.Low);
            }

            return new AntiAliasingPlan(AntialiasingMode.SubpixelMorphologicalAntiAliasing, AntialiasingQuality.High);
        }
    }
}
