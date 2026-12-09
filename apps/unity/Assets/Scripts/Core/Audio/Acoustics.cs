// Phần tính toán thuần của âm thanh 2.0 (client/src/game/sound/acoustics.ts): điểm đường đạn gần tai nhất, thời điểm tiếng
// nứt siêu thanh và tiếng nổ đầu nòng, phân loại môi trường, hình dáng đuôi vang, tiếng dội từ vách, đường bao giảm tiếng.
// Không đụng Web Audio. Hàm TS có tham số mặc định thì C# cũng có (cùng giá trị).
using System;
using System.Collections.Generic;

namespace TenTides.Core.Audio
{
    public static class Acoustics
    {
        // TS: acoustics.ts dòng 5–14.
        /// <summary>Vận tốc âm thanh (m/s).</summary>
        public const double SpeedOfSound = 343;
        /// <summary>Độ trễ tối đa của tiếng (không để tiếng đến quá muộn so với hình).</summary>
        public const double MaxSoundDelay = 1.1;
        /// <summary>Đạn bay ngang trong chừng này mét thì nghe tiếng nứt siêu thanh.</summary>
        public const double CrackRange = 12;
        /// <summary>Sát hơn chừng này mét: tiếng "chát" ngay mang tai.</summary>
        public const double SnapRange = 1;
        /// <summary>Sát hơn chừng này mét: tiếng rít lệch theo bên đạn bay.</summary>
        public const double WhizRange = 4;

        // TS: acoustics.ts dòng 91–96.
        /// <summary>Số hướng dò tường quanh một điểm (đều nhau, hướng k: góc k·2π/N, vector (cos, sin) trên mặt x–z).</summary>
        public const int ProbeDirs = 8;
        /// <summary>Dò tường xa tối đa (m).</summary>
        public const double ProbeReach = 40;

        private static double Clamp(double v, double a, double b) => Math.Max(a, Math.Min(b, v));

        // ------------------------------------------------------------------ đường đạn sượt qua

        /// <summary>
        /// Điểm trên đoạn thẳng đầu nòng (o) → điểm cuối (e) gần tai (l) nhất. Ghi vào `output` nếu có (khỏi tạo rác).
        /// TS: acoustics.ts dòng 34–53.
        /// </summary>
        public static Approach ClosestApproach(
            double ox, double oy, double oz,
            double ex, double ey, double ez,
            double lx, double ly, double lz,
            Approach output = null)
        {
            Approach o = output ?? new Approach();
            double dx = ex - ox;
            double dy = ey - oy;
            double dz = ez - oz;
            double len = JsMath.Hypot(dx, dy, dz);
            double k = len > 1e-6 ? 1 / len : 0;
            double t = Clamp(((lx - ox) * dx + (ly - oy) * dy + (lz - oz) * dz) * k, 0, len);
            o.T = t;
            o.Len = len;
            o.X = ox + dx * k * t;
            o.Y = oy + dy * k * t;
            o.Z = oz + dz * k * t;
            o.Miss = JsMath.Hypot(o.X - lx, o.Y - ly, o.Z - lz);
            return o;
        }

        /// <summary>
        /// Thời điểm và loại tiếng khi đạn bay ngang tai. `along`, `miss`, `passes` lấy từ ClosestApproach (`passes`: đạn thật sự
        /// bay qua điểm đó chứ không găm trước), `shooterDist` là khoảng cách đầu nòng → tai. Đạn siêu thanh: tiếng nứt tới
        /// trước, tiếng nổ đầu nòng tới sau (luôn sau tiếng nứt dù có trần độ trễ). Đạn cận âm hay bắn giảm thanh: không nứt,
        /// chỉ rít khi rất gần. TS: acoustics.ts dòng 73–89.
        /// </summary>
        public static FlybyResult FlybyTiming(double along, double miss, bool passes, double shooterDist, double velocity, bool suppressed, double minAlong = 4)
        {
            bool supersonic = velocity > SpeedOfSound && !suppressed;
            double reportDelay = Math.Min(MaxSoundDelay, Math.Max(0, shooterDist) / SpeedOfSound);
            double crackDelay = Math.Max(0, along) / Math.Max(1, velocity) + miss / SpeedOfSound;
            // Có trần độ trễ cho tiếng nổ: tiếng nứt vẫn phải tới trước nó.
            if (supersonic) crackDelay = Math.Min(crackDelay, Math.Max(0, reportDelay - 0.02));
            else crackDelay = Math.Min(crackDelay, MaxSoundDelay);
            FlybyZone zone = FlybyZone.None;
            if (along > minAlong)
            {
                if (miss < SnapRange) zone = FlybyZone.Snap;
                else if (miss < WhizRange) zone = FlybyZone.Whiz;
                else if (supersonic && passes && miss < CrackRange) zone = FlybyZone.Crack;
            }
            return new FlybyResult { Supersonic = supersonic, CrackDelay = crackDelay, ReportDelay = reportDelay, Zone = zone };
        }

