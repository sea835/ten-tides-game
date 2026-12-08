// Hình học hải chiến: đổi toạ độ tàu / thế giới, ụ pháo, bắn đạn, dò tia trúng thân tàu, boong, điểm cháy (TS:
// packages/content/src/naval.ts 243-422, 504-571; wrap, segPointDist, dist3 của server naval.ts 2169-2182).
using System;
using System.Collections.Generic;

namespace TenTides.Core.Naval
{
    /// <summary>Tư thế tàu: vị trí thế giới và góc quay quanh trục đứng (TS: ShipPose naval.ts 245-250).</summary>
    public readonly struct ShipPose
    {
        public readonly double X, Y, Z, RotY;
        public ShipPose(double x, double y, double z, double rotY) { X = x; Y = y; Z = z; RotY = rotY; }
    }

    /// <summary>Điểm trúng thân tàu: khoảng cách t (m) và bộ phận (TS: rayShip naval.ts 298).</summary>
    public readonly struct RayHit
    {
        public readonly double T;
        public readonly string Part;
        public RayHit(double t, string part) { T = t; Part = part; }
    }

    public static class NavalGeometry
    {
        /// <summary>Góc về (−π, π] (TS: wrap naval.ts 266).</summary>
        public static double Wrap(double a) => Math.Atan2(Math.Sin(a), Math.Cos(a));

        /// <summary>Math.sign của JS: 0 khi bằng 0 (Math.Sign của C# ném lỗi với NaN và không khớp).</summary>
        public static double JsSign(double x) => x > 0 ? 1 : x < 0 ? -1 : 0;

        /// <summary>Toạ độ riêng của tàu sang thế giới (TS: shipToWorld naval.ts 252-256).</summary>
        public static V3 ShipToWorld(ShipPose s, double lx, double ly, double lz)
        {
            double c = Math.Cos(s.RotY);
            double sn = Math.Sin(s.RotY);
            return new V3(s.X + c * lx + sn * lz, s.Y + ly, s.Z - sn * lx + c * lz);
        }

        /// <summary>Thế giới sang toạ độ riêng của tàu (TS: worldToShip naval.ts 258-264). Y tính tương đối so với tàu.</summary>
        public static V3 WorldToShip(ShipPose s, double x, double y, double z)
        {
            double dx = x - s.X;
            double dz = z - s.Z;
            double c = Math.Cos(s.RotY);
            double sn = Math.Sin(s.RotY);
            return new V3(c * dx - sn * dz, y - s.Y, sn * dx + c * dz);
        }

        /// <summary>Ụ có quay tới được hướng thế giới `yaw` không (TS: mountCovers naval.ts 269-271).</summary>
        public static bool MountCovers(ShipPose s, ShipMount m, double yaw, double slack = 0) =>
            Math.Abs(Wrap(yaw - (s.RotY + m.Rest))) <= m.Arc + slack;

        /// <summary>Kẹp hướng ngắm thế giới vào cung bắn của ụ (TS: clampMountYaw naval.ts 274-277).</summary>
        public static double ClampMountYaw(ShipPose s, ShipMount m, double yaw)
        {
            double rel = Wrap(yaw - (s.RotY + m.Rest));
            return s.RotY + m.Rest + Math.Max(-m.Arc, Math.Min(m.Arc, rel));
        }

        /// <summary>Góc nâng để đạn sơ tốc v rơi trúng điểm cách d mét theo phương ngang, thấp hơn dy mét. NaN nếu ngoài tầm (TS: shellElevation naval.ts 283-288).</summary>
        public static double ShellElevation(double v, double d, double dy, double g = 9.81)
        {
            double v2 = v * v;
            double disc = v2 * v2 - g * (g * d * d + 2 * -dy * v2);
            if (disc < 0) return double.NaN;
            return Math.Atan2(v2 - Math.Sqrt(disc), g * d);
        }

        /// <summary>Thời gian bay (giây) của đạn sơ tốc v góc nâng elev qua quãng ngang d (TS: shellTime naval.ts 291-293).</summary>
        public static double ShellTime(double v, double elev, double d) => d / Math.Max(1, v * Math.Cos(elev));

        /// <summary>Vị trí đạn (thế giới) sau t giây từ o, vận tốc v, trọng lực g (TS: ballisticAt naval.ts 569-571).</summary>
        public static V3 BallisticAt(V3 o, V3 v, double t, double g = 9.81) =>
            new V3(o.X + v.X * t, o.Y + v.Y * t - 0.5 * g * t * t, o.Z + v.Z * t);

