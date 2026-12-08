// Dò đường đạn phía máy bắn (Shooter.tsx fire() dòng 889–948): đạn đi theo đường cong, từng đoạn dây cung dò tường
// (có xuyên vách mỏng, có nảy trên kim loại / bê tông) và dò người. Vật lý thế giới để bên gọi cấp qua IShotWorld.
// Kết quả là gói FireMessage: người nào, phần nào, bao xa (m) — đúng thứ server sẽ kiểm tra lại.
using System;
using System.Collections.Generic;
using TenTides.Core.Combat;
using TenTides.Core.Weapons;

namespace TenTides.Core.Fire
{
    /// <summary>Kết quả một tia chạm vật cản: quãng T (m, trên tia), pháp tuyến, chỉ số khối (−1 nếu không phải khối).</summary>
    public readonly struct ShotCast
    {
        public readonly double T;
        public readonly V3 N;
        public readonly int Box;
        public ShotCast(double t, V3 n, int box) { T = t; N = n; Box = box; }
    }

    /// <summary>Thế giới cho việc dò đạn (phía client: raycast Rapier; phía test: giả lập).</summary>
    public interface IShotWorld
    {
        /// <summary>Vật cản đầu tiên trên tia (o, d đơn vị) trong `max` mét; null nếu không có.</summary>
        ShotCast? Cast(V3 o, V3 d, double max);
        /// <summary>Chỉ mục khối để xét xuyên vách và nảy; null nếu không cần.</summary>
        BoxIndex Boxes { get; }
    }

    /// <summary>Người có thể bị trúng: id, tư thế (đã tua nếu cần), còn sống, đội.</summary>
    public sealed class ShotTarget
    {
        public string Id;
        public BodyPose Pose;
        public bool Alive;
        public string Team = "";
    }

    /// <summary>Kết quả dò một tia: điểm trúng đã báo, quãng đạn dừng (s), vị trí dừng.</summary>
    public sealed class RayTrace
    {
        public readonly List<FireHit> Hits = new List<FireHit>();
        /// <summary>Quãng đạn dừng trên tia (m) = mốc kết thúc vệt đạn.</summary>
        public double S;
        public V3 End;
    }

    public static class FireTrace
    {
        /// <summary>Người địch: không phải mình, còn sống, không cùng đội (dòng 147–149).</summary>
        public static bool IsEnemy(ShotTarget t, string me, string myTeam) =>
            t.Id != me && t.Alive && !(myTeam != "" && t.Team == myTeam);

        /// <summary>
        /// Dò một tia (dòng 889–948). `o` là đầu nòng, `d` hướng đơn vị, `k` số tia. Tường dò theo từng đoạn dây cung
        /// (BulletSteps); vách mỏng cho đạn xuyên một lần; người dò bằng RayBody cùng hình học với server.
        /// </summary>
        public static RayTrace TraceRay(WeaponDef def, V3 o, V3 d, int k, IShotWorld world, IReadOnlyList<ShotTarget> enemies)
        {
            double maxRange = WeaponRules.MaxRangeOf(def);
            var steps = BulletPhysics.BulletSteps(def.Velocity, maxRange);
            var cal = Ballistics.CaliberOf(def.Ammo, def.Pellets);
            var index = world.Boxes;
            var rt = new RayTrace { S = maxRange };
            V3 normal = new V3(0, 1, 0);
            string target = "";
            HitPart part = HitPart.Body;
            bool wall = false;
            int pens = 0;
            int wallBox = -1;
            // Hướng đoạn đang dò (cd trong TS là vector dùng chung, dừng vòng thì vẫn là đoạn chạm tường).
            V3 cd = new V3(0, 0, 0);

            for (int i = 1; i < steps.Count; i++)
            {
                V3 a3 = BulletPhysics.BulletAt(o, d, def.Velocity, steps[i - 1]);
                V3 b3 = BulletPhysics.BulletAt(o, d, def.Velocity, steps[i]);
                V3 diff = b3 - a3;
                double len = Math.Sqrt(diff.X * diff.X + diff.Y * diff.Y + diff.Z * diff.Z);
                cd = FireRules.Norm(diff);
                double t = len;
                ShotCast? hw = world.Cast(a3, cd, len);
                double offset = 0;
                // Vách gỗ, tường vữa mỏng: đạn xuyên qua một lần, để lỗ hai mặt (dòng 908–925).
                if (hw.HasValue && pens < 1 && index != null)
                {
                    int bi = hw.Value.Box;
                    BattleBox box = bi >= 0 ? index.Boxes[bi] : null;
                    double tin = hw.Value.T;
                    double tout = box != null && Ballistics.PenetrableBy(box, cal) ? Boxes.BoxSpan(index, bi, a3, cd).Item2 : double.PositiveInfinity;
                    if (box != null && tout < double.PositiveInfinity && Ballistics.Penetration(box, cal, tout - tin) > 0)
                    {
                        pens++;
                        offset = tout + 0.01;
                        V3 from2 = new V3(a3.X + cd.X * offset, a3.Y + cd.Y * offset, a3.Z + cd.Z * offset);
                        hw = offset < len ? world.Cast(from2, cd, len - offset) : null;
                    }
                }
                if (hw.HasValue)
                {
                    t = offset + hw.Value.T;
                    normal = hw.Value.N;
                    wall = true;
                    wallBox = hw.Value.Box;
                }
                foreach (ShotTarget e in enemies)
                {
                    PersonRayHit? h = HitBody.RayBody(a3, cd, e.Pose);
                    if (h.HasValue && h.Value.T < t)
                    {
                        t = h.Value.T;
                        target = e.Id;
                        part = h.Value.Part;
                    }
                }
                if (target != "" || wall)
                {
                    double seg = len == 0 ? 1 : len;
                    rt.S = steps[i - 1] + (t / seg) * (steps[i] - steps[i - 1]);
                    break;
                }
            }

            rt.End = BulletPhysics.BulletAt(o, d, def.Velocity, rt.S);
            if (target != "") rt.Hits.Add(new FireHit { Target = target, Part = part, D = rt.S, Ray = k });

            // Đạn sượt kim loại / bê tông thì nảy (dòng 951–979): tia nảy dò người, điểm trúng tính cả quãng nảy.
            if (wall && target == "" && wallBox >= 0 && index != null)
            {
                RicochetResult? bounce = Ballistics.Ricochet(index, wallBox, rt.End, cd);
                if (bounce.HasValue)
                {
                    V3 rd = bounce.Value.D;
                    V3 from = new V3(rt.End.X + rd.X * 0.02, rt.End.Y + rd.Y * 0.02, rt.End.Z + rd.Z * 0.02);
                    ShotCast? back = world.Cast(from, rd, Ballistics.RicochetRange);
                    double t2 = back.HasValue ? back.Value.T : Ballistics.RicochetRange;
                    string hit2 = "";
                    HitPart part2 = HitPart.Body;
                    foreach (ShotTarget e in enemies)
                    {
                        PersonRayHit? h = HitBody.RayBody(from, rd, e.Pose);
                        if (h.HasValue && h.Value.T < t2)
                        {
                            t2 = h.Value.T;
                            hit2 = e.Id;
                            part2 = h.Value.Part;
                        }
                    }
                    if (hit2 != "") rt.Hits.Add(new FireHit { Target = hit2, Part = part2, D = rt.S + 0.02 + t2, Ray = k });
                }
            }
            return rt;
        }
    }
}
