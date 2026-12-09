using System;
using System.Collections.Generic;
using TenTides.Core.Combat;
using UnityEngine;

namespace TenTides.UI
{
    /// <summary>Loại vạch ngắm theo ống (sights.json "reticle" của ống có kính).</summary>
    public enum ScopeReticleKind
    {
        None = 0,
        /// <summary>4x: chữ thập mảnh + chấm đỏ giữa.</summary>
        Cross = 1,
        /// <summary>8x trở lên: chữ thập mảnh + vạch dày ba phía (mil).</summary>
        Mil = 2,
        /// <summary>2x (ACOG): chữ V đỏ, đỉnh đúng tâm.</summary>
        Chevron = 3,
    }

    /// <summary>Một vạch bù đạn rơi (BDC): cự ly (m) và tan của góc rơi so với vạch zero.</summary>
    public struct ScopeTick
    {
        public int Meters;
        public float TanAngle;
        /// <summary>Độ lệch dọc so với tâm, theo điểm ảnh của màn hình đang dùng (dương = xuống dưới).</summary>
        public float OffsetPx;
        /// <summary>Độ dài vạch theo đơn vị vh của web (max(1,2; 6 − d/150)).</summary>
        public float WidthVh;
    }

    /// <summary>Dữ liệu ống ngắm HudBinder đổ vào HudModel mỗi khung.</summary>
    public sealed class ScopeState
    {
        /// <summary>Đang nhìn qua ống kính (ngắm và súng có ống có kính).</summary>
        public bool Active;
        public string SightName = string.Empty;
        public float Zoom = 1f;
        public ScopeReticleKind Reticle;
        /// <summary>Tiến độ đưa súng lên ngắm 0–1 (FireStance.AdsT).</summary>
        public float AdsT;
        /// <summary>Thước ngắm đang chỉnh (m).</summary>
        public float ZeroMeters = 100f;
        public float BulletVelocity = 800f;
        public float MaxRangeMeters = 600f;
        /// <summary>Góc nhìn dọc THẬT của camera (độ), thu dần lúc đưa súng lên.</summary>
        public float CameraFovDeg = 70f;
        /// <summary>Hướng nhìn đã làm mượt (độ), để tính thị sai.</summary>
        public float LookYawDeg;
        public float LookPitchDeg;
        /// <summary>Tốc độ đi ngang (m/s), để tính lắc người khi di chuyển.</summary>
        public float SpeedMps;
        public readonly List<ScopeTick> Ticks = new List<ScopeTick>(8);
    }

    /// <summary>
    /// Phép tính ống ngắm: kích cỡ vành kính, vạch bù đạn rơi, độ hiện dần, thị sai khi lắc.
    /// // TS: apps/client/src/game/battle/BattleHud.tsx dòng 134–228 (ScopeView), battle.css dòng 183–315.
    /// </summary>
    public static class ScopeMath
    {
        /// <summary>
        /// Bán kính vành kính theo vmin (web: ống bội thấp có ô nhìn rộng, 15x trở lên hẹp nhất).
        /// // TS: BattleHud.tsx dòng 187.
        /// </summary>
        public static float EyeRadiusVmin(float zoom)
        {
            return zoom <= 2f ? 44f : zoom <= 4f ? 36f : zoom < 15f ? 32f : 28f;
        }

        /// <summary>Chuyển tên "reticle" trong sights.json sang loại vạch.</summary>
        public static ScopeReticleKind ReticleOf(string reticle)
        {
            switch (reticle)
            {
                case "cross": return ScopeReticleKind.Cross;
                case "mil": return ScopeReticleKind.Mil;
                case "chevron": return ScopeReticleKind.Chevron;
                default: return ScopeReticleKind.None;
            }
        }

        /// <summary>
        /// Kính hiện dần trong lúc đưa súng lên ngắm (web: fade theo thời gian ngắm). Dùng AdsT làm tiến độ, mờ hẳn đến 0,5 rồi đầy ở 0,9.
        /// </summary>
        public static float Opacity(float adsT)
        {
            return Mathf.Clamp01((adsT - 0.5f) / 0.4f);
        }

