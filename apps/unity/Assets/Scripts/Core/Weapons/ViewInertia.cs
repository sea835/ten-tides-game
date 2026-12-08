// Quán tính súng trước mặt (thủ tục): lia chuột thì súng trễ lại và lăn nhẹ, bước ngang thì nghiêng, tăng tốc thì lùi,
// đang bay thì nổi/trĩu, đáp đất thì nhún. Lò xo giải nghiệm giải tích nên độc lập tần số khung hình.
// Port từ apps/client/src/game/battle/viewInertia.ts. `rand` thay cho Math.random của landKick.
using System;

namespace TenTides.Core.Weapons
{
    /// <summary>Lò xo một chiều: vị trí, vận tốc.</summary>
    public sealed class Spring1
    {
        public double X;
        public double V;
    }

    public sealed class Inertia
    {
        public bool Init;
        public double LastYaw;
        public double LastPitch;
        /// <summary>Trễ theo cú xoay chuột (ngang, dọc, lăn).</summary>
        public Spring1 SwayX = new Spring1();
        public Spring1 SwayY = new Spring1();
        public Spring1 SwayRoll = new Spring1();
        /// <summary>Vận tốc đi đã làm mượt: chênh với vận tốc thật là phần súng trễ theo quán tính.</summary>
        public Spring1 VelX = new Spring1();
        public Spring1 VelZ = new Spring1();
        /// <summary>Nổi / trĩu khi đang bay.</summary>
        public Spring1 Air = new Spring1();
        /// <summary>Nhún khi đáp đất.</summary>
        public Spring1 Land = new Spring1();
        public Spring1 LandRoll = new Spring1();
        /// <summary>Kết quả cộng vào súng (toạ độ camera): vị trí (m) và góc (rad).</summary>
        public double X;
        public double Y;
        public double Z;
        public double Rx;
        public double Ry;
        public double Rz;
    }

    public static class ViewInertia
    {
        /// <summary>
        /// Kéo lò xo về `target` với tần số góc `w` và hệ số tắt dần `zeta` (< 1: hơi nảy). Giải nghiệm giải tích trong một bước
        /// (đích giữ nguyên trong bước).
        /// </summary>
        public static void SpringTo(Spring1 sp, double target, double dt, double w, double zeta)
        {
            if (dt <= 0) return;
            double z = zeta < 0.999 ? zeta : 0.999;
            double x0 = sp.X - target;
            double v0 = sp.V;
            double wd = w * Math.Sqrt(1 - z * z);
            double e = Math.Exp(-z * w * dt);
            double c = Math.Cos(wd * dt);
            double s = Math.Sin(wd * dt);
            sp.X = target + e * (x0 * c + ((v0 + z * w * x0) / wd) * s);
            sp.V = e * (v0 * c - ((z * w * v0 + w * w * x0) / wd) * s);
        }

        private static double Clamp(double v, double a) => v > a ? a : v < -a ? -a : v;

        public static Inertia NewInertia() => new Inertia();

        /// <summary>Đáp đất với độ nặng `power` (0–1): đá lò xo nhún, lăn nhẹ ngẫu nhiên một bên (`rand` < 0.5 thì lăn trái).</summary>
        public static void LandKick(Inertia s, double power, Func<double> rand)
        {
            s.Land.V -= 0.35 + power * 2.2;
            s.LandRoll.V += (rand() < 0.5 ? -1 : 1) * power * 1.2;
        }

        /// <summary>Đặt lại mốc góc nhìn (khi súng vừa hiện lại) để không coi bước nhảy góc là một cú lia chuột.</summary>
        public static void ResetInertia(Inertia s, double yaw, double pitch)
        {
            s.LastYaw = yaw;
            s.LastPitch = pitch;
            s.Init = true;
        }

        /// <summary>
        /// Cập nhật quán tính. `yaw`, `pitch`: góc nhìn (pitch dương là cúi); `vx`, `vy`, `vz`: vận tốc mình trong toạ độ camera
        /// (x phải, y lên, z lùi về sau); `aim`: mức ngắm 0–1; `airborne`: đang bay.
        /// </summary>
        public static void UpdateInertia(Inertia s, double dt, double yaw, double pitch, double vx, double vy, double vz, double aim, bool airborne)
        {
            if (!s.Init) ResetInertia(s, yaw, pitch);
            double dYaw = yaw - s.LastYaw;
            if (dYaw > Math.PI) dYaw -= Math.PI * 2;
            else if (dYaw < -Math.PI) dYaw += Math.PI * 2;
            double dPitch = pitch - s.LastPitch;
            s.LastYaw = yaw;
            s.LastPitch = pitch;
            double free = 1 - aim * 0.9;
            double inv = dt > 1e-4 ? 1 / dt : 0;
            // Tốc độ xoay (rad/s), chặn trần để cú vẩy 180° không ném súng ra khỏi màn hình.
            double wYaw = Clamp(dYaw * inv, 12);
            double wPitch = Clamp(dPitch * inv, 10);
            SpringTo(s.SwayX, Clamp(wYaw * 0.0075, 0.05) * free, dt, 15, 0.55);
            SpringTo(s.SwayY, Clamp(wPitch * 0.006, 0.035) * free, dt, 16, 0.6);
            SpringTo(s.SwayRoll, Clamp(-wYaw * 0.012, 0.12) * free, dt, 12, 0.5);

            // Quán tính đi lại: vận tốc mượt đuổi theo vận tốc thật, phần chênh đẩy súng ngược hướng tăng tốc.
            SpringTo(s.VelX, vx, dt, 9, 0.8);
            SpringTo(s.VelZ, vz, dt, 9, 0.8);
            double lagX = Clamp(s.VelX.X - vx, 6);
            double lagZ = Clamp(s.VelZ.X - vz, 8);
            // Đang bay: rơi thì súng nổi lên, bật lên thì súng trĩu xuống.
            SpringTo(s.Air, airborne ? Clamp(-vy * 0.0045, 0.035) * free : 0, dt, 10, 0.7);
            SpringTo(s.Land, 0, dt, 12, 0.42);
            SpringTo(s.LandRoll, 0, dt, 13, 0.45);

            double strafe = Clamp(s.VelX.X, 8);
            s.X = s.SwayX.X + (lagX * 0.004 - strafe * 0.0015) * free;
            s.Y = s.SwayY.X + s.Air.X + s.Land.X * 0.055 * (1 - aim * 0.6);
            s.Z = lagZ * 0.004 * free;
            // Nòng lệch theo trễ ngang / dọc; đáp đất thì chúc nòng.
            s.Ry = -s.SwayX.X * 1.4;
            s.Rx = s.SwayY.X * 1.2 - s.Land.X * 0.07 * (1 - aim * 0.6) - s.Air.X * 0.6;
            // Bước ngang thì súng nghiêng theo chiều đi.
            s.Rz = s.SwayRoll.X - strafe * 0.012 * free + s.LandRoll.X * 0.04 * free;
        }
    }
}
