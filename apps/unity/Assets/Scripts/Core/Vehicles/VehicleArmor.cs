// Dò tia trúng vỏ xe, mặt trúng, giáp theo mặt, đứt xích (TS: vehicles.ts rayVehicle 443-478, armorFactor 489-496,
// trackHit 502-516). Hộp xoay theo rotY, nửa kích thước theo loại xe.
using System;

namespace TenTides.Core.Vehicles
{
    /// <summary>Mặt vỏ xe bị trúng (TS: ArmorFace).</summary>
    public enum ArmorFace { Front, Side, Rear, Top }

    /// <summary>Tia trúng vỏ xe: khoảng cách, mặt trúng, cos góc tới (1 là đâm thẳng).</summary>
    public readonly struct VehicleHit
    {
        public readonly double T;
        public readonly ArmorFace Face;
        public readonly double Cos;

        public VehicleHit(double t, ArmorFace face, double cos) { T = t; Face = face; Cos = cos; }
    }

    /// <summary>Hệ số giáp: mult nhân sát thương; ricochet là đạn nảy đi, không mất máu.</summary>
    public readonly struct ArmorResult
    {
        public readonly double Mult;
        public readonly bool Ricochet;

        public ArmorResult(double mult, bool ricochet) { Mult = mult; Ricochet = ricochet; }
    }

    public static class VehicleArmor
    {
        /// <summary>
        /// Tia (o, d đơn vị) gặp vỏ xe trong `max` mét: null nếu không trúng. Gốc tia nằm sẵn trong hộp thì trúng hông ngay
        /// tại chỗ (t = 0). Trục 0 ngang, 1 cao, 2 dọc (dương là mũi xe). TS: rayVehicle.
        /// </summary>
        public static VehicleHit? RayVehicle(VehiclePose v, V3 o, V3 d, double max)
        {
            double[] half = VehicleSpecs.Of(v.Kind).Half;
            double c = Math.Cos(v.RotY);
            double s = Math.Sin(v.RotY);
            double rx = o.X - v.X;
            double ry = o.Y - (v.Y + half[1]);
            double rz = o.Z - v.Z;
            double[] lo = { rx * c - rz * s, ry, rx * s + rz * c };
            double[] ld = { d.X * c - d.Z * s, d.Y, d.X * s + d.Z * c };
            double tmin = 0;
            double tmax = max;
            int axis = -1;
            for (int k = 0; k < 3; k++)
            {
                double hk = half[k];
                if (Math.Abs(ld[k]) < 1e-9)
                {
                    if (Math.Abs(lo[k]) > hk) return null;
                    continue;
                }
                double t1 = (-hk - lo[k]) / ld[k];
                double t2 = (hk - lo[k]) / ld[k];
                if (t1 > t2) { double tmp = t1; t1 = t2; t2 = tmp; }
                if (t1 > tmin)
                {
                    tmin = t1;
                    axis = k;
                }
                if (t2 < tmax) tmax = t2;
                if (tmin > tmax) return null;
            }
            if (axis < 0) return new VehicleHit(0, ArmorFace.Side, 1);
            double cos = Math.Abs(ld[axis]);
            // Đi theo chiều dọc âm (từ mũi về đuôi) là đâm vào mặt trước.
            ArmorFace face = axis == 1 ? ArmorFace.Top : axis == 0 ? ArmorFace.Side : ld[2] < 0 ? ArmorFace.Front : ArmorFace.Rear;
            return new VehicleHit(tmin, face, cos);
        }

        /// <summary>
        /// Hệ số sát thương theo mặt trúng (chỉ xe tăng có giáp nghiêng). `roll` 0–1 là số ngẫu nhiên cho nảy đạn: đạn
        /// sượt vào giáp trước thì có thể nảy đi. TS: armorFactor.
        /// </summary>
        public static ArmorResult ArmorFactor(string kind, ArmorFace face, double cos, double roll)
        {
            if (kind != "tank") return new ArmorResult(1, false);
            switch (face)
            {
                case ArmorFace.Front:
                    if (cos < HullArmor.RicochetCos && roll < HullArmor.RicochetChance) return new ArmorResult(0, true);
                    return new ArmorResult(HullArmor.Front, false);
                case ArmorFace.Side: return new ArmorResult(HullArmor.Side, false);
                case ArmorFace.Rear: return new ArmorResult(HullArmor.Rear, false);
                default: return new ArmorResult(HullArmor.Top, false);
            }
        }

