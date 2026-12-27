using TenTides.Core.Combat;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Phần va chạm theo thời gian bay (B-GUN-1, B-GUN-2) của WeaponFxPool: vệt đạn bay theo lực cản (BulletTime thay
    /// len / speed), bụi phụt sau vách khi đạn xuyên, tia lửa + tia phụ khi nảy.
    /// </summary>
    public sealed partial class WeaponFxPool
    {
        /// <summary>
        /// Thời gian vệt đạn bay hết dây cung len (m): rocket theo động cơ, đạn thường có lực cản như server
        /// (BulletPhysics.BulletTime, SERVER-RULES-1209 mục 2).
        /// </summary>
        public static float TracerFlightSec(float speed, float len, Boost? boost)
        {
            if (speed <= 0f || len <= 0f) return 0f;
            return boost.HasValue
                ? (float)BulletPhysics.FlightTime(speed, len, boost)
                : (float)BulletPhysics.BulletTime(speed, len);
        }

        /// <summary>
        /// Quãng đã bay (phần của len, 0–1) sau tt giây với lực cản: s(t) = ln(1 + k·v0·t) / k (ngược của BulletTime).
        /// </summary>
        public static float TracerAlongDrag(float speed, float len, float tt)
        {
            if (len <= 1e-4f || speed <= 0f) return 1f;
            double k = BulletPhysics.BulletDragOf(speed);
            double s = System.Math.Log(1.0 + k * speed * System.Math.Max(0f, tt)) / k;
            return Mathf.Clamp01((float)(s / len));
        }

        /// <summary>
        /// Vị trí đầu vệt đạn thường (không động cơ) sau tt giây: dọc dây cung theo quãng có cản, cộng độ võng so với dây
        /// cung ½·g·(u·T² − t²) (u = phần quãng, T = thời gian bay cả dây cung) để trùng đường cong BulletAt.
        /// </summary>
        private static Vector3 TracerPosDrag(in TracerSlot t, float tt)
        {
            float len = Vector3.Distance(t.Origin, t.End);
            float u = TracerAlongDrag(t.Speed, len, tt);
            Vector3 p = Vector3.Lerp(t.Origin, t.End, u);
            float T = t.FlightSec;
            p.y += 0.5f * (float)BulletPhysics.BulletGravity * Mathf.Max(0f, u * T * T - tt * tt);
            return p;
        }

        private Mesh _clodMesh;

        private Mesh DirtClod()
        {
            if (_clodMesh == null) _ownedFallbacks.Add(_clodMesh = TenTides.WreckSmoke.CombatFx.ClodMesh());
            return _clodMesh;
        }

        /// <summary>Mặt sau vách khi đạn xuyên: bụi + mảnh phụt ra theo hướng đạn (gấp đôi lượng găm thường).</summary>
        public void SpawnExitBurst(Vector3 point, Vector3 normalOut, Vector3 bulletDir, WeaponImpactSurface surface)
        {
            if (!_prewarmed) Prewarm();
            Vector3 n = normalOut.sqrMagnitude > 1e-6f ? normalOut.normalized : bulletDir;
            Vector3 dir = bulletDir.sqrMagnitude > 1e-6f ? (n + bulletDir.normalized * 1.4f).normalized : n;
            SpawnSurfaceImpact(point, dir, surface, 2);
        }

        /// <summary>Đạn nảy: chùm tia lửa vọt theo hướng nảy (web Decals.tsx dòng 377–393) và một vệt mờ ngắn theo viên nảy.</summary>
        public void SpawnRicochetFx(Vector3 point, Vector3 dir, float length, float speed, float nowSec)
        {
            if (!_prewarmed) Prewarm();
            if (dir.sqrMagnitude < 1e-6f) return;
            dir.Normalize();
            EmitSparksBurst(point, dir, 7, 9f, 18f, 0.014f, 0.024f, 0.10f, 0.25f, new Color(1f, 0.80f, 0.42f, 1f));
            if (length > 0.5f && speed > 1f)
            {
                _tracerGateArmed = false; // viên nảy luôn vẽ, không qua lọc viên vạch
                SpawnTracer(point + dir * 0.05f, point + dir * length, speed, nowSec, mine: false);
            }
        }
    }
}
