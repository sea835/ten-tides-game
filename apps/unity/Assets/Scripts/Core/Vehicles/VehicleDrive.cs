// Một bước lái xe (TS: squad.ts tankStep 437-484; vehicles.ts approach, advance, jeepStep, boatStep, vehicleStep dòng 335-408).
// Mỗi bước: đuổi vận tốc về vận tốc muốn có, quay thân, thử đi tới, đâm thì trượt dọc vật cản. Dùng chung cho máy người
// lái (client dự đoán) và server, nên phải khớp từng bit với TS (sai số ULP cho phép, xem test).
using System;

namespace TenTides.Core.Vehicles
{
    /// <summary>Kết quả một bước: tư thế mới, vận tốc mới, có bị vật cản chặn không.</summary>
    public readonly struct DriveStep
    {
        public readonly VehiclePose Pose;
        public readonly double Speed;
        public readonly bool Blocked;

        public DriveStep(VehiclePose pose, double speed, bool blocked)
        {
            Pose = pose; Speed = speed; Blocked = blocked;
        }
    }

    public static class VehicleDrive
    {
        /// <summary>Đuổi vận tốc hiện tại về vận tốc muốn có: tăng tốc, phanh (đạp ngược chiều), trôi (nhả ga). TS: approach.</summary>
        public static double Approach(double speed, double want, double accel, double brake, double coast, double dt)
        {
            double rate = accel;
            if (want == 0) rate = coast;
            else if (Math.Sign(want) != Math.Sign(speed) && Math.Abs(speed) > 0.3) rate = brake;
            else if (Math.Abs(want) < Math.Abs(speed)) rate = coast * 1.5;
            return speed + Math.Max(-rate * dt, Math.Min(rate * dt, want - speed));
        }

        /// <summary>Kết quả của Advance (x, z, hướng, vận tốc, có đâm không).</summary>
        private readonly struct Moved
        {
            public readonly double X, Z, RotY, V;
            public readonly bool Blocked;
            public Moved(double x, double z, double rotY, double v, bool blocked) { X = x; Z = z; RotY = rotY; V = v; Blocked = blocked; }
        }

        /// <summary>
        /// Thử đi tới theo `rotY`; đâm thì thử lệch hướng và chậm lại (trượt dọc vật cản); không đi được thì dội lại chút
        /// ít và giữ hướng cũ. TS: advance, vehicles.ts 344-370.
        /// </summary>
        private static Moved Advance(Func<double, double, double, bool> fits, VehiclePose t, double rotY, double v, double dt)
        {
            // Đang kẹt sẵn: cho đi để thoát ra.
            if (!fits(t.X, t.Z, t.RotY))
                return new Moved(t.X + Math.Sin(rotY) * v * dt, t.Z + Math.Cos(rotY) * v * dt, rotY, v, false);
            bool ok = TryAt(fits, t, rotY, rotY, v, dt, 1, out double px, out double pz);
            if (ok) return new Moved(px, pz, rotY, v, false);
            if (Math.Abs(v) > 0.05)
            {
                double[][] tries = { new[] { 0.3, 0.7 }, new[] { -0.3, 0.7 }, new[] { 0.7, 0.45 }, new[] { -0.7, 0.45 } };
                foreach (double[] tr in tries)
                {
                    if (TryAt(fits, t, rotY + tr[0], rotY, v, dt, tr[1], out px, out pz))
                        return new Moved(px, pz, rotY, v * 0.8, true);
                }
            }
            // Đâm thẳng: dội lại chút ít. Không quay được tại chỗ thì giữ hướng cũ.
            double r = fits(t.X, t.Z, rotY) ? rotY : t.RotY;
            return new Moved(t.X, t.Z, r, -v * 0.15, true);
        }

        // Thử một bước đi theo `heading` với hệ số k; footprint kiểm theo `footprint` (hướng thân mới). TS: at(heading, k) trong advance.
        private static bool TryAt(Func<double, double, double, bool> fits, VehiclePose t, double heading, double footprint, double v, double dt, double k, out double x, out double z)
        {
            x = t.X + Math.Sin(heading) * v * k * dt;
            z = t.Z + Math.Cos(heading) * v * k * dt;
            return fits(x, z, footprint);
        }

        /// <summary>Một bước xe trinh sát (TS: jeepStep). Bẻ lái kiểu ô tô, chạy nhanh bẻ ít, lội nước thì chậm.</summary>
        public static DriveStep JeepStep(VehicleMap map, VehiclePose t, double throttle, double steer, double speed, double dt)
        {
            double h = VehicleFit.TankGround(map, t.X, t.Z);
            double cap = h < 0 ? JeepSpec.WaterSpeed : 1;
            double want = (throttle > 0 ? throttle * JeepSpec.Forward : throttle * JeepSpec.Reverse) * cap;
            double v = Approach(speed, want, JeepSpec.Accel, JeepSpec.Brake, JeepSpec.Coast, dt);
            if (Math.Abs(v) > JeepSpec.Forward * cap && Math.Abs(want) <= Math.Abs(v))
                v -= Math.Sign(v) * Math.Min(Math.Abs(v) - JeepSpec.Forward * cap, 8 * dt);
            double authority = 1 - 0.55 * Math.Min(1, Math.Abs(v) / JeepSpec.Forward);
            double yawRate = v / JeepSpec.Wheelbase * Math.Tan(steer * JeepSpec.Steer * authority);
            double rotY = t.RotY - yawRate * dt;
            Moved r = Advance((x, z, ry) => VehicleFit.JeepFits(map, x, z, ry), t, rotY, v, dt);
            return new DriveStep(new VehiclePose(r.X, VehicleFit.TankGround(map, r.X, r.Z), r.Z, r.RotY, "jeep"), r.V, r.Blocked);
        }

