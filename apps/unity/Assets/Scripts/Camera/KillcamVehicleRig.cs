using System;
using TenTides.Core;

namespace TenTides.CameraSystem
{
    /// <summary>
    /// Camera killcam khi kẻ giết ngồi trong xe: vai lính (KillcamView) sẽ nằm trong thân xe, nên lùi ra sau và lên trên xe,
    /// vẫn nhìn theo hướng nòng đang ngắm. Công thức thuần (toạ độ web: +z phía trước ứng với rotY = 0), kiểm được trong EditMode.
    /// Không có bản tương đương trong web: bản web chỉ có camera sát vai (Killcam.tsx dòng 128–138).
    /// </summary>
    public static class KillcamVehicleRig
    {
        /// <summary>Khoảng lùi tối thiểu sau xe (m).</summary>
        public const double MinBack = 6.0;
        /// <summary>Lùi thêm phía sau mũi xe, ngoài nửa chiều dài thân (m).</summary>
        public const double BackMargin = 3.5;
        /// <summary>Cao hơn nóc xe (m).</summary>
        public const double UpMargin = 2.6;
        /// <summary>Lệch sang phải để thấy nòng, không bị thân xe che (m).</summary>
        public const double SideOffset = 1.4;
        /// <summary>Tầm nhìn về phía trước theo hướng ngắm (m), như KillcamView.LookWant.</summary>
        public const double LookDistance = 30.0;

        /// <summary>Nửa kích thước thân {ngang, cao, dọc} theo loại xe; loại lạ coi như xe tăng (khớp VehicleSpecs.Of).</summary>
        public static double[] HalfOf(string kind)
        {
            if (string.IsNullOrEmpty(kind))
            {
                kind = "tank";
            }

            try
            {
                return TenTides.Core.Vehicles.VehicleSpecs.Of(kind).Half;
            }
            catch (NotSupportedException)
            {
                // Trực thăng thuộc Air (không có bảng thân xe): lấy cỡ xe tăng làm mốc.
                return TenTides.Core.Vehicles.VehicleSpecs.Of("tank").Half;
            }
        }

        /// <summary>Độ cao điểm ngắm trên thân (m): nòng / tháp pháo nằm khoảng đó so với mặt đất dưới xe.</summary>
        public static double EyeHeight(double[] half) => half[1] + 0.8;

        /// <summary>Vị trí camera mong muốn: sau xe theo hướng ngắm, trên nóc xe, lệch phải.</summary>
        public static V3 CameraWant(double x, double y, double z, double rotY, double[] half)
        {
            double back = Math.Max(MinBack, half[2] + BackMargin);
            double up = half[1] * 2.0 + UpMargin;
            return new V3(
                x - Math.Sin(rotY) * back - Math.Cos(rotY) * SideOffset,
                y + up,
                z - Math.Cos(rotY) * back + Math.Sin(rotY) * SideOffset);
        }

        /// <summary>Điểm nhìn: xa phía trước theo hướng ngắm, từ độ cao nòng.</summary>
        public static V3 LookWant(double x, double y, double z, double rotY, double aimPitch, double[] half)
        {
            double eyeY = y + EyeHeight(half);
            double cp = Math.Cos(aimPitch);
            return new V3(
                x + Math.Sin(rotY) * cp * LookDistance,
                eyeY + Math.Sin(aimPitch) * LookDistance,
                z + Math.Cos(rotY) * cp * LookDistance);
        }

        /// <summary>Điểm xe mà bộ chống xuyên phải giữ trong tầm nhìn (tâm thân xe, ngang nòng).</summary>
        public static V3 Pivot(double x, double y, double z, double[] half)
        {
            return new V3(x, y + EyeHeight(half), z);
        }
    }
}
