using UnityEngine;

namespace TenTides.Audio.Footsteps
{
    /// <summary>Manh mối định vị riêng cho bước chân người khác: xa gần, trước sau, tầng trên dưới, qua tường. Thuần số.</summary>
    public static class FootstepSpatial
    {
        /// <summary>Mắt người nghe cao hơn chân chừng này (m).</summary>
        public const float EyeHeight = 1.6f;
        /// <summary>Lệch cao từ mức này (m), và đủ dốc, thì coi là khác tầng.</summary>
        public const float LevelHeight = 2.5f;
        public const float AboveResonanceQ = 1.6f;

        /// <summary>
        /// Suy giảm bước địch: 1/d (mỗi lần gấp đôi khoảng cách −6 dB, tai phân được gần / vừa / xa), thay đường cũ chỉ chênh 7 dB
        /// giữa 5 và 25 m. Ngồi / trườn không bao giờ to hơn đường cũ để còn lén được. Tầm cắt vẫn là HearingOf.
        /// </summary>
        public static float DistanceGain(FootstepKind kind, float distance)
        {
            float g = 9.2f / Mathf.Max(distance, 5f);
            return kind == FootstepKind.Crouch || kind == FootstepKind.Prone ? 0.7f * Mathf.Min(1f, g) : g;
        }

        /// <summary>Chân người bước cao hơn chân người nghe bao nhiêu mét.</summary>
        public static float Rise(Vector3 source, Vector3 listener) => source.y - (listener.y - EyeHeight);

        public static float Horizontal(Vector3 source, Vector3 listener)
        {
            float dx = source.x - listener.x, dz = source.z - listener.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>+1 tầng trên, −1 tầng dưới, 0 cùng tầng (dốc thoải không tính).</summary>
        public static int Level(float rise, float horizontal)
        {
            if (Mathf.Abs(rise) < LevelHeight || Mathf.Abs(rise) < 0.35f * horizontal) return 0;
            return rise > 0f ? 1 : -1;
        }

        public static float LevelGain(float rise, float horizontal)
        {
            int level = Level(rise, horizontal);
            return level > 0 ? 0.85f : level < 0 ? 0.75f : 1f;
        }

        /// <summary>Tần số cắt: phía sau đục dần tới 1,3 kHz, trên đầu 2,8 kHz, dưới sàn 900 Hz, sau tường 900 Hz.</summary>
        public static float CutoffHz(float baseHz, float frontDot, float rise, float horizontal, float occlusionLoss)
        {
            float hz = baseHz;
            if (frontDot < 0f) hz = Mathf.Min(hz, LogLerp(1300f, -frontDot * 1.4f));
            int level = Level(rise, horizontal);
            if (level != 0) hz = Mathf.Min(hz, level > 0 ? 2800f : 900f);
            if (occlusionLoss > AudioMath.OcclusionEpsilon) hz = Mathf.Min(hz, LogLerp(900f, occlusionLoss));
            return hz;
        }

        private static float LogLerp(float toHz, float t) => 16000f * Mathf.Pow(toHz / 16000f, Mathf.Clamp01(t));
    }
}
