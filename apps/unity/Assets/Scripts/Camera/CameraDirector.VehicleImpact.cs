using TenTides.Settings;
using UnityEngine;

namespace TenTides.CameraSystem
{
    /// <summary>
    /// Đường cong rung khi XE MẶT ĐẤT / TÀU va chạm (không phải trực thăng). Bản web chỉ có đường cong trực thăng
    /// (Heli.tsx dòng 518, tuyến tính, cắt ở 2 m/s); xe nặng và va gần mặt đất nên Unity dùng đường cong riêng:
    /// dưới 3 m/s không rung, rồi tăng mượt (smoothstep) tới trần ở 20 m/s. Không có TS tương ứng.
    /// </summary>
    public static class VehicleImpactShake
    {
        public const float MinSpeed = 3f;
        public const float FullSpeed = 20f;
        public const float MinStrength = 0.06f;
        public const float MaxStrength = 0.75f;

        /// <summary>Cường độ Impulse 0–<see cref="MaxStrength"/> cho tốc độ va chạm (m/s); 0 khi tắt rung hoặc va quá nhẹ.</summary>
        public static float Strength(double impactSpeed, in GameSettingsData settings)
        {
            if (!GameSettings.IsScreenShakeEnabled(in settings) || double.IsNaN(impactSpeed) || impactSpeed <= MinSpeed)
            {
                return 0f;
            }

            float t = Mathf.Clamp01((float)((impactSpeed - MinSpeed) / (FullSpeed - MinSpeed)));
            float eased = t * t * (3f - 2f * t);
            return Mathf.Lerp(MinStrength, MaxStrength, eased);
        }
    }

    public sealed partial class CameraDirector
    {
        /// <summary>
        /// Rung camera khi xe (không phải trực thăng) va chạm tại `worldPos` với tốc độ `impactSpeed` m/s.
        /// Dùng <see cref="VehicleImpactShake"/> thay vì đường cong trực thăng của <see cref="EmitHeliImpact"/>.
        /// </summary>
        public void EmitVehicleImpact(Vector3 worldPos, double impactSpeed)
        {
            float strength = VehicleImpactShake.Strength(impactSpeed, GameSettings.Current);
            if (strength <= 0f)
            {
                return;
            }

            EnsureImpulseSources();
            if (hurtImpulseSource != null)
            {
                hurtImpulseSource.GenerateImpulseAtPositionWithVelocity(worldPos, Vector3.down * strength);
                ImpulseCount++;
            }
        }
    }
}
