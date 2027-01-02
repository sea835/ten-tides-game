using System;
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Air;
using TenTides.Core.Combat;
using TenTides.Core.Naval;
using TenTides.Core.Vehicles;
using TenTides.TerrainView;
using UnityEngine;

namespace TenTides.AirView
{
    /// <summary>Lệnh lái một khung (góc theo toạ độ web, rad).</summary>
    public struct JetCommand
    {
        public double WantYaw, WantPitch;
        /// <summary>Cần ga giữ nguyên vị trí: −1 .. <see cref="JetFlight.LeverMax"/>; 0 là ga hành trình.</summary>
        public double Lever;
        public bool Afterburner;
        /// <summary>A = −1, D = +1.</summary>
        public int Turn;
    }

    public struct JetBody
    {
        public UnitPose Pose;
        public bool Airborne;
        /// <summary>Từ lúc nhấc bánh tới khi lên đủ cao.</summary>
        public bool TakingOff;
    }

    /// <summary>Phần thuần của điều khiển tiêm kích: chạy đà / bay, điểm rơi bom, cảnh báo đất, chọn mục tiêu, nhiệt pháo.</summary>
    public static class JetFlight
    {
        /// <summary>Gốc của JetView ở trọng tâm, cách đáy bánh chừng này.</summary>
        public const float GearHeight = 1.85f;
        public const double LeverMax = 0.7;
        private const double Deg = Math.PI / 180.0;

        public static double Wrap(double a) => Math.Atan2(Math.Sin(a), Math.Cos(a));

        public static JetBody Enter(VehicleMap map, double x, double y, double z, double rotY, double tilt, double roll)
        {
            double ground = HeliFlight.Ground(map, x, z);
            bool air = y - ground > 1.5;
            return new JetBody
            {
                Airborne = air,
                Pose = new UnitPose(x, air ? y : ground, z, rotY, air ? -tilt : 0, air ? -roll : 0, air ? WarJetSpec.EntrySpeed : 0),
            };
        }

        public static double ThrottleOf(in JetCommand c) => c.Afterburner ? 1.0 : Math.Max(-1.0, Math.Min(LeverMax, c.Lever));

        public static JetBody Step(VehicleMap map, JetBody b, in JetCommand c, double dt)
        {
            UnitPose p = b.Pose;
            double throttle = ThrottleOf(in c);
            double wantYaw = c.WantYaw, wantPitch = c.WantPitch;

            if (!b.Airborne)
            {
                bool pull = p.Speed >= WarJetSpec.LiftSpeed && throttle >= 0 && (wantPitch > 3 * Deg || p.Speed >= 75);
                if (!pull)
                {
                    // Trên đất chuột chỉ bẻ lái nhẹ; A/D là bánh mũi. Yaw web tăng là rẽ trái.
                    double steer = c.Turn != 0 ? c.Turn : Math.Max(-1.0, Math.Min(1.0, -Wrap(wantYaw - p.Yaw) * 2.0));
                    UnitPose r = WarJet.Roll(p, throttle > 0 ? throttle / (c.Afterburner ? 1.0 : LeverMax) : throttle, steer, dt);
                    b.Pose = new UnitPose(r.X, HeliFlight.Ground(map, r.X, r.Z), r.Z, r.Yaw, 0, 0, r.Speed);
                    return b;
                }
                b.Airborne = true;
                b.TakingOff = true;
            }

            if (WarJet.Bounds(p.X, p.Z) == 2)
            {
                wantYaw = Math.Atan2(-p.X, -p.Z);
                wantPitch = Math.Max(-0.1, Math.Min(0.1, wantPitch));
                throttle = Math.Max(0.0, throttle);
            }
            else if (c.Turn != 0)
            {
                wantYaw -= c.Turn * 0.45;
            }

            // Vừa rời đất mà thả chuột thì không được chúi xuống đường băng.
            b.TakingOff &= p.Y - HeliFlight.Ground(map, p.X, p.Z) < 20;
            if (b.TakingOff)
            {
                wantPitch = Math.Max(wantPitch, 9 * Deg);
                throttle = Math.Max(throttle, 0.3);
            }

            b.Pose = LiftOverFarHills(WarJet.Step(p, wantYaw, wantPitch, throttle, dt), dt);
            return b;
        }

        /// <summary>Núi xa chỉ client biết (server không): ngóc mũi trước khi tới sườn và không cho thấp hơn mặt núi + 4 m.</summary>
        private static UnitPose LiftOverFarHills(UnitPose q, double dt)
        {
            double floor = FarTerrain.Floor(q.X, q.Z) + 4;
            double ahead = FarTerrain.Floor(q.X + Math.Sin(q.Yaw) * q.Speed, q.Z + Math.Cos(q.Yaw) * q.Speed) + 4;
            if (q.Y >= floor && q.Y >= ahead) return q;
            double pitch = Math.Max(q.Pitch, Math.Min(0.3, q.Pitch + 1.5 * dt));
            return new UnitPose(q.X, Math.Max(q.Y, floor), q.Z, q.Yaw, pitch, q.Roll, q.Speed);
        }

        /// <summary>Đất nhìn thấy dưới máy bay: đất trong dữ liệu hoặc núi xa.</summary>
        private static double Surface(VehicleMap map, double x, double z) => Math.Max(HeliFlight.Ground(map, x, z), FarTerrain.Floor(x, z));

        public static V3 Forward(double yaw, double pitch) => new V3(Math.Sin(yaw) * Math.Cos(pitch), Math.Sin(pitch), Math.Cos(yaw) * Math.Cos(pitch));

