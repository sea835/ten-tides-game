// Luật xe phía server (và bản dự đoán của client): sát thương và máu, nổ gần xe, nhịp bắn, đứt xích / xác cháy, ghế,
// chỗ xuống xe, kiểm tra tốc độ gói move, và một nhịp não máy lái / xạ thủ máy (TS: vehicles.ts damage 578-608,
// blast 610-620, fire 504-521, gun 456-493, enter/nearestEnterable 326-372, exitSpot 255-300, move 392-429, tick 691-745,
// driveAI 632-689; emplacements.ts tickBot 343-420 phần không ngẫu nhiên). Các hàm cần ngẫu nhiên nhận số 0–1 từ ngoài.
using System;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;

namespace TenTides.Core.Vehicles
{
    public static class VehicleRules
    {
        // ------------------------------------------------------------------ máu và sát thương

        /// <summary>Máu sau khi mất `amount`: làm tròn như JS, không xuống dưới 0 (TS: damage, v.hp = max(0, round(hp − amount))).</summary>
        public static double HpAfter(double hp, double amount) => Math.Max(0, JsMath.Round(hp - amount));

        /// <summary>
        /// Bắn xe của đội mình (người bắn cùng đội, không phải chính người ngồi trên xe, không phải đấu đơn): bỏ qua. TS: damage 587.
        /// </summary>
        public static bool IgnoredFriendlyFire(bool attackerExists, string attackerTeam, string vehicleTeam, bool solo, bool attackerOnBoard)
        {
            return attackerExists && attackerTeam != "" && attackerTeam == vehicleTeam && !solo && !attackerOnBoard;
        }

        /// <summary>Đạn thường găm vào xe: sát thương = raw × bulletFactor × hệ số giáp (TS: bulletHit 499-500).</summary>
        public static double BulletDamage(double raw, double bulletFactor, double armorMult) => raw * bulletFactor * armorMult;

        /// <summary>
        /// Nổ gần xe: null nếu ngoài bán kính, không thì sát thương theo khoảng cách (điểm tâm xe cao 1,2 m, trừ 2 m vùng vỏ).
        /// TS: blast 610-620.
        /// </summary>
        public static double? BlastDamage(double vx, double vy, double vz, double x, double y, double z, double maxDamage, double radius, double blastFactor)
        {
            double d = Math.Max(0, JsMath.Hypot(vx - x, vy + 1.2 - y, vz - z) - 2);
            if (d > radius) return null;
            double k = Math.Pow(1 - d / radius, 1.2);
            return maxDamage * k * blastFactor;
        }

        /// <summary>Đạn nổ trúng thẳng vỏ xe: nảy đi (không mất máu) hoặc mất `armor × mult` (TS: hitArmor 748-758).</summary>
        public static (bool Ricochet, double Damage) ShellOnHull(string kind, ArmorFace face, double cos, double roll, double armor)
        {
            ArmorResult a = VehicleArmor.ArmorFactor(kind, face, cos, roll);
            if (a.Ricochet) return (true, 0);
            return (false, armor * a.Mult);
        }

        // ------------------------------------------------------------------ nhịp bắn

        /// <summary>Đã nạp đủ để bắn (TS: now < readyAt thì từ chối).</summary>
        public static bool FireReady(double now, double readyAt) => !(now < readyAt);

        /// <summary>Lúc nạp xong sau một phát (s giây, đổi ra ms). TS: readyAt.set(vid, now + reload·1000).</summary>
        public static double NextReady(double now, double seconds) => now + seconds * 1000;

        /// <summary>Lúc được bắn phát kế của đại liên: 0,8 chu kỳ (TS: gun, 482).</summary>
        public static double NextGunShot(double now) => now + 60000 / MountSpec.HmgRpm * 0.8;

        // ------------------------------------------------------------------ đứt xích, xác cháy

        /// <summary>Đếm ngược đứt xích / xác cháy: còn lại bao nhiêu sau dt giây (TS: tick 709-729).</summary>
        public static double Countdown(double left, double dt) => left - dt;

        /// <summary>Số hiển thị đứt xích: làm tròn lên (TS: tick, shown = ceil(now)).</summary>
        public static double TracksShown(double left) => Math.Ceiling(left);

        // ------------------------------------------------------------------ ghế

        /// <summary>Ghế trống đầu tiên (ghế lái trước), −1 nếu đầy. `taken(k)` cho biết ghế k có người (TS: freeSeat).</summary>
        public static int FreeSeat(int seats, Func<int, bool> taken)
        {
            for (int k = 0; k < seats; k++) if (!taken(k)) return k;
            return -1;
        }

