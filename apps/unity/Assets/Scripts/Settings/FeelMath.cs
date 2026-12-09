using System;
using UnityEngine;

namespace TenTides.Settings
{
    /// <summary>Hiệu ứng cảm giác có công tắc riêng trong Cài đặt (xem GameSettingsData.feel*).</summary>
    public enum FeelEffect
    {
        BarrelHeat = 0,
        GunKick = 1,
        Hurt = 2,
        Chromatic = 3,
        MotionBlur = 4,
        Dof = 5,
    }

    /// <summary>Rung vai của một khẩu súng: góc đá lên (độ) và cường độ rung Cinemachine Impulse (0–1).</summary>
    public readonly struct GunKickProfile
    {
        public readonly float KickDegrees;
        public readonly float Shake;

        public GunKickProfile(float kickDegrees, float shake)
        {
            KickDegrees = kickDegrees;
            Shake = shake;
        }
    }

    /// <summary>
    /// Toán thuần của các hiệu ứng cảm giác (gun-feel): rung vai theo lớp súng, mức bị thương, xung chromatic, mức motion blur
    /// và DOF. Chỉ tính CẢM GIÁC, không đụng độ giật thật (Core Recoil) và không dùng trong quyết định bắn. Không có TS tương ứng
    /// (Unity thuần); hằng số chỉnh bằng ảnh/video, giữ ở đây để test được.
    /// </summary>
    public static class FeelMath
    {
        // ------------------------------------------------------------------ B-GUN-5: rung vai

        /// <summary>Góc đá tối đa cộng dồn khi xả liên thanh (độ), trước nhân cường độ cài đặt.</summary>
        public const float MaxKickPitchDegrees = 1.6f;

        /// <summary>Hệ số giảm khi đang ngắm (ADS): vai tựa chắc hơn.</summary>
        public const float AdsKickScale = 0.65f;

        /// <summary>
        /// Hồ sơ rung vai theo súng. Lớp súng cho giá trị gốc; vài súng nặng/nhẹ riêng đè lên (DP-28, AWM, Deagle, Minigun).
        /// SMG gần như không rung; sniper/shotgun/launcher mạnh nhất.
        /// </summary>
        public static GunKickProfile GunKickFor(string weaponId, string weaponClass)
        {
            switch (weaponId)
            {
                case "dp28": return new GunKickProfile(0.75f, 0.16f);
                case "awm": return new GunKickProfile(1.35f, 0.26f);
                case "deagle": return new GunKickProfile(0.70f, 0.10f);
                case "minigun": return new GunKickProfile(0.10f, 0.03f);
                case "akm": return new GunKickProfile(0.38f, 0.08f);
            }

            switch (weaponClass)
            {
                case "pistol": return new GunKickProfile(0.35f, 0.04f);
                case "smg": return new GunKickProfile(0.08f, 0.01f);
                case "ar": return new GunKickProfile(0.30f, 0.06f);
                case "lmg": return new GunKickProfile(0.40f, 0.09f);
                case "dmr": return new GunKickProfile(0.65f, 0.12f);
                case "shotgun": return new GunKickProfile(1.00f, 0.20f);
                case "sniper": return new GunKickProfile(1.10f, 0.16f);
                case "launcher": return new GunKickProfile(1.20f, 0.30f);
                default: return new GunKickProfile(0.30f, 0.05f);
            }
        }

        /// <summary>
        /// Cường độ rung Cinemachine Impulse khi TỰ bắn (0 khi "tắt rung" bật, tắt hiệu ứng, hoặc cường độ 0).
        /// </summary>
        public static float ComputeFireStrength(string weaponId, string weaponClass, float adsT, in GameSettingsData s)
        {
            if (!GameSettings.IsScreenShakeEnabled(in s) || !s.feelGunKick || s.feelGunKickAmount <= 0f)
            {
                return 0f;
            }

            float ads = Mathf.Lerp(1f, AdsKickScale, Mathf.Clamp01(adsT));
            return GunKickFor(weaponId, weaponClass).Shake * ads * s.feelGunKickAmount;
        }

