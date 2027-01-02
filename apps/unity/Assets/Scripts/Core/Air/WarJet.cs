// Máy bay phản lực chiến trường (TS: packages/content/src/warJet.ts). Bay bằng NavalMotion.JetStep; gốc toạ độ ở đáy bánh.
// Đổi UnitPose → VehicleState / vehicleMove: rotY = Yaw, tilt = −Pitch, roll = −Roll. Toạ độ web như mọi Core.
using System;
using System.Collections.Generic;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;
using TenTides.Core.Naval;
using TenTides.Core.Vehicles;

namespace TenTides.Core.Air
{
    public static class WarJetSpec
    {
        public const double Hp = 700;
        public static readonly double[] Half = { 1.2, 1.0, 7.2 };
        public const double Enter = 6, BulletFactor = 0.25, BlastFactor = 0.8;
        public const double PitchMax = 1, RollMax = 1.25, Ceiling = 260;
        public const double Warn = 800, Airspace = 900, HardLimit = 1000;
        public const double LiftSpeed = 50, Respawn = 120;
        public const int Bombs = 2, Missiles = 2, Flares = 2;
        public const double CannonGap = 0.08, CannonDamage = 18, CannonRange = 700, CannonSpread = 0.006, CannonOverheat = 2.5, CannonCooldown = 3;
        public const double RollAccel = 14, RollBrake = 20, RollCoast = 2, RollTurn = 0.6;
        public const double EntryRange = 650, EntryAlt = 120, EntrySpeed = 80;
    }

    public static class WarJet
    {
        private static double Clamp(double v, double a, double b) => Math.Max(a, Math.Min(b, v));

        public static UnitPose Step(UnitPose pose, double wantYaw, double wantPitch, double throttle, double dt)
        {
            const double max = WarJetSpec.PitchMax;
            UnitPose n = NavalMotion.JetStep(pose, wantYaw, Clamp(wantPitch, -max, max), throttle, dt);
            // JetStep coi dưới 54 m/s là thiếu tốc: ở 50–54 m/s sẽ dúi mũi xuống đường băng.
            bool lifting = throttle > 0 && pose.Speed >= WarJetSpec.LiftSpeed && wantPitch > pose.Pitch;
            double pitch = Clamp(lifting ? Math.Max(n.Pitch, pose.Pitch) : n.Pitch, -max, max);
            double pitchRate = n.PitchRate;
            double y = pose.Y + Math.Sin(pitch) * n.Speed * dt;
            if (y >= WarJetSpec.Ceiling)
            {
                y = WarJetSpec.Ceiling;
                pitch = Math.Min(pitch, 0);
                pitchRate = Math.Min(pitchRate, 0);
            }
            return new UnitPose(n.X, y, n.Z, n.Yaw, pitch, n.Roll, n.Speed, n.YawRate, pitchRate);
        }

        /// <summary>Chạy đà (steer dương là rẽ phải). y giữ nguyên (người gọi đặt y = HeliFlight.Ground).</summary>
        public static UnitPose Roll(UnitPose pose, double throttle, double steer, double dt)
        {
            double t = Clamp(throttle, -1, 1);
            double a = t > 0 ? t * WarJetSpec.RollAccel : t < 0 ? t * WarJetSpec.RollBrake : -WarJetSpec.RollCoast;
            double speed = Clamp(pose.Speed + a * dt, 0, NavalConst.JetMax);
            double yaw = pose.Yaw - Clamp(steer, -1, 1) * WarJetSpec.RollTurn * Math.Min(1, 0.3 + speed / 15) * dt;
            return new UnitPose(pose.X + Math.Sin(yaw) * speed * dt, pose.Y, pose.Z + Math.Cos(yaw) * speed * dt, yaw, 0, 0, speed);
        }

        /// <summary>0 trong vùng trời, 1 cảnh báo, 2 phải tự quay đầu.</summary>
        public static int Bounds(double x, double z)
        {
            double d = JsMath.Hypot(x, z);
            return d > WarJetSpec.Airspace ? 2 : d > WarJetSpec.Warn ? 1 : 0;
        }

        /// <summary>Đâm đất, nhà hay thân cây lớn (cây đã đổ: truyền `treeDead`).</summary>
        public static bool Blocked(VehicleMap map, IReadOnlyList<MapTree> trees, double x, double y, double z, Func<int, bool> treeDead = null)
        {
            double ground = HeliFlight.Ground(map, x, z);
            if (y < ground - 0.5) return true;
            if (Boxes.BoxAt(map.Index, x, y + 1, z, 0.5) >= 0) return true;
            if (y > ground + 25 || trees == null) return false;
            for (int i = 0; i < trees.Count; i++)
            {
                MapTree t = trees[i];
                if (t.Height >= 5 && Math.Abs(t.X - x) < 1.5 && Math.Abs(t.Z - z) < 1.5 && !(treeDead != null && treeDead(i)) && y < HeliFlight.Ground(map, t.X, t.Z) + t.Height) return true;
            }
            return false;
        }

        public static bool MoveOk(VehicleMap map, IReadOnlyList<MapTree> trees, V3 prev, V3 next, double elapsed)
        {
            double dx = next.X - prev.X, dy = next.Y - prev.Y, dz = next.Z - prev.Z;
            double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (dist > NavalConst.JetMax * 1.3 * elapsed + 8 || next.Y > WarJetSpec.Ceiling + 1) return false;
            bool roll = prev.Y - HeliFlight.Ground(map, prev.X, prev.Z) < 1.5 && next.Y - HeliFlight.Ground(map, next.X, next.Z) < 1.5;
            if (!roll && dist < NavalConst.JetMin * 0.5 * elapsed - 8) return false;
            int n = (int)Math.Max(1, Math.Ceiling(dist / 3));
            for (int k = 1; k <= n; k++)
                if (Blocked(map, trees, prev.X + dx * k / n, prev.Y + dy * k / n, prev.Z + dz * k / n)) return false;
            return true;
        }

        /// <summary>Chỗ đỗ ở đầu bắc đường băng, mũi hướng −z (TS: jetPark khi giữ sân bay). Trả (X, Z, RotY).</summary>
        public static (double X, double Z, double RotY) RunwayPark(double stripX, double stripZ1) => (stripX, stripZ1 - WarJetSpec.Half[2] - 2, Math.PI);

        /// <summary>Cạnh sân trực thăng nhà (TS: jetPark khi không giữ sân bay). Trả (X, Z, RotY).</summary>
        public static (double X, double Z, double RotY) PadPark(double padX, double padZ, double padRotY) => (padX + Math.Cos(padRotY) * 16, padZ - Math.Sin(padRotY) * 16, padRotY);

        /// <summary>Điểm vào trận từ rìa phía căn cứ (baseX, baseZ), mũi hướng về tâm bản đồ (TS: jetEntry).</summary>
        public static UnitPose Entry(double baseX, double baseZ)
        {
            double d = JsMath.Hypot(baseX, baseZ);
            if (d == 0) d = 1;
            double x = baseX / d * WarJetSpec.EntryRange;
            double z = baseZ / d * WarJetSpec.EntryRange;
            return new UnitPose(x, WarJetSpec.EntryAlt, z, Math.Atan2(-x, -z), 0, 0, WarJetSpec.EntrySpeed);
        }
    }
}
