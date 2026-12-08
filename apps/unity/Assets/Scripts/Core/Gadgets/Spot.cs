// Ống nhòm đánh dấu và bắn lựu M203 (phía máy mình và server): client gadgets.ts gadgetFrame (dòng 74–160),
// server gadgets.ts spot/canSee/launch (dòng 225–234, 244–296). Hàm thuần: tia và va chạm do lớp gọi cung cấp.
using System;
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Combat;

namespace TenTides.Core.Gadgets
{
    public static class Spot
    {
        /// <summary>Mắt người nhìn: cao theo tư thế (prone 0,35; crouch 1,1; đứng 1,55) (canSee, gadgets.ts dòng 277–296).</summary>
        public static V3 Eye(double x, double y, double z, bool prone, bool crouching) =>
            new V3(x, y + (prone ? 0.35 : crouching ? 1.1 : 1.55), z);

        /// <summary>Điểm đánh dấu trên người địch (spot, gadgets.ts dòng 244–275): prone 0,3; crouch 0,8; đứng 1,2 (dấu nằm dưới 1,2 m).</summary>
        public static double TargetY(double y, bool prone, bool crouching) => y + (prone ? 0.3 : crouching ? 0.8 : 1.2);

        /// <summary>Điểm đánh dấu xe địch: nóc thân, cao 1,4 m (spot, gadgets.ts dòng 244–275).</summary>
        public const double VehicleSpotY = 1.4;

        /// <summary>
        /// Người nhìn thấy điểm `target` không (canSee): trong tầm ống nhòm (420 m), không vật chắn. blocked(gốc, hướng, quãng)
        /// trả true nếu có khối, đồi, thân cây chắn trước mục tiêu. Tia dừng cách mục tiêu 0,6 m.
        /// </summary>
        public static bool CanSee(V3 eye, V3 target, double range, Func<V3, V3, double, bool> blocked)
        {
            double dx = target.X - eye.X;
            double dy = target.Y - eye.Y;
            double dz = target.Z - eye.Z;
            double len = JsMath.Hypot(dx, dy, dz);
            if (len > range) return false;
            if (len < 0.5) return true;
            var dir = new V3(dx / len, dy / len, dz / len);
            return !blocked(eye, dir, len - 0.6);
        }

        /// <summary>Kiểm tra mục tiêu người (spot, gadgets.ts dòng 244–275): địch, còn sống, không phải mình.</summary>
        public static bool PlayerTargetOk(bool self, bool alive, bool hostile) => !self && alive && hostile;

        /// <summary>Kiểm tra mục tiêu xe (spot, gadgets.ts dòng 244–275): xe còn máu; có người lái thì người đó phải là địch, không thì xe phe kia (hoặc không ai).</summary>
        public static bool VehicleTargetOk(double hp, bool hasDriver, bool driverHostile, string vehicleTeam, string myTeam)
        {
            if (hp <= 0) return false;
            if (hasDriver) return driverHostile;
            return !string.IsNullOrEmpty(vehicleTeam) && vehicleTeam != myTeam;
        }

        /// <summary>Địch theo phe (hostile): không có phe, hoặc khác phe.</summary>
        public static bool Hostile(string aTeam, string bTeam) => string.IsNullOrEmpty(aTeam) || aTeam != bTeam;

        public struct Sphere
        {
            public string Id;
            public V3 C;
            public double R;
            public Sphere(string id, V3 c, double r) { Id = id; C = c; R = r; }
        }

        /// <summary>
        /// Địch đứng trên đường ngắm ở đâu (enemyAlong, client comms.ts dòng 190–220): quả cầu gần nhất trên tia, nới theo
        /// khoảng cách (r + 0,006·t). Trả về id, hay "" nếu không trúng trước maxT. Quả cầu ở sau gốc (t ≤ 0) bị bỏ.
        /// </summary>
        public static string EnemyAlong(IEnumerable<Sphere> targets, V3 o, V3 d, double maxT)
        {
            string best = "";
            double bestT = maxT;
            foreach (var s in targets)
            {
                double t = (s.C.X - o.X) * d.X + (s.C.Y - o.Y) * d.Y + (s.C.Z - o.Z) * d.Z;
                if (t <= 0 || t >= bestT) continue;
                double px = o.X + d.X * t - s.C.X;
                double py = o.Y + d.Y * t - s.C.Y;
                double pz = o.Z + d.Z * t - s.C.Z;
                double rr = s.R + t * 0.006;
                if (px * px + py * py + pz * pz < rr * rr)
                {
                    best = s.Id;
                    bestT = t;
                }
            }
            return best;
        }

        /// <summary>
        /// M203 phía máy mình (client gadgets.ts dòng 112–130): bắn từ trước ngực tới điểm đang nhắm (hit: khoảng cách tới khối
        /// trúng, null nếu không; 80 m nếu trống), ngóc nòng bù độ rơi theo cự ly. Trả về (điểm xuất phát, hướng d) gửi server:
        /// d = (dx, tan(pitch), dz) chưa chuẩn hoá.
        /// </summary>
        public static (V3 O, V3 D) M203Aim(V3 cam, V3 dir, double? hitT, V3 local, bool prone, bool crouching)
        {
            double t = hitT.HasValue ? hitT.Value + 0.4 : 80;
            double px = cam.X + dir.X * t;
            double py = cam.Y + dir.Y * t;
            double pz = cam.Z + dir.Z * t;
            var o = new V3(local.X + dir.X * 0.6, local.Y + (prone ? 0.35 : crouching ? 1.05 : 1.45), local.Z + dir.Z * 0.6);
            double dx = px - o.X;
            double dy = py - o.Y;
            double dz = pz - o.Z;
            double dist = JsMath.Hypot(dx, dy, dz);
            if (dist == 0 || double.IsNaN(dist)) dist = 1;
            double flat = JsMath.Hypot(dx, dz);
            if (flat == 0 || double.IsNaN(flat)) flat = 1;
            double v = GadgetConst.M203Velocity;
            double lift = Math.Atan((0.5 * BulletPhysics.BulletGravity * Math.Min(90, Math.Max(4, dist))) / (v * v));
            double pitch = Math.Atan2(dy, flat) + lift;
            return (o, new V3(dx / flat, Math.Tan(pitch), dz / flat));
        }

        /// <summary>
        /// Server nhận M203 (gadgets.ts launch, dòng 225–234): đầu nòng sát người bắn (ngang 4 m, cao từ −1 đến +3 m), hướng
        /// khác không. Trả về hướng chuẩn hoá, hay null nếu bỏ.
        /// </summary>
        public static V3? M203LaunchDir(V3 o, V3 d, double px, double py, double pz)
        {
            if (JsMath.Hypot(o.X - px, o.Z - pz) > 4 || o.Y < py - 1 || o.Y > py + 3) return null;
            double l = JsMath.Hypot(d.X, d.Y, d.Z);
            if (l < 1e-6) return null;
            return new V3(d.X / l, d.Y / l, d.Z / l);
        }
    }
}
