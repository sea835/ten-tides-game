// AUD-HELI: viên gạch DSP nhỏ cho bộ tổng hợp trực thăng (thuần C#, chạy trên luồng audio, không cấp phát).
using System;

namespace TenTides.Audio
{
    /// <summary>Bộ lọc biquad 2 cực (dạng chuyển vị II, double). Hệ số theo "Audio EQ Cookbook" của R. Bristow-Johnson.</summary>
    internal struct HeliBiquad
    {
        private double _b0, _b1, _b2, _a1, _a2, _z1, _z2;

        /// <summary>Lọc thấp: tần số cắt `fc` (Hz), hệ số phẩm chất `q` (0,7071 = Butterworth 2 cực).</summary>
        public void Lowpass(double fc, double q, double sr)
        {
            double w = 2 * Math.PI * Clamp(fc, 5, sr * 0.45) / sr, cs = Math.Cos(w), al = Math.Sin(w) / (2 * q), a0 = 1 + al;
            _b0 = (1 - cs) / 2 / a0;
            _b1 = (1 - cs) / a0;
            _b2 = _b0;
            _a1 = -2 * cs / a0;
            _a2 = (1 - al) / a0;
        }

        /// <summary>Lọc cao.</summary>
        public void Highpass(double fc, double q, double sr)
        {
            double w = 2 * Math.PI * Clamp(fc, 5, sr * 0.45) / sr, cs = Math.Cos(w), al = Math.Sin(w) / (2 * q), a0 = 1 + al;
            _b0 = (1 + cs) / 2 / a0;
            _b1 = -(1 + cs) / a0;
            _b2 = _b0;
            _a1 = -2 * cs / a0;
            _a2 = (1 - al) / a0;
        }

        /// <summary>Thông dải (độ lợi đỉnh 0 dB): dùng làm cộng hưởng của thân cánh / thân máy bay.</summary>
        public void Bandpass(double f, double q, double sr)
        {
            double w = 2 * Math.PI * Clamp(f, 5, sr * 0.45) / sr, cs = Math.Cos(w), al = Math.Sin(w) / (2 * q), a0 = 1 + al;
            _b0 = al / a0;
            _b1 = 0;
            _b2 = -al / a0;
            _a1 = -2 * cs / a0;
            _a2 = (1 - al) / a0;
        }

        public double Process(double x)
        {
            double y = _b0 * x + _z1;
            _z1 = _b1 * x - _a1 * y + _z2;
            _z2 = _b2 * x - _a2 * y;
            return y;
        }

        public void Reset()
        {
            _z1 = 0;
            _z2 = 0;
        }

        private static double Clamp(double v, double lo, double hi) => v < lo ? lo : (v > hi ? hi : v);
    }
}
