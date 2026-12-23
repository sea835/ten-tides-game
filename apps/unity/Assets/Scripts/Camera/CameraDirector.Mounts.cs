using TenTides.Settings;
using UnityEngine;

namespace TenTides.CameraSystem
{
    /// <summary>Cường độ rung mỗi viên của đại liên gắn (xe, thuyền, súng cửa trực thăng, ụ súng): nhẹ nhưng liên tục, mạnh hơn khi xe chạy và khi nòng quá nhiệt.</summary>
    public static class MountShake
    {
        public const float PerShot = 0.05f;
        public const float MovingExtra = 0.03f;
        public const float Overheat = 0.25f;

        /// <summary>0 khi tắt rung màn hình.</summary>
        public static float Strength(float moving01, bool overheated, in GameSettingsData settings)
        {
            if (!GameSettings.IsScreenShakeEnabled(in settings)) return 0f;
            if (overheated) return Overheat;
            return PerShot + MovingExtra * Mathf.Clamp01(moving01);
        }
    }

    public sealed partial class CameraDirector
    {
        /// <summary>Rung camera cho một viên đại liên gắn do MÌNH bắn (người khác bắn không rung màn hình mình).</summary>
        public void EmitMountFire(Vector3 worldPos, float moving01, bool overheated)
        {
            float strength = MountShake.Strength(moving01, overheated, GameSettings.Current);
            if (strength <= 0f) return;
            EnsureImpulseSources();
            if (hurtImpulseSource == null) return;
            hurtImpulseSource.GenerateImpulseAtPositionWithVelocity(worldPos, Vector3.down * strength);
            ImpulseCount++;
        }
    }
}
