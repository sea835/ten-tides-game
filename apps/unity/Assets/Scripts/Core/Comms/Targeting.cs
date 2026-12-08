// Chọn đích cho dấu trên máy mình: địch đứng trên tia (enemyAlong, dùng lại Gadgets.Spot.EnemyAlong), đồ dưới đất
// (lootAlong), xe tăng trống của đội (emptyTankAlong), và dò tia đặt dấu (CommsWorld.probe).
// TS: apps/client/src/game/battle/comms.ts dòng 186–268; CommsWorld.tsx dòng 89–117.
using System;
using System.Collections.Generic;
using TenTides.Core.Gadgets;
using TenTides.Core.Protocol;

namespace TenTides.Core.Comms
{
    public static class Targeting
    {
        /// <summary>
        /// Địch đứng trên đường ngắm (comms.ts dòng 190–222): người sống khác đội (thân trụ: tâm y+1,0; 0,8 ngồi; 0,35 nằm;
        /// bán kính 0,75, nằm 0,7), rồi xe có người lái địch (tâm y+1,3, bán kính 3). Trả về id người, hay "".
        /// </summary>
        public static string EnemyAlong(CommsState s, string me, V3 o, V3 d, double maxT)
        {
            string myTeam = s.Player(me)?.Team ?? "";
            var spheres = new List<Spot.Sphere>();
            foreach (var b in s.Players)
            {
                if (b.Id == me || !b.Alive || (myTeam != "" && b.Team == myTeam)) continue;
                double cy = b.Y + (b.Prone ? 0.35 : b.Crouch ? 0.8 : 1.0);
                spheres.Add(new Spot.Sphere(b.Id, new V3(b.X, cy, b.Z), b.Prone ? 0.7 : 0.75));
            }
            foreach (var v in s.Vehicles)
            {
                if (v.Hp <= 0 || v.Driver == "" || v.Driver == me) continue;
                var driver = s.Player(v.Driver);
                if (driver == null || (myTeam != "" && driver.Team == myTeam)) continue;
                spheres.Add(new Spot.Sphere(v.Driver, new V3(v.X, v.Y + 1.3, v.Z), 3));
            }
            return Spot.EnemyAlong(spheres, o, d, maxT);
        }

        /// <summary>
        /// Đồ dưới đất nằm dọc tia (comms.ts dòng 227–246): trong maxT và không xa quá 60 m; bán kính 0,7 + 0,012·t, tâm
        /// hạ 0,15 m. Trả về khoá món gần nhất, hay "".
        /// </summary>
        public static string LootAlong(CommsState s, V3 o, V3 d, double maxT)
        {
            string best = "";
            double bestT = Math.Min(maxT, 60);
            foreach (var g in s.GroundItems)
            {
                double cx = g.X - o.X;
                double cy = g.Y + 0.15 - o.Y;
                double cz = g.Z - o.Z;
                double t = cx * d.X + cy * d.Y + cz * d.Z;
                if (t <= 0 || t >= bestT) continue;
                double px = d.X * t - cx;
                double py = d.Y * t - cy;
                double pz = d.Z * t - cz;
                double r = 0.7 + t * 0.012;
                if (px * px + py * py + pz * pz < r * r)
                {
                    best = g.Key;
                    bestT = t;
                }
            }
            return best;
        }

        /// <summary>
        /// Xe tăng trống (không người lái, của đội `team` hay chưa của ai) nằm dọc tia (comms.ts dòng 249–268): tâm y+1,2,
        /// bán kính 3,6. Trả về id xe, hay "".
        /// </summary>
        public static string EmptyTankAlong(CommsState s, string team, V3 o, V3 d, double maxT)
        {
            string best = "";
            double bestT = maxT;
            foreach (var v in s.Vehicles)
            {
                if (v.Hp <= 0 || v.Driver != "" || (v.Team != "" && v.Team != team)) continue;
                double cx = v.X - o.X;
                double cy = v.Y + 1.2 - o.Y;
                double cz = v.Z - o.Z;
                double t = cx * d.X + cy * d.Y + cz * d.Z;
                if (t <= 0 || t >= bestT) continue;
                double px = d.X * t - cx;
                double py = d.Y * t - cy;
                double pz = d.Z * t - cz;
                if (px * px + py * py + pz * pz < 3.6 * 3.6)
                {
                    best = v.Id;
                    bestT = t;
                }
            }
            return best;
        }

