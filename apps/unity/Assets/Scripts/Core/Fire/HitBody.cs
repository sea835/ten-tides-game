// Thân người để dò đạn (dùng chung client và server): đứng, ngồi xổm, nghiêng người, nằm sấp.
// Port packages/content/src/squad.ts: LEAN, PRONE, rightOf, leanShift, proneParts, raySegment, pointSegment, raySphere,
// rayBody, rayLeaning, checkBodyPoint. Thứ tự phép tính giữ nguyên để khớp bit (vector: CoreTests~/Vectors/fire.json).
using System;
using TenTides.Core.Combat;

namespace TenTides.Core.Fire
{
    /// <summary>Tư thế thân người (TS: BodyPose). Lean 0 là đứng thẳng.</summary>
    public sealed class BodyPose
    {
        public double X, Y, Z, RotY;
        public bool Crouch, Prone;
        public double Lean;
    }

    /// <summary>Kết quả dò tia vào người: khoảng cách trên tia và phần trúng.</summary>
    public readonly struct PersonRayHit
    {
        public readonly double T;
        public readonly HitPart Part;
        public PersonRayHit(double t, HitPart part) { T = t; Part = part; }
    }

    /// <summary>Kết quả server kiểm tra một điểm trúng: có phải đầu không.</summary>
    public readonly struct PointCheck
    {
        public readonly bool Head;
        public PointCheck(bool head) { Head = head; }
    }

    public static class HitBody
    {
        // squad.ts LEAN
        public const double LeanSide = 0.4;
        public const double LeanDrop = 0.06;
        public const double LeanHipStand = 0.95;
        public const double LeanHipCrouch = 0.6;
        public const double LeanBodyR = 0.28;

        // squad.ts PRONE
        public const double ProneBack = -0.95;
        public const double ProneFront = 0.5;
        public const double ProneY = 0.2;
        public const double ProneR = 0.24;
        public const double ProneHeadFwd = 0.78;
        public const double ProneHeadY = 0.32;
        public const double ProneHeadR = 0.15;

        /// <summary>Vector phải (x, z) của người đang nhìn theo rotY (squad.ts rightOf).</summary>
        public static (double X, double Z) RightOf(double rotY) => (-Math.Cos(rotY), Math.Sin(rotY));

        /// <summary>Độ lệch (m) của một điểm trên thân ở độ cao h khi nghiêng lean (squad.ts leanShift).</summary>
        public static V3 LeanShift(double rotY, double lean, bool crouch, double h)
        {
            double l = Math.Max(-1, Math.Min(1, lean));
            if (Math.Abs(l) < 1e-3) return new V3(0, 0, 0);
            double hip = crouch ? LeanHipCrouch : LeanHipStand;
            double head = crouch ? 1.12 : 1.62;
            double k = Math.Max(0, Math.Min(1.1, (h - hip) / (head - hip)));
            var (rx, rz) = RightOf(rotY);
            return new V3(rx * LeanSide * l * k, -LeanDrop * Math.Abs(l) * k, rz * LeanSide * l * k);
        }

        /// <summary>Tâm đầu và hai đầu trục thân khi nằm sấp (squad.ts proneParts).</summary>
        public static (V3 Head, V3 A, V3 C) ProneParts(BodyPose b)
        {
            double fx = Math.Sin(b.RotY);
            double fz = Math.Cos(b.RotY);
            return (
                new V3(b.X + fx * ProneHeadFwd, b.Y + ProneHeadY, b.Z + fz * ProneHeadFwd),
                new V3(b.X + fx * ProneBack, b.Y + ProneY, b.Z + fz * ProneBack),
                new V3(b.X + fx * ProneFront, b.Y + ProneY, b.Z + fz * ProneFront));
        }

