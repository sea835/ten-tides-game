using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// Doppler tính tay cho phương tiện (AudioSource.dopplerLevel của loop bị tắt nên cao độ chỉ đổi qua `rate`).
    /// f' = f · (c + v_người_nghe_hướng_tới) / (c − v_nguồn_hướng_tới).
    /// </summary>
    public static class DopplerMath
    {
        public const float SpeedOfSound = 343f;
        public const float MinFactor = 0.82f;
        public const float MaxFactor = 1.22f;

        /// <summary>Hệ số nhân cao độ. `amount` 0 tắt, 1 vật lý đủ. Nguồn và người nghe trùng chỗ → 1.</summary>
        public static float Factor(Vector3 source, Vector3 sourceVelocity, Vector3 listener, Vector3 listenerVelocity, float amount = 1f)
        {
            Vector3 toListener = listener - source;
            float d = toListener.magnitude;
            if (d < 1f || amount <= 0f)
            {
                return 1f;
            }

            Vector3 dir = toListener / d;
            // Nguồn tiến về người nghe: dot > 0. Người nghe tiến về nguồn: −dot(vL, dir) > 0.
            float vs = Mathf.Clamp(Vector3.Dot(sourceVelocity, dir), -0.9f * SpeedOfSound, 0.9f * SpeedOfSound);
            float vl = Mathf.Clamp(-Vector3.Dot(listenerVelocity, dir), -0.9f * SpeedOfSound, 0.9f * SpeedOfSound);
            float f = (SpeedOfSound + vl) / (SpeedOfSound - vs);
            f = Mathf.Clamp(f, MinFactor, MaxFactor);
            return Mathf.Lerp(1f, f, Mathf.Clamp01(amount));
        }
    }

    /// <summary>W23: rung sàn khi phương tiện lướt qua gần — phần thêm (0–0,5) vào mức tầng trầm của máy.</summary>
    public static class VehicleAudioMath
    {
        public const float PassByNear = 8f;
        public const float PassByFar = 40f;
        public const float PassByMax = 0.5f;

        /// <summary>Tải máy 0–1 do dốc: `forwardY` = thành phần đứng của hướng mũi xe (sin góc ngóc). Chỉ tính khi đang chạy (> 0,5 m/s) và dốc lên > ~3°.</summary>
        public static float GradeLoad(float forwardY, float speedAbs)
        {
            if (speedAbs < 0.5f) return 0f;
            return Mathf.Clamp01((forwardY - 0.05f) * 4f);
        }

        /// <summary>
        /// Gần (≤ 8 m) và nhanh thì +0,5 tầng trầm, tắt dần tới 40 m; đứng yên vẫn còn 40 % (máy nổ gần luôn "rung").
        /// `weight` 1 cho xe nặng (xe tăng), nhỏ hơn cho xe nhẹ.
        /// </summary>
        public static float PassByBass(float distance, float speed, float topSpeed, float weight = 1f)
        {
            float t = Mathf.Clamp01((distance - PassByNear) / (PassByFar - PassByNear));
            float close = 1f - t * t * (3f - 2f * t);
            float speedK = Mathf.Clamp01(speed / Mathf.Max(1f, topSpeed));
            return PassByMax * Mathf.Clamp01(weight) * close * (0.4f + 0.6f * speedK);
        }
    }

    /// <summary>Vận tốc làm mượt suy từ vị trí từng khung (nguồn không có vận tốc sẵn).</summary>
    public sealed class MotionTracker
    {
        private Vector3 _last;
        private bool _has;
        public Vector3 Velocity { get; private set; }
        public Vector3 Position => _last;

        public void Reset()
        {
            _has = false;
            Velocity = Vector3.zero;
        }

        public void Step(Vector3 pos, float dt, float smoothing = 0.12f)
        {
            if (!_has || dt <= 1e-5f)
            {
                _last = pos;
                _has = true;
                return;
            }

            Vector3 inst = (pos - _last) / dt;
            // Dịch chuyển tức thời (bị đặt lại vị trí) không phải vận tốc.
            if (inst.sqrMagnitude > 250f * 250f)
            {
                inst = Velocity;
            }

            float a = 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, smoothing));
            Velocity = Vector3.Lerp(Velocity, inst, a);
            _last = pos;
        }
    }

    /// <summary>Ước tải máy 0–1 từ gia tốc dọc (tăng tốc = nhấn ga): dùng cho xe người khác khi không có ga.</summary>
    public sealed class AccelLoad
    {
        private float _prev;
        private bool _has;
        private float _load;
        public float Value => _load;

        public void Reset()
        {
            _has = false;
            _load = 0f;
        }

        /// <param name="speedAbs">|tốc độ| (m/s).</param>
        /// <param name="fullAccel">Gia tốc (m/s²) ứng với tải 1.</param>
        public float Step(float speedAbs, float dt, float fullAccel)
        {
            if (!_has || dt <= 1e-5f)
            {
                _prev = speedAbs;
                _has = true;
                return _load;
            }

            float accel = (speedAbs - _prev) / dt;
            _prev = speedAbs;
            float target = Mathf.Clamp01(accel / Mathf.Max(0.1f, fullAccel));
            float a = 1f - Mathf.Exp(-dt / (target > _load ? 0.15f : 0.5f));
            _load = Mathf.Lerp(_load, target, a);
            return _load;
        }
    }

    /// <summary>
    /// Phát hiện va đâm từ tốc độ sụt đột ngột (B-VEH-5: "tốc độ giảm đột ngột"). Giữ đỉnh |tốc độ| trong cửa sổ ngắn;
    /// khi đỉnh − hiện tại vượt ngưỡng thì báo va chạm, cường độ theo mức sụt, có thời gian nghỉ.
    /// </summary>
    public sealed class ImpactDetector
    {
        public const float WindowSeconds = 0.3f;
        public const float MinPeak = 4f;
        public const float MinDrop = 5f;
        public const float FullDrop = 14f;
        public const float CooldownSeconds = 0.6f;

        private float _peak;
        private float _peakAge;
        private float _cooldown;

        public void Reset()
        {
            _peak = 0f;
            _peakAge = 0f;
            _cooldown = 0f;
        }

        /// <summary>Trả về true khi vừa va. `intensity` 0–1 (mức sụt / FullDrop).</summary>
        public bool Step(float speed, float dt, out float intensity)
        {
            intensity = 0f;
            float s = Mathf.Abs(speed);
            _cooldown = Mathf.Max(0f, _cooldown - dt);
            _peakAge += dt;
            if (s >= _peak || _peakAge > WindowSeconds)
            {
                _peak = s;
                _peakAge = 0f;
                return false;
            }

            float drop = _peak - s;
            if (_peak >= MinPeak && drop >= MinDrop && _cooldown <= 0f)
            {
                intensity = Mathf.Clamp01(drop / FullDrop);
                _cooldown = CooldownSeconds;
                // Sau va, đỉnh bắt đầu lại từ tốc độ mới để một cú đâm không báo hai lần.
                _peak = s;
                _peakAge = 0f;
                return true;
            }

            return false;
        }
    }

    /// <summary>Nhịp bíp của còi khoá / cảnh báo (TS: AirDefense.tsx 82–83, Heli.tsx 644–645).</summary>
    public static class BeepCadence
    {
        /// <summary>IGLA: khoá chín bíp mỗi 140 ms, đang khoá mỗi 320 ms.</summary>
        public static double LockIntervalMs(bool locked) => locked ? 140.0 : 320.0;

        /// <summary>Buồng lái: 3 (tên lửa tới) 260 ms, 2 (đã bị khoá) 330 ms, 1 (bị ngắm) 750 ms.</summary>
        public static double WarnIntervalMs(int level) => level >= 3 ? 260.0 : level >= 2 ? 330.0 : 750.0;

        /// <summary>Nhóm mẫu của bíp khoá IGLA.</summary>
        public static string LockGroup(bool locked) => locked ? VehicleSoundGroups.LockLocked : VehicleSoundGroups.LockSeek;

        /// <summary>Nhóm mẫu của còi buồng lái theo mức (≤0 → null).</summary>
        public static string WarnGroup(int level)
        {
            if (level <= 0) return null;
            return level >= 3 ? VehicleSoundGroups.WarnMissile : level >= 2 ? VehicleSoundGroups.WarnLocked : VehicleSoundGroups.WarnAimed;
        }
    }

    /// <summary>Bộ hẹn giờ bíp: trả true khi tới hạn rồi tự dời hạn kế tiếp.</summary>
    public sealed class BeepTimer
    {
        private double _next;

        public void Reset() => _next = 0.0;

        public bool Due(double nowMs, double intervalMs)
        {
            if (nowMs < _next)
            {
                return false;
            }

            _next = nowMs + intervalMs;
            return true;
        }
    }

    /// <summary>Đường bao của còi báo động phòng không (TS: streaks.ts playSiren).</summary>
    public static class SirenEnvelope
    {
        public const float Level = 0.5f;
        public const float FadeIn = 0.6f;
        public const float FadeOut = 0.8f;
        public const float MinSeconds = 1f;
        public const float MaxSeconds = 7.5f;

        public static float Duration(float seconds) => Mathf.Clamp(seconds, MinSeconds, MaxSeconds);

        /// <summary>Mức tại giây `t` của còi dài `duration` giây: lên trong 0,6 s, giữ, xuống trong 0,8 s cuối.</summary>
        public static float At(float t, float duration)
        {
            if (t <= 0f || t >= duration)
            {
                return 0f;
            }

            float up = Mathf.Clamp01(t / FadeIn);
            float down = Mathf.Clamp01((duration - t) / FadeOut);
            return Level * Mathf.Min(up, down);
        }
    }

    /// <summary>Điểm bắt đầu phát tiếng rít đạn sắp rơi (mẫu kết thúc đúng lúc chạm đất, TS: mortar.ts playMortarWhistle).</summary>
    public static class WhistleMath
    {
        public const float MinSeconds = 0.4f;

        /// <summary>Vị trí bắt đầu (giây) trong mẫu dài `clipLength` để tiếng kết thúc sau `secondsToImpact` giây.</summary>
        public static float StartOffset(float clipLength, float secondsToImpact)
        {
            float dur = Mathf.Max(MinSeconds, Mathf.Min(clipLength, secondsToImpact));
            return Mathf.Max(0f, clipLength - dur);
        }

        /// <summary>Trễ (giây) trước khi bắt đầu phát: nếu thời gian rơi lâu hơn mẫu thì chờ phần dư.</summary>
        public static float StartDelay(float clipLength, float secondsToImpact)
        {
            return Mathf.Max(0f, secondsToImpact - clipLength);
        }
    }
}
