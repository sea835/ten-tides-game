using UnityEngine;

namespace TenTides.VehiclesView
{
    /// <summary>
    /// Động học xích xe tăng: tốc độ từng bên theo tốc độ tiến và tốc độ quay, và độ cuộn UV tương ứng.
    /// </summary>
    public static class TrackKinematics
    {
        /// <summary>Nửa khoảng cách hai dải xích (m), khớp dải xích trong GroundVehicleMeshes.CreateTank (x = ±1,38).</summary>
        public const float TankHalfGauge = 1.38f;

        /// <summary>
        /// Tốc độ mặt xích từng bên (m/s, dương là chạy về phía trước xe).
        /// yawRateRight dương khi xe quay sang phải (chiều Unity). Quay phải thì xích trái nhanh hơn xích phải;
        /// quay tại chỗ thì hai bên ngược dấu nhau.
        /// </summary>
        public static void SideSpeeds(float forwardSpeed, float yawRateRight, float halfGauge, out float left, out float right)
        {
            left = forwardSpeed + yawRateRight * halfGauge;
            right = forwardSpeed - yawRateRight * halfGauge;
        }

        /// <summary>
        /// Cộng độ cuộn texture (đơn vị: số lần lặp của họa tiết, giữ trong [0,1)).
        /// tileLength là chiều dài xích ứng với một lần lặp họa tiết (m). Tốc độ dương làm họa tiết ở mặt dưới lùi về sau thân xe.
        /// </summary>
        public static float Advance(float offset, float sideSpeed, float dt, float tileLength)
        {
            if (tileLength <= 1e-4f) return offset;
            return Mathf.Repeat(offset + sideSpeed * dt / tileLength, 1f);
        }

        /// <summary>Góc quay bánh (rad) cộng thêm khi mặt xích chạy sideSpeed trong dt, bánh bán kính radius.</summary>
        public static float WheelAngleDelta(float sideSpeed, float dt, float radius)
        {
            return radius > 1e-4f ? sideSpeed * dt / radius : 0f;
        }
    }

    /// <summary>
    /// Sổ vết xích trên đất: vòng tròn tối đa 256 đoạn, mờ dần và biến mất sau 30 giây.
    /// Chỉ là dữ liệu; <see cref="TrackMarkRenderer"/> vẽ ra.
    /// </summary>
    public sealed class TrackMarkLedger
    {
        public const int MaxMarks = 256;
        public const float FadeSeconds = 30f;

        public struct Mark
        {
            public bool Used;
            public Vector3 A;
            public Vector3 B;
            public float HalfWidth;
            public float BornSec;
        }

        private readonly Mark[] _marks = new Mark[MaxMarks];
        private int _next;

        public int Capacity => MaxMarks;
        public Mark this[int index] => _marks[index];

        /// <summary>Ghi một đoạn vết; ghi đè đoạn cũ nhất khi đầy. Trả về chỉ số ô đã dùng.</summary>
        public int Add(Vector3 a, Vector3 b, float halfWidth, float nowSec)
        {
            int i = _next;
            _next = (_next + 1) % MaxMarks;
            _marks[i] = new Mark { Used = true, A = a, B = b, HalfWidth = halfWidth, BornSec = nowSec };
            return i;
        }

        /// <summary>Độ đậm (0..1) của một ô tại thời điểm nowSec: giảm tuyến tính tới 0 sau FadeSeconds.</summary>
        public float Alpha(int index, float nowSec)
        {
            Mark m = _marks[index];
            if (!m.Used) return 0f;
            float age = nowSec - m.BornSec;
            if (age < 0f) return 1f;
            return Mathf.Clamp01(1f - age / FadeSeconds);
        }

        /// <summary>Số ô còn nhìn thấy (độ đậm &gt; 0) tại nowSec.</summary>
        public int ActiveCount(float nowSec)
        {
            int n = 0;
            for (int i = 0; i < MaxMarks; i++)
            {
                if (Alpha(i, nowSec) > 0f) n++;
            }
            return n;
        }

        /// <summary>Xoá hết (khi đổi bản đồ).</summary>
        public void Clear()
        {
            for (int i = 0; i < MaxMarks; i++) _marks[i] = default;
            _next = 0;
        }
    }

    /// <summary>Theo dõi vị trí cuối để quyết định lúc nào ghi đoạn vết tiếp theo (thuần số).</summary>
    public struct TrackMarkTrail
    {
        public Vector3 Last;
        public bool Has;

        /// <summary>
        /// Trả true và đặt <paramref name="from"/> khi đã đi đủ minStep kể từ điểm cuối (rồi cập nhật điểm cuối).
        /// Nhảy xa hơn maxJump (dịch chuyển, hồi sinh) thì chỉ đặt lại gốc, không vẽ vệt dài.
        /// </summary>
        public bool TryStep(Vector3 pos, float minStep, float maxJump, out Vector3 from)
        {
            from = pos;
            if (!Has)
            {
                Last = pos;
                Has = true;
                return false;
            }
            Vector3 d = pos - Last;
            d.y = 0f;
            float dist = d.magnitude;
            if (dist > maxJump)
            {
                Last = pos;
                return false;
            }
            if (dist < minStep) return false;
            from = Last;
            Last = pos;
            return true;
        }

        public void Reset()
        {
            Has = false;
        }
    }
}
