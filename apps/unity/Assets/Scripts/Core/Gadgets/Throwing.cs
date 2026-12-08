// Port lựu đạn, bom khói, bom choáng và mìn: packages/content/src/battleItems.ts (THROWABLES, FRAG, SMOKE, FLASH),
// apps/server/src/battle/BattleRoom.ts (throwGrenade, tickThrown, flashbang, placeMine, mineY, tickMines) và client
// Shooter.tsx (ném: vận tốc, điểm xuất phát). Hàm thuần; phần đụng state (kit, người, xe) do lớp gọi điều khiển.
using System;
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Protocol;

namespace TenTides.Core.Gadgets
{
    public sealed class ThrowableDef
    {
        public string Id;
        public string Name;
        public int Price;
        public int Max;
    }

    /// <summary>Quả ném đang bay (Thrown trong BattleRoom.ts).</summary>
    public sealed class ThrownGrenade
    {
        public string Kind;
        public double X, Y, Z;
        public double Vx, Vy, Vz;
        public double Fuse;
        public int Bounced;
    }

    public static class Throwables
    {
        public static readonly IReadOnlyDictionary<string, ThrowableDef> All = new Dictionary<string, ThrowableDef>
        {
            ["frag"] = new ThrowableDef { Id = "frag", Name = "Lựu đạn", Price = 300, Max = 4 },
            ["smoke"] = new ThrowableDef { Id = "smoke", Name = "Bom khói", Price = 200, Max = 4 },
            ["flash"] = new ThrowableDef { Id = "flash", Name = "Bom choáng", Price = 250, Max = 3 },
            ["mine"] = new ThrowableDef { Id = "mine", Name = "Mìn", Price = 450, Max = 3 },
        };

        // FRAG {fuse 3.5, radius 8, damage 120}
        public const double FragFuse = 3.5;
        public const double FragRadius = 8;
        public const double FragDamage = 120;
        // SMOKE {fuse 2, seconds 20, radius 7}
        public const double SmokeFuse = 2;
        public const double SmokeSeconds = 20;
        public const double SmokeRadius = 7;
        // SMOKE_SIGHT {radius 6, lift 1.5}
        public const double SmokeSightRadius = 6;
        public const double SmokeSightLift = 1.5;
        // FLASH {fuse 1.6, radius 28, seconds 5}
        public const double FlashFuse = 1.6;
        public const double FlashRadius = 28;
        public const double FlashSecondsMax = 5;
        // SMOKE_CLEAR {radius 6, seconds 6}
        public const double SmokeClearRadius = 6;
        public const double SmokeClearSeconds = 6;

        /// <summary>Trọng lực quả ném (BattleRoom.ts GRAVITY, dòng 142), khác trọng lực đạn.</summary>
        public const double Gravity = 20;
        /// <summary>Vận tốc tối đa của quả ném sau khi server kẹp (throwGrenade: 24 m/s).</summary>
        public const double MaxThrowSpeed = 24;
        /// <summary>Nảy: hệ số mất đà (tường, sàn) và ma sát mặt đất (tickThrown).</summary>
        public const double BounceWallDamp = 0.4;
        public const double BounceCeilDamp = 0.35;
        public const double BounceGroundDamp = 0.3;
        public const double SlideDamp = 0.55;
        public const double RollDamp = 0.8;
        public const double BounceMinVy = 1;
        /// <summary>Khoảng hở với mặt đất / khối khi kiểm tra va chạm (pad) và số bước con mỗi khung.</summary>
        public const double Pad = 0.08;
        public const int Steps = 3;

        public static double FuseOf(string kind) => kind == "frag" ? FragFuse : kind == "flash" ? FlashFuse : SmokeFuse;

        /// <summary>
        /// Vị trí và vận tốc ném phía máy mình (Shooter.tsx dòng 654–655): mắt lệch xuống khi ném thấp tay, bay theo hướng
        /// nhìn. Trả về (điểm xuất phát, vận tốc) trước khi server kẹp.
        /// </summary>
        public static (V3 O, V3 V) ClientThrow(V3 local, V3 fwd, bool underhand)
        {
            var o = new V3(local.X, local.Y + (underhand ? 1.0 : 1.5), local.Z) + fwd * 0.5;
            var v = fwd * (underhand ? 8 : 17) + new V3(0, underhand ? 2 : 3.5, 0);
            return (o, v);
        }

