// Cối 82 ly: tầm bắn, thời gian bay, góc ngẩng để trúng một tầm, điểm rơi dự đoán, và quả đạn bay từng nhịp (TS:
// emplacements.ts mortarRange, mortarFlightTime, mortarElevationFor, mortarDir, mortarMuzzle, mortarImpact dòng 113-161;
// apps/server/src/battle/emplacements.ts fire 143-164 (lệch ngẫu nhiên), stepShell 186-251 (va chạm, nổ, tiếng rít).
// Không tính sức cản không khí. Va chạm với khối/cây/xe/người đi qua hàm đưa vào (MortarWorld).
using System;
using System.Collections.Generic;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;

namespace TenTides.Core.Vehicles
{
    /// <summary>Quả đạn cối đang bay (TS: MortarShell).</summary>
    public sealed class MortarShell
    {
        public double X, Y, Z, Vx, Vy, Vz, Age;
        public bool Whistled;
        /// <summary>Vehicle id của khẩu cối bắn (bỏ qua chính nó lúc mới rời nòng).</summary>
        public string From;
    }

    public enum MortarStatus { Flying, Gone, Exploded }

    /// <summary>Kết quả một lần gọi StepMortar: trạng thái, tiếng rít (nếu có), điểm nổ và xe trúng thẳng (nếu có).</summary>
    public readonly struct MortarStep
    {
        public readonly MortarStatus Status;
        public readonly bool HasWhistle;
        public readonly double WhistleX, WhistleY, WhistleZ, WhistleT;
        public readonly double BlastX, BlastY, BlastZ;
        /// <summary>Xe trúng thẳng (id), rỗng nếu nổ trên đất / người.</summary>
        public readonly string Direct;

        public MortarStep(MortarStatus status, bool hasWhistle, double wx, double wy, double wz, double wt, double bx, double by, double bz, string direct)
        {
            Status = status; HasWhistle = hasWhistle; WhistleX = wx; WhistleY = wy; WhistleZ = wz; WhistleT = wt;
            BlastX = bx; BlastY = by; BlastZ = bz; Direct = direct;
        }
    }

    /// <summary>Thế giới cho đạn cối: địa hình, khối, cây đổ và các hàm dò tia trúng xe và người (TS: room.map, room.state).</summary>
    public sealed class MortarWorld
    {
        public ITerrain Terrain;
        public BoxIndex Index;
        /// <summary>Dò cây (raycastTrunks), trả khoảng cách hoặc Infinity. Mặc định không có cây.</summary>
        public Func<V3, V3, double, double> Trunks = (o, d, max) => double.PositiveInfinity;
        /// <summary>Các xe (id, tư thế) theo thứ tự duyệt của TS.</summary>
        public IReadOnlyList<(string Id, VehiclePose Pose)> Vehicles = new List<(string, VehiclePose)>();
        /// <summary>Dò người (rayBody) đã lọc theo phơi lộ và khoảng cách như TS; trả t nhỏ nhất hoặc Infinity.</summary>
        public Func<V3, V3, double, double> BodyT = (o, d, max) => double.PositiveInfinity;
    }

    public static class Mortar
    {
        private const double G = BulletPhysics.BulletGravity;

        /// <summary>Tầm bắn (m) ở góc ngẩng `elev`, độ cao rơi `drop` (âm là mục tiêu cao hơn). 0 nếu không với tới. TS: mortarRange.</summary>
        public static double Range(double elev, double drop = 0, double velocity = MortarSpec.Velocity)
        {
            double vy = velocity * Math.Sin(elev);
            double disc = vy * vy + 2 * G * drop;
            if (disc < 0) return 0;
            double t = (vy + Math.Sqrt(disc)) / G;
            return velocity * Math.Cos(elev) * t;
        }

        /// <summary>Thời gian bay (s) tới chỗ rơi. TS: mortarFlightTime.</summary>
        public static double FlightTime(double elev, double drop = 0, double velocity = MortarSpec.Velocity)
        {
            double vy = velocity * Math.Sin(elev);
            double disc = vy * vy + 2 * G * drop;
            return disc < 0 ? 0 : (vy + Math.Sqrt(disc)) / G;
        }