        /// <summary>
        /// Dò tia đặt dấu từ camera (CommsWorld.tsx dòng 90–117). `physicsT`: khoảng cách trúng vật lý, null nếu không trúng.
        /// Không trúng thì lấy điểm đất dọc tia (bước 2 m tới 400 m), không thì 150 m. Ưu tiên: địch (tia tới t + 1,5),
        /// đồ dưới đất (cùng tia), chỗ trống. Gốc tia lùi 6 m khi ngồi xe tăng, 0,3 m khi đi bộ.
        /// </summary>
        public static PingMessage Probe(CommsState s, string me, V3 cam, V3 dir, bool inVehicle, double? physicsT, Func<double, double, double> heightAt)
        {
            double skip = inVehicle ? 6 : 0.3;
            double ox = cam.X + dir.X * skip;
            double oy = cam.Y + dir.Y * skip;
            double oz = cam.Z + dir.Z * skip;
            double t;
            if (physicsT.HasValue) t = physicsT.Value;
            else
            {
                t = 150;
                for (double st = 2; st < CommsRules.PingRange; st += 2)
                {
                    if (oy + dir.Y * st < heightAt(ox + dir.X * st, oz + dir.Z * st))
                    {
                        t = st;
                        break;
                    }
                }
            }
            var origin = new V3(ox, oy, oz);
            string target = EnemyAlong(s, me, origin, dir, t + 1.5);
            if (target != "")
            {
                var p = s.Player(target);
                if (p != null) return new PingMessage { kind = "enemy", target = target, x = p.X, y = p.Y, z = p.Z };
            }
            string item = LootAlong(s, origin, dir, t + 1.5);
            var g = item != "" ? s.Ground(item) : null;
            if (g != null) return new PingMessage { kind = "loot", item = item, x = g.X, y = g.Y, z = g.Z };
            return new PingMessage { kind = "spot", x = ox + dir.X * t, y = oy + dir.Y * t, z = oz + dir.Z * t };
        }
    }

    /// <summary>
    /// Ô dấu trên màn hình (CommsWorld.tsx dòng 26–27, 46–67): phần toạ độ chuẩn (NDC) sau phép chiếu. Dấu ở sau lưng hay
    /// ngoài khung thì nép vào mép và mũi tên quay về phía dấu. Phép chiếu ma trận và pixel vẽ thuộc về lớp hiển thị.
    /// </summary>
    public static class MarkerScreen
    {
        public const double EdgeX = 0.93;
        public const double EdgeY = 0.86;

        /// <summary>Kẹp (nx, ny) vào mép (`behind`: dấu ở sau lưng camera, lật lại trước khi kẹp). Trả về toạ độ mới, cờ mép, và góc mũi tên (rad).</summary>
        public static (double Nx, double Ny, bool Edge, double ArrowRad) Clamp(double nx, double ny, bool behind)
        {
            if (behind)
            {
                nx = -nx;
                ny = -ny;
            }
            double over = Math.Max(Math.Abs(nx) / EdgeX, Math.Abs(ny) / EdgeY);
            bool edge = behind || over > 1;
            double arrow = 0;
            if (edge)
            {
                double k = 1 / Math.Max(over, 1e-3);
                nx *= k;
                ny *= k;
                arrow = Math.Atan2(-ny, nx);
            }
            return (nx, ny, edge, arrow);
        }

        /// <summary>Toạ độ pixel của ô trên màn hình (CommsWorld.tsx dòng 60): gốc trên trái.</summary>
        public static (double Px, double Py) ToPixels(double nx, double ny, double width, double height) =>
            (((nx + 1) / 2) * width, ((1 - ny) / 2) * height);

        /// <summary>Số mét ghi dưới ô (CommsWorld.tsx dòng 62): làm tròn nửa lên như Math.round của JS.</summary>
        public static double DistanceLabel(double x, double y, double z, double lx, double ly, double lz) =>
            JsMath.Round(JsMath.Hypot(x - lx, y - ly, z - lz));
    }
}
