using UnityEngine;

namespace TenTides.AtmosphereView
{
    /// <summary>
    /// Mức thời tiết (0–1) của trời: mây, mưa, sương, bão, tuyết, bụi (bụi chỉ ở sa mạc).
    /// </summary>
    public struct WeatherLevels
    {
        public float Cloud, Rain, Fog, Storm, Snow, Dust;
    }

    /// <summary>
    /// Trạng thái khí quyển tại một giờ và thời tiết. Mọi màu là tuyến tính (project Linear). Vector là toạ độ WEB
    /// (x web = −x Unity), AtmosphereController đổi sang Unity.
    /// </summary>
    public struct AtmosphereSnapshot
    {
        public float Elevation, Night, Dusk, Day, Overcast;
        /// <summary>Hướng từ tâm tới mặt trời (web), đã chuẩn hoá.</summary>
        public Vector3 SunDir;
        /// <summary>Hướng đèn chiếu theo ngày (mặt trời) hoặc đêm (trăng).</summary>
        public Vector3 LightDir;
        public Color SunColor;
        public float SunIntensity;
        public Color Top, Horizon;
        public Color HemiColor, GroundColor;
        public float HemiIntensity;
        public Color FogColor;
        public float FogNear, FogFar, CameraFar;
        /// <summary>Phơi sáng đích (mắt thích nghi dần tới đây).</summary>
        public float ExposureTarget;
        /// <summary>0–1: ngả xanh lạnh như mắt thấy trong đêm.</summary>
        public float NightGrade;
        public WeatherLevels Weather;
    }

    /// <summary>
    /// Bản C# của DayCycle.tsx (đồng hồ mặt trời, bảng màu war-drab) và bảng TARGETS của Weather.tsx. Thuần số, không
    /// đụng đối tượng Unity nên test EditMode đối chiếu được với vector sinh từ TS (atmosphere.json).
    /// </summary>
    public static class AtmosphereMath
    {
        /// <summary>Mặt trời lặn lúc này trong ngày (0–1); phần sau là đêm.</summary>
        public const float Sunset = 0.82f;

        /// <summary>
        /// Hệ số nhân ánh trời môi trường (SH L2 từ bầu trời + phản xạ đất) so với đèn bán cầu của web:
        /// SH L2 + ReflectionProbe giữ độ sáng tán cây và mặt khuất nắng tự nhiên mà không làm phẳng độ tương phản.
        /// </summary>
        public const float AmbientGain = 0.9f;

        // Bảng màu DayCycle.tsx (hex sRGB, đổi sang tuyến tính như three.Color).
        private static readonly Color DayTop = Hex("#6f8ba3");
        private static readonly Color DayHorizon = Hex("#c8d1d4");
        private static readonly Color DuskTop = Hex("#2c3c78");
        private static readonly Color DuskHorizon = Hex("#f39a68");
        private static readonly Color NightTop = Hex("#050d1e");
        private static readonly Color NightHorizon = Hex("#13253f");
        private static readonly Color SunWarm = Hex("#ffb070");
        private static readonly Color SunNoon = Hex("#fff4e0");
        private static readonly Color Moon = Hex("#8fb3ff");
        private static readonly Color GroundDay = Hex("#c2a36b");
        private static readonly Color GroundNight = Hex("#1a2130");
        private static readonly Color MoonSky = Hex("#4a6aa8");
        private static readonly Color Overcast = Hex("#8f9aa3");
        private static readonly Color StormSky = Hex("#4b5560");
        private static readonly Color Mist = Hex("#c9d3d8");
        private static readonly Vector3 MoonDir = new Vector3(-30f, 45f, 20f).normalized;
        /// <summary>Hướng mặt trăng trong hệ toạ độ Unity (x web = -x Unity).</summary>
        public static readonly Vector3 UnityMoonDir = new Vector3(30f, 45f, 20f).normalized;
        /// <summary>Bụi sa mạc: màu cát (cùng tông GroundDay).</summary>
        public static readonly Color DustColor = Hex("#c2a36b");