        /// <summary>
        /// Góc ngẩng nhánh cao (trong [45°, 85°]) để rơi cách `range` m; dò nhị phân 40 bước. null nếu ngoài tầm.
        /// TS: mortarElevationFor.
        /// </summary>
        public static double? ElevationFor(double range, double drop = 0)
        {
            double lo = MortarSpec.ElevMin;
            double hi = MortarSpec.ElevMax;
            if (range > Range(lo, drop) || range < Range(hi, drop)) return null;
            for (int k = 0; k < 40; k++)
            {
                double mid = (lo + hi) / 2;
                if (Range(mid, drop) > range) lo = mid;
                else hi = mid;
            }
            return (lo + hi) / 2;
        }

        /// <summary>Hướng nòng (đơn vị) theo phương vị `az` và góc ngẩng `elev`. TS: mortarDir.</summary>
        public static V3 Dir(double az, double elev)
        {
            double c = Math.Cos(elev);
            return new V3(Math.Sin(az) * c, Math.Sin(elev), Math.Cos(az) * c);
        }

        /// <summary>Gốc ống và đầu nòng cối trong thế giới (đế cối cố định theo xe). TS: mortarMuzzle.</summary>
        public static Muzzle MuzzleOf(VehiclePose v, double az, double elev)
        {
            var pivot = new V3(v.X + MortarSpec.Mount.X, v.Y + MortarSpec.Mount.Y, v.Z + MortarSpec.Mount.Z);
            V3 d = Dir(az, elev);
            var o = new V3(pivot.X + d.X * MortarSpec.Tube, pivot.Y + d.Y * MortarSpec.Tube, pivot.Z + d.Z * MortarSpec.Tube);
            return new Muzzle(pivot, o, d);
        }

        /// <summary>
        /// Điểm rơi dự đoán (chỉ địa hình): bay từng bước `step` s từ `o` theo `d` tới khi chạm đất hay nước.
        /// Trả (x, y, z, t). TS: mortarImpact dòng 161-184.
        /// </summary>
        public static (double X, double Y, double Z, double T) Impact(ITerrain terrain, V3 o, V3 d, double velocity = MortarSpec.Velocity, double step = 0.05)
        {
            double x = o.X;
            double y = o.Y;
            double z = o.Z;
            double vx = d.X * velocity;
            double vy = d.Y * velocity;
            double vz = d.Z * velocity;
            for (double t = 0; t < MortarSpec.MaxFlight; t += step)
            {
                double nx = x + vx * step;
                double nz = z + vz * step;
                double ny = y + vy * step - 0.5 * G * step * step;
                vy -= G * step;
                double ground = Math.Max(0, terrain.HeightAt(nx, nz));
                if (vy < 0 && ny <= ground)
                {
                    // Nội suy chỗ chạm đất trong bước cuối.
                    double g0 = Math.Max(0, terrain.HeightAt(x, z));
                    double k = Math.Max(0, Math.Min(1, (y - g0) / Math.Max(1e-6, y - g0 - (ny - ground))));
                    return (x + (nx - x) * k, ground, z + (nz - z) * k, t + step * k);
                }
                x = nx;
                y = ny;
                z = nz;
            }
            return (x, y, z, MortarSpec.MaxFlight);
        }

        /// <summary>
        /// Bắn: kẹp góc ngẩng, lệch ngẫu nhiên (`r1`, `r2` là hai số 0–1 thay cho Math.random theo thứ tự gọi của TS),
        /// rồi đầu nòng và vận tốc đầu của quả đạn. TS: server Emplacements.fire, emplacements.ts 143-164.
        /// </summary>
        public static MortarShell Launch(VehiclePose v, string vid, double turret, double elev, double r1, double r2, out Muzzle muzzle)
        {
            double pitch = VehicleAim.ClampElevation(elev);
            double az = turret + (r1 - 0.5) * 2 * MortarSpec.Spread;
            double el = pitch + (r2 - 0.5) * 2 * MortarSpec.Spread;
            muzzle = MuzzleOf(v, az, el);
            return new MortarShell
            {
                X = muzzle.O.X, Y = muzzle.O.Y, Z = muzzle.O.Z,
                Vx = muzzle.D.X * MortarSpec.Velocity, Vy = muzzle.D.Y * MortarSpec.Velocity, Vz = muzzle.D.Z * MortarSpec.Velocity,
                Age = 0, From = vid, Whistled = false,
            };
        }