        /// <summary>Bom rời thân mang theo vận tốc máy bay, rơi tự do. false khi chạm trước 1,2 s (bom chưa mở ngòi) hay sau 10 s.</summary>
        public static bool BombImpact(VehicleMap map, in UnitPose p, out V3 hit)
        {
            V3 f = Forward(p.Yaw, p.Pitch);
            double x = p.X, y = p.Y - 0.5, z = p.Z; // điểm thả và vận tốc như server
            double v = ReleaseSpeed(p.Speed);
            double vx = f.X * v, vy = f.Y * v, vz = f.Z * v;
            const double step = 0.05;
            for (int i = 0; i < 200; i++)
            {
                vy -= 9.81 * step;
                x += vx * step;
                y += vy * step;
                z += vz * step;
                double ground = HeliFlight.Ground(map, x, z);
                if (y <= ground || Boxes.BoxAt(map.Index, x, y, z, 0.3) >= 0)
                {
                    hit = new V3(x, Math.Max(y, ground), z);
                    return (i + 1) * step >= 1.2;
                }
            }
            hit = default;
            return false;
        }

        public static double ReleaseSpeed(double speed) => Math.Max(NavalConst.JetMin, Math.Min(NavalConst.JetMax, speed));

        /// <summary>Thời gian rơi (s) từ o tới e khi vận tốc đứng lúc thả là vy; tối thiểu 1,2 s (ngòi).</summary>
        public static double BombFallTime(in V3 o, in V3 e, double vy) => Math.Max(1.2, (vy + Math.Sqrt(Math.Max(0, vy * vy + 2 * 9.81 * (o.Y - e.Y)))) / 9.81);

        /// <summary>Vị trí và vận tốc trên parabol đi đúng từ o (t = 0) tới e (t = total).</summary>
        public static (V3 Pos, V3 Vel) BombAt(in V3 o, in V3 e, double total, double t)
        {
            double vx = (e.X - o.X) / total, vz = (e.Z - o.Z) / total, vy = (e.Y - o.Y + 4.905 * total * total) / total;
            return (new V3(o.X + vx * t, o.Y + vy * t - 4.905 * t * t, o.Z + vz * t), new V3(vx, vy - 9.81 * t, vz));
        }

        /// <summary>Giữ nguyên đường bay thì đâm đất / nhà trong <paramref name="seconds"/> giây.</summary>
        public static bool TerrainAhead(VehicleMap map, in UnitPose p, double seconds)
        {
            if (p.Pitch > -0.03 && p.Y - Surface(map, p.X, p.Z) > 40) return false;
            V3 f = Forward(p.Yaw, p.Pitch);
            for (double t = 0.25; t <= seconds; t += 0.25)
            {
                double d = p.Speed * t;
                double x = p.X + f.X * d, y = p.Y + f.Y * d, z = p.Z + f.Z * d;
                if (y < Surface(map, x, z) + 4 || Boxes.BoxAt(map.Index, x, y, z, 4) >= 0) return true;
            }
            return false;
        }

        /// <summary>Mục tiêu tên lửa: máy bay địch trong nón 0,35 rad quanh mũi, trong 600 m (khớp luật server), không bị đồi / nhà che. Lấy cái gần mũi nhất.</summary>
        public static string PickTarget(VehicleMap map, in UnitPose own, IReadOnlyList<JetContact> contacts)
        {
            string best = "";
            double bestCos = Math.Cos(0.35);
            V3 f = Forward(own.Yaw, own.Pitch);
            var from = new V3(own.X, own.Y + 1, own.Z);
            for (int i = 0; i < contacts.Count; i++)
            {
                JetContact c = contacts[i];
                if (!c.Enemy || !c.Airborne) continue;
                double px = c.X - from.X, py = c.Y + 1 - from.Y, pz = c.Z - from.Z;
                double dist = Math.Sqrt(px * px + py * py + pz * pz);
                if (dist > 600 || dist < 5) continue;
                double cos = (px * f.X + py * f.Y + pz * f.Z) / dist;
                if (cos < bestCos) continue;
                var d = new V3(px / dist, py / dist, pz / dist);
                if (VehicleRays.RaycastTerrain(map.World, from, d, dist - 3) < dist - 3) continue;
                best = c.Id;
                bestCos = cos;
            }
            return best;
        }

        /// <summary>Nhiệt pháo 0..1 đoán ở máy mình (bắn liền 2,5 s thì kẹt 3 s); server báo thì lấy số server.</summary>
        public static void StepHeat(ref double heat, ref double lockedFor, bool firing, double dt)
        {
            if (lockedFor > 0)
            {
                lockedFor -= dt;
                heat = Math.Max(0, lockedFor / WarJetSpec.CannonCooldown);
                return;
            }
            heat = Math.Max(0, heat + (firing ? dt / WarJetSpec.CannonOverheat : -dt / WarJetSpec.CannonCooldown));
            if (heat >= 1)
            {
                heat = 1;
                lockedFor = WarJetSpec.CannonCooldown;
            }
        }

        /// <summary>Tư thế web (y ở đáy bánh) → vị trí, góc Unity của JetView (gốc ở trọng tâm).</summary>
        public static void ViewTransform(double x, double y, double z, double rotY, double tilt, double roll, out Vector3 pos, out Quaternion rot)
        {
            rot = AirUtils.WebHeliRotation(rotY, tilt, roll);
            pos = new Vector3((float)-x, (float)y, (float)z) + rot * new Vector3(0f, GearHeight, 0f);
        }
    }

    /// <summary>Một máy bay thấy trên HUD / bản đồ nhỏ.</summary>
    public struct JetContact
    {
        public string Id;
        public double X, Y, Z, RotY;
        public string Team;
        public bool Enemy, Jet, Airborne;
    }
}
