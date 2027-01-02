// Tư thế xe, chỗ ngồi, đầu nòng pháo và súng gắn (TS: vehicles.ts vehicleLocal, seatPos, mountMuzzle, SEATS dòng 112-171;
// squad.ts cannonMuzzle, cannonPitch dòng 486-497). Trực thăng bỏ qua (Air).
using System;

namespace TenTides.Core.Vehicles
{
    /// <summary>Vị trí và hướng xe (TS: TankPose / phần đầu của VehicleState). Kind là loại xe (chuỗi như TS).</summary>
    public readonly struct VehiclePose
    {
        public readonly double X, Y, Z, RotY;
        public readonly string Kind;

        public VehiclePose(double x, double y, double z, double rotY, string kind = "tank")
        {
            X = x; Y = y; Z = z; RotY = rotY; Kind = kind;
        }
    }

    /// <summary>Đầu nòng súng gắn: trụ xoay, đầu nòng, hướng nòng (đơn vị).</summary>
    public readonly struct Muzzle
    {
        public readonly V3 Pivot, O, D;
        public Muzzle(V3 pivot, V3 o, V3 d) { Pivot = pivot; O = o; D = d; }
    }

    /// <summary>Chỗ ngồi của một loại xe (TS: SEATS[kind]). Ghế 0 luôn là ghế lái.</summary>
    public sealed class SeatTable
    {
        public readonly V3[] Seats;
        /// <summary>Ghế cầm đại liên (−1: không có).</summary>
        public readonly int Gunner;
        /// <summary>Ghế xạ thủ thứ hai (trực thăng, không dùng ở đây) và trụ của nó; −1 nếu không có.</summary>
        public readonly int Gunner2 = -1;
        public readonly V3 Mount;

        public SeatTable(V3[] seats, int gunner, V3 mount)
        {
            Seats = seats;
            Gunner = gunner;
            Mount = mount;
        }
    }

    public static class VehicleGeometry
    {
        private static readonly SeatTable TankSeats = new SeatTable(new[] { new V3(0, 1.6, 0) }, -1, new V3(0, TankSpec.GunY, 0));

        private static readonly SeatTable JeepSeats = new SeatTable(
            new[] { new V3(0.45, 1.3, 0.25), new V3(-0.45, 1.3, 0.25), new V3(0, 1.4, -1.25), new V3(-0.5, 1.4, -1.95) },
            2,
            new V3(0, 2.05, -1.0));

        private static readonly SeatTable BoatSeats = new SeatTable(
            new[] { new V3(0, 0.85, -2.3), new V3(0, 0.95, 2.9), new V3(0.75, 0.7, 0.7), new V3(-0.75, 0.7, 0.7), new V3(0, 0.7, -0.6) },
            1,
            new V3(0, 1.75, 3.25));

        private static readonly SeatTable RhibSeats = new SeatTable(
            new[] { new V3(0, 0.75, -1.6), new V3(0, 0.85, 2.15), new V3(0.6, 0.6, 0.2), new V3(-0.6, 0.6, 0.2) },
            1,
            new V3(0, 1.6, 2.55));

        private static readonly SeatTable NestSeats = new SeatTable(new[] { NestSpec.Seat }, 0, NestSpec.Mount);
        private static readonly SeatTable MortarSeats = new SeatTable(new[] { MortarSpec.Seat }, 0, MortarSpec.Mount);

        private static readonly SeatTable JetSeats = new SeatTable(new[] { new V3(0, 1.9, 3) }, -1, new V3(0, 1.2, 6));

        /// <summary>Bảng ghế theo loại xe; loại lạ rơi về xe tăng như TS (seatsOf).</summary>
        public static SeatTable SeatsOf(string kind)
        {
            switch (kind)
            {
                case "jeep": return JeepSeats;
                case "boat": return BoatSeats;
                case "rhib": return RhibSeats;
                case "hmg_nest": return NestSeats;
                case "mortar": return MortarSeats;
                case "jet": return JetSeats;
                case "heli": throw new NotSupportedException("heli thuộc Air (aircraft.ts), chưa port");
                default: return TankSeats;
            }
        }

