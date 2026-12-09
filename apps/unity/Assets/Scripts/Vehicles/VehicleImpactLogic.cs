using UnityEngine;

namespace TenTides.VehiclesView
{
    /// <summary>
    /// Phát hiện va chạm của xe để phát tia lửa, mảnh vỡ và rung camera.
    /// Hai nguồn: (1) <c>DriveStep.Blocked</c> chuyển từ false sang true khi đang chạy nhanh (xe do mình lái);
    /// (2) tốc độ tụt đột ngột so với đỉnh vừa qua (xe khác, nội suy từ state).
    /// </summary>
    public sealed class VehicleImpactDetector
    {
        /// <summary>Tốc độ tối thiểu (m/s) lúc đâm để tính là va chạm.</summary>
        public const float MinBlockedSpeed = 2.5f;
        /// <summary>Tốc độ tụt tối thiểu (m/s) trong cửa sổ ngắn để tính là va chạm với xe khác.</summary>
        public const float MinSpeedDrop = 5f;
        /// <summary>Giữa hai lần báo tối thiểu (giây) để không nháy mỗi khung khi trượt dọc tường.</summary>
        public const float CooldownSeconds = 0.4f;
        /// <summary>Đỉnh tốc độ được giữ trong cửa sổ này (giây).</summary>
        public const float PeakWindowSeconds = 0.25f;

        private float _cooldown;
        private bool _wasBlocked;
        private float _peak;
        private float _peakAge;

        /// <summary>
        /// Gọi mỗi bước với tốc độ trước/sau (m/s, có dấu) và cờ bị chặn. Trả về tốc độ va chạm (m/s, ≥ 0), 0 nếu không có.
        /// </summary>
        public float Step(bool blocked, float speedBefore, float speedAfter, float dt)
        {
            _cooldown = Mathf.Max(0f, _cooldown - dt);
            float result = 0f;

            bool edge = blocked && !_wasBlocked;
            _wasBlocked = blocked;
            float before = Mathf.Abs(speedBefore);
            if (edge && before >= MinBlockedSpeed)
            {
                result = before;
            }

            // Cửa sổ đỉnh tốc độ cho phát hiện tụt đột ngột.
            float now = Mathf.Abs(speedAfter);
            _peakAge += dt;
            if (now >= _peak || _peakAge > PeakWindowSeconds)
            {
                _peak = now;
                _peakAge = 0f;
            }
            else if (_peak - now >= MinSpeedDrop && result <= 0f)
            {
                result = _peak - now;
                _peak = now;
                _peakAge = 0f;
            }

            if (result > 0f)
            {
                if (_cooldown > 0f) return 0f;
                _cooldown = CooldownSeconds;
            }
            return result;
        }

        public void Reset()
        {
            _cooldown = 0f;
            _wasBlocked = false;
            _peak = 0f;
            _peakAge = 0f;
        }
    }

    /// <summary>Số hạt và cường độ theo tốc độ va chạm.</summary>
    public static class VehicleImpactLogic
    {
        /// <summary>Số tia lửa: 6 ở 2,5 m/s tới 28 ở ≥ 14 m/s.</summary>
        public static int SparkCount(float impactSpeed)
        {
            float t = Mathf.InverseLerp(2.5f, 14f, impactSpeed);
            return Mathf.RoundToInt(Mathf.Lerp(6f, 28f, t));
        }

        /// <summary>Số mảnh vỡ nhỏ: 2 tới 10.</summary>
        public static int DebrisCount(float impactSpeed)
        {
            float t = Mathf.InverseLerp(2.5f, 14f, impactSpeed);
            return Mathf.RoundToInt(Mathf.Lerp(2f, 10f, t));
        }

        /// <summary>Xung chúi thân (rad/s), dương = mũi chúi xuống: đâm thẳng làm thân nhún về trước.</summary>
        public static float PitchKick(float impactSpeed, float maxPitchRate = 0.9f)
        {
            return Mathf.Clamp(impactSpeed * 0.06f, 0f, maxPitchRate);
        }

        /// <summary>
        /// Tốc độ dùng để tính rung camera cho xe không phải của mình: giảm theo khoảng cách (đầy trong 4 m, hết ở 30 m).
        /// </summary>
        public static float RemoteShakeSpeed(float impactSpeed, float distanceMeters)
        {
            float full = 4f, max = 30f;
            if (distanceMeters <= full) return impactSpeed;
            if (distanceMeters >= max) return 0f;
            float t = 1f - (distanceMeters - full) / (max - full);
            return impactSpeed * t * t * (3f - 2f * t);
        }
    }
}
