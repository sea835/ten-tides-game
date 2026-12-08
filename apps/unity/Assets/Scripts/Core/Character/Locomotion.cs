// Port locomotion.ts: IK hai khúc cho chân, nghiêng người khớp hộp trúng đạn server, nhún khi nhảy / đáp đất, hàm làm
// mượt. Mapping: `out` của TS được trả về bằng giá trị (struct ZY, ThighKnee, LeanHead, JumpCurveResult).
using System;

namespace TenTides.Core.Character
{
    /// <summary>Điểm (z, y) trong mặt phẳng dọc chân.</summary>
    public readonly struct ZY
    {
        public readonly double Z, Y;
        public ZY(double z, double y) { Z = z; Y = y; }
    }

    public readonly struct ThighKnee
    {
        public readonly double Thigh, Knee;
        public ThighKnee(double thigh, double knee) { Thigh = thigh; Knee = knee; }
    }

    public readonly struct LeanHead
    {
        public readonly double Side, Drop, Pivot;
        public LeanHead(double side, double drop, double pivot) { Side = side; Drop = drop; Pivot = pivot; }
    }

    public readonly struct JumpCurveResult
    {
        public readonly double Wind, Ext;
        public JumpCurveResult(double wind, double ext) { Wind = wind; Ext = ext; }
    }

    public static class Locomotion
    {
        /// <summary>Dài đùi, dài cẳng chân (khớp với Character.tsx).</summary>
        public const double THIGH = 0.43;
        public const double SHIN = 0.41;

        /// <summary>Eo (gốc ngả thân trên), cổ tính từ eo, tâm đầu tính từ cổ.</summary>
        const double Waist = 1.0;
        const double NeckLen = 0.55;
        const double HeadCenter = 0.1;

        public const double LEAN_HIP = 0.1;
        public const double LEAN_TORSO = 0.52;
        public const double LEAN_HEAD = 0.25;

        /// <summary>Tâm đầu lệch ngang, hạ thấp (m) khi nghiêng lean (−1…1), và độ cao gốc ngả.</summary>
        public static LeanHead LeanHeadAt(double lean)
        {
            double t = LEAN_TORSO * lean;
            double h = t - LEAN_HEAD * lean;
            double side = LEAN_HIP * lean + NeckLen * Math.Sin(t) + HeadCenter * Math.Sin(h);
            double drop = NeckLen * (1 - Math.Cos(t)) + HeadCenter * (1 - Math.Cos(h));
            return new LeanHead(side, drop, Waist);
        }

        /// <summary>Cổ chân ở đâu khi đùi xoay thigh, gối gập knee (ankleAt).</summary>
        public static ZY AnkleAt(double thigh, double knee)
        {
            double s = thigh + knee;
            double z = -THIGH * Math.Sin(thigh) - SHIN * Math.Sin(s);
            double y = -THIGH * Math.Cos(thigh) - SHIN * Math.Cos(s);
            return new ZY(z, y);
        }

        /// <summary>Ngược lại AnkleAt: góc đùi và gối để cổ chân chạm (z, y) (solveLeg).</summary>
        public static ThighKnee SolveLeg(double z, double y)
        {
            double d = Math.Min(THIGH + SHIN - 1e-4, Math.Max(0.12, JsMath.Hypot(z, y)));
            double phi = Math.Atan2(-z, -y);
            double cosK = (THIGH * THIGH + SHIN * SHIN - d * d) / (2 * THIGH * SHIN);
            double knee = Math.PI - Math.Acos(Math.Min(1, Math.Max(-1, cosK)));
            double cosB = (THIGH * THIGH + d * d - SHIN * SHIN) / (2 * THIGH * d);
            double thigh = phi - Math.Acos(Math.Min(1, Math.Max(-1, cosB)));
            return new ThighKnee(thigh, knee);
        }

        /// <summary>Tiến đều về đích với bước step mỗi lần gọi, không vượt quá.</summary>
        public static double Approach(double v, double target, double step) =>
            v < target ? Math.Min(target, v + step) : Math.Max(target, v - step);

        /// <summary>Smoothstep: nhanh-chậm hai đầu.</summary>
        public static double Smooth01(double k)
        {
            double t = Math.Min(1, Math.Max(0, k));
            return t * t * (3 - 2 * t);
        }

        /// <summary>Nhún khi đáp đất theo tốc độ rơi (0–1); rơi chậm dưới 2 m/s thì không nhún.</summary>
        public static double LandImpact(double fallSpeed) => Math.Min(1, Math.Max(0, (fallSpeed - 2) / 10));

        /// <summary>Lượng nhún theo thời gian sau khi chạm đất: dồn 60 ms rồi hồi lên dần.</summary>
        public static double LandCurve(double t)
        {
            if (t < 0) return 0;
            return t < 0.06 ? t / 0.06 : Math.Exp(-(t - 0.06) * 6.5);
        }

        /// <summary>Nhún lấy đà khi nhảy (chỉ là hình): gập gối 50 ms đầu rồi duỗi người tới 0,3 s.</summary>
        public static JumpCurveResult JumpCurve(double t)
        {
            double wind = t < 0 ? 0 : t < 0.05 ? t / 0.05 : Math.Max(0, 1 - (t - 0.05) / 0.06);
            double ext = t < 0.05 || t > 0.3 ? 0 : Math.Sin((Math.PI * (t - 0.05)) / 0.25);
            return new JumpCurveResult(wind, ext);
        }
    }
}
