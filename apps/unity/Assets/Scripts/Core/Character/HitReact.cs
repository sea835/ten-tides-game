// Mở rộng so với web (B-MOV-1, B-MOV-2a): phản ứng trúng đạn theo hướng đạn tới. Bản web chọn ngẫu nhiên bên giật
// (Character.tsx lò xo _hit/_hitZ); ở đây hướng đạn (từ tia `shot` hay tâm nổ `boom`) quyết định giật trước/sau/trái/phải.
// Toạ độ web: mặt nhìn +Z, trái +X, quy đổi thế giới → thân bằng cùng công thức vận tốc cục bộ của SoldierAnimator.
using System;

namespace TenTides.Core.Character
{
    public static class HitReact
    {
        /// <summary>Hướng trúng chỉ có hiệu lực chừng này giây (tin `shot` tới trước bản cập nhật HP vài chục ms).</summary>
        public const double Window = 0.6;
        /// <summary>Tốc độ (m/s) một phát đạn đẩy xác.</summary>
        public const double BulletKick = 2.6;
        /// <summary>Tầm (m) nổ còn đẩy được lính.</summary>
        public const double BlastRange = 14;
        /// <summary>Tốc độ (m/s) đẩy xác ở sát tâm nổ.</summary>
        public const double BlastKickMax = 10;

        /// <summary>
        /// Đổi hướng ngang (dx, dz) trong hệ thế giới sang hệ thân quay yaw, đơn vị. False nếu gần như thẳng đứng
        /// (không có thành phần ngang để chọn bên).
        /// </summary>
        public static bool ToLocal(double dx, double dz, double yaw, out double lx, out double lz)
        {
            double h = Math.Sqrt(dx * dx + dz * dz);
            if (h < 1e-6)
            {
                lx = 0;
                lz = 0;
                return false;
            }
            double ux = dx / h, uz = dz / h;
            double c = Math.Cos(yaw), s = Math.Sin(yaw);
            lx = ux * c - uz * s;
            lz = ux * s + uz * c;
            return true;
        }

        /// <summary>
        /// Vận tốc đẩy lò xo thân và đầu cho hướng đạn bay (dx, dz) với lính quay yaw. k là mức nặng (0,5–1,5).
        /// pitchV &gt; 0 là ngửa ra sau (bị bắn từ trước); rollV &gt; 0 là nghiêng sang phải (bị bắn từ bên trái).
        /// Trúng đầu: lò xo đầu mạnh gấp ~6 lần thân bình thường. Trả false khi không có hướng ngang (rơi về giật ra sau).
        /// </summary>
        public static bool Springs(double dx, double dz, double yaw, double k, bool head,
            out double pitchV, out double rollV, out double headPitchV, out double headRollV)
        {
            if (head) k *= 1.3;
            if (!ToLocal(dx, dz, yaw, out double lx, out double lz))
            {
                pitchV = 5.0 * k;
                rollV = 0;
                headPitchV = pitchV * (head ? 2.2 : 0.35);
                headRollV = 0;
                return false;
            }
            pitchV = 5.0 * k * (0.15 - 0.85 * lz);
            rollV = 4.0 * k * -lx;
            headPitchV = pitchV * (head ? 2.2 : 0.35);
            headRollV = rollV * (head ? 2.0 : 0.35);
            return true;
        }

        /// <summary>Mức nặng k của lần nổ theo khoảng cách tới tâm (0 nếu ngoài tầm).</summary>
        public static double BlastK(double dist)
        {
            if (dist >= BlastRange) return 0;
            double f = 1 - dist / BlastRange;
            return 0.6 + 0.9 * f;
        }

        /// <summary>Tốc độ đẩy xác theo khoảng cách tới tâm nổ (m/s, 0 nếu ngoài tầm).</summary>
        public static double BlastKickSpeed(double dist)
        {
            if (dist >= BlastRange) return 0;
            double f = 1 - dist / BlastRange;
            return 3.0 + (BlastKickMax - 3.0) * f * f;
        }
    }
}
