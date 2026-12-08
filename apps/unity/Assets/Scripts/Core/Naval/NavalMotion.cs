// Chuyển động hải chiến: một bước lái tàu, tàu mắc cạn, tên lửa / ngư lôi / máy bay (TS: packages/content/src/naval.ts
// 426-535). Hàm thuần, không RNG; địa hình lấy qua ITerrain (heightAt giải tích, xem MapGen/NavalMap.cs).
using System;
using TenTides.Core.MapGen;

namespace TenTides.Core.Naval
{
    /// <summary>Tư thế và tốc độ tàu (TS: ShipMotion naval.ts 426-429).</summary>
    public readonly struct ShipMotion
    {
        public readonly ShipPose Pose;
        public readonly double Speed;
        public ShipMotion(ShipPose pose, double speed) { Pose = pose; Speed = speed; }
    }

    /// <summary>Tư thế đơn vị bay / chạy (TS: UnitPose naval.ts 469-480). YawRate, PitchRate chỉ máy bay dùng (mặc định 0).</summary>
    public readonly struct UnitPose
    {
        public readonly double X, Y, Z, Yaw, Pitch, Roll, Speed, YawRate, PitchRate;
        public UnitPose(double x, double y, double z, double yaw, double pitch, double roll, double speed, double yawRate = 0, double pitchRate = 0)
        {
            X = x; Y = y; Z = z; Yaw = yaw; Pitch = pitch; Roll = roll; Speed = speed; YawRate = yawRate; PitchRate = pitchRate;
        }
    }

    public static class NavalMotion
    {
        /// <summary>
        /// Một bước lái tàu (TS: shipStep naval.ts 436-446). `throttle` −1…1 (âm là lùi), `rudder` −1…1 (dương bẻ sang phải).
        /// `drive`: máy hỏng thì yếu đi; `steer`: cầu chỉ huy hỏng thì bẻ lái yếu. `blocked(x, z, rotY)`: mắc cạn / đâm.
        /// </summary>
        public static ShipMotion ShipStep(ShipClass cls, ShipMotion m, double throttle, double rudder, double dt, double drive = 1, double steer = 1, Func<double, double, double, bool> blocked = null)
        {
            double want = throttle >= 0 ? throttle * cls.Speed * drive : throttle * cls.Reverse * drive;
            double rate = cls.Accel * (NavalGeometry.JsSign(want - m.Speed) != NavalGeometry.JsSign(m.Speed) && Math.Abs(m.Speed) > 0.5 ? 1.6 : 1);
            double speed = m.Speed + Math.Max(-rate * dt, Math.Min(rate * dt, want - m.Speed));
            double grip = Math.Min(1, Math.Abs(speed) / (cls.Speed * 0.35)) * (speed < 0 ? -0.6 : 1);
            double rotY = m.Pose.RotY - rudder * cls.Turn * steer * grip * dt;
            double x = m.Pose.X + Math.Sin(rotY) * speed * dt;
            double z = m.Pose.Z + Math.Cos(rotY) * speed * dt;
            if (blocked != null && blocked(x, z, rotY))
            {
                // Đâm / mắc cạn: không tới được chỗ mới, bẻ lái giữ nguyên, bật lùi nhẹ.
                double keepRot = blocked(m.Pose.X, m.Pose.Z, rotY) ? m.Pose.RotY : rotY;
                return new ShipMotion(new ShipPose(m.Pose.X, m.Pose.Y, m.Pose.Z, keepRot), -speed * 0.2);
            }
            return new ShipMotion(new ShipPose(x, m.Pose.Y, z, rotY), speed);
        }

        /// <summary>
        /// Tàu có mắc cạn ở (x, z, rotY) không: mũi, đuôi, hai mạn chạm đáy nông hơn mớn nước, hay ra ngoài bản đồ
        /// (TS: shipAground naval.ts 449-465). `mapHalf` là nửa cạnh bản đồ (TS: map.half ?? 700).
        /// </summary>
        public static bool ShipAground(ShipClass cls, ITerrain terrain, double mapHalf, double x, double z, double rotY)
        {
            double half = mapHalf - 20;
            if (Math.Abs(x) > half || Math.Abs(z) > half) return true;
            double c = Math.Cos(rotY);
            double s = Math.Sin(rotY);
            double[][] pts =
            {
                new[] { 0, cls.Length / 2 },
                new[] { 0, -cls.Length / 2 },
                new[] { cls.Beam / 2, 0 },
                new[] { -cls.Beam / 2, 0 },
                new[] { cls.Beam / 3, cls.Length / 3 },
                new[] { -cls.Beam / 3, cls.Length / 3 },
            };
            foreach (var p in pts)
            {
                double lx = p[0], lz = p[1];
                if (terrain.HeightAt(x + c * lx + s * lz, z - s * lx + c * lz) > -cls.Draft) return true;
            }
            return false;
        }

        /// <summary>Quay dần hướng cur về want (rad), tối đa rate rad mỗi giây (TS: steerToward naval.ts 483-486).</summary>
        public static double SteerToward(double cur, double want, double rate, double dt)
        {
            double d = NavalGeometry.Wrap(want - cur);
            return cur + Math.Max(-rate * dt, Math.Min(rate * dt, d));
        }