        /// <summary>
        /// Một bước thuyền (BOAT, RHIB dùng spec riêng): quay theo trớn (đứng yên chỉ xoay chậm), lùi thì lái ngược.
        /// TS: boatStep, vehicles.ts 392-399.
        /// </summary>
        public static DriveStep BoatStep(VehicleMap map, VehiclePose t, double throttle, double steer, double speed, double dt, BoatParams spec)
        {
            double want = throttle > 0 ? throttle * spec.Forward : throttle * spec.Reverse;
            double v = Approach(speed, want, spec.Accel, spec.Brake, spec.Coast, dt);
            double grip = Math.Max(0.2, Math.Min(1, Math.Abs(v) / 5));
            double rotY = t.RotY - steer * spec.Turn * grip * (v < -0.3 ? -1 : 1) * dt;
            Moved r = Advance((x, z, ry) => VehicleFit.BoatFits(map, x, z, ry, spec), t, rotY, v, dt);
            return new DriveStep(new VehiclePose(r.X, 0, r.Z, r.RotY, "boat"), r.V, r.Blocked);
        }

        /// <summary>
        /// Một bước xe tăng (TS: squad.ts tankStep): tiến / lùi theo throttle, quay tại chỗ được. Đâm thì trượt dọc vật cản
        /// (lệch hướng, chậm 15%); kẹt hẳn thì dừng.
        /// </summary>
        public static DriveStep TankStep(VehicleMap map, VehiclePose t, double throttle, double steer, double speed, double dt)
        {
            double want = throttle > 0 ? throttle * TankSpec.Forward : throttle * TankSpec.Reverse;
            double accel = Math.Abs(want) > Math.Abs(speed) ? 2.2 : 4.5;
            double v = speed + Math.Max(-accel * dt, Math.Min(accel * dt, want - speed));
            // Quay tại chỗ được: rotY giảm là quay sang phải (steer +1 trừ góc).
            double rotY = t.RotY - steer * TankSpec.Turn * dt;
            double turn = rotY;
            bool blocked = false;
            double px, pz;
            bool ok;
            if (!VehicleFit.TankFits(map, t.X, t.Z, t.RotY))
            {
                // Đang kẹt sẵn (chỗ đứng hiện tại đã chạm tường): cho đi để thoát ra.
                px = t.X + Math.Sin(rotY) * v * dt;
                pz = t.Z + Math.Cos(rotY) * v * dt;
                ok = true;
            }
            else
            {
                ok = TryTank(map, t, rotY, rotY, v, dt, 1, out px, out pz);
                if (!ok && Math.Abs(v) > 0.05)
                {
                    blocked = true;
                    double[][] tries = { new[] { 0.35, 0.75 }, new[] { -0.35, 0.75 }, new[] { 0.8, 0.5 }, new[] { -0.8, 0.5 }, new[] { 1.3, 0.3 }, new[] { -1.3, 0.3 } };
                    foreach (double[] tr in tries)
                    {
                        if (TryTank(map, t, rotY + tr[0], rotY, v, dt, tr[1], out px, out pz)) { ok = true; break; }
                    }
                    if (ok) v *= 0.85;
                }
                if (!ok)
                {
                    blocked = true;
                    v = 0;
                    if (!VehicleFit.TankFits(map, t.X, t.Z, rotY))
                        return new DriveStep(new VehiclePose(t.X, t.Y, t.Z, t.RotY, "tank"), 0, blocked);
                    px = t.X;
                    pz = t.Z;
                }
            }
            return new DriveStep(new VehiclePose(px, VehicleFit.TankGround(map, px, pz), pz, turn, "tank"), v, blocked);
        }

        // Thử một bước xe tăng đi theo `heading`, footprint theo hướng thân mới `footprint` (TS: at trong tankStep).
        private static bool TryTank(VehicleMap map, VehiclePose t, double heading, double footprint, double v, double dt, double k, out double x, out double z)
        {
            x = t.X + Math.Sin(heading) * v * k * dt;
            z = t.Z + Math.Cos(heading) * v * k * dt;
            return VehicleFit.TankFits(map, x, z, footprint);
        }

        /// <summary>Một bước theo loại xe; drive false (đứt xích): bánh không kéo, chỉ quay tại chỗ (TS: vehicleStep).</summary>
        public static DriveStep VehicleStep(string kind, VehicleMap map, VehiclePose t, double throttle, double steer, double speed, double dt, bool drive = true)
        {
            double th = drive ? throttle : 0;
            switch (kind)
            {
                case "jeep": return JeepStep(map, t, th, steer, speed, dt);
                case "boat": return BoatStep(map, t, th, steer, speed, dt, BoatSpec.Boat);
                case "rhib": return BoatStep(map, t, th, steer, speed, dt, RhibSpec.Rhib);
                case "jet": throw new NotSupportedException("jet bay bằng Air.WarJet");
                case "heli": throw new NotSupportedException("heli thuộc Air (aircraft.ts), chưa port");
                default: return TankStep(map, t, th, steer, drive ? speed : 0, dt);
            }
        }
    }
}
