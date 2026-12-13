using System;
using System.Globalization;
using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Phép tính chớp kính ống ngắm của lính địch (B-GUN-6): kính ống phóng đại phản chiếu ánh sáng về phía người đứng đúng hướng
    /// nòng, nên bắn tỉa địch lộ vị trí khi nòng quay về phía mình. Chỉ là hiệu ứng thêm, không đổi hoạt ảnh lính.
    /// Web không có hiệu ứng này (phần "làm tốt hơn web"), các hằng số tự đặt và ghi lý do bên cạnh.
    /// </summary>
    public static class GlintMath
    {
        /// <summary>Góc lệch nòng so với hướng tới camera mà từ đó trở lên chớp tắt hẳn (độ). Kính phẳng chỉ phản chiếu trong nón hẹp.</summary>
        public const float MaxAngleDeg = 10f;

        /// <summary>Độ phóng đại tối thiểu của ống để có kính chớp (4x trở lên; ống 2x, red dot, holo kính phẳng nhỏ nên không chớp).</summary>
        public const float MinZoom = 4f;

        /// <summary>
        /// Súng tỉa có ống ngắm liền thân (lớp "sniper" trong weapons.json). Test đối chiếu với bảng dữ liệu để khỏi lệch khi thêm súng.
        /// </summary>
        public static readonly string[] SniperWeaponIds = { "awm", "kar98k" };

        /// <summary>Đường kính góc của chớp sáng (độ): đủ lớn để thấy ở 300 m trở lên mà không thành đốm to khi ở gần.</summary>
        public const float AngularSizeDeg = 0.45f;

        /// <summary>Kích thước chớp nhỏ nhất và lớn nhất ngoài đời (m): gần thì nhỏ như mặt kính, xa thì giới hạn để khỏi to quá.</summary>
        public const float MinSizeMeters = 0.12f;
        public const float MaxSizeMeters = 6f;

        /// <summary>Độ nhấp nháy: chớp dao động trong [1 − FlickerDepth, 1] (thở và tay lắc nên ánh phản chiếu không đứng yên).</summary>
        public const float FlickerDepth = 0.22f;

        /// <summary>Tần số nhấp nháy (Hz) của hai sóng cộng lại.</summary>
        public const float FlickerHzA = 7.3f;
        public const float FlickerHzB = 11.9f;

        /// <summary>Cường độ chớp tại 0°: đã nhân vào màu HDR của vật liệu (mức > 1 để Bloom bắt).</summary>
        public const float PeakBrightness = 3.2f;

        /// <summary>
        /// Cường độ chớp 0–1 theo góc lệch. 0° = 1, giảm mượt (smoothstep) về 0 ở <see cref="MaxAngleDeg"/>; 5° ≈ 0,5.
        /// Đồng đội, không ngắm hoặc ống không đủ phóng đại thì 0.
        /// </summary>
        /// <param name="angleDeg">Góc giữa hướng nòng và hướng từ ống tới camera (độ, không âm).</param>
        /// <param name="isEnemy">false (đồng đội) → 0.</param>
        /// <param name="aiming">Lính đang ngắm (nâng súng lên mắt).</param>
        /// <param name="magnified">Súng có ống phóng đại ≥ <see cref="MinZoom"/> hoặc là súng tỉa.</param>
        public static float Intensity(float angleDeg, bool isEnemy = true, bool aiming = true, bool magnified = true)
        {
            if (!isEnemy || !aiming || !magnified || float.IsNaN(angleDeg))
            {
                return 0f;
            }

            float a = Mathf.Abs(angleDeg);
            if (a >= MaxAngleDeg)
            {
                return 0f;
            }

            float t = 1f - a / MaxAngleDeg;
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// Hệ số nhấp nháy trong [1 − <see cref="FlickerDepth"/>, 1] theo thời gian. <paramref name="seed"/> lệch pha giữa các lính
        /// để nhiều kính cùng chớp không đồng bộ.
        /// </summary>
        public static float Flicker(float time, float seed)
        {
            float w = 0.5f + 0.5f * (0.6f * Mathf.Sin(time * FlickerHzA + seed) + 0.4f * Mathf.Sin(time * FlickerHzB + seed * 1.7f + 1.1f));
            return 1f - FlickerDepth * (1f - Mathf.Clamp01(w));
        }

        /// <summary>Góc (độ) giữa hướng nòng và hướng từ vị trí kính tới camera; 180 nếu một trong hai vector gần 0.</summary>
        public static float AngleDeg(Vector3 barrelDir, Vector3 lensPos, Vector3 cameraPos)
        {
            Vector3 to = cameraPos - lensPos;
            if (barrelDir.sqrMagnitude < 1e-8f || to.sqrMagnitude < 1e-8f)
            {
                return 180f;
            }

            return Vector3.Angle(barrelDir, to);
        }

        /// <summary>Kích thước chớp (m) ở khoảng cách <paramref name="distance"/>: cố định theo góc nhìn, kẹp trong [Min, Max].</summary>
        public static float SizeMeters(float distance)
        {
            float s = Mathf.Max(0f, distance) * Mathf.Tan(AngularSizeDeg * Mathf.Deg2Rad);
            return Mathf.Clamp(s, MinSizeMeters, MaxSizeMeters);
        }

        /// <summary>Độ phóng đại của id ống kiểu "x4", "x8", "x15", "x20" (sights.json); 1 nếu không phải ống phóng đại.</summary>
        public static float SightZoom(string sightId)
        {
            if (string.IsNullOrEmpty(sightId) || sightId.Length < 2 || sightId[0] != 'x')
            {
                return 1f;
            }

            return float.TryParse(sightId.AsSpan(1), NumberStyles.Float, CultureInfo.InvariantCulture, out float z) && z >= 1f ? z : 1f;
        }

        /// <summary>Súng này là súng tỉa liền ống?</summary>
        public static bool IsSniper(string weaponId)
        {
            return !string.IsNullOrEmpty(weaponId) && Array.IndexOf(SniperWeaponIds, weaponId) >= 0;
        }

        /// <summary>Có kính phóng đại ≥ 4x (ống lắp hoặc súng tỉa)?</summary>
        public static bool HasMagnifiedScope(string weaponId, string sightId)
        {
            return IsSniper(weaponId) || SightZoom(sightId) >= MinZoom;
        }
    }
}