        /// <summary>Góc đá lên của một phát (độ): cùng điều kiện tắt như <see cref="ComputeFireStrength"/>.</summary>
        public static float ComputeKickDegrees(string weaponId, string weaponClass, float adsT, in GameSettingsData s)
        {
            if (!GameSettings.IsScreenShakeEnabled(in s) || !s.feelGunKick || s.feelGunKickAmount <= 0f)
            {
                return 0f;
            }

            float ads = Mathf.Lerp(1f, AdsKickScale, Mathf.Clamp01(adsT));
            return GunKickFor(weaponId, weaponClass).KickDegrees * ads * s.feelGunKickAmount;
        }

        // ------------------------------------------------------------------ B-VIS-7: hậu kỳ phản hồi

        /// <summary>Máu từ ngưỡng này trở lên thì chưa có vignette máu (tỉ lệ 0–1).</summary>
        public const float LowHpStart = 0.55f;

        /// <summary>Máu từ ngưỡng này trở xuống thì hiệu ứng đầy.</summary>
        public const float LowHpFull = 0.15f;

        /// <summary>Mức chết (đang xem lại/killcam): mất màu đậm nhưng không tối hẳn.</summary>
        public const float DeadLevel = 0.85f;

        /// <summary>Mức "bị thương" 0–1 theo máu (smoothstep từ <see cref="LowHpStart"/> xuống <see cref="LowHpFull"/>).</summary>
        public static float LowHealthLevel(float hp, float maxHp, bool alive)
        {
            if (!alive)
            {
                return DeadLevel;
            }

            if (maxHp <= 0f || float.IsNaN(hp) || float.IsNaN(maxHp))
            {
                return 0f;
            }

            float frac = Mathf.Clamp01(hp / maxHp);
            float t = Mathf.Clamp01((LowHpStart - frac) / (LowHpStart - LowHpFull));
            return t * t * (3f - 2f * t);
        }

        /// <summary>Xung 0–1 khi trúng đạn: nhẹ nhất 0,25, đầy ở ~60 sát thương.</summary>
        public static float PulseFromDamage(double amount)
        {
            if (double.IsNaN(amount) || amount <= 0.0)
            {
                return 0f;
            }

            return Mathf.Clamp((float)(0.25 + amount / 80.0), 0.25f, 1f);
        }

        /// <summary>Xung 0–1 khi có nổ gần (đầy trong 3 m, hết ở 18 m, smoothstep).</summary>
        public static float PulseFromExplosion(float distanceMeters)
        {
            if (float.IsNaN(distanceMeters))
            {
                return 0f;
            }

            float t = 1f - Mathf.Clamp01((Mathf.Max(0f, distanceMeters) - 3f) / 15f);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Hằng thời gian tan của xung trúng/nổ (giây).</summary>
        public const float PulseDecaySeconds = 0.32f;

        /// <summary>Mức choáng 0–1 từ thời gian choáng còn lại (giây): đầy khi ≥ 1,5 s.</summary>
        public static float StunLevel(double stunSeconds, double dizzySeconds)
        {
            double s = Math.Max(Math.Max(stunSeconds, dizzySeconds), 0.0);
            return Mathf.Clamp01((float)(s / 1.5));
        }

        /// <summary>
        /// Mức motion blur 0–1 từ tốc độ ngang (m/s) và tốc độ xoay camera (độ/giây). Chạy nhanh chỉ cho tối đa ~55%,
        /// ngoặt gắt cho tới ~80%. Ngắm thì giảm theo AdsT (ống ngắm không nhoè).
        /// </summary>
        public static float MotionBlurLevel(float speedMps, float turnDegPerSec, float adsT)
        {
            float run = Smooth(4.0f, 9.0f, speedMps) * 0.55f;
            float turn = Smooth(150f, 520f, turnDegPerSec) * 0.8f;
            return Mathf.Max(run, turn) * (1f - Mathf.Clamp01(adsT * 1.5f));
        }

        /// <summary>Mức DOF 0–1: tăng theo AdsT, không có khi ống ngắm phóng đại hay súng không hiện.</summary>
        public static float DofLevel(float adsT, bool scoped, bool gunVisible)
        {
            if (scoped || !gunVisible)
            {
                return 0f;
            }

            return Smooth(0.15f, 0.95f, adsT);
        }

        /// <summary>Cho phép hiệu ứng nặng GPU theo mức đồ hoạ: Thấp tắt motion blur, DOF và khí nóng (khói vẫn có, ít hơn).</summary>
        public static bool QualityAllows(FeelEffect effect, GraphicsQuality quality)
        {
            if (quality != GraphicsQuality.Low)
            {
                return true;
            }

            return effect != FeelEffect.MotionBlur && effect != FeelEffect.Dof;
        }

        /// <summary>Công tắc và cường độ của một hiệu ứng trong cài đặt (0 nếu tắt hoặc cường độ 0).</summary>
        public static float Amount(in GameSettingsData s, FeelEffect effect)
        {
            switch (effect)
            {
                case FeelEffect.BarrelHeat: return s.feelBarrelHeat ? s.feelBarrelHeatAmount : 0f;
                case FeelEffect.GunKick: return s.feelGunKick ? s.feelGunKickAmount : 0f;
                case FeelEffect.Hurt: return s.feelHurt ? s.feelHurtAmount : 0f;
                case FeelEffect.Chromatic: return s.feelChromatic ? s.feelChromaticAmount : 0f;
                case FeelEffect.MotionBlur: return s.feelMotionBlur ? s.feelMotionBlurAmount : 0f;
                case FeelEffect.Dof: return s.feelDof ? s.feelDofAmount : 0f;
                default: return 0f;
            }
        }

        /// <summary>Smoothstep 0→1 khi x đi từ a tới b (a &lt; b), hoặc 1→0 nếu a &gt; b.</summary>
        public static float Smooth(float a, float b, float x)
        {
            if (Mathf.Approximately(a, b))
            {
                return x >= b ? 1f : 0f;
            }

            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }
    }

