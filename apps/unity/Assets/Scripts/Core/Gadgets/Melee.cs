// Dao (cận chiến): client chọn người bị đâm (Shooter.tsx dòng 457–469) và server kiểm tra lại
// (BattleRoom.ts melee, dòng 1721–1749). Đâm từ sau lưng nhân đôi sát thương. Hàm thuần.
using System;
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Core.Protocol;

namespace TenTides.Core.Gadgets
{
    public static class Melee
    {
        // MELEE {range 2.4, damage 50, backstab 2, cooldown 0.7} (battleItems.ts dòng 489)
        public const double Range = 2.4;
        public const double Damage = 50;
        public const double Backstab = 2;
        public const double Cooldown = 0.7;

        /// <summary>Server bỏ qua lệnh đâm nếu chưa đủ 85% thời gian hồi (BattleRoom.ts dòng 1725).</summary>
        public const double ServerCooldownFactor = 0.85;

        /// <summary>Thông điệp melee gửi server: target bỏ đi khi rỗng (Shooter.tsx dòng 466).</summary>
        public static MeleeMessage Message(double yaw, string target) =>
            new MeleeMessage { yaw = yaw, target = string.IsNullOrEmpty(target) ? null : target };

        /// <summary>Người có thể bị đâm (candidate của ClientPick).</summary>
        public struct Body
        {
            public string Id;
            public double X, Y, Z;
            public bool Enemy;
            public Body(string id, double x, double y, double z, bool enemy) { Id = id; X = x; Y = y; Z = z; Enemy = enemy; }
        }

        /// <summary>
        /// Máy mình chọn người gần nhất trong tầm với, phía trước mặt (fx, fz = (−sin yaw, −cos yaw) theo góc camera),
        /// lệch độ cao dưới 1,6 m. Trả về id, hay "" nếu không có ai.
        /// </summary>
        public static string ClientPick(IEnumerable<Body> bodies, V3 local, double fx, double fz)
        {
            string target = "";
            double best = Range;
            foreach (var b in bodies)
            {
                if (!b.Enemy) continue;
                double dx = b.X - local.X;
                double dz = b.Z - local.Z;
                double d = JsMath.Hypot(dx, dz);
                if (d > best || Math.Abs(b.Y - local.Y) > 1.6) continue;
                if (d > 0.6 && (dx * fx + dz * fz) / d < 0.45) continue;
                best = d;
                target = b.Id;
            }
            return target;
        }

        /// <summary>Server: lệnh đâm có bị bỏ qua vì hồi chiêu không (now, last tính bằng ms).</summary>
        public static bool CooldownPassed(double nowMs, double lastMs) => !(nowMs - lastMs < Cooldown * 1000 * ServerCooldownFactor);

        /// <summary>
        /// Server kiểm tra trúng đâm (BattleRoom.melee): người bị đâm trong Range + 0,4 m, lệch độ cao dưới 1,6 m, phía trước
        /// mặt (dot ≥ 0,35), không có tường chắn; trả về sát thương đã nhân (×2 nếu người bị đâm quay lưng). Null nếu bỏ.
        /// attacker là chân người đâm (mắt cao hơn 1,3 m); target, targetRotY là người bị đâm; yaw là góc camera người đâm.
        /// </summary>
        public static double? ServerDamage(V3 attacker, double yaw, V3 target, double targetRotY, BoxIndex index)
        {
            double dx = target.X - attacker.X;
            double dz = target.Z - attacker.Z;
            double d = JsMath.Hypot(dx, dz);
            if (d > Range + 0.4 || Math.Abs(target.Y - attacker.Y) > 1.6) return null;
            double fx = -Math.Sin(yaw);
            double fz = -Math.Cos(yaw);
            if (d > 0.6 && (dx * fx + dz * fz) / d < 0.35) return null;
            double dd = d == 0 ? 1 : d;
            var eye = new V3(attacker.X, attacker.Y + 1.3, attacker.Z);
            var dir = new V3(dx / dd, (target.Y - attacker.Y) / dd, dz / dd);
            if (d > 0.5 && Boxes.RaycastBoxes(index, eye, dir, d) < d - 0.2) return null;
            // Người bị đâm quay lưng lại (mặt họ cùng hướng với hướng đâm) thì là đâm lén.
            bool back = Math.Sin(targetRotY) * dir.X + Math.Cos(targetRotY) * dir.Z > 0.5;
            return Damage * (back ? Backstab : 1);
        }
    }
}