        /// <summary>Tia (o, d đơn vị, thế giới) gặp khối đặc nào của tàu trong `max` mét (TS: rayShip naval.ts 298-318).</summary>
        public static RayHit? RayShip(ShipClass cls, ShipPose s, V3 o, V3 d, double max)
        {
            var lo = WorldToShip(s, o.X, o.Y, o.Z);
            double c = Math.Cos(s.RotY);
            double sn = Math.Sin(s.RotY);
            var ld = new[] { c * d.X - sn * d.Z, d.Y, sn * d.X + c * d.Z };
            double best = max;
            ShipBox hit = null;
            foreach (var b in cls.Boxes)
            {
                if (!b.Solid || b.Mat == "rail") continue;
                double t = RayAabb(lo, ld, b, best);
                if (t < best)
                {
                    best = t;
                    hit = b;
                }
            }
            if (hit == null) return null;
            double px = lo.X + ld[0] * best;
            double py = lo.Y + ld[1] * best;
            double pz = lo.Z + ld[2] * best;
            return new RayHit(best, PartAt(cls, px, py, pz, hit.Part));
        }

        private static double RayAabb(V3 o, double[] d, ShipBox b, double max)
        {
            // Dốc cầu thang (khối nghiêng) coi như hộp bao không nghiêng: đủ cho đạn.
            double[] half = { b.W / 2, Truthy(b.Pitch) ? Math.Max(b.H, Math.Abs(Math.Sin(b.Pitch.Value)) * b.D) / 2 : b.H / 2, b.D / 2 };
            double[] ctr = { b.X, b.Y, b.Z };
            double[] ov = { o.X, o.Y, o.Z };
            double t0 = 0;
            double t1 = max;
            for (int k = 0; k < 3; k++)
            {
                double dk = d[k];
                double ok = ov[k] - ctr[k];
                if (Math.Abs(dk) < 1e-9)
                {
                    if (Math.Abs(ok) > half[k]) return double.PositiveInfinity;
                    continue;
                }
                double a = (-half[k] - ok) / dk;
                double c = (half[k] - ok) / dk;
                if (a > c) { double tmp = a; a = c; c = tmp; }
                t0 = Math.Max(t0, a);
                t1 = Math.Min(t1, c);
                if (t0 > t1) return double.PositiveInfinity;
            }
            return t0;
        }

        /// <summary>Số truthy của JS: có giá trị và khác 0 (TS: `b.pitch ? ... : ...`).</summary>
        public static bool Truthy(double? x) => x.HasValue && x.Value != 0 && !double.IsNaN(x.Value);

        /// <summary>Điểm (toạ độ riêng) có nằm trong thân tàu (khối đặc) không, nới pad mét (TS: insideShip naval.ts 344-350).</summary>
        public static bool InsideShip(ShipClass cls, double lx, double ly, double lz, double pad = 0)
        {
            foreach (var b in cls.Boxes)
            {
                if (!b.Solid || b.Mat == "rail") continue;
                if (Math.Abs(lx - b.X) <= b.W / 2 + pad && Math.Abs(ly - b.Y) <= b.H / 2 + pad && Math.Abs(lz - b.Z) <= b.D / 2 + pad) return true;
            }
            return false;
        }

        /// <summary>
        /// Bộ phận gần điểm nhất: bộ phận có vũ khí / cầu chỉ huy nếu trong bán kính, không thì gợi ý (hint) nếu có, không
        /// thì khoang theo chiều dọc (TS: partAt naval.ts 353-367).
        /// </summary>
        public static string PartAt(ShipClass cls, double lx, double ly, double lz, string hint = null)
        {
            string best = "";
            double bestD = double.PositiveInfinity;
            foreach (var p in cls.Parts)
            {
                if (p.Kind == "section") continue;
                double d = JsMath.Hypot(lx - p.At.X, ly - p.At.Y, lz - p.At.Z);
                if (d < p.R && d < bestD)
                {
                    bestD = d;
                    best = p.Id;
                }
            }
            if (best.Length > 0) return best;
            if (!string.IsNullOrEmpty(hint) && cls.Parts.Exists(p => p.Id == hint)) return hint;
            return lz > cls.Length * 0.2 ? "bow" : lz < -cls.Length * 0.2 ? "stern" : "mid";
        }

        /// <summary>Mặt sàn cao nhất dưới điểm trên tàu (TS: deckBelow naval.ts 370-384), hay −∞ nếu không ở trên tàu.</summary>
        public static double DeckBelow(ShipClass cls, double lx, double ly, double lz)
        {
            double top = double.NegativeInfinity;
            foreach (var b in cls.Boxes)
            {
                if (!b.Solid) continue;
                if (Math.Abs(lx - b.X) > b.W / 2 || Math.Abs(lz - b.Z) > b.D / 2) continue;
                double y = b.Y + b.H / 2;
                if (Truthy(b.Pitch))
                {
                    // Dốc: chỉ trong đoạn chiếu xuống mặt ngang (không kéo dài mặt dốc ra ngoài hai đầu).
                    if (Math.Abs(lz - b.Z) > (b.D / 2) * Math.Cos(b.Pitch.Value)) continue;
                    y = b.Y + b.H / 2 + Math.Tan(-b.Pitch.Value) * (lz - b.Z);
                }
                if (y <= ly + 0.6 && y > top) top = y;
            }
            return top;
        }