        /// <summary>Khoảng cách gần nhất giữa tia (o, d) và đoạn [a, b]: tham số t trên tia và khoảng cách (squad.ts raySegment).</summary>
        public static (double T, double Dist) RaySegment(V3 o, V3 d, V3 a, V3 b)
        {
            double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z;
            double wx = o.X - a.X, wy = o.Y - a.Y, wz = o.Z - a.Z;
            double A = d.X * d.X + d.Y * d.Y + d.Z * d.Z;
            double B = d.X * ux + d.Y * uy + d.Z * uz;
            double C = ux * ux + uy * uy + uz * uz;
            double D = d.X * wx + d.Y * wy + d.Z * wz;
            double E = ux * wx + uy * wy + uz * wz;
            double den = A * C - B * B;
            double s = den > 1e-9 ? (A * E - B * D) / den : 0;
            s = Math.Max(0, Math.Min(1, s));
            double t = (B * s - D) / A;
            if (t < 0) t = 0;
            double px = o.X + d.X * t - (a.X + ux * s);
            double py = o.Y + d.Y * t - (a.Y + uy * s);
            double pz = o.Z + d.Z * t - (a.Z + uz * s);
            return (t, JsMath.Hypot(px, py, pz));
        }

        /// <summary>Khoảng cách từ điểm p tới đoạn [a, b] (squad.ts pointSegment).</summary>
        public static double PointSegment(V3 p, V3 a, V3 b)
        {
            double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z;
            double L = ux * ux + uy * uy + uz * uz;
            if (L == 0) L = 1;
            double k = Math.Max(0, Math.Min(1, ((p.X - a.X) * ux + (p.Y - a.Y) * uy + (p.Z - a.Z) * uz) / L));
            return JsMath.Hypot(p.X - a.X - ux * k, p.Y - a.Y - uy * k, p.Z - a.Z - uz * k);
        }

        /// <summary>Tia gặp cầu (tâm c, bán kính r) ở t > 0, hoặc null (squad.ts raySphere).</summary>
        public static double? RaySphere(V3 o, V3 d, V3 c, double r)
        {
            double ox = o.X - c.X, oy = o.Y - c.Y, oz = o.Z - c.Z;
            double b = ox * d.X + oy * d.Y + oz * d.Z;
            double q = ox * ox + oy * oy + oz * oz - r * r;
            double disc = b * b - q;
            if (disc < 0) return null;
            double t = -b - Math.Sqrt(disc);
            return t > 0 ? t : (double?)null;
        }

        /// <summary>
        /// Tia (o, d đơn vị) gặp thân người ở tư thế b: đứng / ngồi xổm là cầu đầu + trụ đứng bán kính 0,3; nằm sấp là
        /// trụ nằm dọc + cầu đầu phía trước; nghiêng thì sang RayLeaning. Trả khoảng cách và phần trúng, hoặc null.
        /// </summary>
        public static PersonRayHit? RayBody(V3 o, V3 d, BodyPose b)
        {
            if (b.Prone)
            {
                var (head, a, c) = ProneParts(b);
                PersonRayHit? bestP = null;
                double? th = RaySphere(o, d, head, ProneHeadR);
                if (th.HasValue) bestP = new PersonRayHit(th.Value, HitPart.Head);
                var seg = RaySegment(o, d, a, c);
                if (seg.Dist < ProneR)
                {
                    double t = Math.Max(0, seg.T - Math.Sqrt(ProneR * ProneR - seg.Dist * seg.Dist));
                    if (t > 0 && (!bestP.HasValue || t < bestP.Value.T)) bestP = new PersonRayHit(t, HitPart.Body);
                }
                return bestP;
            }
            double headY = b.Y + (b.Crouch ? 1.12 : 1.62);
            if (Math.Abs(b.Lean) >= 1e-3) return RayLeaning(o, d, b, headY);
            PersonRayHit? best = null;
            double? thh = RaySphere(o, d, new V3(b.X, headY, b.Z), 0.15);
            if (thh.HasValue) best = new PersonRayHit(thh.Value, HitPart.Head);
            // Thân: trụ đứng bán kính 0,3 từ chân tới vai.
            double top = b.Y + (b.Crouch ? 0.98 : 1.46);
            double ox = o.X - b.X, oz = o.Z - b.Z;
            double aa = d.X * d.X + d.Z * d.Z;
            if (aa > 1e-8)
            {
                double bq = ox * d.X + oz * d.Z;
                double cc = ox * ox + oz * oz - 0.3 * 0.3;
                double disc = bq * bq - aa * cc;
                if (disc >= 0)
                {
                    double t = (-bq - Math.Sqrt(disc)) / aa;
                    double y = o.Y + d.Y * t;
                    if (t > 0 && y > b.Y + 0.05 && y < top && (!best.HasValue || t < best.Value.T)) best = new PersonRayHit(t, HitPart.Body);
                }
            }
            return best;
        }

