using System;
using TenTides.Core;
using TenTides.Core.Combat;
using UnityEngine;

namespace TenTides.Weapons.Impacts
{
    /// <summary>Một lần đạn xuyên vách (toạ độ web như BoxIndex): khối, điểm vào / ra, pháp tuyến hướng ra của hai mặt.</summary>
    public struct PenHole
    {
        public int Box;
        public BoxMat Mat;
        public V3 In;
        public V3 Out;
        public V3 NormalIn;
        public V3 NormalOut;
        /// <summary>Quãng đạn (m dọc đường đạn) ở mặt vào và mặt ra.</summary>
        public double SIn;
        public double SOut;
        /// <summary>Phần sát thương còn lại sau vách (Ballistics.Penetration).</summary>
        public double Mult;
    }

    /// <summary>
    /// Toán đường đạn cho hiệu ứng va chạm: thời điểm tới (lực cản như server), dựng lại hướng bắn từ điểm cuối server gửi,
    /// dò vách đạn xuyên như server (BattleRoom.shootRays + bulletThrough), đạn nảy. Không cấp phát.
    /// Toạ độ "web" (V3) là toạ độ server: x ngược dấu với Unity.
    /// </summary>
    public static class ImpactBallistics
    {
        /// <summary>Nới khi so quãng chạm với quãng điểm cuối (m): điểm cuối tính lại từ float Unity.</summary>
        public const double EndSlack = 0.05;

        /// <summary>Số vách tối đa mỗi tia (SERVER-RULES-1209 mục 4: "mỗi tia vẫn xuyên tối đa 1 lớp").</summary>
        public const int MaxPens = 1;

        /// <summary>Thời gian (s) đạn bay s mét: đạn thường có lực cản (BulletTime), rocket theo động cơ (FlightTime).</summary>
        public static double ArrivalSec(double velocity, double s, Boost? boost = null)
        {
            if (velocity <= 0 || s <= 0) return 0;
            return boost.HasValue ? BulletPhysics.FlightTime(velocity, s, boost) : BulletPhysics.BulletTime(velocity, s);
        }

        /// <summary>Tiếng từ điểm p tới người nghe trễ thêm quãng / tốc độ âm thanh (343 m/s).</summary>
        public static double SoundDelaySec(Vector3 p, Vector3 listener) =>
            Vector3.Distance(p, listener) / TenTides.Audio.AudioMath.SpeedOfSound;

        public static Vector3 ToUnity(V3 w) => new Vector3((float)-w.X, (float)w.Y, (float)w.Z);
        public static V3 ToWeb(Vector3 u) => new V3(-u.x, u.y, u.z);

        /// <summary>
        /// Dựng lại hướng bắn d (đơn vị) và quãng s sao cho đường đạn từ o qua s mét tới đúng end
        /// (end = o + d·s − rơi(s)·ŷ, rơi theo WeaponDrop: có cản với đạn thường, động cơ với rocket). Lặp điểm bất động.
        /// </summary>
        public static void SolveRay(V3 o, V3 end, double velocity, Boost? boost, out V3 d, out double s)
        {
            double dx = end.X - o.X, dy0 = end.Y - o.Y, dz = end.Z - o.Z;
            s = Math.Sqrt(dx * dx + dy0 * dy0 + dz * dz);
            if (s < 1e-6 || velocity <= 0)
            {
                d = s < 1e-6 ? new V3(0, 0, 1) : new V3(dx / s, dy0 / s, dz / s);
                return;
            }
            for (int i = 0; i < 10; i++)
            {
                double dy = dy0 + BulletPhysics.WeaponDrop(velocity, s, boost);
                s = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            }
            double fy = dy0 + BulletPhysics.WeaponDrop(velocity, s, boost);
            d = new V3(dx / s, fy / s, dz / s);
        }

        /// <summary>Độ dài đoạn dây cung đường đạn như BulletSteps (TS: battleItems.ts bulletSteps).</summary>
        public static double StepLength(double velocity) => Math.Max(12, Math.Min(60, velocity / 18));

