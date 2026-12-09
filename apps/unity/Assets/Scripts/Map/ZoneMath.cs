using System;
using UnityEngine;

namespace TenTides.Map
{
    /// <summary>
    /// Phần tính thuần cho tường vùng an toàn và vòng kế tiếp trong thế giới: điều kiện hiện, làm mượt bán kính giữa
    /// các gói trạng thái, điểm trên vòng, đổi toạ độ web sang Unity (x đảo dấu).
    /// </summary>
    public static class ZoneMath
    {
        /// <summary>Số đoạn của tường trụ (TS: Effects.tsx dòng 100, CylinderGeometry 128 đoạn).</summary>
        public const int WallSegments = 128;

        /// <summary>Số đoạn của vòng kế tiếp (TS: Effects.tsx dòng 118–145, 160 điểm).</summary>
        public const int RingSegments = 160;

        /// <summary>Chiều cao tường (m) và độ cao đáy (TS: Effects.tsx dòng 110–111, scale y 160, y −20).</summary>
        public const float WallHeight = 160f;
        public const float WallBaseY = -20f;

        /// <summary>Vòng kế tiếp nằm cao hơn mặt đất bấy nhiêu mét (TS: Effects.tsx dòng 141, +0,6).</summary>
        public const float RingLift = 0.6f;

        /// <summary>
        /// Tường chỉ vẽ khi đang trận, không phải chiến trường, và bán kính hợp lệ. Chiến trường đặt bán kính 2000 m phủ
        /// cả bản đồ nên không vẽ (TS: Effects.tsx dòng 106–108).
        /// </summary>
        public static bool WallVisible(string phase, string battleMode, double r)
        {
            return phase == "battle" && battleMode != "war" && r > 0.5 && r < 1000.0;
        }

        /// <summary>Vòng kế tiếp chỉ hiện khi có vòng kế và nó khác vòng hiện tại (TS: Effects.tsx dòng 132).</summary>
        public static bool RingVisible(string phase, double r, double nr)
        {
            return phase == "battle" && nr > 0.5 && Math.Abs(nr - r) > 0.5;
        }

        /// <summary>Đổi toạ độ web (x, y, z) sang Unity: x đảo dấu, y và z giữ.</summary>
        public static Vector3 WebToUnity(double x, double y, double z)
        {
            return new Vector3((float)-x, (float)y, (float)z);
        }

        /// <summary>Điểm thứ i trên vòng n đoạn, toạ độ web (TS: Effects.tsx dòng 137–141).</summary>
        public static void RingPoint(int i, int n, double cx, double cz, double r, out double x, out double z)
        {
            double a = (double)i / n * Math.PI * 2.0;
            x = cx + Math.Cos(a) * r;
            z = cz + Math.Sin(a) * r;
        }

        /// <summary>Khoá làm tròn để biết vòng kế đã đổi chưa (TS: Effects.tsx dòng 133–134).</summary>
        public static string RingKey(double nx, double nz, double nr)
        {
            return nx.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + "," +
                   nz.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + "," +
                   nr.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// Làm mượt vùng an toàn giữa các gói trạng thái của server: tiến dần về giá trị đích theo hàm mũ để tường co đều
    /// thay vì giật từng nấc. Nhảy xa (sang giai đoạn mới, vào phòng) thì đặt thẳng.
    /// </summary>
    public sealed class ZoneSmoother
    {
        /// <summary>Tốc độ tiến về đích (1/giây). Với 12, sau 0,25 s đã đi được 95% khoảng cách.</summary>
        public const double Rate = 12.0;

        /// <summary>Lệch hơn ngần này mét thì đặt thẳng, không làm mượt.</summary>
        public const double SnapMeters = 30.0;

        public double X { get; private set; }
        public double Z { get; private set; }
        public double R { get; private set; }
        public bool Initialized { get; private set; }

        public void Reset()
        {
            Initialized = false;
            X = Z = R = 0.0;
        }

        /// <summary>Tiến một khung dt giây về (tx, tz, tr). Trả về true nếu giá trị hiện tại đổi.</summary>
        public bool Step(double tx, double tz, double tr, double dt)
        {
            double ox = X, oz = Z, orr = R;
            if (!Initialized || Math.Abs(tr - R) > SnapMeters || Math.Abs(tx - X) > SnapMeters || Math.Abs(tz - Z) > SnapMeters)
            {
                X = tx;
                Z = tz;
                R = tr;
                Initialized = true;
            }
            else
            {
                double k = Blend(dt);
                X += (tx - X) * k;
                Z += (tz - Z) * k;
                R += (tr - R) * k;
                // Gần đích thì chốt để không tiến mãi vô tận.
                if (Math.Abs(tr - R) < 0.005) R = tr;
                if (Math.Abs(tx - X) < 0.005) X = tx;
                if (Math.Abs(tz - Z) < 0.005) Z = tz;
            }
            return ox != X || oz != Z || orr != R;
        }

        /// <summary>Hệ số trộn 0..1 cho khung dt giây (độc lập tốc độ khung).</summary>
        public static double Blend(double dt)
        {
            if (dt <= 0.0) return 0.0;
            return 1.0 - Math.Exp(-Rate * dt);
        }
    }
}