        // ------------------------------------------------------------------ môi trường quanh điểm bắn / nghe

        /// <summary>
        /// Phân loại: trong nhà (có mái, tường kín), phố (nhiều vách quanh), rừng, đỉnh đồi trống, hay bãi trống.
        /// TS: acoustics.ts dòng 110–124.
        /// </summary>
        public static Acoustic ClassifyEnvironment(EnvProbe p)
        {
            int near = 0;
            int mid = 0;
            for (int i = 0; i < p.Walls.Count; i++)
            {
                double w = p.Walls[i];
                if (w < 12) near++;
                if (w < 30) mid++;
            }
            int n = Math.Max(1, p.Walls.Count);
            if (p.Roof < 8 && near >= Math.Ceiling(n * 0.6)) return Acoustic.Indoor;
            if (mid >= Math.Ceiling(n * 0.375)) return Acoustic.Urban;
            if (p.Trees >= 8) return Acoustic.Forest;
            if (p.Rise > 6 && mid <= 1) return Acoustic.Hilltop;
            return Acoustic.Open;
        }

        /// <summary>Hình dáng đuôi vang theo môi trường (TS: ENV_SHAPE, dòng 142–152).</summary>
        public static EnvShape EnvShapeOf(Acoustic kind) => Shapes[(int)kind];

        // Thứ tự theo enum Acoustic.
        private static readonly EnvShape[] Shapes =
        {
            // open
            new EnvShape(1, 1, double.PositiveInfinity, 0, 20000, 0, 0),
            // Đỉnh đồi: không có gì dội lại, tiếng súng khô và tan nhanh vào không trung.
            new EnvShape(0.5, 0.35, 0.3, 0.45, 6000, 0, 0),
            // Rừng: lá cây nuốt cao tần, đuôi khuếch tán dày hơn chút.
            new EnvShape(0.95, 1.25, double.PositiveInfinity, 0, 2600, 0, 0.25),
            // Phố: tiếng dội rời từ các bức tường quanh.
            new EnvShape(0.85, 0.85, double.PositiveInfinity, 0, 20000, 0, 0.55),
            // Trong nhà: ùng ục, vang ngắn, không có đuôi ngoài trời.
            new EnvShape(0.35, 0.3, 0.22, 0.3, 2200, 0.85, 0.4),
        };

        /// <summary>
        /// Tiếng dội rời từ các vách quanh điểm bắn: mỗi vách cách d mét dội lại sau 2d/343 giây, nhỏ dần theo khoảng cách, lệch
        /// trái phải theo hướng vách so với hướng nhìn `yaw`. Lấy tối đa `max` vách gần nhất, bỏ các tiếng dội quá sát nhau
        /// (dưới 12 ms). TS: acoustics.ts dòng 166–190.
        /// </summary>
        public static List<EchoTap> EchoTaps(IReadOnlyList<double> walls, double yaw, double strength, int max = 3, double minDist = 1.5)
        {
            var output = new List<EchoTap>();
            if (strength <= 0) return output;
            int n = walls.Count;
            // Chọn dần vách gần nhất chưa lấy (n nhỏ nên làm thẳng tay, khỏi sắp xếp).
            int used = 0;
            while (output.Count < max)
            {
                int best = -1;
                double bestD = double.PositiveInfinity;
                for (int i = 0; i < n; i++)
                {
                    double d = walls[i];
                    if ((used & (1 << i)) != 0 || !(d >= minDist) || d >= bestD) continue;
                    best = i;
                    bestD = d;
                }
                if (best < 0) break;
                used |= 1 << best;
                double delay = (2 * bestD) / SpeedOfSound;
                bool close = false;
                foreach (EchoTap o in output)
                    if (Math.Abs(o.Delay - delay) < 0.012) { close = true; break; }
                if (close) continue;
                double a = ((double)best / n) * Math.PI * 2;
                double dx = Math.Cos(a);
                double dz = Math.Sin(a);
                double right = dx * Math.Cos(yaw) - dz * Math.Sin(yaw);
                output.Add(new EchoTap { Delay = delay, Gain = (strength * 0.6) / (1 + bestD / 12), Pan = Clamp(right * 0.8, -0.8, 0.8) });
            }
            return output;
        }

        // ------------------------------------------------------------------ giảm tiếng (ù tai, bị áp chế)

        /// <summary>
        /// Độ giảm (0–1) của một lần giảm tiếng ở thời điểm `now`: giảm nhanh, giữ ~30% thời gian rồi hồi dần về 0.
        /// TS: acoustics.ts dòng 208–215.
        /// </summary>
        public static double DuckAt(Duck x, double now)
        {
            double s = now - x.Start;
            if (s < 0 || s >= x.Seconds) return 0;
            if (s < x.Attack) return x.Depth * (s / x.Attack);
            double hold = Math.Max(x.Attack, x.Seconds * 0.3);
            if (s < hold) return x.Depth;
            return x.Depth * Math.Max(0, 1 - (s - hold) / Math.Max(0.1, x.Seconds - hold));
        }
    }
}