        /// <summary>Đổi hex sRGB sang màu tuyến tính, giống new THREE.Color("#hex") của web.</summary>
        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out Color c);
            return c.linear;
        }

        /// <summary>Mức thời tiết đích theo tên của state (sunny, cloudy, rain, fog, storm, snow). Chuỗi khác: trời quang.</summary>
        public static WeatherLevels LevelsFor(string weather, string biome)
        {
            var w = new WeatherLevels { Cloud = 0.15f };
            switch (weather)
            {
                case "cloudy": w.Cloud = 0.6f; break;
                case "rain": w.Cloud = 0.85f; w.Rain = 0.65f; break;
                case "fog": w.Cloud = 0.4f; w.Fog = 1f; break;
                case "storm": w.Cloud = 1f; w.Rain = 1f; w.Storm = 1f; break;
                case "snow": w.Cloud = 0.75f; w.Fog = 0.4f; w.Snow = 1f; break;
                case "sunny": break;
            }
            // Sa mạc: bụi cuốn theo gió, bão cát thì dày hơn.
            if (biome == "desert") w.Dust = 0.35f + 0.65f * w.Storm;
            return w;
        }

        /// <summary>Hàm smoothstep của three.js/GLSL.</summary>
        public static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        /// <summary>Mặt phẳng xa theo tầm sương (DayCycle.farForFog): tối thiểu 60 m, làm tròn 10 m.</summary>
        public static float FarForFog(float fogFar)
        {
            return Mathf.Max(60f, Mathf.Ceil((fogFar + 15f) / 10f) * 10f);
        }

        /// <summary>Khí quyển cho giờ đã cho và thời tiết đích (đã chuyển mức theo biome/tên thời tiết).</summary>
        public static AtmosphereSnapshot Compute(double clock, string weather, string biome)
        {
            return ComputeWith(clock, LevelsFor(weather, biome));
        }

        /// <summary>
        /// Khí quyển với mức thời tiết cho sẵn (thường là mức đã làm mượt, như web tính từ weatherFx đã trôi dần).
        /// </summary>
        public static AtmosphereSnapshot ComputeWith(double clock, WeatherLevels w)
        {
            float t = (float)clock;
            float u = Mathf.Min(1f, t / Sunset);
            float elevation = t < Sunset ? Mathf.Sin(Mathf.PI * u) : 0f;
            float dusk = Smooth(0f, 0.12f, elevation);
            float day = Smooth(0.15f, 0.5f, elevation);
            float night = t >= Sunset ? 1f : 1f - Smooth(0f, 0.1f, elevation);

            float overcast = Mathf.Max(0f, w.Cloud - 0.3f) / 0.7f;

            Color top = Mix(Mix(NightTop, DuskTop, dusk), DayTop, day);
            Color horizon = Mix(Mix(NightHorizon, DuskHorizon, dusk), DayHorizon, day);
            // Mây dày thì trời xám lại (ban đêm vẫn tối); sương thì chân trời trắng đục.
            Color grey = Scale(Mix(Overcast, StormSky, w.Storm), 0.25f + 0.75f * (1f - night));
            top = Mix(top, grey, overcast * (0.75f + 0.2f * w.Storm));
            horizon = Mix(horizon, grey, overcast * (0.55f + 0.3f * w.Storm));
            if (w.Fog > 0f) horizon = Mix(horizon, Scale(Mist, 0.2f + 0.8f * (1f - night)), w.Fog * 0.8f);

            float azimuth = Mathf.PI * u;
            Vector3 sunDir = new Vector3(Mathf.Cos(azimuth) * 70f, 8f + elevation * 60f, -25f).normalized;
            Vector3 lightDir;
            Color sunColor;
            float sunIntensity;
            if (t < Sunset)
            {
                sunIntensity = (0.6f + 2.1f * Mathf.Pow(elevation, 0.6f)) * (1f - 0.6f * overcast - 0.2f * w.Storm);
                sunColor = Mix(SunWarm, SunNoon, day);
                lightDir = sunDir;
            }
            else
            {
                // Đêm battle: trăng sáng hơn để vẫn đánh nhau được.
                sunIntensity = 1.05f * (1f - 0.5f * overcast);
                sunColor = Moon;
                lightDir = MoonDir;
            }

            float hemiIntensity = (0.75f + 0.25f * dusk + 0.4f * day) * (1f + 0.35f * night) * (1f - 0.15f * overcast);
            Color hemiColor = Mix(Mix(horizon, MoonSky, night * 0.7f), top, 0.25f * day);
            Color groundColor = Mix(GroundNight, GroundDay, 0.3f + 0.7f * day);

            float murk = Mathf.Max(w.Fog, w.Rain * 0.55f);
            float fogNear = 70f - 62f * murk;
            float fogFar = (280f - 80f * night) * (1f - 0.76f * murk);

            return new AtmosphereSnapshot
            {
                Elevation = elevation,
                Night = night,
                Dusk = dusk,
                Day = day,
                Overcast = overcast,
                SunDir = sunDir,
                LightDir = lightDir,
                SunColor = sunColor,
                SunIntensity = sunIntensity,
                Top = top,
                Horizon = horizon,
                HemiColor = hemiColor,
                GroundColor = groundColor,
                HemiIntensity = hemiIntensity,
                FogColor = horizon,
                FogNear = fogNear,
                FogFar = fogFar,
                CameraFar = FarForFog(fogFar),
                ExposureTarget = (1f + 1.1f * night) * (1f + 0.2f * overcast),
                NightGrade = night * (1f - 0.4f * overcast),
                Weather = w,
            };
        }

        /// <summary>Lerp không kẹp, alpha luôn 1 (màu sương/trời không cần alpha).</summary>
        public static Color Mix(Color a, Color b, float t)
        {
            return new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, 1f);
        }

        public static Color Scale(Color c, float s)
        {
            return new Color(c.r * s, c.g * s, c.b * s, 1f);
        }

        /// <summary>Đuổi giá trị về đích theo kiểu web: `k` là tỉ lệ mỗi khung (đã kẹp 0–1).</summary>
        public static float Approach(float current, float goal, float k)
        {
            return current + (goal - current) * Mathf.Clamp01(k);
        }

        /// <summary>Tốc độ âm thanh trong không khí (m/s) để trễ tiếng sấm sau tia chớp.</summary>
        public const float SpeedOfSound = 343f;

        /// <summary>
        /// Tuyết đọng trên mặt đất (0–1) sau dt giây: phủ dần khi đang tuyết (mức tuyết &gt; 0,5), tan chậm hơn khi hết.
        /// </summary>
        // TS: apps/client/src/game/Weather.tsx dòng 53–55
        public static float SnowCoverStep(float cover, float snowLevel, float dt)
        {
            float goal = snowLevel > 0.5f ? 1f : 0f;
            float rate = goal > 0f ? 0.08f : 0.03f;
            return Mathf.Clamp01(cover + (goal - cover) * Mathf.Min(1f, Mathf.Max(0f, dt) * rate));
        }

        /// <summary>
        /// Độ loé của tia chớp theo số giây kể từ lúc đánh: loé hai nhịp rồi tắt hẳn sau 0,46 s (như mắt thấy chớp).
        /// </summary>
        // TS: apps/client/src/game/Weather.tsx dòng 240–242
        public static float LightningFlicker(float since)
        {
            if (since < 0f) return 0f;
            if (since < 0.08f) return 1f;
            if (since < 0.16f) return 0.25f;
            if (since < 0.26f) return 0.8f;
            return Mathf.Max(0f, 1f - (since - 0.26f) * 5f);
        }

        /// <summary>Trễ của tiếng sấm (s) theo khoảng cách tới chỗ sét đánh, âm thanh đi 343 m/s.</summary>
        public static float ThunderDelay(float distance)
        {
            return Mathf.Max(0f, distance) / SpeedOfSound;
        }
    }
}