        /// <summary>
        /// Lựu đạn, mìn nổ sát dải xích (hai bên thân, sát đất) thì đứt xích. Mìn mạnh hơn, với xa hơn; nổ trên cao thì không.
        /// TS: trackHit.
        /// </summary>
        public static bool TrackHit(VehiclePose v, double x, double y, double z, string weapon)
        {
            if (v.Kind != "tank" || (weapon != "frag" && weapon != "mine")) return false;
            if (y - v.Y > 1.6 || y - v.Y < -1.5) return false;
            double c = Math.Cos(v.RotY);
            double s = Math.Sin(v.RotY);
            double dx = x - v.X;
            double dz = z - v.Z;
            double across = Math.Abs(dx * c - dz * s);
            double along = Math.Abs(dx * s + dz * c);
            double hw = TankSpec.Half[0];
            double hl = TankSpec.Half[2];
            // Dải xích: từ mép ngoài thân vào trong 0,75 m, chạy suốt chiều dọc.
            double da = Math.Max(0, Math.Max(across - hw, hw - 0.75 - across));
            double dl = Math.Max(0, along - hl);
            return JsMath.Hypot(da, dl) <= (weapon == "mine" ? 3 : 1.8);
        }
    }

    /// <summary>Bảng thông số theo loại xe (TS: vehicleSpec). Trực thăng bỏ qua.</summary>
    public readonly struct VehicleSpecInfo
    {
        public readonly double Hp;
        public readonly double[] Half;
        public readonly double Enter;
        public readonly double BulletFactor;
        public readonly double BlastFactor;
        public readonly double Forward;
        public readonly int Seats;

        public VehicleSpecInfo(double hp, double[] half, double enter, double bulletFactor, double blastFactor, double forward, int seats)
        {
            Hp = hp; Half = half; Enter = enter; BulletFactor = bulletFactor; BlastFactor = blastFactor; Forward = forward; Seats = seats;
        }
    }

    public static class VehicleSpecs
    {
        /// <summary>Thông số chung theo loại xe (TS: vehicleSpec, vehicles.ts 174-181). Loại lạ là xe tăng như TS.</summary>
        public static VehicleSpecInfo Of(string kind)
        {
            switch (kind)
            {
                case "jeep": return new VehicleSpecInfo(JeepSpec.Hp, JeepSpec.Half, JeepSpec.Enter, JeepSpec.BulletFactor, JeepSpec.BlastFactor, JeepSpec.Forward, VehicleGeometry.SeatCount("jeep"));
                case "boat": return new VehicleSpecInfo(BoatSpec.Hp, BoatSpec.Boat.Half, BoatSpec.Boat.Enter, BoatSpec.Boat.BulletFactor, BoatSpec.Boat.BlastFactor, BoatSpec.Boat.Forward, VehicleGeometry.SeatCount("boat"));
                case "rhib": return new VehicleSpecInfo(RhibSpec.Hp, RhibSpec.Rhib.Half, RhibSpec.Rhib.Enter, RhibSpec.Rhib.BulletFactor, RhibSpec.Rhib.BlastFactor, RhibSpec.Rhib.Forward, VehicleGeometry.SeatCount("rhib"));
                case "hmg_nest": return new VehicleSpecInfo(NestSpec.Hp, NestSpec.Half, NestSpec.Enter, NestSpec.BulletFactor, NestSpec.BlastFactor, 0, 1);
                case "mortar": return new VehicleSpecInfo(MortarSpec.Hp, MortarSpec.Half, MortarSpec.Enter, MortarSpec.BulletFactor, MortarSpec.BlastFactor, 0, 1);
                case "jet": return new VehicleSpecInfo(TenTides.Core.Air.WarJetSpec.Hp, TenTides.Core.Air.WarJetSpec.Half, TenTides.Core.Air.WarJetSpec.Enter, TenTides.Core.Air.WarJetSpec.BulletFactor, TenTides.Core.Air.WarJetSpec.BlastFactor, TenTides.Core.Naval.NavalConst.JetMax, 1);
                case "heli": throw new NotSupportedException("heli thuộc Air (aircraft.ts), chưa port");
                default: return new VehicleSpecInfo(TankSpec.Hp, TankSpec.Half, TankSpec.Enter, TankSpec.BulletFactor, TankSpec.BlastFactor, TankSpec.Forward, 1);
            }
        }
    }
}