        /// <summary>
        /// Vạch bù đạn rơi (chỉ ống từ 4x trở lên): vạch mỗi 100 m kể từ trên cự ly zero, kéo tới tầm đạn tối đa, bỏ vạch
        /// quá sát vạch trước và dừng khi lệch quá 30 vh khỏi tâm.
        /// // TS: BattleHud.tsx dòng 154–173.
        /// </summary>
        public static void ComputeTicks(
            float zoom,
            float bulletVelocity,
            float zeroMeters,
            float maxRangeMeters,
            float cameraFovDeg,
            float baseFovDeg,
            float viewportHeightPx,
            List<ScopeTick> output)
        {
            output.Clear();
            if (zoom < 4f || bulletVelocity <= 1f || zeroMeters <= 0f)
            {
                return;
            }

            double halfTanView = Math.Tan(Math.Max(1f, baseFovDeg) * Math.PI / 360.0) / zoom;
            double halfTanCam = Math.Tan(Math.Clamp(cameraFovDeg, 0.5f, 170f) * Math.PI / 360.0);
            double lift = BulletPhysics.BulletDrop(bulletVelocity, zeroMeters) / zeroMeters;
            double lastY = 0.0;
            for (double d = Math.Ceiling((zeroMeters + 1.0) / 100.0) * 100.0; d <= maxRangeMeters; d += 100.0)
            {
                double angle = BulletPhysics.BulletDrop(bulletVelocity, d) / d - lift;
                double y = 50.0 * Math.Tan(angle) / halfTanView;
                if (y > 30.0)
                {
                    break;
                }

                if (y - lastY < 1.4)
                {
                    continue;
                }

                lastY = y;
                double ta = Math.Tan(angle);
                output.Add(new ScopeTick
                {
                    Meters = (int)d,
                    TanAngle = (float)ta,
                    OffsetPx = (float)(viewportHeightPx * 0.5 * ta / halfTanCam),
                    WidthVh = (float)Math.Max(1.2, 6.0 - d / 150.0),
                });
            }
        }
    }

    /// <summary>
    /// Thị sai nhẹ của ống: vành kính bám theo hướng nhìn có độ trễ nên khi xoay chuột nó "trôi" ngược chiều một chút,
    /// cộng thêm lắc nhịp thở khi di chuyển. Chỉ thay đổi hình, không ảnh hưởng đường đạn.
    /// </summary>
    public sealed class ScopeParallax
    {
        /// <summary>Tốc độ bám của vành kính (1/giây): càng nhỏ càng trễ.</summary>
        public const float FollowRate = 9f;
        /// <summary>Lệch tối đa của vành kính, tính theo độ góc nhìn của ống.</summary>
        public const float MaxLagDeg = 0.9f;
        /// <summary>Hệ số giảm khi đứng yên: lắc nhẹ cả lúc đứng (nhịp thở).</summary>
        public const float IdleSway = 0.12f;

        private float _lagYaw;
        private float _lagPitch;
        private float _time;
        private bool _init;

        /// <summary>Lệch hiện tại của vành kính (px, màn hình y hướng xuống).</summary>
        public Vector2 OffsetPx { get; private set; }

        public void Reset()
        {
            _init = false;
            OffsetPx = Vector2.zero;
        }

        /// <summary>
        /// Cập nhật một khung. Độ lệch góc quy ra điểm ảnh theo góc nhìn của ống (zoom đã chia vào cameraFovDeg).
        /// </summary>
        public Vector2 Step(float yawDeg, float pitchDeg, float speedMps, float cameraFovDeg, float viewportHeightPx, float dt)
        {
            if (dt <= 0f)
            {
                return OffsetPx;
            }

            if (!_init)
            {
                _init = true;
                _lagYaw = yawDeg;
                _lagPitch = pitchDeg;
            }

            _time += dt;
            float follow = Mathf.Min(1f, dt * FollowRate);
            _lagYaw += Mathf.DeltaAngle(_lagYaw, yawDeg) * follow;
            _lagPitch += (pitchDeg - _lagPitch) * follow;

            float dYaw = Mathf.Clamp(Mathf.DeltaAngle(_lagYaw, yawDeg), -MaxLagDeg, MaxLagDeg);
            float dPitch = Mathf.Clamp(pitchDeg - _lagPitch, -MaxLagDeg, MaxLagDeg);

            // Lắc nhịp thở / bước chân: biên độ theo tốc độ đi, hai tần số khác nhau cho hai trục (tính bằng px của màn hình).
            float move = Mathf.Clamp01(speedMps / 4f);
            float amp = Mathf.Lerp(IdleSway, 1f, move) * 0.0035f * viewportHeightPx;
            float swayX = Mathf.Sin(_time * 1.9f) * amp;
            float swayY = Mathf.Sin(_time * 1.3f + 1.1f) * amp * 1.3f;

            // Ống phóng đại càng cao thì cùng một độ trễ góc ra nhiều px hơn; chặn ở 3,5% chiều cao màn hình cho khỏi văng.
            float pxPerDeg = viewportHeightPx * 0.5f / Mathf.Tan(Mathf.Clamp(cameraFovDeg, 0.5f, 170f) * 0.5f * Mathf.Deg2Rad) * Mathf.Deg2Rad;
            float maxPx = viewportHeightPx * 0.035f;
            float lagX = Mathf.Clamp(-dYaw * pxPerDeg * 0.25f, -maxPx, maxPx);
            float lagY = Mathf.Clamp(-dPitch * pxPerDeg * 0.25f, -maxPx, maxPx);
            OffsetPx = new Vector2(lagX + swayX, lagY + swayY);
            return OffsetPx;
        }
    }
}