        /// <summary>
        /// Dò các vách đạn xuyên trước điểm cuối sEnd, đi đúng các đoạn dây cung server dùng (BulletSteps tới maxRange) và
        /// đúng luật bulletThrough (Ballistics.PenetrableBy / Penetration theo cỡ đạn). Ghi vào holes, trả số lỗ.
        /// Chỉ nhận lỗ mà đạn đã ra khỏi khối trước sEnd (đạn găm giữa khối thì không có lỗ ra).
        /// </summary>
        public static int ScanPenetrations(BoxIndex index, V3 o, V3 d, double velocity, double maxRange, double sEnd, Caliber cal, PenHole[] holes)
        {
            if (index == null || holes == null || holes.Length == 0 || velocity <= 0) return 0;
            int count = 0;
            int maxPens = Math.Min(MaxPens, holes.Length);
            double seg = StepLength(velocity);
            double s0 = 0;
            double next = seg;
            while (s0 < maxRange && s0 <= sEnd + EndSlack)
            {
                double s1 = next < maxRange ? next : maxRange;
                next += seg;
                V3 a = BulletPhysics.BulletAt(o, d, velocity, s0);
                V3 b = BulletPhysics.BulletAt(o, d, velocity, s1);
                double raw = JsMath.Hypot(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
                double len = raw == 0 ? 1 : raw;
                var cd = new V3((b.X - a.X) / len, (b.Y - a.Y) / len, (b.Z - a.Z) / len);
                double from = 0;
                int skip = -1;
                while (true)
                {
                    var org = new V3(a.X + cd.X * from, a.Y + cd.Y * from, a.Z + cd.Z * from);
                    RayHit hit = Boxes.RaycastBoxesHit(index, org, cd, len - from, true, skip);
                    if (hit.I < 0) break;
                    double t = from + hit.T;
                    double sHit = s0 + (t / len) * (s1 - s0);
                    if (sHit > sEnd + EndSlack) return count;
                    BattleBox box = index.Boxes[hit.I];
                    if (count >= maxPens || !Ballistics.PenetrableBy(box, cal)) return count;
                    var (tin, tout) = Boxes.BoxSpan(index, hit.I, a, cd);
                    double keep = Ballistics.Penetration(box, cal, tout - Math.Max(tin, from));
                    if (!(keep > 0)) return count;
                    double sOut = s0 + (tout / len) * (s1 - s0);
                    if (sOut >= sEnd - EndSlack) return count;
                    var pin = new V3(a.X + cd.X * t, a.Y + cd.Y * t, a.Z + cd.Z * t);
                    var pout = new V3(a.X + cd.X * tout, a.Y + cd.Y * tout, a.Z + cd.Z * tout);
                    holes[count++] = new PenHole
                    {
                        Box = hit.I,
                        Mat = box.Mat,
                        In = pin,
                        Out = pout,
                        NormalIn = Ballistics.BoxNormalAt(index, hit.I, pin),
                        NormalOut = Ballistics.BoxNormalAt(index, hit.I, pout),
                        SIn = sHit,
                        SOut = sOut,
                        Mult = keep,
                    };
                    from = tout + 0.01;
                    skip = hit.I;
                    if (from >= len) break;
                }
                s0 = s1;
            }
            return count;
        }

        /// <summary>Hướng dây cung của đoạn chứa quãng s (cd trong shootRays, dùng xét nảy như server).</summary>
        public static V3 ChordDirAt(V3 o, V3 d, double velocity, double maxRange, double s)
        {
            double seg = StepLength(velocity);
            double s0 = 0, next = seg, s1 = Math.Min(seg, maxRange);
            while (next < maxRange && s > next)
            {
                s0 = next;
                next += seg;
                s1 = next < maxRange ? next : maxRange;
            }
            if (s1 <= s0) s1 = s0 + seg;
            V3 a = BulletPhysics.BulletAt(o, d, velocity, s0);
            V3 b = BulletPhysics.BulletAt(o, d, velocity, s1);
            double raw = JsMath.Hypot(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
            double len = raw == 0 ? 1 : raw;
            return new V3((b.X - a.X) / len, (b.Y - a.Y) / len, (b.Z - a.Z) / len);
        }

        /// <summary>
        /// Đạn dừng ở end (quãng sEnd) trên một khối: có nảy không (Ballistics.Ricochet, như server ricochetPath), hướng nảy
        /// và quãng bay thẳng của viên nảy (tới khối gần nhất, tối đa RicochetRange; địa hình, cây không xét).
        /// </summary>
        public static bool TryRicochet(BoxIndex index, V3 o, V3 d, double velocity, double maxRange, double sEnd, V3 end, out V3 rd, out double len)
        {
            rd = default;
            len = 0;
            if (index == null) return false;
            V3 cd = ChordDirAt(o, d, velocity, maxRange, sEnd);
            // Khối đạn găm: dò ngắn quanh điểm cuối theo hướng bay.
            var back = new V3(end.X - cd.X * 0.3, end.Y - cd.Y * 0.3, end.Z - cd.Z * 0.3);
            RayHit hit = Boxes.RaycastBoxesHit(index, back, cd, 0.6, true);
            if (hit.I < 0) return false;
            var p = new V3(back.X + cd.X * hit.T, back.Y + cd.Y * hit.T, back.Z + cd.Z * hit.T);
            RicochetResult? r = Ballistics.Ricochet(index, hit.I, p, cd);
            if (!r.HasValue) return false;
            rd = r.Value.D;
            var from = new V3(p.X + rd.X * 0.02, p.Y + rd.Y * 0.02, p.Z + rd.Z * 0.02);
            len = Math.Min(Ballistics.RicochetRange, Boxes.RaycastBoxes(index, from, rd, Ballistics.RicochetRange, true));
            return true;
        }
    }
}