        /// <summary>
        /// Xe tăng lên được không (TS: nearestEnterable, xe tăng 356-360): có người lái thì chỉ đổi chỗ với máy cùng đội;
        /// trống thì không lên xe của phe địch (trừ đấu đơn).
        /// </summary>
        public static bool TankBoardable(bool hasDriver, bool driverIsBotSameTeam, string vehicleTeam, string playerTeam, bool solo)
        {
            if (hasDriver) return driverIsBotSameTeam;
            return !(vehicleTeam != "" && playerTeam != "" && vehicleTeam != playerTeam && !solo);
        }

        /// <summary>
        /// Xe trinh sát, thuyền lên được không (TS: nearestEnterable, xe khác 361-367): cần ghế trống; có người thì chỉ
        /// lên cùng đồng đội (không đấu đơn, không phải người không đội); không ai thì không lên xe địch.
        /// </summary>
        public static bool SeatedBoardable(int freeSeat, int crewCount, bool crewAllSameTeam, bool solo, string playerTeam, string vehicleTeam)
        {
            if (freeSeat < 0) return false;
            if (crewCount > 0 && (solo || playerTeam == "" || !crewAllSameTeam)) return false;
            if (crewCount == 0 && vehicleTeam != "" && playerTeam != "" && vehicleTeam != playerTeam && !solo) return false;
            return true;
        }

        /// <summary>Đổi sang ghế `seat` (TS: switchSeat 380-383).</summary>
        public static bool SwitchSeatAllowed(int seat, int seats, bool seatTaken, int from) =>
            seat < seats && !seatTaken && from >= 0 && from != seat;

        /// <summary>
        /// Chỗ xuống xe (TS: exitSpot 255-300): thử các điểm bên hông / đầu / đuôi, điểm phải đủ thấp, không quá 2,5 m so
        /// với xe và không kẹt trong khối. Thuyền ngoài khơi nhảy xuống nước; không có chỗ thì ra phía trên xe.
        /// </summary>
        public static V3 ExitSpot(string kind, VehiclePose v, VehicleMap map)
        {
            double c = Math.Cos(v.RotY);
            double s = Math.Sin(v.RotY);
            double[] half = VehicleSpecs.Of(kind).Half;
            double hw = half[0], hh = half[1], hl = half[2];
            double shallow = kind == "tank" ? 0.3 : -1.3;
            bool boat = kind == "boat" || kind == "rhib";
            double[,] spots = boat
                ? new double[,] { { 0, hl + 1.6 }, { -1.2, hl + 1.2 }, { 1.2, hl + 1.2 }, { 0, hl + 3.5 }, { -hw - 1.3, 1.5 }, { hw + 1.3, 1.5 }, { -hw - 1.3, -1.5 }, { hw + 1.3, -1.5 } }
                : new double[,] { { -hw - 1.1, 0 }, { hw + 1.1, 0 }, { 0, -hl - 1.3 }, { 0, hl + 1.3 }, { -hw - 1.3, -hl + 0.1 }, { hw + 1.3, -hl + 0.1 } };
            for (int i = 0; i < spots.GetLength(0); i++)
            {
                double u = spots[i, 0];
                double w = spots[i, 1];
                double x = v.X + c * u + s * w;
                double z = v.Z - s * u + c * w;
                double h = VehicleFit.TankGround(map, x, z);
                if (h < shallow || Math.Abs(Math.Max(h, 0) - Math.Max(v.Y, 0)) > 2.5 || Boxes.InsideBox(map.Index, x, Math.Max(h, 0) + 0.9, z, 0.4)) continue;
                return new V3(x, h + 0.05, z);
            }
            if (boat)
            {
                double u = -hw - 1.4;
                return new V3(v.X + c * u, -0.9, v.Z - s * u);
            }
            return new V3(v.X, v.Y + hh * 2 + 0.1, v.Z);
        }

        // ------------------------------------------------------------------ gói move của người lái

        /// <summary>
        /// Gói vị trí của người lái có hợp lý không (TS: move 392-429): không vượt tốc độ xe (tank 1,8×, xe khác 1,45×,
        /// cộng 0,5 m), trong mép bản đồ 1,2×, đúng mặt đất (thuyền không lên cạn, xe trinh sát không xuống nước sâu), và
        /// xích còn lành nếu đứt thì không rời chỗ.
        /// </summary>
        public static bool MoveAllowed(string kind, double fromX, double fromZ, double toX, double toZ, double elapsedMs, double tracks, ITerrain world, double mapHalf)
        {
            double forward = VehicleSpecs.Of(kind).Forward;
            double limit = kind == "tank" ? forward * 1.8 : forward * 1.45;
            double h = world.HeightAt(toX, toZ);
            bool boat = kind == "boat" || kind == "rhib";
            bool wrongGround = boat ? h > 0.2 : kind == "jeep" ? h < -1.4 : false;
            double dist = JsMath.Hypot(toX - fromX, toZ - fromZ);
            bool reject = dist > limit * (elapsedMs / 1000) + 0.5 || JsMath.Hypot(toX, toZ) > mapHalf * 1.2 || wrongGround || (tracks > 0 && dist > 0.6);
            return !reject;
        }

