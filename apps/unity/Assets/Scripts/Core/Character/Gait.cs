// Port gait.ts: nhịp chân chung cho mọi thứ đi theo bước. Quy ước pha: mỗi bước (một chân chạm đất) là π radian,
// tốc độ pha = π × nhịp. Sải (m/bước) × nhịp (bước/giây) = tốc độ: chân không lướt trên đất.
// Mapping: hàm `out` (footPath) trả về đối tượng FootPath mới (FootPathAt); TurnState/Spring là class để sửa tại chỗ.
using System;

namespace TenTides.Core.Character
{
    public enum GaitMode { Stand, Crouch, Prone }

    /// <summary>Trạng thái bàn chân (gait.ts FootPath). Dùng lại một đối tượng, không cấp phát mỗi khung hình.</summary>
    public sealed class FootPath
    {
        /** Cổ chân trước / sau hông theo hướng đi (m). */
        public double Z;
        /** Nhấc cổ chân khỏi đất (m). */
        public double Lift;
        /** Bàn chân gập (rad, dương là mũi chúc xuống). */
        public double Toe;
        /** Đang chạm đất. */
        public bool Stance;
        /** Đã đi được bao nhiêu phần của pha hiện tại, 0–1. */
        public double K;
    }

    /// <summary>Trạng thái hai bàn chân khi đứng yên (gait.ts TurnState). T = −1 là đứng yên.</summary>
    public sealed class TurnState
    {
        public double Feet, From, T;
    }

    /// <summary>Kết quả updateTurn: độ lệch chân so với thân và độ nhấc chân −1…1.</summary>
    public sealed class TurnOut
    {
        public double Offset, Step;
    }

    /// <summary>Lò xo một chiều (gait.ts springStep dùng `{x, v}`).</summary>
    public sealed class Spring
    {
        public double X, V;
    }

    public static class Gait
    {
        // Mốc nhịp khi đứng: tốc độ (m/s) → nhịp (bước/giây), đi 1,4 m/s 115 bước/phút, chạy 5,5 m/s 175, nước rút 8,6 m/s 195.
        static readonly double[] Speeds = { 0, 1.4, 5.5, 8.6, 16 };
        static readonly double[] CadenceTable = { 1.3, 115.0 / 60, 175.0 / 60, 195.0 / 60, 3.6 };
        /** Biên độ vung đùi (rad, nửa biên độ) ở các mốc tốc độ trên. */
        static readonly double[] SwingTable = { 0.1, 0.36, 0.6, 0.72, 0.8 };
        /** Phần chu kỳ một chân chạm đất (duty). */
        static readonly double[] DutyTable = { 0.66, 0.62, 0.29, 0.17, 0.12 };

        /** Ngồi xổm: sải ngắn hơn đứng chừng này lần. */
        public const double CrouchStride = 0.8;
        /** Cổ chân tới khớp ngón (m). */
        public const double FootToe = 0.15;
        /** Phần trước hông của quãng chạm đất. */
        const double Front = 0.36;
        /** Lượt bước xoay kéo dài chừng này (giây). */
        public const double TurnTime = 0.42;
        /** Vùng chết quay thân (rad). */
        public static readonly double TurnDeadzone = (50 * Math.PI) / 180;

        static double Table(double[] ys, double v)
        {
            double s = Math.Max(0, v);
            for (int i = 1; i < Speeds.Length; i++)
            {
                if (s <= Speeds[i])
                {
                    double k = (s - Speeds[i - 1]) / (Speeds[i] - Speeds[i - 1]);
                    return ys[i - 1] + (ys[i] - ys[i - 1]) * k;
                }
            }
            return ys[ys.Length - 1];
        }

        static double Sq(double x) => x * x;

        /// <summary>Nhịp bước (bước/giây) ở tốc độ v (m/s).</summary>
        public static double Cadence(double v, GaitMode mode = GaitMode.Stand)
        {
            if (mode == GaitMode.Prone)
            {
                // Bò: mỗi nhịp đẩy người đi chừng 0,42–0,55 m.
                double s = Math.Max(0, v);
                return Math.Max(0.6, s / (0.42 + 0.1 * s));
            }
            double c = Table(CadenceTable, v);
            return mode == GaitMode.Crouch ? c / CrouchStride : c;
        }

        /// <summary>Sải (m mỗi bước): sải × nhịp = v.</summary>
        public static double StrideLen(double v, GaitMode mode = GaitMode.Stand) => Math.Max(0, v) / Cadence(v, mode);

        /// <summary>Tốc độ pha (rad/giây): π mỗi bước.</summary>
        public static double PhaseRate(double v, GaitMode mode = GaitMode.Stand) => Math.PI * Cadence(v, mode);

        /// <summary>Biên độ vung đùi (rad) cho dáng đi đơn giản.</summary>
        public static double SwingAmp(double v) => Table(SwingTable, v);

        /// <summary>Phần chu kỳ một chân chạm đất (0–1).</summary>
        public static double Duty(double v, GaitMode mode = GaitMode.Stand) =>
            mode == GaitMode.Crouch ? Math.Min(0.7, Table(DutyTable, v) + 0.12) : Table(DutyTable, v);

        /// <summary>Đi (0) hay chạy (1): chuyển trong khoảng 2–3,2 m/s.</summary>
        public static double RunBlend(double v)
        {
            double t = Math.Min(1, Math.Max(0, (v - 2) / 1.2));
            return t * t * (3 - 2 * t);
        }

        /// <summary>Hướng đi so với hướng mặt: atan2(lx, lz), 0 tiến, ±π/2 ngang, ±π lùi.</summary>
        public static double MoveAngle(double lx, double lz) => Math.Atan2(lx, lz);