        /// <summary>Người đang nghiêng (squad.ts rayLeaning): đầu lệch theo leanShift, thân trên là trụ bo tròn từ hông tới vai.</summary>
        private static PersonRayHit? RayLeaning(V3 o, V3 d, BodyPose b, double headY)
        {
            double lean = b.Lean;
            V3 hs = LeanShift(b.RotY, lean, b.Crouch, headY - b.Y);
            PersonRayHit? best = null;
            double? th = RaySphere(o, d, new V3(b.X + hs.X, headY + hs.Y, b.Z + hs.Z), 0.15);
            if (th.HasValue) best = new PersonRayHit(th.Value, HitPart.Head);
            double hip = b.Y + (b.Crouch ? LeanHipCrouch : LeanHipStand);
            // Thân trên: từ hông (không lệch) tới dưới vai một chút.
            double topH = (b.Crouch ? 0.98 : 1.46) - LeanBodyR * 0.5;
            V3 ts = LeanShift(b.RotY, lean, b.Crouch, topH);
            var seg = RaySegment(o, d, new V3(b.X, hip, b.Z), new V3(b.X + ts.X, b.Y + topH + ts.Y, b.Z + ts.Z));
            if (seg.Dist < LeanBodyR)
            {
                double t = Math.Max(0, seg.T - Math.Sqrt(LeanBodyR * LeanBodyR - seg.Dist * seg.Dist));
                if (t > 0 && (!best.HasValue || t < best.Value.T)) best = new PersonRayHit(t, HitPart.Body);
            }
            // Chân và hông: trụ đứng bán kính 0,3 từ chân tới hông.
            double ox = o.X - b.X, oz = o.Z - b.Z;
            double aa = d.X * d.X + d.Z * d.Z;
            if (aa > 1e-8)
            {
                double bq = ox * d.X + oz * d.Z;
                double cc = ox * ox + oz * oz - 0.3 * 0.3;
                double disc = bq * bq - aa * cc;
                if (disc >= 0)
                {
                    double t = (-bq - Math.Sqrt(disc)) / aa;
                    double y = o.Y + d.Y * t;
                    if (t > 0 && y > b.Y + 0.05 && y < hip && (!best.HasValue || t < best.Value.T)) best = new PersonRayHit(t, HitPart.Body);
                }
            }
            return best;
        }

        /// <summary>
        /// Server kiểm tra lại một điểm trúng p: có nằm sát thân b (dung sai `slack` ngang, m) không, và có phải đầu không.
        /// Null nếu điểm quá xa thân (squad.ts checkBodyPoint; slack mặc định 1,6, server đã tua về thì 0,5).
        /// </summary>
        public static PointCheck? CheckBodyPoint(V3 p, BodyPose b, bool claimedHead, double slack = 1.6)
        {
            if (b.Prone)
            {
                var (head, a, c) = ProneParts(b);
                double toHead = JsMath.Hypot(p.X - head.X, p.Y - head.Y, p.Z - head.Z);
                double toBody = PointSegment(p, a, c);
                if (toHead > 0.65 && toBody > 0.8) return null;
                return new PointCheck(claimedHead && toHead < 0.45);
            }
            double height = b.Crouch ? 1.25 : 1.8;
            // Đang nghiêng: đo khoảng cách ngang từ trục thân đã lệch ở đúng độ cao điểm trúng.
            V3 sh = LeanShift(b.RotY, b.Lean, b.Crouch, p.Y - b.Y);
            if (JsMath.Hypot(p.X - b.X - sh.X, p.Z - b.Z - sh.Z) > slack || p.Y < b.Y - 0.5 || p.Y > b.Y + height + 0.5) return null;
            return new PointCheck(claimedHead && p.Y > b.Y + height - 0.55);
        }
    }
}
