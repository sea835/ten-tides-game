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
        /// <summary>Hơi thở của người ngắm (nín thở bằng Shift): quyết định độ lắc vành kính và độ trôi bóng mép (B-GUN-6).</summary>
        public readonly ScopeBreath Breath = new ScopeBreath();

        /// <summary>
        /// Cập nhật hơi thở một khung. <paramref name="holdKey"/>: đang giữ phím nín thở (Shift). Chỉ tính là đang ngắm khi
        /// <see cref="Active"/> và AdsT &gt; 0,6 (web: <c>stance.adsT &gt; 0.6</c>).
        /// </summary>
        public void StepBreath(float dt, bool holdKey)
        {
            Breath.Step(dt, Active && AdsT > ScopeBreath.ScopedAdsT, holdKey);
        }
    }

    /// <summary>
    /// Hơi thở khi nhìn qua ống: giữ phím thì nín thở (hình ống gần như đứng yên) tới khi cạn hơi; cạn thì thở dốc, ống lắc mạnh
    /// cho tới khi hồi đủ 40%. Hệ số lắc <see cref="SwayK"/> cũng được WeaponController đọc (qua <see cref="CurrentSwayK"/>) để giảm/tăng lắc camera thật qua ống (<see cref="ScopeSway"/>).
    /// // TS: apps/client/src/game/battle/Shooter.tsx dòng 738–757 (updateSteady): 4 s nín, hồi 2 s (3 s khi cạn), mở lại ở 40%,
    /// hệ số lắc 0,12 / 1 / 1,7 trộn theo dt·6.
    /// </summary>
    public sealed class ScopeBreath
    {
        /// <summary>Ngưỡng AdsT để tính là đang ngắm (web: adsT &gt; 0.6).</summary>
        public const float ScopedAdsT = 0.6f;
        /// <summary>Thời gian nín thở tối đa (s).</summary>
        public const float HoldSeconds = 4f;
        /// <summary>Thời gian hồi đầy hơi khi chưa cạn (s).</summary>
        public const float RecoverSeconds = 2f;
        /// <summary>Thời gian hồi đầy hơi sau khi cạn (s): thở dốc nên chậm hơn.</summary>
        public const float RecoverExhaustedSeconds = 3f;
        /// <summary>Phải hồi tới mức này thì mới nín thở lại được.</summary>
        public const float ReopenAt = 0.4f;
        /// <summary>Hệ số lắc khi đang nín thở: gần như đứng yên (web 0,12).</summary>
        public const float SwayHeld = 0.12f;
        /// <summary>Hệ số lắc khi cạn hơi (web 1,7).</summary>
        public const float SwayExhausted = 1.7f;
        /// <summary>Tốc độ trộn hệ số lắc (1/s, web dt·6) để không giật hình lúc bắt đầu / thả nín thở.</summary>
        public const float BlendRate = 6f;

        /// <summary>Hơi còn lại 0–1.</summary>
        public float Level { get; private set; } = 1f;
        public bool Holding { get; private set; }
        public bool Exhausted { get; private set; }
        /// <summary>Hệ số lắc đã trộn mượt: 0,12 nín thở, 1 thường, 1,7 cạn hơi.</summary>
        public float SwayK { get; private set; } = 1f;
        /// <summary>Thời gian cộng dồn lúc đang ngắm (s), làm pha cho lắc và trôi.</summary>
        public float Time { get; private set; }

        /// <summary>0–1: mức "đang nín thở" (SwayK thấp hơn 1).</summary>
        public float HeldAmount => Mathf.Clamp01((1f - SwayK) / (1f - SwayHeld));
        /// <summary>0–1: mức "cạn hơi" (SwayK cao hơn 1).</summary>
        public float ExhaustAmount => Mathf.Clamp01((SwayK - 1f) / (SwayExhausted - 1f));

        public void Reset()
        {
            Level = 1f;
            Holding = false;
            Exhausted = false;
            SwayK = 1f;
            Time = 0f;
        }

        private static ScopeBreath _latest;
        private static int _latestFrame = int.MinValue;

        /// <summary>Số khung tối đa kể từ lần <see cref="Step"/> cuối mà <see cref="CurrentSwayK"/> còn tin được (HUD dừng cập nhật thì về 1).</summary>
        public const int LatestMaxAgeFrames = 3;

        /// <summary>
        /// Hệ số lắc của hơi thở ĐANG chạy (cái HUD vừa <see cref="Step"/> ở khung <paramref name="frame"/> hoặc vài khung trước): 0,12 khi nín
        /// thở, 1 thường, 1,7 khi cạn hơi. Hệ khác (WeaponController, không tham chiếu HUD) đọc để giảm lắc camera thật.
        /// Không có hơi thở nào chạy gần đây thì trả 1.
        /// </summary>
        public static float CurrentSwayK(int frame)
        {
            if (_latest == null || frame - _latestFrame > LatestMaxAgeFrames || frame < _latestFrame)
            {
                return 1f;
            }

            return _latest.SwayK;
        }

        /// <summary>Quên hơi thở đang chạy (test, đổi cảnh).</summary>
        public static void ForgetLatest()
        {
            _latest = null;
            _latestFrame = int.MinValue;
        }

        public void Step(float dt, bool scoped, bool holdKey)
        {
            if (dt <= 0f)
            {
                return;
            }

            _latest = this;
            _latestFrame = UnityEngine.Time.frameCount;

            bool want = scoped && holdKey && !Exhausted;
            Holding = want && Level > 0f;
            if (Holding)
            {
                Level = Mathf.Max(0f, Level - dt / HoldSeconds);
                if (Level <= 0f)
                {
                    Exhausted = true;
                }
            }
            else
            {
                Level = Mathf.Min(1f, Level + dt / (Exhausted ? RecoverExhaustedSeconds : RecoverSeconds));
            }

            if (Exhausted && Level >= ReopenAt)
            {
                Exhausted = false;
            }

            if (!scoped)
            {
                // Không nhìn qua ống: chỉ hồi hơi, hệ số lắc về 1 ngay (web đặt sway = 0 khi ngoài ống).
                SwayK = 1f;
                Holding = false;
                return;
            }

            Time += dt;
            float target = Holding ? SwayHeld : Exhausted ? SwayExhausted : 1f;
            SwayK += (target - SwayK) * Mathf.Min(1f, dt * BlendRate);
        }
    }

    /// <summary>
    /// Lắc tay khi nhìn qua ống (độ lớn theo tư thế, nhân hệ số hơi thở của <see cref="ScopeBreath"/>): nằm sấp vững nhất, di chuyển lắc
    /// nhiều, nín thở còn 12%, cạn hơi 170%. Kết quả là hai góc xoay (rad) cho camera, như <c>stance.swayYaw/swayPitch</c> của web.
    /// // TS: apps/client/src/game/battle/Shooter.tsx dòng 750–756 (amp, swayYaw, swayPitch); LocalPlayer.tsx dòng 1105–1108 (xoay camera).
    /// </summary>
    public static class ScopeSway
    {
        /// <summary>Biên độ gốc (rad) khi đứng, hệ số hơi thở 1.</summary>
        public const float BaseAmplitudeRad = 0.0014f;

        /// <summary>Biên độ lắc (rad): web <c>0,0014 · k · (nằm sấp 0,3 | ngồi 0,65 | 1) · (đang di chuyển 2,2 | 1)</c>.</summary>
        public static float Amplitude(float swayK, bool prone, bool crouching, bool moving)
        {
            return BaseAmplitudeRad * Mathf.Max(0f, swayK) * (prone ? 0.3f : crouching ? 0.65f : 1f) * (moving ? 2.2f : 1f);
        }

        /// <summary>Hai góc lắc (rad) tại thời điểm <paramref name="tSec"/> với biên độ <paramref name="amp"/> (tổng hai sóng, tỉ số tần số lệch nhau để không lặp).</summary>
        public static void Angles(float tSec, float amp, out float yawRad, out float pitchRad)
        {
            yawRad = amp * (Mathf.Sin(tSec * 1.27f) + 0.45f * Mathf.Sin(tSec * 3.1f + 1.3f));
            pitchRad = amp * (0.8f * Mathf.Sin(tSec * 0.93f + 2f) + 0.5f * Mathf.Sin(tSec * 2.7f + 0.4f));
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
        /// <summary>Biên độ trôi bóng mép khi cạn hơi, tính theo bán kính vành kính.</summary>
        public const float ShadowDriftFrac = 0.18f;
        /// <summary>Biên độ lắc thêm của vành kính khi cạn hơi, tính theo chiều cao màn hình (nhân ExhaustAmount).</summary>
        public const float ExhaustWobbleFrac = 0.012f;
        /// <summary>Phần lắc của vành kính còn lại khi nín thở hoàn toàn (thị sai theo chuột vẫn còn một chút).</summary>
        public const float HeldRingKeep = 0.15f;

        /// <summary>
        /// Vị trí vành kính sau khi tính hơi thở: nín thở thì thu thị sai và lắc về gần đứng yên, cạn hơi thì cộng thêm lắc mạnh
        /// (hai tần số khác nhau cho hai trục).
        /// </summary>
        public static Vector2 RingOffset(Vector2 parallaxPx, ScopeBreath breath, float viewportHeightPx)
        {
            if (breath == null)
            {
                return parallaxPx;
            }

            Vector2 o = parallaxPx * Mathf.Lerp(1f, HeldRingKeep, breath.HeldAmount);
            float ex = breath.ExhaustAmount;
            if (ex > 0f)
            {
                float a = ExhaustWobbleFrac * viewportHeightPx * ex;
                o += new Vector2(Mathf.Sin(breath.Time * 5.3f) * a, Mathf.Sin(breath.Time * 4.1f + 0.8f) * a * 1.2f);
            }

            return o;
        }

        /// <summary>
        /// Bóng mép trôi theo hơi thở: cạn hơi thì bóng lệch chậm quanh một phía (px). Nín thở hay thở thường thì không trôi.
        /// </summary>
        public static Vector2 ShadowDrift(ScopeBreath breath, float radiusPx)
        {
            if (breath == null)
            {
                return Vector2.zero;
            }

            float a = ShadowDriftFrac * radiusPx * breath.ExhaustAmount;
            return new Vector2(Mathf.Sin(breath.Time * 1.7f), Mathf.Cos(breath.Time * 1.1f + 0.6f)) * a;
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