        /// <summary>
        /// Một nhịp bay của quả đạn, chia thành bước ≤ 0,05 s. Dò khối, địa hình, cây, xe, người theo đường từng bước;
        /// trúng thì nổ (trước đó xe trúng thẳng bị tính sát thương ở bên gọi), tiếng rít khi rơi trong MortarSpec.Whistle giây.
        /// TS: stepShell, server emplacements.ts 186-251.
        /// </summary>
        public static MortarStep StepShell(MortarShell sh, double dt, MortarWorld w)
        {
            int n = Math.Max(1, (int)Math.Ceiling(dt / 0.05));
            double h = dt / n;
            bool hasWhistle = false;
            double wx = 0, wy = 0, wz = 0, wt = 0;
            for (int k = 0; k < n; k++)
            {
                sh.Age += h;
                if (sh.Age > MortarSpec.MaxFlight) return new MortarStep(MortarStatus.Gone, hasWhistle, wx, wy, wz, wt, 0, 0, 0, "");
                var a = new V3(sh.X, sh.Y, sh.Z);
                var b = new V3(sh.X + sh.Vx * h, sh.Y + sh.Vy * h - 0.5 * G * h * h, sh.Z + sh.Vz * h);
                sh.Vy -= G * h;
                double len = JsMath.Hypot(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
                if (len == 0) len = 1e-6;
                var cd = new V3((b.X - a.X) / len, (b.Y - a.Y) / len, (b.Z - a.Z) / len);
                double t = Math.Min(Boxes.RaycastBoxes(w.Index, a, cd, len, true), Math.Min(VehicleRays.RaycastTerrain(w.Terrain, a, cd, len), w.Trunks(a, cd, len)));
                // Rơi xuống biển: nổ trên mặt nước.
                if (b.Y < 0 && cd.Y < 0) t = Math.Min(t, Math.Max(0, -a.Y / cd.Y));
                string direct = "";
                foreach (var (vid, v) in w.Vehicles)
                {
                    if (vid == sh.From && sh.Age < 1) continue;
                    if (Math.Abs(v.X - a.X) + Math.Abs(v.Z - a.Z) > len + 12) continue;
                    VehicleHit? hv = VehicleArmor.RayVehicle(v, a, cd, len);
                    if (hv.HasValue && hv.Value.T < t)
                    {
                        t = hv.Value.T;
                        direct = vid;
                    }
                }
                double tb = w.BodyT(a, cd, len);
                if (tb < t)
                {
                    t = tb;
                    direct = "";
                }
                if (t < len)
                {
                    double back = Math.Min(t, 0.25);
                    double x = a.X + cd.X * (t - back);
                    double y = a.Y + cd.Y * (t - back);
                    double z = a.Z + cd.Z * (t - back);
                    return new MortarStep(MortarStatus.Exploded, hasWhistle, wx, wy, wz, wt, x, y + 0.2, z, direct);
                }
                sh.X = b.X;
                sh.Y = b.Y;
                sh.Z = b.Z;
                if (!sh.Whistled && sh.Vy < 0)
                {
                    // Sắp rơi: tính chỗ chạm đất dự đoán, báo tiếng rít nếu còn đủ gần.
                    double ground = Math.Max(0, w.Terrain.HeightAt(sh.X, sh.Z));
                    double tg = (sh.Vy + Math.Sqrt(Math.Max(0, sh.Vy * sh.Vy + 2 * G * (sh.Y - ground)))) / G;
                    if (tg < MortarSpec.Whistle)
                    {
                        sh.Whistled = true;
                        hasWhistle = true;
                        wx = sh.X + sh.Vx * tg;
                        wy = ground;
                        wz = sh.Z + sh.Vz * tg;
                        wt = tg;
                    }
                }
            }
            return new MortarStep(MortarStatus.Flying, hasWhistle, wx, wy, wz, wt, 0, 0, 0, "");
        }
    }
}