    /// <summary>
    /// Lò xo đá camera khi bắn (view-kick): mỗi phát cộng một xung vận tốc, lò xo giảm chấn tới hạn kéo về 0 trong ~0,15 s.
    /// Thuần số, không biết camera; người dùng đọc <see cref="PitchDeg"/> (đá lên, độ) và <see cref="RollDeg"/> rồi tự xoay.
    /// </summary>
    public sealed class KickSpring
    {
        /// <summary>Tần số riêng (rad/s): đỉnh sau 1/ω ≈ 33 ms.</summary>
        public const float Omega = 30f;

        public float PitchDeg;
        public float RollDeg;
        private float _pitchVel;
        private float _rollVel;

        /// <summary>Cộng một phát: đỉnh đạt gần <paramref name="kickDeg"/> độ (nếu đứng yên), nghiêng nhẹ <paramref name="rollDeg"/>.</summary>
        public void Kick(float kickDeg, float rollDeg)
        {
            // Giảm chấn tới hạn: x(t) = v0·t·e^(−ωt) đỉnh v0/(ω·e) ⇒ v0 = đỉnh·ω·e.
            const float e = 2.71828183f;
            _pitchVel += kickDeg * Omega * e;
            _rollVel += rollDeg * Omega * e;
        }

        /// <summary>
        /// Bước lò xo bằng nghiệm chính xác của giảm chấn tới hạn (ζ = 1), nên ổn định ở mọi độ dài khung:
        /// x' = e^(−ωh)·[x + (v + ωx)·h], v' = e^(−ωh)·[v − ω·(v + ωx)·h].
        /// </summary>
        public void Step(float dt, float maxPitchDeg)
        {
            dt = Mathf.Clamp(dt, 0f, 0.1f);
            if (dt > 0f)
            {
                float k = Mathf.Exp(-Omega * dt);
                float p = _pitchVel + Omega * PitchDeg;
                PitchDeg = k * (PitchDeg + p * dt);
                _pitchVel = k * (_pitchVel - Omega * p * dt);
                float r = _rollVel + Omega * RollDeg;
                RollDeg = k * (RollDeg + r * dt);
                _rollVel = k * (_rollVel - Omega * r * dt);
            }

            if (PitchDeg > maxPitchDeg)
            {
                PitchDeg = maxPitchDeg;
                if (_pitchVel > 0f) _pitchVel = 0f;
            }
            else if (PitchDeg < -maxPitchDeg)
            {
                PitchDeg = -maxPitchDeg;
                if (_pitchVel < 0f) _pitchVel = 0f;
            }
        }

        public bool IsResting => Mathf.Abs(PitchDeg) < 0.0005f && Mathf.Abs(RollDeg) < 0.0005f
            && Mathf.Abs(_pitchVel) < 0.01f && Mathf.Abs(_rollVel) < 0.01f;

        public void Reset()
        {
            PitchDeg = RollDeg = _pitchVel = _rollVel = 0f;
        }
    }
}