        /// <summary>
        /// Chỗ đám cháy của bộ phận: điểm trên mặt sàn đứng được gần bộ phận nhất (TS: firePoint naval.ts 392-416).
        /// Lưới quét dz −12…12, dx −reach…reach đúng thứ tự TS để hoà điểm chọn cùng một chỗ.
        /// </summary>
        public static V3 FirePoint(ShipClass cls, ShipPart part)
        {
            double ax = part.At.X, ay = part.At.Y, az = part.At.Z;
            V3 best = new V3(ax, cls.Deck, az);
            double bestScore = double.PositiveInfinity;
            double reach = Math.Ceiling(Math.Max(8, cls.Beam / 2));
            for (int dz = -12; dz <= 12; dz++)
            {
                for (double dx = -reach; dx <= reach; dx++)
                {
                    double x = ax + dx;
                    double z = az + dz;
                    if (Math.Abs(x) > cls.Beam / 2 - 0.6 || Math.Abs(z) > cls.Length / 2 - 2) continue;
                    double floor = DeckBelow(cls, x, Math.Max(ay, cls.Deck) + 5, z);
                    if (!double.IsFinite(floor) || InsideShip(cls, x, floor + 1, z) || InsideShip(cls, x, floor + 1.7, z)) continue;
                    double score = JsMath.Hypot(dx, dz, (floor - ay) * 0.7);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = new V3(x, floor, z);
                    }
                }
            }
            return best;
        }

        /// <summary>Như FirePoint, theo mã bộ phận (không có thì giữa boong) (TS: firePointOf naval.ts 419-422).</summary>
        public static V3 FirePointOf(ShipClass cls, string partId)
        {
            var part = cls.Parts.Find(p => p.Id == partId);
            return part != null ? FirePoint(cls, part) : new V3(0, cls.Deck, 0);
        }

        /// <summary>
        /// Điểm hội tụ của các ổ phòng không: theo tia ngắm từ mắt người ngắm, tới mục tiêu gần tia nhất (lệch không quá
        /// ~5°), không thì `fallback` m (TS: aaAimPoint naval.ts 542-560).
        /// </summary>
        public static V3 AaAimPoint(V3 eye, double yaw, double pitch, IEnumerable<V3> targets, double fallback = 400)
        {
            double cp = Math.Cos(pitch);
            double d0 = Math.Sin(yaw) * cp;
            double d1 = Math.Sin(pitch);
            double d2 = Math.Cos(yaw) * cp;
            double dist = fallback;
            double best = double.PositiveInfinity;
            foreach (var t in targets)
            {
                double rx = t.X - eye.X;
                double ry = t.Y - eye.Y;
                double rz = t.Z - eye.Z;
                double along = rx * d0 + ry * d1 + rz * d2;
                if (along < 20) continue;
                double off = JsMath.Hypot(rx - d0 * along, ry - d1 * along, rz - d2 * along) / along;
                if (off < 0.09 && off < best)
                {
                    best = off;
                    dist = along;
                }
            }
            return new V3(eye.X + d0 * dist, eye.Y + d1 * dist, eye.Z + d2 * dist);
        }

        /// <summary>Mắt người ngắm phòng không của tàu, toạ độ riêng (TS: aaEye naval.ts 563-566).</summary>
        public static V3 AaEye(ShipClass cls)
        {
            foreach (var r in cls.Roles)
            {
                if (Array.IndexOf(r.Weapons, "aa") >= 0) return new V3(r.Station.X, r.Station.Y + 2.3, r.Station.Z);
            }
            return new V3(0, cls.Deck + 4, 0);
        }

        /// <summary>Khoảng cách từ điểm tới đoạn thẳng 3 chiều (server naval.ts 2176-2182).</summary>
        public static double SegPointDist(V3 a, V3 b, V3 p)
        {
            double ab0 = b.X - a.X, ab1 = b.Y - a.Y, ab2 = b.Z - a.Z;
            double ap0 = p.X - a.X, ap1 = p.Y - a.Y, ap2 = p.Z - a.Z;
            double l2 = ab0 * ab0 + ab1 * ab1 + ab2 * ab2;
            double t = l2 < 1e-9 ? 0 : Math.Max(0, Math.Min(1, (ab0 * ap0 + ab1 * ap1 + ab2 * ap2) / l2));
            return JsMath.Hypot(ap0 - ab0 * t, ap1 - ab1 * t, ap2 - ab2 * t);
        }
    }
}