        /// <summary>Một bước tên lửa: bay thẳng tốc độ đều, quay dần về hướng ngắm; không chúi xuống nước (TS: navalMissileStep naval.ts 489-495).</summary>
        public static UnitPose NavalMissileStep(UnitPose u, double wantYaw, double wantPitch, double dt)
        {
            double yaw = SteerToward(u.Yaw, wantYaw, NavalConst.MissileTurn, dt);
            double pitch = Math.Max(-0.9, Math.Min(0.9, SteerToward(u.Pitch, wantPitch, NavalConst.MissileTurn, dt)));
            double v = NavalWeapons.Of("missile").Speed;
            double cp = Math.Cos(pitch);
            return new UnitPose(
                u.X + Math.Sin(yaw) * cp * v * dt,
                u.Y + Math.Sin(pitch) * v * dt,
                u.Z + Math.Cos(yaw) * cp * v * dt,
                yaw, pitch, NavalGeometry.Wrap(wantYaw - u.Yaw) * 0.8, v);
        }

        /// <summary>Một bước ngư lôi (thẳng hay dẫn đường): chạy ngầm ở độ sâu cố định (TS: torpedoStep naval.ts 498-502).</summary>
        public static UnitPose TorpedoStep(UnitPose u, double wantYaw, bool guided, double dt)
        {
            double yaw = guided ? SteerToward(u.Yaw, wantYaw, NavalConst.GtorpedoTurn, dt) : u.Yaw;
            double v = guided ? NavalWeapons.Of("gtorpedo").Speed : NavalWeapons.Of("torpedo").Speed;
            return new UnitPose(u.X + Math.Sin(yaw) * v * dt, NavalConst.TorpedoDepth, u.Z + Math.Cos(yaw) * v * dt, yaw, 0, 0, v);
        }

        /// <summary>
        /// Một bước máy bay kiểu "bay theo chuột" (TS: jetStep naval.ts 508-535): mũi quay dần về hướng ngắm với quán tính,
        /// nghiêng cánh khi lượn, ga đổi tốc độ; chậm quá thì mất lực nâng, chúi xuống.
        /// </summary>
        public static UnitPose JetStep(UnitPose u, double wantYaw, double wantPitch, double throttle, double dt)
        {
            double target = Math.Max(NavalConst.JetMin, Math.Min(NavalConst.JetMax, NavalConst.JetCruise + throttle * (throttle > 0 ? NavalConst.JetMax - NavalConst.JetCruise : NavalConst.JetCruise - NavalConst.JetMin)));
            double speed = u.Speed + Math.Max(-NavalConst.JetAccel * dt, Math.Min(NavalConst.JetAccel * dt, target - u.Speed));
            double agility = 0.55 + 0.45 * Math.Min(1, speed / NavalConst.JetCruise);
            // Quán tính: tốc độ quay muốn có tỉ lệ với độ lệch, tốc độ quay thật đuổi theo nó mượt.
            double dyaw = NavalGeometry.Wrap(wantYaw - u.Yaw);
            double maxYaw = NavalConst.JetTurn * agility;
            double wantYawRate = Math.Max(-maxYaw, Math.Min(maxYaw, dyaw * 2.6));
            double yawRate = u.YawRate + (wantYawRate - u.YawRate) * (1 - Math.Exp(-dt * 4.5));
            double yaw = u.Yaw + yawRate * dt;
            double maxPitch = NavalConst.JetClimb * agility;
            double wantPitchRate = Math.Max(-maxPitch, Math.Min(maxPitch, (wantPitch - u.Pitch) * 3));
            double pitchRate = u.PitchRate + (wantPitchRate - u.PitchRate) * (1 - Math.Exp(-dt * 5.5));
            double pitch = u.Pitch + pitchRate * dt;
            if (pitch > 1 || pitch < -1.1)
            {
                pitch = Math.Max(-1.1, Math.Min(1, pitch));
                pitchRate = 0;
            }
            // Thiếu tốc: mũi chúc dần xuống. Leo dốc thì chậm lại, bổ nhào thì nhanh lên.
            if (speed < NavalConst.JetMin + 6) pitch = SteerToward(pitch, -0.5, 0.6, dt);
            speed -= Math.Sin(pitch) * 9.81 * dt * 0.6;
            // Nghiêng cánh theo vòng lượn, mượt.
            double roll = u.Roll + (Math.Max(-1.25, Math.Min(1.25, (yawRate / NavalConst.JetTurn) * 1.15)) - u.Roll) * (1 - Math.Exp(-dt * 4));
            double cp = Math.Cos(pitch);
            double y = Math.Min(NavalConst.JetCeiling, u.Y + Math.Sin(pitch) * speed * dt);
            return new UnitPose(u.X + Math.Sin(yaw) * cp * speed * dt, y, u.Z + Math.Cos(yaw) * cp * speed * dt, NavalGeometry.Wrap(yaw), pitch, roll, speed, yawRate, pitchRate);
        }
    }
}
