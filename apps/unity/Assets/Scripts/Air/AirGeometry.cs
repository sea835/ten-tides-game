using System;
using TenTides.Core;
using TenTides.Core.Air;
using TenTides.Core.Vehicles;
using TenTides.Localization;

namespace TenTides.AirView
{
    /// <summary>
    /// Bảng ghế, trụ súng máy cửa hông trực thăng (SEATS.heli trong packages/content/src/vehicles.ts)
    /// và thông số ụ phòng không AA. Giữ ở AirView vì Core/Vehicles chưa mở rộng cho "heli".
    /// </summary>
    public static class AirGeometry
    {
        /// <summary>Toạ độ ghế trên trực thăng theo hệ riêng (x dương = trái, y cao từ đáy càng, z dương = mũi).</summary>
        public static readonly V3[] HeliSeats =
        {
            new V3(0.4, 0.95, 1.2),   // 0: Phi công
            new V3(0.95, 0.85, -0.2), // 1: Súng máy cửa trái
            new V3(-0.95, 0.85, -0.2),// 2: Súng máy cửa phải
            new V3(-0.4, 0.95, 1.2),  // 3: Ghế phụ
        };

        /// <summary>Tên ghế gốc tiếng Việt (khoá tra bảng); hiển thị qua <see cref="HeliSeatName"/>.</summary>
        public static readonly string[] HeliSeatNames =
        {
            "Phi công",
            "Súng máy cửa trái",
            "Súng máy cửa phải",
            "Ghế phụ",
        };

        /// <summary>Tên ghế đã dịch theo ngôn ngữ hiện tại (chỉ số ngoài khoảng thì kẹp vào 0–3).</summary>
        public static string HeliSeatName(int seat)
        {
            return Loc.Tr(HeliSeatNames[Math.Max(0, Math.Min(seat, HeliSeatNames.Length - 1))]);
        }

        /// <summary>Trụ xoay súng máy cửa trái (ghế 1) và cửa phải (ghế 2) theo hệ riêng trực thăng.</summary>
        public static readonly V3 DoorMountLeft = new V3(1.45, 1.35, 0.35);
        public static readonly V3 DoorMountRight = new V3(-1.45, 1.35, 0.35);

        /// <summary>Thông số ụ phòng không AA (khi có ụ AA trong state hoặc kiểm thử).</summary>
        public static class AaEmplacementSpec
        {
            public const double Hp = 360;
            public static readonly double[] Half = { 1.3, 0.8, 1.3 };
            public const double Enter = 3.0;
            public static readonly V3 Seat = new V3(0.0, 0.55, -0.55);
            public static readonly V3 Mount = new V3(0.0, 1.45, 0.0);
        }

        public static bool IsHeliGunnerSeat(int seat) => seat == 1 || seat == 2;

        public static V3 HeliLocal(in HeliPose v, double lx, double ly, double lz)
        {
            double c = Math.Cos(v.RotY);
            double s = Math.Sin(v.RotY);
            return new V3(v.X + c * lx + s * lz, v.Y + ly, v.Z - s * lx + c * lz);
        }

        public static V3 HeliSeatPos(in HeliPose v, int seat)
        {
            V3 s = seat >= 0 && seat < HeliSeats.Length ? HeliSeats[seat] : HeliSeats[0];
            return HeliLocal(in v, s.X, s.Y, s.Z);
        }

        public static Muzzle HeliMountMuzzle(in HeliPose v, double yaw, double pitch, int seat)
        {
            V3 m = seat == 2 ? DoorMountRight : DoorMountLeft;
            V3 pivot = HeliLocal(in v, m.X, m.Y, m.Z);
            double cp = Math.Cos(pitch);
            var d = new V3(Math.Sin(yaw) * cp, Math.Sin(pitch), Math.Cos(yaw) * cp);
            var o = new V3(
                pivot.X + d.X * MountSpec.Barrel,
                pivot.Y + d.Y * MountSpec.Barrel,
                pivot.Z + d.Z * MountSpec.Barrel);
            return new Muzzle(pivot, o, d);
        }
    }
}