        /// <summary>Số ghế (vehicleSpec(kind).seats).</summary>
        public static int SeatCount(string kind) => SeatsOf(kind).Seats.Length;

        /// <summary>Điểm (lx, ly, lz) theo hệ riêng của xe → thế giới (không tính nghiêng). TS: vehicleLocal.</summary>
        public static V3 VehicleLocal(VehiclePose v, double lx, double ly, double lz)
        {
            double c = Math.Cos(v.RotY);
            double s = Math.Sin(v.RotY);
            return new V3(v.X + c * lx + s * lz, v.Y + ly, v.Z - s * lx + c * lz);
        }

        /// <summary>Chỗ ngồi thứ `seat` trong thế giới; chỉ số ngoài bảng thì lấy ghế 0 như TS (`?? seats[0]`).</summary>
        public static V3 SeatPos(string kind, VehiclePose v, int seat)
        {
            V3[] seats = SeatsOf(kind).Seats;
            V3 s = seat >= 0 && seat < seats.Length ? seats[seat] : seats[0];
            return VehicleLocal(v, s.X, s.Y, s.Z);
        }

        /// <summary>Ghế cầm đại liên của loại xe (−1: không có). TS: gunnerSeat.</summary>
        public static int GunnerSeat(string kind) => SeatsOf(kind).Gunner;

        /// <summary>Ghế `seat` có cầm súng không. TS: isGunnerSeat.</summary>
        public static bool IsGunnerSeat(string kind, int seat)
        {
            SeatTable s = SeatsOf(kind);
            return seat >= 0 && (seat == s.Gunner || seat == s.Gunner2);
        }


        /// <summary>Trụ đại liên và đầu nòng theo hướng `yaw`, góc ngẩng `pitch` (TS: mountMuzzle). Trụ phụ không dùng.</summary>
        public static Muzzle MountMuzzle(string kind, VehiclePose v, double yaw, double pitch)
        {
            V3 m = SeatsOf(kind).Mount;
            V3 pivot = VehicleLocal(v, m.X, m.Y, m.Z);
            double cp = Math.Cos(pitch);
            var d = new V3(Math.Sin(yaw) * cp, Math.Sin(pitch), Math.Cos(yaw) * cp);
            var o = new V3(pivot.X + d.X * MountSpec.Barrel, pivot.Y + d.Y * MountSpec.Barrel, pivot.Z + d.Z * MountSpec.Barrel);
            return new Muzzle(pivot, o, d);
        }

        /// <summary>Đầu nòng pháo xe tăng theo tư thế, hướng tháp, góc nòng (TS: cannonMuzzle).</summary>
        public static Muzzle CannonMuzzle(VehiclePose t, double turret, double pitch)
        {
            double cp = Math.Cos(pitch);
            var d = new V3(Math.Sin(turret) * cp, Math.Sin(pitch), Math.Cos(turret) * cp);
            double pivotY = t.Y + TankSpec.GunY;
            var o = new V3(t.X + d.X * TankSpec.Barrel, pivotY + d.Y * TankSpec.Barrel, t.Z + d.Z * TankSpec.Barrel);
            return new Muzzle(new V3(t.X, pivotY, t.Z), o, d);
        }

        /// <summary>
        /// Góc nòng pháo để đạn bay cong rơi đúng mục tiêu cách d mét, cao hơn nòng dy mét, kẹp trong cung pháo
        /// (TS: cannonPitch, squad.ts 486-490).
        /// </summary>
        public static double CannonPitch(double d, double dy, double velocity = TankSpec.Velocity)
        {
            const double g = 9.81;
            double drop = g * d * d / (2 * velocity * velocity);
            return Math.Max(TankSpec.PitchDown, Math.Min(TankSpec.PitchUp, Math.Atan2(dy + drop, Math.Max(1, d))));
        }
    }
}
