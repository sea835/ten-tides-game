using UnityEngine;

namespace TenTides.AtmosphereView
{
    /// <summary>Gió tại một thời điểm (toạ độ Unity, mặt phẳng xz).</summary>
    public struct WindSample
    {
        /// <summary>Hướng gió thổi tới (x, z Unity), đã chuẩn hoá.</summary>
        public Vector2 Dir;
        /// <summary>Tốc độ gió trung bình (m/s) theo thời tiết, chưa cộng cơn giật.</summary>
        public float MeanSpeed;
        /// <summary>Độ giật (0–1): bão giật mạnh, trời lặng gần như đều.</summary>
        public float Gustiness;
        /// <summary>Hệ số giật tức thời (≥ 1): nhân vào tốc độ trung bình.</summary>
        public float Gust;
        /// <summary>Tốc độ tức thời = MeanSpeed × Gust.</summary>
        public float Speed => MeanSpeed * Gust;
        /// <summary>Vectơ gió tức thời (m/s) trên xz.</summary>
        public Vector2 Velocity => Dir * Speed;
    }

    /// <summary>
    /// Gió theo thời tiết (B-VIS-5): tốc độ trung bình, độ giật, hướng đổi chậm và cơn giật tất định theo thời gian.
    /// Thuần số (không đụng đối tượng Unity) để test EditMode. Web không có gió theo thời tiết (gió cỏ là hằng số), nên
    /// đây là thiết kế mới, không port. Mốc: trời quang ≈ 2 m/s, mưa ≈ 4,8 m/s, bão ≈ 10,5 m/s, sương ≈ 0,9 m/s.
    /// </summary>
    public static class WindMath
    {
        /// <summary>Hướng gió gốc: trùng hướng cỏ cũ (0,8; 0,5) để trời quang trông như trước.</summary>
        public static readonly float BaseAngle = Mathf.Atan2(0.5f, 0.8f);

        /// <summary>Tốc độ gió trời quang (m/s), mốc để đổi sang biên độ lắc cỏ/cây cũ.</summary>
        public static readonly float SunnySpeed = MeanSpeed(AtmosphereMath.LevelsFor("sunny", "temperate"));

        /// <summary>Biên độ lắc cỏ của trời quang (giá trị cũ của _GrassWind.z).</summary>
        public const float GrassBaseAmplitude = 0.22f;

        /// <summary>Tốc độ gió trung bình (m/s) theo mức thời tiết: mây/mưa/bão/tuyết/bụi làm mạnh lên, sương làm lặng đi.</summary>
        public static float MeanSpeed(in WeatherLevels w)
        {
            float s = 1.8f + 1.2f * w.Cloud + 3.0f * w.Rain + 4.5f * w.Storm + 1.2f * w.Snow + 1.5f * w.Dust - 1.4f * w.Fog;
            return Mathf.Max(0.4f, s);
        }

        /// <summary>Độ giật 0–1: bão giật nhiều, mưa giật vừa, sương gần như không giật.</summary>
        public static float Gustiness(in WeatherLevels w)
        {
            return Mathf.Clamp01(0.22f + 0.5f * w.Storm + 0.15f * w.Rain + 0.1f * w.Dust - 0.15f * w.Fog);
        }

        /// <summary>
        /// Bao cơn giật 0–1 tại thời điểm t (s): tổng ba sóng lệch pha, kẹp dưới 0 để có lúc lặng xen lúc giật.
        /// </summary>
        public static float GustEnvelope(float t)
        {
            float e = 0.55f * Mathf.Sin(0.71f * t) + 0.3f * Mathf.Sin(1.93f * t + 1.7f) + 0.15f * Mathf.Sin(0.29f * t + 4.1f);
            return Mathf.Clamp01(e);
        }

        /// <summary>Hệ số giật tức thời ≥ 1 (tối đa 1 + 1,5 × độ giật).</summary>
        public static float GustFactor(float t, float gustiness)
        {
            float e = GustEnvelope(t);
            return 1f + 1.5f * Mathf.Clamp01(gustiness) * e * e;
        }

        /// <summary>Hướng gió: quay chậm quanh hướng gốc, bão thì xoay nhiều và nhanh hơn.</summary>
        public static Vector2 Direction(in WeatherLevels w, float t)
        {
            float a = BaseAngle + 0.35f * Mathf.Sin(t * 0.013f) + 0.45f * w.Storm * Mathf.Sin(t * 0.047f + 0.6f);
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        }

        /// <summary>Gió đầy đủ tại thời điểm t (s) với mức thời tiết đã làm mượt.</summary>
        public static WindSample Sample(in WeatherLevels w, float t)
        {
            float g = Gustiness(in w);
            return new WindSample
            {
                Dir = Direction(in w, t),
                MeanSpeed = MeanSpeed(in w),
                Gustiness = g,
                Gust = GustFactor(t, g),
            };
        }

        /// <summary>
        /// Biên độ lắc cỏ (_GrassWind.z) theo tốc độ tức thời: trời quang = 0,22 như cũ, tăng chậm hơn tuyến tính (cỏ
        /// rạp có giới hạn), trần 1,1.
        /// </summary>
        public static float GrassAmplitude(float speed)
        {
            float r = Mathf.Max(0f, speed) / SunnySpeed;
            return Mathf.Min(1.1f, GrassBaseAmplitude * Mathf.Pow(r, 0.85f));
        }

        /// <summary>Hệ số nhân biên độ lắc cây (_WindStrength gốc của MapVegetation): trời quang = 1, trần 3.</summary>
        public static float VegetationScale(float speed)
        {
            float r = Mathf.Max(0f, speed) / SunnySpeed;
            return Mathf.Clamp(Mathf.Pow(r, 0.8f), 0.3f, 3f);
        }
    }
}
