// Hình học dùng chung của các bản đồ chiến trường: smooth/lerp, khoảng cách tới đoạn/đường, răng cưa hào, hào (TrenchField).
// Port packages/content/src/warKit.ts (smooth, lerp, segDist, polyDist, zigzag, Trench, TrenchField) và các hàm cùng loại.
using System;
using System.Collections.Generic;

namespace TenTides.Core.MapGen
{
    public static class Geo
    {
        public static double Smooth(double a, double b, double v)
        {
            double t = Math.Min(1, Math.Max(0, (v - a) / (b - a)));
            return t * t * (3 - 2 * t);
        }

        public static double Lerp(double a, double b, double t) => a + (b - a) * t;

        /// <summary>Khoảng cách từ (x, z) tới đoạn a–b.</summary>
        public static double SegDist(double x, double z, double ax, double az, double bx, double bz)
        {
            double dx = bx - ax;
            double dz = bz - az;
            double l2 = dx * dx + dz * dz;
            double t = l2 < 1e-9 ? 0 : Math.Max(0, Math.Min(1, ((x - ax) * dx + (z - az) * dz) / l2));
            return JsMath.Hypot(x - ax - dx * t, z - az - dz * t);
        }

        /// <summary>Khoảng cách tới đường gấp khúc.</summary>
        public static double PolyDist(IReadOnlyList<Pt> pts, double x, double z)
        {
            double best = double.PositiveInfinity;
            for (int i = 1; i < pts.Count; i++) best = Math.Min(best, SegDist(x, z, pts[i - 1].X, pts[i - 1].Z, pts[i].X, pts[i].Z));
            return best;
        }

        /// <summary>Đường răng cưa từ a tới b, mỗi khúc dài chừng seg mét, lệch xen kẽ ±amp (TS: zigzag).</summary>
        public static List<Pt> Zigzag(Pt a, Pt b, double amp, double seg)
        {
            double dx = b.X - a.X;
            double dz = b.Z - a.Z;
            double len = JsMath.Hypot(dx, dz);
            int n = Math.Max(1, (int)JsMath.Round(len / seg));
            double ux = dx / len;
            double uz = dz / len;
            var output = new List<Pt> { a };
            for (int k = 1; k < n; k++)
            {
                double t = (double)k / n;
                double off = k % 2 == 1 ? amp : -amp;
                output.Add(new Pt(a.X + dx * t - uz * off, a.Z + dz * t + ux * off));
            }
            output.Add(b);
            return output;
        }

        /// <summary>Vòng răng cưa tròn, đóng kín (TS: ring / ringPts: điểm cuối nối lại điểm đầu).</summary>
        public static List<Pt> Ring(double cx, double cz, double r, int n, double zig)
        {
            var pts = new List<Pt>();
            for (int k = 0; k < n; k++)
            {
                double a = (double)k / n * Math.PI * 2;
                double rr = r + (k % 2 == 1 ? zig : -zig);
                pts.Add(new Pt(cx + Math.Cos(a) * rr, cz + Math.Sin(a) * rr));
            }
            pts.Add(pts[0]);
            return pts;
        }

        /// <summary>Cung tròn răng cưa tâm (cx, cz), bán kính r, từ góc a0 tới a1 (TS: arc trong warPhaDin.ts).</summary>
        public static List<Pt> Arc(double cx, double cz, double r, double a0, double a1, double zig)
        {
            int n = Math.Max(3, (int)JsMath.Round((a1 - a0) * r / 7));
            var pts = new List<Pt>();
            for (int k = 0; k <= n; k++)
            {
                double a = a0 + (a1 - a0) * k / n;
                double rr = r + (k % 2 == 1 ? zig : -zig);
                pts.Add(new Pt(cx + Math.Cos(a) * rr, cz + Math.Sin(a) * rr));
            }
            return pts;
        }

        /// <summary>Chia đường gấp khúc thành các đoạn liên tiếp thoả ok, bỏ đoạn quá ngắn (≤ 2 điểm).</summary>
        public static List<List<Pt>> SplitBy(IReadOnlyList<Pt> pts, Func<Pt, bool> ok)
        {
            var output = new List<List<Pt>>();
            var cur = new List<Pt>();
            foreach (var p in pts)
            {
                if (ok(p)) cur.Add(p);
                else
                {
                    if (cur.Count > 2) output.Add(cur);
                    cur = new List<Pt>();
                }
            }
            if (cur.Count > 2) output.Add(cur);
            return output;
        }
    }

    /// <summary>Một chiến hào: đường đi, nửa bề rộng đáy (mặc định 1,6 m), sâu (mặc định 1,5 m) (TS: Trench).</summary>
    public sealed class Trench
    {
        public readonly IReadOnlyList<Pt> Pts;
        public readonly double Half;
        public readonly double Depth;
        public Trench(IReadOnlyList<Pt> pts, double half = 1.6, double depth = 1.5)
        {
            Pts = pts;
            Half = half;
            Depth = depth;
        }
    }

    /// <summary>Hào (TS: TrenchField). Bản TS tra theo ô lưới; bản này duyệt mọi đoạn nhưng bỏ nhanh đoạn ở xa bằng hộp bao,
    /// nên cho cùng giá trị (max trên các đoạn trong phạm vi, và các đoạn ngoài phạm vi vốn bị bỏ qua).</summary>
    public sealed class TrenchField
    {
        private readonly List<(double ax, double az, double bx, double bz, double half, double depth)> _segs = new List<(double, double, double, double, double, double)>();

        public TrenchField(IEnumerable<Trench> trenches)
        {
            foreach (var t in trenches)
                for (int i = 1; i < t.Pts.Count; i++)
                    _segs.Add((t.Pts[i - 1].X, t.Pts[i - 1].Z, t.Pts[i].X, t.Pts[i].Z, t.Half, t.Depth));
        }

        /// <summary>Độ sâu khoét xuống ở (x, z): đủ sâu trong lòng hào, thành dốc chừng 1,4 m ra mép.</summary>
        public double Cut(double x, double z)
        {
            double best = 0;
            foreach (var s in _segs)
            {
                double reach = s.half + 1.4;
                // Hộp bao của đoạn nới reach: ngoài hộp thì khoảng cách > reach, bỏ qua như TS.
                if (x < Math.Min(s.ax, s.bx) - reach || x > Math.Max(s.ax, s.bx) + reach) continue;
                if (z < Math.Min(s.az, s.bz) - reach || z > Math.Max(s.az, s.bz) + reach) continue;
                double d = Geo.SegDist(x, z, s.ax, s.az, s.bx, s.bz);
                if (d > reach) continue;
                best = Math.Max(best, s.depth * (1 - Geo.Smooth(s.half, reach, d)));
            }
            return best;
        }

        /// <summary>Đang ở trong lòng hào.</summary>
        public bool Inside(double x, double z) => Cut(x, z) > 0.8;
    }
}