        /// <summary>Gấp góc về [−π/2, π/2].</summary>
        public static double FoldAngle(double a)
        {
            double w = Math.Atan2(Math.Sin(a), Math.Cos(a));
            return w > Math.PI / 2 ? w - Math.PI : w < -Math.PI / 2 ? w + Math.PI : w;
        }

        /// <summary>Quãng một bàn chân lướt dưới hông lúc chạm đất (m).</summary>
        public static double ContactLen(double v, GaitMode mode = GaitMode.Stand) => Duty(v, mode) * 2 * StrideLen(v, mode);

        static double HeelUp(double len) => Math.Min(0.9, len);

        /// <summary>
        /// Quỹ đạo cổ chân trong chu kỳ một chân u (0–1). Ghi vào `o` rồi trả về `o` (gait.ts footPath).
        /// </summary>
        public static FootPath FootPathAt(double u, double len, double dutyK, double lift, double run, FootPath o)
        {
            double f = u - Math.Floor(u);
            if (f < dutyK)
            {
                double s = f / dutyK;
                // Cuối pha chạm đất thì kiễng gót quanh khớp ngón; đầu pha gót chạm, mũi ngóc lên.
                double ang = (s > 0.55 ? Sq((s - 0.55) / 0.45) : 0) * HeelUp(len);
                o.Z = len * (Front - s) + FootToe * (1 - Math.Cos(ang));
                o.Stance = true;
                o.K = s;
                o.Lift = FootToe * Math.Sin(ang);
                o.Toe = ang - (s < 0.15 ? (1 - s / 0.15) * 0.25 * (1 - run) : 0);
                return o;
            }
            double s2 = (f - dutyK) / (1 - dutyK);
            // Vung: từ mũi rời đất về gót chạm tới, êm hai đầu; chạy thì vung ra trước muộn hơn.
            double a0 = HeelUp(len);
            double z0 = len * (Front - 1) + FootToe * (1 - Math.Cos(a0));
            double sz = Math.Pow(s2, 1 + 0.6 * run);
            o.Z = z0 + (len * Front - z0) * sz * sz * (3 - 2 * sz);
            o.Stance = false;
            o.K = s2;
            double top = Math.Sin(Math.PI * Math.Pow(s2, 1 - 0.35 * run));
            o.Lift = FootToe * Math.Sin(a0) * Sq(1 - s2) + lift * top;
            o.Toe = a0 * Sq(1 - s2) - 0.25 * s2 * s2 * (1 - run);
            return o;
        }

        /// <summary>Độ nhấc chân khi vung (m).</summary>
        public static double LiftHeight(double v, GaitMode mode = GaitMode.Stand)
        {
            double r = RunBlend(v);
            return (mode == GaitMode.Crouch ? 0.07 : 0.08) + r * Math.Min(0.28, 0.035 * v);
        }

        /// <summary>Dồn trọng tâm khi đứng yên, −1…1 (hai sóng 7,5 s và 11,3 s, qua tanh).</summary>
        public static double WeightShift(double t)
        {
            double raw = Math.Sin((t * Math.PI * 2) / 7.5) + 0.5 * Math.Sin((t * Math.PI * 2) / 11.3 + 1);
            return Math.Tanh(2.2 * raw) / Math.Tanh(2.2 * 1.5);
        }

        /// <summary>Lắc nhẹ không đều (−1…1) cho đầu, thân khi đứng yên.</summary>
        public static double IdleNoise(double t, double period) =>
            0.65 * Math.Sin((t * Math.PI * 2) / period) + 0.35 * Math.Sin((t * Math.PI * 2) / (period * 0.53) + 2.1);

        /// <summary>Trạng thái mới, chân nhìn cùng hướng thân.</summary>
        public static TurnState NewTurnState(double yaw) => new TurnState { Feet = yaw, From = yaw, T = -1 };

        static double Diff(double a, double b) => Math.Atan2(Math.Sin(a - b), Math.Cos(a - b));

        /// <summary>
        /// Cập nhật hướng chân (gait.ts updateTurn). Ghi vào `o` rồi trả về `o`.
        /// </summary>
        public static TurnOut UpdateTurn(TurnState s, double yaw, bool moving, double dt, TurnOut o)
        {
            o.Step = 0;
            if (moving)
            {
                s.Feet = yaw;
                s.T = -1;
            }
            else if (s.T >= 0)
            {
                s.T += dt;
                double k = Math.Min(1, s.T / TurnTime);
                double e = k * k * (3 - 2 * k);
                s.Feet = s.From + Diff(yaw, s.From) * e;
                // Nửa đầu nhấc chân bên phía quay tới, nửa sau chân kia.
                double side = Diff(yaw, s.From) > 0 ? 1 : -1;
                o.Step = k < 0.5 ? side * Math.Sin(Math.PI * k * 2) : -side * Math.Sin(Math.PI * (k - 0.5) * 2);
                if (k >= 1) s.T = -1;
            }
            else if (Math.Abs(Diff(yaw, s.Feet)) > TurnDeadzone)
            {
                s.From = s.Feet;
                s.T = 0;
            }
            // Quay quá nhanh thì chân không kịp: kẹp lệch hông vào vùng chết × 1,3.
            double off = Diff(s.Feet, yaw);
            double lim = TurnDeadzone * 1.3;
            if (Math.Abs(off) > lim)
            {
                off = Math.Sign(off) * lim;
                s.Feet = yaw + off;
            }
            o.Offset = off;
            return o;
        }

        /// <summary>Lò xo tắt dần một chiều, bán định (bước nửa ẩn). Cập nhật tại chỗ.</summary>
        public static void SpringStep(Spring s, double dt, double stiff = 160, double damp = 16)
        {
            s.V += (-stiff * s.X - damp * s.V) * dt;
            s.X += s.V * dt;
        }
    }
}