        /// <summary>Server nhận ném (throwGrenade): điểm xuất phát trong 3 m theo ngang, lệch độ cao so với chân không quá 1,5 m quanh 1,4 m.</summary>
        public static bool PlaceOk(double px, double py, double pz, V3 o) =>
            !(JsMath.Hypot(o.X - px, o.Z - pz) > 3) && !(Math.Abs(o.Y - py - 1.4) > 1.5);

        /// <summary>Kẹp vận tốc ném tới 24 m/s (k = 24/speed nếu nhanh hơn). Trả về vận tốc đã kẹp.</summary>
        public static V3 ClampSpeed(V3 v)
        {
            double speed = JsMath.Hypot(v.X, v.Y, v.Z);
            double k = speed > MaxThrowSpeed ? MaxThrowSpeed / speed : 1;
            return v * k;
        }

        /// <summary>Tạo quả ném từ điểm xuất phát và vận tốc (đã qua PlaceOk). Vận tốc kẹp theo ClampSpeed.</summary>
        /// <summary>Thông điệp battleThrow gửi server (Shooter.tsx dòng 657: kind, o, v).</summary>
        public static BattleThrowMessage Message(string kind, V3 o, V3 v) =>
            new BattleThrowMessage { kind = kind, o = new[] { o.X, o.Y, o.Z }, v = new[] { v.X, v.Y, v.Z } };

        public static ThrownGrenade Create(string kind, V3 o, V3 v)
        {
            V3 c = ClampSpeed(v);
            return new ThrownGrenade { Kind = kind, X = o.X, Y = o.Y, Z = o.Z, Vx = c.X, Vy = c.Y, Vz = c.Z, Fuse = FuseOf(kind), Bounced = 0 };
        }

        /// <summary>
        /// Một khung của quả ném (tickThrown): đếm giảm ngòi, rồi tích phân ba bước con. Va khối (insideBox, pad 0,08) thì nảy
        /// (trần đảo chiều đứng, tường đảo ngang); chạm đất thì nảy nhẹ và trượt. Trả về true nếu còn sống (ngòi > 0).
        /// </summary>
        public static bool Tick(ThrownGrenade g, double dt, Func<double, double, double, double, bool> insideBox, Func<double, double, double> heightAt)
        {
            g.Fuse -= dt;
            for (int k = 0; k < Steps; k++)
            {
                double h = dt / Steps;
                g.Vy -= Gravity * h;
                double nx = g.X + g.Vx * h;
                double ny = g.Y + g.Vy * h;
                double nz = g.Z + g.Vz * h;
                if (insideBox(nx, ny, nz, Pad))
                {
                    // Chạm tường, sàn: nảy ngược, mất đà.
                    bool ceil = insideBox(g.X, ny, g.Z, Pad);
                    if (ceil) g.Vy = -g.Vy * BounceCeilDamp;
                    else
                    {
                        g.Vx = -g.Vx * BounceWallDamp;
                        g.Vz = -g.Vz * BounceWallDamp;
                    }
                    g.Vx *= RollDamp;
                    g.Vz *= RollDamp;
                    g.Bounced++;
                    continue;
                }
                double ground = heightAt(nx, nz);
                if (ny < ground + Pad)
                {
                    g.X = nx;
                    g.Z = nz;
                    g.Y = ground + Pad;
                    g.Vy = Math.Abs(g.Vy) * BounceGroundDamp;
                    g.Vx *= SlideDamp;
                    g.Vz *= SlideDamp;
                    if (g.Vy < BounceMinVy) g.Vy = 0;
                    g.Bounced++;
                    continue;
                }
                g.X = nx;
                g.Y = ny;
                g.Z = nz;
            }
            return g.Fuse > 0;
        }

