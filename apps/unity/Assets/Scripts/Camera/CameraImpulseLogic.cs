using System;
using TenTides.Core.Protocol;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.CameraSystem
{
    /// <summary>
    /// Tính toán cường độ rung camera (Cinemachine Impulse) theo loại sự kiện, khoảng cách và cài đặt trợ năng.
    /// </summary>
    public static class CameraImpulseLogic
    {
        public const float MaxExplosionStrength = 1.4f;
        public const float FragBaseStrength = 1.15f;
        public const float FragFullRadiusMeters = 2.5f;
        public const float FragMaxRadiusMeters = 35f;

        public const float ShellBaseStrength = 1.35f;
        public const float ShellFullRadiusMeters = 4.5f;
        public const float ShellMaxRadiusMeters = 60f;

        public const float TankCannonBaseStrength = 0.55f;
        public const float TankCannonFullRadiusMeters = 3f;
        public const float TankCannonMaxRadiusMeters = 35f;

        public const float MortarFireBaseStrength = 0.30f;
        public const float MortarFireFullRadiusMeters = 2.5f;
        public const float MortarFireMaxRadiusMeters = 24f;

        public const float MaxHurtStrength = 0.6f;

        /// <summary>
        /// Hệ số suy giảm tuyến tính-mượt từ 1 (trong vùng fullRadius) về 0 (từ maxRadius trở ra).
        /// </summary>
        public static float ComputeDistanceAttenuation(float distanceMeters, float fullRadiusMeters, float maxRadiusMeters)
        {
            if (float.IsNaN(distanceMeters) || float.IsInfinity(distanceMeters) || maxRadiusMeters <= 0f)
            {
                return 0f;
            }

            float d = Mathf.Max(0f, distanceMeters);
            float fullR = Mathf.Max(0f, fullRadiusMeters);
            if (d <= fullR)
            {
                return 1f;
            }
            if (d >= maxRadiusMeters || maxRadiusMeters <= fullR)
            {
                return 0f;
            }

            float t = 1f - (d - fullR) / (maxRadiusMeters - fullR);
            // Smoothstep nhẹ để cảm giác giảm theo khoảng cách tự nhiên hơn.
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// Tính cường độ rung khi nổ (BoomMessage). Trả 0 nếu screenShakeDisabled bật hoặc là khói/lựu choáng.
        /// </summary>
        // TS: apps/client/src/game/battle/Effects.tsx dòng 603–617, Wreckage.tsx dòng 224
        public static float ComputeExplosionStrength(string kind, float distanceMeters, in GameSettingsData settings)
        {
            if (!GameSettings.IsScreenShakeEnabled(in settings))
            {
                return 0f;
            }

            if (string.Equals(kind, BoomMessage.KindValues.Smoke, StringComparison.Ordinal)
                || string.Equals(kind, BoomMessage.KindValues.Flash, StringComparison.Ordinal))
            {
                return 0f;
            }

            bool isBig = string.Equals(kind, BoomMessage.KindValues.Shell, StringComparison.Ordinal);
            float baseAmp = isBig ? ShellBaseStrength : FragBaseStrength;
            float fullR = isBig ? ShellFullRadiusMeters : FragFullRadiusMeters;
            float maxR = isBig ? ShellMaxRadiusMeters : FragMaxRadiusMeters;

            float atten = ComputeDistanceAttenuation(distanceMeters, fullR, maxR);
            return Mathf.Clamp(baseAmp * atten, 0f, MaxExplosionStrength);
        }

        /// <summary>
        /// Tính cường độ rung khi bắn pháo xe tăng.
        /// </summary>
        // TS: apps/client/src/game/battle/Vehicles.tsx dòng 444
        public static float ComputeTankCannonStrength(float distanceMeters, bool isLocalShooter, in GameSettingsData settings)
        {
            if (!GameSettings.IsScreenShakeEnabled(in settings))
            {
                return 0f;
            }

            if (isLocalShooter)
            {
                return TankCannonBaseStrength;
            }

            return TankCannonBaseStrength * ComputeDistanceAttenuation(distanceMeters, TankCannonFullRadiusMeters, TankCannonMaxRadiusMeters);
        }

        /// <summary>
        /// Tính cường độ rung khi bắn cối 82mm.
        /// </summary>
        // TS: apps/client/src/game/battle/Emplacements.tsx dòng 426
        public static float ComputeMortarFireStrength(float distanceMeters, bool isLocalShooter, in GameSettingsData settings)
        {
            if (!GameSettings.IsScreenShakeEnabled(in settings))
            {
                return 0f;
            }

            if (isLocalShooter)
            {
                return MortarFireBaseStrength;
            }

            return MortarFireBaseStrength * ComputeDistanceAttenuation(distanceMeters, MortarFireFullRadiusMeters, MortarFireMaxRadiusMeters);
        }

        /// <summary>
        /// Tính cường độ rung khi người chơi cục bộ trúng đạn.
        /// </summary>
        // TS: apps/client/src/game/battle/Shooter.tsx dòng 424
        public static float ComputeHurtStrength(double damageAmount, in GameSettingsData settings)
        {
            if (!GameSettings.IsScreenShakeEnabled(in settings) || damageAmount <= 0.0)
            {
                return 0f;
            }

            return Mathf.Clamp((float)(damageAmount / 120.0), 0.08f, MaxHurtStrength);
        }

        /// <summary>
        /// Tính cường độ rung khi trực thăng va chạm mạnh.
        /// </summary>
        // TS: apps/client/src/game/battle/Heli.tsx dòng 518
        public static float ComputeHeliImpactStrength(double impactSpeed, in GameSettingsData settings)
        {
            if (!GameSettings.IsScreenShakeEnabled(in settings) || impactSpeed <= 2.0)
            {
                return 0f;
            }

            return Mathf.Clamp((float)(impactSpeed * 0.045), 0.05f, 0.9f);
        }

        /// <summary>
        /// Gain áp lên CinemachineImpulseListener: về 0 khi tắt rung màn hình, giảm khi ngắm qua ống ngắm zoom cao.
        /// </summary>
        // TS: apps/client/src/game/LocalPlayer.tsx dòng 1115
        public static float ComputeListenerGain(in GameSettingsData settings, float zoomFactor)
        {
            if (!GameSettings.IsScreenShakeEnabled(in settings))
            {
                return 0f;
            }

            if (zoomFactor >= 3f)
            {
                return Mathf.Clamp(3f / zoomFactor, 0.15f, 1f);
            }

            return 1f;
        }
    }
}
