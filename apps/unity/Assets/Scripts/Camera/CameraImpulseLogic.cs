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

        // ------------------------------------------------------------------ rung khi tự bắn: pitch-up ngắn + rung tần số cao

        /// <summary>Góc ngóc lên tối thiểu của camera mỗi phát (độ) khi có rung.</summary>
        public const float FirePitchBaseDeg = 0.25f;
        /// <summary>Độ ngóc thêm theo cường độ rung (độ trên mỗi đơn vị cường độ).</summary>
        public const float FirePitchPerStrength = 2.6f;
        /// <summary>Trần góc ngóc của một phát (độ).</summary>
        public const float FirePitchMaxDeg = 1.8f;
        /// <summary>Biên độ rung tần số cao tối thiểu (độ) và phần cộng theo cường độ.</summary>
        public const float FireBuzzBaseDeg = 0.05f;
        public const float FireBuzzPerStrength = 0.45f;

        /// <summary>
        /// Góc ngóc lên (độ) của camera cho một phát có cường độ <paramref name="strength"/> (0 khi "tắt rung màn hình" hoặc cường độ 0).
        /// Cường độ đã theo lớp súng (<see cref="FeelMath.ComputeFireStrength"/>), nên sniper/shotgun ngóc nhiều, SMG nhẹ nhưng vẫn thấy.
        /// </summary>
        public static float ComputeFirePitchUpDeg(float strength, in GameSettingsData settings)
        {
            if (!GameSettings.IsScreenShakeEnabled(in settings) || strength <= 0f || float.IsNaN(strength))
            {
                return 0f;
            }

            return Mathf.Min(FirePitchMaxDeg, FirePitchBaseDeg + FirePitchPerStrength * strength);
        }

        /// <summary>Biên độ (độ) rung tần số cao vài chục ms của một phát (0 khi tắt rung hoặc cường độ 0).</summary>
        public static float ComputeFireBuzzDeg(float strength, in GameSettingsData settings)
        {
            if (!GameSettings.IsScreenShakeEnabled(in settings) || strength <= 0f || float.IsNaN(strength))
            {
                return 0f;
            }

            return FireBuzzBaseDeg + FireBuzzPerStrength * strength;
        }
    }

    /// <summary>
    /// Cú giật camera của một phát bắn (tự bắn): ngóc lên ngắn (lò xo thiếu giảm chấn, đỉnh ~22 ms, hồi ~150 ms) cộng một nhịp rung
    /// tần số cao (~75 Hz, tắt trong ~30 ms) lên pitch và roll. CameraDirector đọc <see cref="PitchDeg"/>/<see cref="RollDeg"/> mỗi khung
    /// rồi xoay camera lính. Thuần số, cộng dồn khi bắn liên thanh (kẹp <see cref="MaxPitchDeg"/>).
    /// </summary>
    public sealed class FireJolt
    {
        public const float Sigma = 36f;
        public const float Wd = 36f;
        public const float BuzzHz = 75f;
        public const float BuzzDecaySeconds = 0.03f;
        public const float MaxPitchDeg = 3f;

        private FeelSpring _pitch;
        private float _buzzAmp;
        private float _buzzTime;
        private float _buzzSign = 1f;

        /// <summary>Góc ngóc lên đang áp (độ, dương = nhìn lên), kèm rung.</summary>
        public float PitchDeg { get; private set; }
        public float RollDeg { get; private set; }

        public bool IsResting => Mathf.Abs(_pitch.X) < 0.002f && Mathf.Abs(_pitch.V) < 0.05f && _buzzAmp < 0.002f;

        /// <summary>Thêm một phát: <paramref name="pitchUpDeg"/> là đỉnh ngóc, <paramref name="buzzDeg"/> biên độ rung, <paramref name="sign"/> ±1 (pha ngẫu nhiên).</summary>
        public void Kick(float pitchUpDeg, float buzzDeg, float sign)
        {
            if (pitchUpDeg > 0f)
            {
                _pitch.Kick(pitchUpDeg, Sigma, Wd);
            }

            if (buzzDeg > 0f)
            {
                _buzzAmp = Mathf.Min(MaxPitchDeg, _buzzAmp + buzzDeg);
                _buzzTime = 0f;
                _buzzSign = sign >= 0f ? 1f : -1f;
            }
        }

        public void Step(float dt)
        {
            dt = Mathf.Clamp(dt, 0f, 0.1f);
            _pitch.Step(dt, Sigma, Wd, MaxPitchDeg);
            _buzzTime += dt;
            float env = _buzzAmp * Mathf.Exp(-_buzzTime / BuzzDecaySeconds);
            if (env < 0.002f)
            {
                _buzzAmp = 0f;
                env = 0f;
            }

            float s = Mathf.Sin(_buzzTime * BuzzHz * 2f * Mathf.PI) * env * _buzzSign;
            PitchDeg = _pitch.X + s;
            RollDeg = Mathf.Cos(_buzzTime * BuzzHz * 2f * Mathf.PI * 0.8f) * env * 0.6f * _buzzSign;
        }

        public void Reset()
        {
            _pitch.Reset();
            _buzzAmp = 0f;
            _buzzTime = 0f;
            PitchDeg = 0f;
            RollDeg = 0f;
        }
    }

    /// <summary>
    /// Cú giật đầu khi MÌNH bị bắn trúng (W23): đầu giật mạnh 3–5° rồi hồi trong ~0,25 s, thân nhẹ hơn nhiều; hướng giật theo
    /// phía đạn tới (đạn từ phải: đầu hất sang trái + nghiêng). Ba lò xo (ngóc, xoay ngang, nghiêng) cùng hằng số
    /// <see cref="Sigma"/>/<see cref="Wd"/> (đỉnh ~40 ms, còn < 1% sau 0,25 s). Dùng cùng chỗ với <see cref="FireJolt"/>.
    /// </summary>
    public sealed class HurtJolt
    {
        public const float Sigma = 20f;
        public const float Wd = 16f;
        public const float MaxDeg = 6f;

        private FeelSpring _pitch;
        private FeelSpring _yaw;
        private FeelSpring _roll;

        /// <summary>Góc ngóc lên (độ, dương = nhìn lên).</summary>
        public float PitchDeg => _pitch.X;
        /// <summary>Góc xoay ngang (độ, dương = quay phải).</summary>
        public float YawDeg => _yaw.X;
        public float RollDeg => _roll.X;

        public bool IsResting =>
            Mathf.Abs(_pitch.X) + Mathf.Abs(_yaw.X) + Mathf.Abs(_roll.X) < 0.003f
            && Mathf.Abs(_pitch.V) + Mathf.Abs(_yaw.V) + Mathf.Abs(_roll.V) < 0.05f;

        /// <summary>Độ giật (độ) theo sát thương: <see cref="HurtFeel"/> (0 khi tắt rung màn hình hoặc không có sát thương).</summary>
        public static float KickDeg(double amount, bool armor, bool? explicitHead, in GameSettingsData settings, out bool head)
        {
            head = false;
            if (!GameSettings.IsScreenShakeEnabled(in settings) || amount <= 0.0 || double.IsNaN(amount))
            {
                return 0f;
            }

            head = TenTides.Core.Combat.HurtFeel.IsHeadHit((float)amount, armor, explicitHead);
            float intensity = TenTides.Core.Combat.HurtFeel.Intensity((float)amount, head);
            return TenTides.Core.Combat.HurtFeel.CameraKickDeg(intensity, head);
        }

        /// <summary>
        /// Thêm một cú giật. <paramref name="side"/> −1 (đạn từ trái) … +1 (từ phải), 0 = trước/sau. Đầu: hất ra sau (ngóc) + quay
        /// và nghiêng về phía ngược đạn; thân: chỉ nghiêng/quay nhẹ. Cộng dồn kẹp ở <see cref="MaxDeg"/>.
        /// </summary>
        public void Hit(float kickDeg, bool head, float side)
        {
            if (kickDeg <= 0f || float.IsNaN(kickDeg)) return;
            side = Mathf.Clamp(side, -1f, 1f);
            float pitch = head ? kickDeg * 0.85f : kickDeg * 0.4f;
            float yaw = -side * kickDeg * (head ? 0.55f : 0.35f);
            float roll = side * kickDeg * (head ? 0.7f : 0.5f);
            _pitch.Kick(pitch, Sigma, Wd);
            _yaw.Kick(yaw, Sigma, Wd);
            _roll.Kick(roll, Sigma, Wd);
        }

        public void Step(float dt)
        {
            _pitch.Step(dt, Sigma, Wd, MaxDeg);
            _yaw.Step(dt, Sigma, Wd, MaxDeg);
            _roll.Step(dt, Sigma, Wd, MaxDeg);
        }

        public void Reset()
        {
            _pitch.Reset();
            _yaw.Reset();
            _roll.Reset();
        }
    }

    /// <summary>
    /// Lượng rung màn hình cộng dồn có trần và tan dần theo e^(−7t), như <c>shake.amount</c> của web (LocalPlayer.tsx dòng 1113–1124).
    /// Dùng cho rung khi đạn sượt: mỗi lần cộng trả về phần ĐÃ cộng được (sau khi kẹp), CameraDirector phát đúng phần đó thành Impulse.
    /// // TS: apps/client/src/game/battle/Effects.tsx dòng 933, 939 (min(trần, amount + delta)); LocalPlayer.tsx dòng 1123 (decay).
    /// </summary>
    public sealed class ShakeBank
    {
        public const float DecayRate = 7f;
        public const float Floor = 0.005f;

        public float Amount { get; private set; }

        /// <summary>Cộng <paramref name="delta"/> nhưng không để tổng vượt <paramref name="cap"/>; trả phần thực sự cộng thêm (≥ 0).</summary>
        public float Add(float delta, float cap)
        {
            if (delta <= 0f || cap <= 0f)
            {
                return 0f;
            }

            float next = Mathf.Min(cap, Amount + delta);
            float applied = Mathf.Max(0f, next - Amount);
            Amount = Mathf.Max(Amount, next);
            return applied;
        }

        public void Step(float dt)
        {
            if (dt <= 0f)
            {
                return;
            }

            Amount = Amount > Floor ? Amount * Mathf.Exp(-dt * DecayRate) : 0f;
        }

        public void Reset() => Amount = 0f;
    }
}
