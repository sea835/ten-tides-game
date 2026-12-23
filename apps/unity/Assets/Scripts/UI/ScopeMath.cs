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
        /// <summary>Vỏ rỗng của cơ chế nín thở cũ (đã bỏ theo yêu cầu chủ dự án 2026-12-23); giữ để ScopeElement/ảnh chụp biên dịch được.</summary>
        public readonly ScopeBreath Breath = new ScopeBreath();

        /// <summary>Không còn nín thở: <paramref name="holdKey"/> bị bỏ qua. Chỉ giữ đồng hồ pha cho lắc nhẹ khi đang nhìn qua ống.</summary>
        public void StepBreath(float dt, bool holdKey)
        {
            Breath.Step(dt, Active && AdsT > ScopeBreath.ScopedAdsT, holdKey);
        }
    }

    /// <summary>
    /// Đã BỎ hơi thở / nín thở khi ngắm ống (chủ dự án, 2026-12-23): không nhịp thở, không giữ Shift, không cạn hơi. Lớp này chỉ còn là
    /// vỏ rỗng (mọi hệ số cố định) để mã ngoài vùng còn gọi được; xoá cùng ScopeElement.Breath và ScopeB6Shots khi dọn.
    /// </summary>
    public sealed class ScopeBreath
    {
        /// <summary>Ngưỡng AdsT để tính là đang nhìn qua ống (web: adsT &gt; 0.6).</summary>
        public const float ScopedAdsT = 0.6f;

        public float Level => 1f;
        public bool Holding => false;
        public bool Exhausted => false;
        public float SwayK => 1f;
        public float HeldAmount => 0f;
        public float ExhaustAmount => 0f;
        /// <summary>Thời gian cộng dồn lúc đang ngắm (s).</summary>
        public float Time { get; private set; }

        public void Reset() => Time = 0f;

        public void Step(float dt, bool scoped, bool holdKey)
        {
            if (dt > 0f && scoped) Time += dt;
        }
    }

    /// <summary>
    /// Rung tay rất nhẹ khi nhìn qua ống, theo tư thế (nằm sấp vững nhất, di chuyển lắc nhiều). Không có nhịp thở: sóng nhanh, biên độ
    /// nhỏ nên đọc như run tay chứ không phải phập phồng. Kết quả là hai góc xoay (rad) cho camera.
    /// </summary>
    public static class ScopeSway
    {
        /// <summary>Biên độ gốc (rad) khi đứng (0,0006 ≈ 0,03°: bằng 43% mức cũ, vì không còn nín thở để dập lắc).</summary>
        public const float BaseAmplitudeRad = 0.0006f;

        /// <summary>Biên độ lắc (rad): <c>0,0006 · (nằm sấp 0,3 | ngồi 0,65 | 1) · (đang di chuyển 2,2 | 1)</c>.</summary>
        public static float Amplitude(bool prone, bool crouching, bool moving)
        {
            return BaseAmplitudeRad * (prone ? 0.3f : crouching ? 0.65f : 1f) * (moving ? 2.2f : 1f);
        }

        /// <summary>Hai góc lắc (rad) tại thời điểm <paramref name="tSec"/> với biên độ <paramref name="amp"/> (tần số cao, tỉ số lệch để không lặp).</summary>
        public static void Angles(float tSec, float amp, out float yawRad, out float pitchRad)
        {
            yawRad = amp * (Mathf.Sin(tSec * 7.3f) + 0.45f * Mathf.Sin(tSec * 11.1f + 1.3f));
            pitchRad = amp * (0.8f * Mathf.Sin(tSec * 6.1f + 2f) + 0.5f * Mathf.Sin(tSec * 9.7f + 0.4f));
        }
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

        /// <summary>Hệ số khuếch đại độ lệch vành kính thành độ lệch mắt: lệch vài px đã thấy bóng mép dày lên một phía.</summary>
        public const float ShadowGain = 3f;
        /// <summary>Độ lệch bóng tối đa so với bán kính vành kính (không để bóng nuốt cả ô nhìn).</summary>
        public const float ShadowMaxFrac = 0.35f;

        /// <summary>Vị trí vành kính: chỉ còn thị sai (không còn nhịp thở hay cạn hơi làm lắc thêm).</summary>
        public static Vector2 RingOffset(Vector2 parallaxPx, ScopeBreath breath, float viewportHeightPx)
        {
            return parallaxPx;
        }

        /// <summary>Bóng mép không còn trôi theo hơi thở.</summary>
        public static Vector2 ShadowDrift(ScopeBreath breath, float radiusPx)
        {
            return Vector2.zero;
        }

        /// <summary>
        /// Độ lệch bóng mép (px, màn hình y hướng xuống): mắt lệch về phía nào thì bóng dày lên phía đó, phía ngược lại sáng ra.
        /// Đầu vào là độ lệch của vành kính (thị sai + lắc) và độ trôi do hơi thở; kẹp ở <see cref="ShadowMaxFrac"/> bán kính.
        /// Lệch 0 cho 0: bóng đều quanh vành.
        /// </summary>
        public static Vector2 ShadowOffset(Vector2 ringOffsetPx, Vector2 driftPx, float radiusPx)
        {
            Vector2 e = ringOffsetPx * ShadowGain + driftPx;
            float max = Mathf.Max(0f, radiusPx) * ShadowMaxFrac;
            return Vector2.ClampMagnitude(e, max);
        }

        /// <summary>
        /// Bề dày bóng mép (px) tại hướng <paramref name="dir"/> (từ tâm ra mép): bề dày gốc cộng phần lệch chiếu lên hướng đó,
        /// không âm. Phía lệch tới dày hơn gốc, phía đối diện mỏng hơn (về 0 = mép sáng hẳn).
        /// </summary>
        public static float ShadowThickness(Vector2 shadowOffset, float baseThicknessPx, Vector2 dir)
        {
            return Mathf.Max(0f, baseThicknessPx + Vector2.Dot(shadowOffset, dir.normalized));
        }

        /// <summary>
        /// Dịch tâm của vành bóng thứ <paramref name="i"/> (0 = ngoài cùng sát mép, n−1 = trong cùng) so với tâm vành kính: vành trong
        /// dịch ngược chiều lệch nhiều hơn nên phía lệch tới lấn vào trong (dày), phía đối diện bị đẩy ra ngoài mép (sáng).
        /// Vành trong cùng dịch đúng bằng độ lệch.
        /// </summary>
        public static Vector2 ShadowRingShift(Vector2 shadowOffset, int i, int n)
        {
            return n <= 0 ? Vector2.zero : -shadowOffset * ((i + 1f) / n);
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
    /// cộng thêm lắc bước chân khi di chuyển. Chỉ thay đổi hình, không ảnh hưởng đường đạn.
    /// </summary>
    public sealed class ScopeParallax
    {
        /// <summary>Tốc độ bám của vành kính (1/giây): càng nhỏ càng trễ.</summary>
        public const float FollowRate = 9f;
        /// <summary>Lệch tối đa của vành kính, tính theo độ góc nhìn của ống.</summary>
        public const float MaxLagDeg = 0.9f;
        /// <summary>Hệ số giảm khi đứng yên: gần như đứng im (không còn nhịp thở).</summary>
        public const float IdleSway = 0.04f;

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

            // Lắc bước chân: biên độ theo tốc độ đi, hai tần số khác nhau cho hai trục (tính bằng px của màn hình).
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
