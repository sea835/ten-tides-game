// Phóng đạn nổ (pháo xe tăng, rocket): dò đường bay cong một lần (khối, địa hình, cây, xe, người), rồi trả điểm nổ và
// thời gian bay (TS: vehicles.ts launch 528-576; battle.ts raycastTerrain 1317-1335). Hàm dò cây và người đưa vào
// (room state và cây không có trong Core), đúng thứ tự và lọc như TS.
using System;
using System.Collections.Generic;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;

namespace TenTides.Core.Vehicles
{
    /// <summary>Kết quả phóng: đạn nổ sau `Left` giây tại E; Direct là xe bị bắn trúng thẳng (rỗng nếu không).</summary>
    public readonly struct ShellPlan
    {
        public readonly double Left;
        public readonly V3 E;
        public readonly string Direct;
        public readonly ArmorFace Face;
        public readonly double Cos;
        /// <summary>Quãng đường bay tới chỗ nổ (m), tối đa nếu không trúng gì.</summary>
        public readonly double HitS;

        public ShellPlan(double left, V3 e, string direct, ArmorFace face, double cos, double hitS)
        {
            Left = left; E = e; Direct = direct; Face = face; Cos = cos; HitS = hitS;
        }
    }

    public static class VehicleRays
    {
        /// <summary>
        /// Tia gặp mặt địa hình: bước 1 m, rồi chia đôi 8 lần ở đoạn đầu tiên chui xuống dưới mặt. Trả khoảng cách hoặc
        /// Infinity. TS: raycastTerrain (battle.ts 1317).
        /// </summary>
        public static double RaycastTerrain(ITerrain world, V3 o, V3 d, double max)
        {
            const double step = 1;
            double prev = 0;
            for (double t = step; t <= max + step; t += step)
            {
                double tt = Math.Min(t, max);
                double y = o.Y + d.Y * tt;
                if (y < world.HeightAt(o.X + d.X * tt, o.Z + d.Z * tt))
                {
                    double a = prev;
                    double b = tt;
                    for (int k = 0; k < 8; k++)
                    {
                        double m = (a + b) / 2;
                        if (o.Y + d.Y * m < world.HeightAt(o.X + d.X * m, o.Z + d.Z * m)) b = m;
                        else a = m;
                    }
                    return a;
                }
                prev = tt;
                if (tt >= max) break;
            }
            return double.PositiveInfinity;
        }
    }

    public static class VehicleLaunch
    {
        /// <summary>
        /// Dò một viên đạn nổ từ `o` theo `d`: từng đoạn của đường bay cong (BulletSteps), trúng khối / địa hình / cây thì
        /// dừng; trong đoạn đó xe (trừ `skip`) và người (bodyT, đã lọc như TS) có thể chặn sớm hơn. TS: launch.
        /// </summary>
        public static ShellPlan Launch(
            V3 o,
            V3 d,
            double velocity,
            double max,
            Boost? boost,
            ITerrain terrain,
            BoxIndex index,
            Func<V3, V3, double, double> trunks,
            IReadOnlyList<(string Id, VehiclePose Pose)> vehicles,
            string skip,
            Func<V3, V3, double, double> bodyT)
        {
            List<double> steps = BulletPhysics.BulletSteps(velocity, max);
            double hitS = max;
            string direct = "";
            ArmorFace face = ArmorFace.Side;
            double cos = 1;
            for (int i = 1; i < steps.Count; i++)
            {
                V3 a = BulletPhysics.ProjectileAt(o, d, velocity, steps[i - 1], boost);
                V3 b = BulletPhysics.ProjectileAt(o, d, velocity, steps[i], boost);
                double len = JsMath.Hypot(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
                if (len == 0) len = 1;
                var cd = new V3((b.X - a.X) / len, (b.Y - a.Y) / len, (b.Z - a.Z) / len);
                double t = Math.Min(Boxes.RaycastBoxes(index, a, cd, len, true), Math.Min(VehicleRays.RaycastTerrain(terrain, a, cd, len), trunks(a, cd, len)));
                string hitTank = "";
                ArmorFace hitFace = ArmorFace.Side;
                double hitCos = 1;
                foreach (var (oid, other) in vehicles)
                {
                    if (oid == skip) continue;
                    VehicleHit? hv = VehicleArmor.RayVehicle(other, a, cd, len);
                    if (hv.HasValue && hv.Value.T < t)
                    {
                        t = hv.Value.T;
                        hitTank = oid;
                        hitFace = hv.Value.Face;
                        hitCos = hv.Value.Cos;
                    }
                }
                double tb = bodyT(a, cd, len);
                if (tb < t)
                {
                    t = tb;
                    hitTank = "";
                }
                if (t < len)
                {
                    hitS = steps[i - 1] + (t / len) * (steps[i] - steps[i - 1]);
                    direct = hitTank;
                    face = hitFace;
                    cos = hitCos;
                    break;
                }
            }
            V3 e = BulletPhysics.ProjectileAt(o, d, velocity, hitS, boost);
            return new ShellPlan(BulletPhysics.FlightTime(velocity, hitS, boost), e, direct, face, cos, hitS);
        }
    }
}