        // ------------------------------------------------------------------ não máy lái (bot)

        /// <summary>
        /// Một nhịp lái của máy: đang lùi ra (backUp > 0) thì lùi và bẻ một bên; có mục tiêu thì quay về đó (steer kẹp
        /// −1…1, ga 0,1 khi lệch quá 1,1 rad, 1 khi xa hơn 25 m, không thì 0,55). Trả (ga, lái, backUp mới). TS: driveAI 636-652.
        /// </summary>
        public static (double Throttle, double Steer, double BackUp) AiSteer(double backUp, bool hasGoal, double goalX, double goalZ, VehiclePose v, double dt)
        {
            if (backUp > 0) return (-1, 0.7, backUp - dt);
            if (!hasGoal) return (0, 0, backUp);
            double dx = goalX - v.X;
            double dz = goalZ - v.Z;
            double dist = JsMath.Hypot(dx, dz);
            double want = Math.Atan2(dx, dz);
            double diff = Math.Atan2(Math.Sin(want - v.RotY), Math.Cos(want - v.RotY));
            // Góc cần quay dương (rotY phải tăng) là quay trái: steer âm.
            double steer = Math.Max(-1, Math.Min(1, -diff * 2));
            double throttle = Math.Abs(diff) > 1.1 ? 0.1 : dist > 25 ? 1 : 0.55;
            return (throttle, steer, backUp);
        }

        /// <summary>Đếm kẹt: đâm khi đang tiến và xích lành quá 1,2 s thì lùi ra 1,4 s (TS: driveAI 656-662). Trả (stuck mới, có lùi không).</summary>
        public static (double Stuck, bool BackUp) AiStuck(double stuck, bool blocked, double throttle, double tracks, double dt)
        {
            if (blocked && throttle > 0 && tracks <= 0)
            {
                stuck += dt;
                if (stuck > 1.2) return (0, true);
                return (stuck, false);
            }
            return (Math.Max(0, stuck - dt), false);
        }

        /// <summary>
        /// Tháp và nòng máy lái đuổi về mục tiêu (TS: driveAI 668-681). Trả tháp, nòng mới, và có nên bắn không
        /// (đã ngắm, cách > 8 m). `r1`, `r2` là số ngẫu nhiên bắn lệch lấy ở bên gọi (xem AiShotTurret).
        /// </summary>
        public static (double Turret, double Pitch, bool Fire, double Dist) AiAim(VehiclePose v, double turret, double pitch, bool hasTarget, V3 target, bool targetVehicle, bool prone, bool crouching, double dt)
        {
            double want = v.RotY;
            double wantPitch = 0;
            double dist = 0;
            if (hasTarget)
            {
                dist = JsMath.Hypot(target.X - v.X, target.Z - v.Z);
                want = Math.Atan2(target.X - v.X, target.Z - v.Z);
                double ty = target.Y + (targetVehicle ? 1.3 : prone ? 0.2 : crouching ? 0.7 : 1);
                wantPitch = VehicleGeometry.CannonPitch(dist - TankSpec.Barrel, ty - (v.Y + TankSpec.GunY));
            }
            double diff = Math.Atan2(Math.Sin(want - turret), Math.Cos(want - turret));
            double turn = TankSpec.TurretRate * dt;
            double newTurret = turret + Math.Max(-turn, Math.Min(turn, diff));
            double newPitch = pitch + Math.Max(-0.5 * dt, Math.Min(0.5 * dt, wantPitch - pitch));
            bool fire = hasTarget && Math.Abs(diff) < 0.03 && Math.Abs(wantPitch - newPitch) < 0.02 && dist > 8;
            return (newTurret, newPitch, fire, dist);
        }

        /// <summary>Bắn lệch theo khoảng cách của máy lái (TS: driveAI 686-687): trả (sai số phương vị, sai số nòng) với r1, r2 ∈ [0,1).</summary>
        public static (double Turret, double Pitch) AiShotError(double turret, double pitch, double dist, double r1, double r2)
        {
            double err = 0.004 + dist * 0.00012;
            return (turret + (r1 - 0.5) * 2 * err, pitch + (r2 - 0.5) * err);
        }

        /// <summary>Xạ thủ máy ở ổ đại liên: phần trăm trúng theo khoảng cách và tư thế của người bị bắn (TS: tickBot 401-402).</summary>
        public static double BotHitChance(double dist, bool prone, bool crouching, bool moving)
        {
            return Math.Max(0.06, Math.Min(0.45, 0.55 - dist / 160)) * (prone ? 0.6 : crouching ? 0.8 : 1) * (moving ? 0.8 : 1);
        }
    }
}
