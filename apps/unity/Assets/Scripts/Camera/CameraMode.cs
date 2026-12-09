using UnityEngine;

namespace TenTides.CameraSystem
{
    /// <summary>
    /// Chế độ camera hiện hoạt do CameraDirector điều phối qua CinemachineBrain.
    /// </summary>
    public enum CameraMode
    {
        Soldier = 0,
        Vehicle = 1,
        Heli = 2,
        Naval = 3,
        Killcam = 4,
        Spectator = 5,
    }

    /// <summary>
    /// Tư thế và thông số ống kính mong muốn do từng bộ điều khiển (xe, trực thăng, tàu, killcam, spectator) đẩy vào CameraDirector.
    /// </summary>
    public struct CameraRigPose
    {
        public Vector3 Position;
        public Vector3 LookAt;
        public Vector3 FollowPivot;
        public float RollDeg;
        public float FovDeg;
        public float ZoomFactor;
        public bool Deocclude;
        public float DeoccludeMinDistance;
        public int DeoccludeLayerMask;
    }

    /// <summary>
    /// Luật thuần chọn chế độ camera theo trạng thái trận và tính thời gian chuyển mượt (blend).
    /// Có thể gọi trực tiếp trong EditMode test mà không cần scene hay Play mode.
    /// </summary>
    public static class CameraSelectionLogic
    {
        public const float DefaultBlendDurationSec = 0.32f;
        public const float MinVehicleBlendSec = 0.25f;
        public const float MaxVehicleBlendSec = 0.40f;
        public const float RespawnCutDistanceMeters = 80f;

        /// <summary>
        /// Chọn chế độ camera theo thứ tự ưu tiên: Killcam &gt; Spectator &gt; Trực thăng &gt; Hải chiến &gt; Xe mặt đất &gt; Lính.
        /// </summary>
        public static CameraMode SelectMode(
            bool killcamActive,
            bool spectatorActive,
            bool inHeli,
            bool inNaval,
            bool inVehicle)
        {
            if (killcamActive) return CameraMode.Killcam;
            if (spectatorActive) return CameraMode.Spectator;
            if (inHeli) return CameraMode.Heli;
            if (inNaval) return CameraMode.Naval;
            if (inVehicle) return CameraMode.Vehicle;
            return CameraMode.Soldier;
        }

        /// <summary>
        /// Kiểm tra một chế độ có thuộc nhóm phương tiện (xe, trực thăng, tàu) hay không.
        /// </summary>
        public static bool IsVehicleMode(CameraMode mode)
        {
            return mode == CameraMode.Vehicle
                || mode == CameraMode.Heli
                || mode == CameraMode.Naval;
        }

        /// <summary>
        /// Tính thời gian blend (giây) khi chuyển từ <paramref name="from"/> sang <paramref name="to"/>.
        /// Lên/xuống xe luôn chuyển mượt trong khoảng 0.25–0.4 s; chuyển killcam/spectator/hồi sinh ở cự ly quá xa sẽ cắt thẳng.
        /// </summary>
        public static float ResolveBlendDuration(
            CameraMode from,
            CameraMode to,
            float distanceMeters,
            float vehicleBlendSec = DefaultBlendDurationSec,
            float cutDistanceMeters = RespawnCutDistanceMeters)
        {
            if (from == to)
            {
                return 0f;
            }

            float clampedVehicleBlend = Mathf.Clamp(vehicleBlendSec, MinVehicleBlendSec, MaxVehicleBlendSec);
            if (IsVehicleMode(from) || IsVehicleMode(to))
            {
                // Khi gục sang killcam ở rất xa thì cắt thẳng; lên/xuống xe bình thường luôn blend mượt 0.25–0.4 s.
                if (to == CameraMode.Killcam && distanceMeters > cutDistanceMeters)
                {
                    return 0f;
                }
                return clampedVehicleBlend;
            }

            if (distanceMeters > cutDistanceMeters)
            {
                return 0f;
            }

            return clampedVehicleBlend;
        }
    }
}
