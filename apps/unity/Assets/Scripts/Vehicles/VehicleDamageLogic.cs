using System;
using UnityEngine;

namespace TenTides.VehiclesView
{
    /// <summary>Cấp hư hại nhìn thấy được của một xe/trực thăng/tàu.</summary>
    public enum VehicleDamageTier
    {
        /// <summary>Còn tốt, không hiệu ứng.</summary>
        None = 0,
        /// <summary>Dưới ngưỡng nhẹ: khói trắng (trực thăng: kéo vệt khói).</summary>
        Smoking = 1,
        /// <summary>Dưới ngưỡng nặng: khói đen và lửa nhỏ ở khoang máy.</summary>
        Burning = 2,
        /// <summary>Đã nổ/cháy xác: do hệ xác xe sẵn có xử lý.</summary>
        Wreck = 3,
    }

    /// <summary>Lượng hạt mỗi giây và kích thước cho một cấp hư hại.</summary>
    public readonly struct DamageEmission
    {
        public readonly float WhiteSmokePerSec;
        public readonly float BlackSmokePerSec;
        public readonly float FirePerSec;
        public readonly float SparkPerSec;
        public readonly float Size;

        public DamageEmission(float whiteSmoke, float blackSmoke, float fire, float spark, float size)
        {
            WhiteSmokePerSec = whiteSmoke;
            BlackSmokePerSec = blackSmoke;
            FirePerSec = fire;
            SparkPerSec = spark;
            Size = size;
        }

        public static readonly DamageEmission None = new DamageEmission(0f, 0f, 0f, 0f, 0f);
    }

    /// <summary>
    /// Chọn cấp hư hại theo tỉ lệ HP và tính lượng hạt. Xe mặt đất/tàu: khói trắng dưới 60% HP, khói đen và lửa dưới 30%.
    /// Trực thăng: kéo khói dưới 40% HP, khói đen và lửa dưới 20%.
    /// </summary>
    public static class VehicleDamageLogic
    {
        public const float GroundSmokeBelow = 0.60f;
        public const float GroundFireBelow = 0.30f;
        public const float HeliSmokeBelow = 0.40f;
        public const float HeliFireBelow = 0.20f;

        /// <summary>Ngưỡng (khói, lửa) theo loại.</summary>
        public static void Thresholds(string kind, out float smokeBelow, out float fireBelow)
        {
            if (string.Equals(kind, "heli", StringComparison.Ordinal))
            {
                smokeBelow = HeliSmokeBelow;
                fireBelow = HeliFireBelow;
            }
            else
            {
                smokeBelow = GroundSmokeBelow;
                fireBelow = GroundFireBelow;
            }
        }

        /// <summary>HP/HPmax trong [0,1]; maxHp ≤ 0 coi như còn đầy.</summary>
        public static float HpFraction(double hp, double maxHp)
        {
            if (maxHp <= 0.0) return 1f;
            return (float)Math.Max(0.0, Math.Min(1.0, hp / maxHp));
        }

        /// <summary>Cấp hư hại. hp ≤ 0 là Wreck.</summary>
        public static VehicleDamageTier TierOf(string kind, double hp, double maxHp)
        {
            if (hp <= 0.0) return VehicleDamageTier.Wreck;
            float f = HpFraction(hp, maxHp);
            Thresholds(kind, out float smoke, out float fire);
            if (f < fire) return VehicleDamageTier.Burning;
            if (f < smoke) return VehicleDamageTier.Smoking;
            return VehicleDamageTier.None;
        }

        /// <summary>
        /// Hạt mỗi giây theo cấp và độ nặng trong cấp (HP càng thấp càng nhiều). size là hệ số theo cỡ xe (xe tăng 1).
        /// </summary>
        public static DamageEmission EmissionFor(string kind, VehicleDamageTier tier, float hpFraction, float size)
        {
            Thresholds(kind, out float smokeBelow, out float fireBelow);
            switch (tier)
            {
                case VehicleDamageTier.Smoking:
                {
                    float sev = Mathf.Clamp01((smokeBelow - hpFraction) / Mathf.Max(0.01f, smokeBelow - fireBelow));
                    return new DamageEmission(Mathf.Lerp(4f, 8f, sev), 0f, 0f, 0f, size);
                }
                case VehicleDamageTier.Burning:
                {
                    float sev = Mathf.Clamp01((fireBelow - hpFraction) / Mathf.Max(0.01f, fireBelow));
                    return new DamageEmission(0f, Mathf.Lerp(7f, 12f, sev), Mathf.Lerp(8f, 14f, sev), Mathf.Lerp(1.2f, 3f, sev), size);
                }
                default:
                    return DamageEmission.None;
            }
        }

        /// <summary>Hệ số cỡ khói theo loại xe (xe tăng 1).</summary>
        public static float SizeFor(string kind)
        {
            switch (kind)
            {
                case "tank": return 1f;
                case "heli": return 0.95f;
                case "boat": return 0.85f;
                case "rhib": return 0.7f;
                case "jeep": return 0.7f;
                case "hmg_nest": return 0.45f;
                case "mortar": return 0.4f;
                default: return 0.8f;
            }
        }

        /// <summary>Điểm xả khói/lửa (toạ độ Unity cục bộ của xe): khoang máy. Xe tăng ở đuôi, jeep dưới nắp capô.</summary>
        public static Vector3 EngineLocal(string kind)
        {
            switch (kind)
            {
                case "tank": return new Vector3(0f, 1.65f, -2.3f);
                case "jeep": return new Vector3(0f, 1.05f, 1.35f);
                case "boat": return new Vector3(0f, 1.1f, -2.4f);
                case "rhib": return new Vector3(0f, 0.9f, -2.2f);
                case "heli": return new Vector3(0f, 2.0f, -0.6f);
                case "hmg_nest": return new Vector3(0f, 0.9f, 0f);
                case "mortar": return new Vector3(0f, 0.6f, 0f);
                default: return new Vector3(0f, 1.2f, 0f);
            }
        }

        /// <summary>
        /// Số hạt cần phát trong dt giây với tốc độ perSec, giữ phần lẻ trong acc để tổng đúng theo thời gian.
        /// </summary>
        public static int TakeCount(ref float acc, float perSec, float dt)
        {
            if (perSec <= 0f)
            {
                acc = 0f;
                return 0;
            }
            acc += perSec * Mathf.Max(0f, dt);
            int n = (int)acc;
            acc -= n;
            return Mathf.Min(n, 6);
        }
    }
}