        /// <summary>
        /// Loá của bom choáng với một người (flashbang): nổ trong FlashRadius, nhìn thẳng vào thì lâu, quay lưng thì thoáng.
        /// Trả về số giây loá (0 nếu không đáng kể, ≤ 0,3). Người nhìn được chỗ nổ (không tường) là việc của lớp gọi.
        /// rotY: góc quay thân; aimPitch: góc ngẩng nòng; eyeY: độ cao mắt.
        /// </summary>
        public static double FlashSeconds(V3 blast, double px, double eyeY, double pz, double rotY, double aimPitch)
        {
            double dx = px - blast.X;
            double dy = eyeY - blast.Y;
            double dz = pz - blast.Z;
            double d = JsMath.Hypot(dx, dy, dz);
            if (d > FlashRadius) return 0;
            double dd = d == 0 ? 1 : d;
            double d0 = dx / dd, d1 = dy / dd, d2 = dz / dd;
            double cp = Math.Cos(aimPitch);
            double look = Math.Sin(rotY) * cp * -d0 + Math.Sin(aimPitch) * -d1 + Math.Cos(rotY) * cp * -d2;
            double facing = 0.2 + 0.8 * Math.Max(0, look);
            double near = Math.Pow(1 - d / FlashRadius, 0.6);
            double seconds = FlashSecondsMax * near * facing;
            return seconds > 0.3 ? seconds : 0;
        }
    }

    public static class Mines
    {
        // MINE {trigger 1.2, arm 2, radius 5, damage 150}
        public const double FootTrigger = 1.2;
        public const double MineArm = 2;
        public const double MineRadius = 5;
        public const double MineDamage = 150;
        /// <summary>Mìn thường nổ khi xe cách dưới 2,6 m (tickMines, dòng 1945); mìn chống tăng cùng ngưỡng (AT_MINE.trigger).</summary>
        public const double VehicleTrigger = 2.6;
        /// <summary>Mìn chống tăng nổ: xe trong trigger + 1,5 m nhận sát thương xe (gadgets.ts atBlast).</summary>
        public const double AtBlastVehicleReach = 1.5;

        /// <summary>
        /// Mặt sàn để cài mìn (mineY): null khi đang nhảy, rơi, trượt trên không (mìn lơ lửng sẽ không bao giờ bị giẫm).
        /// floorBelow là hàm sàn của bản đồ (floorBelow(map, x, yTop, z)).
        /// </summary>
        public static double? MineY(double x, double y, double z, Func<double, double, double, double> floorBelow)
        {
            double floor = floorBelow(x, y + 0.6, z);
            return y - floor > 0.6 ? (double?)null : floor;
        }

        /// <summary>Đếm giảm lúc chưa kích hoạt: true khi đã sẵn sàng (armIn ≤ 0). Đúng thứ tự của tickMines.</summary>
        public static bool Armed(ref double armIn, double dt)
        {
            if (armIn > 0)
            {
                armIn -= dt;
                return false;
            }
            return true;
        }

        /// <summary>Xe có kích mìn không (tickMines, dòng 1942–1945). Mìn chống tăng bỏ qua xe phe mình (owner có team).</summary>
        public static bool VehicleTriggers(bool at, double mx, double mz, bool vehicleAlive, bool vehicleMoving, string vehicleDriver, string vehicleTeam, string owner, string ownerTeam, double vx, double vz)
        {
            if (!vehicleAlive || vehicleDriver == owner || !vehicleMoving) return false;
            if (at && !string.IsNullOrEmpty(ownerTeam) && vehicleTeam == ownerTeam) return false;
            return JsMath.Hypot(vx - mx, vz - mz) < VehicleTrigger;
        }

        /// <summary>Người đi bộ kích mìn thường: không phải mìn chống tăng (mìn AT chỉ nổ dưới xe), không phải chủ mìn, lệch ngang dưới 1,2 m, lệch cao dưới 1,2 m.</summary>
        public static bool FootTriggers(bool at, bool isOwner, double mx, double my, double mz, double px, double py, double pz)
        {
            if (at || isOwner) return false;
            if (Math.Abs(px - mx) >= FootTrigger || Math.Abs(pz - mz) >= FootTrigger) return false;
            return JsMath.Hypot(px - mx, pz - mz) < FootTrigger && Math.Abs(py - my) < 1.2;
        }

        /// <summary>Thời gian ngòi sau khi bị kích: 0,2 s với xe, 0,35 s với người (tickMines).</summary>
        public static double ClickFuse(bool vehicle) => vehicle ? 0.2 : 0.35;
    }
}
