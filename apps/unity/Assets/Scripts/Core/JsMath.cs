// Hàm Math của JS cần khớp bit với V8. Math.hypot đúng từng bit như V8 (JavaScript): chuẩn hoá theo số lớn nhất, cộng Kahan, rồi căn. Cần vì ragdoll.ts
// nhạy với sai số bit (đất nghiêng: sqrt thường lệch 3e-3 sau 35 bước), nên không dùng Math.Sqrt(x²+y²+z²) thay.
using System;

namespace TenTides.Core
{
    public static class JsMath
    {
        /// <summary>Math.round của JS: làm tròn nửa lên (+∞). Không dùng Math.Round (làm tròn chẵn) hay Floor(x+0.5) (sai ở 0.49999999999999994).</summary>
        public static double Round(double x)
        {
            double f = Math.Floor(x);
            return x - f >= 0.5 ? f + 1 : f;
        }

        public static double Hypot(double a, double b)
        {
            double aa = Math.Abs(a), ab = Math.Abs(b);
            bool nan = double.IsNaN(a) || double.IsNaN(b);
            double max = 0;
            if (!double.IsNaN(aa) && aa > max) max = aa;
            if (!double.IsNaN(ab) && ab > max) max = ab;
            if (double.IsPositiveInfinity(max)) return double.PositiveInfinity;
            if (nan) return double.NaN;
            if (max == 0) return 0;
            double sum = 0, comp = 0;
            Add(aa / max, ref sum, ref comp);
            Add(ab / max, ref sum, ref comp);
            return Math.Sqrt(sum) * max;
        }

        public static double Hypot(double a, double b, double c)
        {
            double aa = Math.Abs(a), ab = Math.Abs(b), ac = Math.Abs(c);
            bool nan = double.IsNaN(a) || double.IsNaN(b) || double.IsNaN(c);
            double max = 0;
            if (!double.IsNaN(aa) && aa > max) max = aa;
            if (!double.IsNaN(ab) && ab > max) max = ab;
            if (!double.IsNaN(ac) && ac > max) max = ac;
            if (double.IsPositiveInfinity(max)) return double.PositiveInfinity;
            if (nan) return double.NaN;
            if (max == 0) return 0;
            double sum = 0, comp = 0;
            Add(aa / max, ref sum, ref comp);
            Add(ab / max, ref sum, ref comp);
            Add(ac / max, ref sum, ref comp);
            return Math.Sqrt(sum) * max;
        }

        // Một bước Kahan cho n² (bình phương đã chuẩn hoá).
        static void Add(double n, ref double sum, ref double comp)
        {
            double summand = n * n - comp;
            double prelim = sum + summand;
            comp = (prelim - sum) - summand;
            sum = prelim;
        }
    }
}
