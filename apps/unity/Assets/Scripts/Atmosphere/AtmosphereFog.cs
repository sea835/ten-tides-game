using UnityEngine;

namespace TenTides.AtmosphereView
{
    /// <summary>Thông số sương mù theo độ cao + phối cảnh không khí cho một khung (màu tuyến tính, toạ độ Unity).</summary>
    public struct FogSettings
    {
        /// <summary>Mật độ (1/m) ở độ cao gốc khi nhìn ngang.</summary>
        public float Density;
        /// <summary>Độ cao gốc (m): sương dày nhất ở dưới mức này (mặt nước + 1,5 m).</summary>
        public float BaseHeight;
        /// <summary>Độ cao đặc trưng (m) của lớp sương sát đất: lên cao mỗi khoảng này mật độ giảm e lần.</summary>
        public float GroundScale;
        /// <summary>Độ cao đặc trưng (m) của lớp mù khí quyển (mỏng dần chậm hơn nhiều).</summary>
        public float HazeScale;
        /// <summary>Phần mật độ thuộc lớp mù (còn lại là sương sát đất), 0–1.</summary>
        public float HazeFraction;
        /// <summary>Khoảng trong (m) quanh camera không tính sương (giữ cận cảnh rõ như web fogNear).</summary>
        public float NearOffset;
        /// <summary>Độ đục tối đa 0–1.</summary>
        public float MaxOpacity;
        /// <summary>Độ mạnh phối cảnh không khí 0–1 (ban ngày trời trong thì xa ngả xanh nhạt).</summary>
        public float Aerial;
        public Color FogColor;
        public Color AerialColor;
        /// <summary>Màu ánh nắng tán xạ trong sương khi nhìn về phía mặt trời (đã nhân độ mạnh).</summary>
        public Color SunScatter;
        /// <summary>Hướng tới mặt trời (Unity).</summary>
        public Vector3 SunDir;
        /// <summary>Mặt phẳng xa của camera để sương che kín phần bị cắt.</summary>
        public float CameraFar;
        /// <summary>1 / quãng sương (m): đoạn từ hết khoảng trong tới tầm sương web FogFar.</summary>
        public float InvSpan;
        /// <summary>
        /// Số mũ phụ của đường cong theo quãng (0 = tuyến tính như cũ): độ sâu quang học nhân (quãng/FogFar)^DistanceCurve,
        /// nên tại FogFar không đổi (≈ 93 %) còn gần thì trong hơn nhiều (trời quang nhìn rõ ≥ 150 m).
        /// </summary>
        public float DistanceCurve;
    }

    /// <summary>
    /// Sương mù hàm mũ theo độ cao và phối cảnh không khí (B-VIS-3) thay sương Linear của RenderSettings cho vật đục
    /// và bầu trời (pass toàn màn hình HeightFogPass), nước sông (TenTidesRiverWater) dùng cùng hàm trong
    /// Shaders/Sky/TenTidesFog.hlsl. Tầm nhìn bám tầm sương của web (FogFar): nhìn ngang ở độ cao gốc thì đục ≈ 93 %
    /// tại FogFar. Bản C# này khớp từng dòng với HLSL để test EditMode.
    /// </summary>
    public static class AtmosphereFog
    {
        /// <summary>Độ sâu quang học khi nhìn ngang tới FogFar ở độ cao gốc (1 − e^−2,6 ≈ 93 % sương).</summary>
        public const float OpticalDepthAtFogFar = 2.6f;
        /// <summary>Mặt phẳng xa tối đa (m) dù trời trong cỡ nào (giữ chi phí vẽ).</summary>
        public const float MaxCameraFar = 700f;
        /// <summary>Hệ số tầm sương → mặt phẳng xa: ở đó sương đã ≈ 98 % khi nhìn ngang.</summary>
        public const float FarFactor = 1.45f;
        /// <summary>Khoảng cách (m) để màu xa ngả hẳn về màu phối cảnh không khí.</summary>
        public const float AerialDistance = 450f;
        /// <summary>Phần FogNear của web làm khoảng trong quanh camera (trước 0,35: sương bám sát chân quá dày).</summary>
        public const float NearFraction = 0.5f;
        /// <summary>Số mũ phụ của đường cong theo quãng khi trời quang (sương dày/mưa giảm dần về gần tuyến tính).</summary>
        public const float ClearDistanceCurve = 1.2f;
        /// <summary>Tầm nhìn rõ tối thiểu (m) khi trời quang ban ngày: nhìn ngang tới đây sương ≤ <see cref="ClearVisibilityOpacity"/>.</summary>
        public const float ClearVisibilityMeters = 150f;
        /// <summary>Độ đục tối đa cho phép tại <see cref="ClearVisibilityMeters"/> khi trời quang.</summary>
        public const float ClearVisibilityOpacity = 0.45f;
        /// <summary>Mức trung hoà màu sương lúc hoàng hôn (màu chân trời cam đậm pha xám cùng độ sáng; ánh nắng ấm do SunScatter lo).</summary>
        public const float DuskNeutral = 0.55f;

        /// <summary>Thông số sương từ khí quyển của web (FogNear/FogFar/màu) và mức thời tiết đã làm mượt.</summary>
        public static FogSettings Build(in AtmosphereSnapshot s, in WeatherLevels w, float seaLevel)
        {
            float near = s.FogNear * NearFraction;
            float span = Mathf.Max(20f, s.FogFar - near);
            float fog = Mathf.Clamp01(w.Fog);
            float rain = Mathf.Clamp01(w.Rain);
            // Sương dày (fog) bám thung lũng, mưa thì màn mưa cao hơn, trời quang lớp mù thấp vừa phải.
            float ground = Mathf.Lerp(Mathf.Lerp(18f, 32f, rain), 9f, fog);
            float hazeFrac = Mathf.Lerp(0.5f, 0.38f, fog);
            float clear = s.Day * (1f - 0.8f * s.Overcast) * (1f - fog) * (1f - 0.7f * rain);
            float murk = Mathf.Max(fog, rain * 0.55f);

            Color aerial = AtmosphereMath.Mix(s.Horizon, AtmosphereMath.Scale(s.Top, 1.25f), 0.55f);
            float sunAmt = 0.18f * clear * Mathf.Clamp01(s.SunIntensity / 2.7f);
            Vector3 sunDir = new Vector3(-s.SunDir.x, s.SunDir.y, s.SunDir.z).normalized;

            return new FogSettings
            {
                Density = OpticalDepthAtFogFar / span,
                BaseHeight = seaLevel + 1.5f,
                GroundScale = ground,
                HazeScale = 140f,
                HazeFraction = hazeFrac,
                NearOffset = near,
                MaxOpacity = 1f,
                Aerial = clear,
                FogColor = NightTone.Neutralize(NeutralizeDusk(s.FogColor, in s, DuskNeutral), NightTone.Amount(in s)),
                AerialColor = aerial,
                SunScatter = new Color(s.SunColor.r * sunAmt, s.SunColor.g * sunAmt, s.SunColor.b * sunAmt, 1f),
                SunDir = sunDir,
                CameraFar = CameraFar(s.FogNear, s.FogFar),
                InvSpan = 1f / span,
                DistanceCurve = ClearDistanceCurve * (1f - 0.75f * murk),
            };
        }

        /// <summary>
        /// Kéo màu (tuyến tính) về xám cùng độ sáng, hơi lạnh, theo mức hoàng hôn (Dusk × không phải ngày × không phải đêm) × amount:
        /// chân trời hoàng hôn của web (#f39a68) phủ cả sương lẫn ánh trời môi trường thành một màu cam đục; giữ phần ấm cho
        /// mặt trời/tán xạ. Ngày và đêm trả nguyên màu.
        /// </summary>
        public static Color NeutralizeDusk(Color c, in AtmosphereSnapshot s, float amount)
        {
            float k = Mathf.Clamp01(s.Dusk * (1f - s.Day) * (1f - s.Night)) * Mathf.Clamp01(amount);
            if (k <= 0f) return c;
            float lum = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
            var grey = new Color(lum * 0.96f, lum * 1.0f, lum * 1.1f, 1f);
            return AtmosphereMath.Mix(c, grey, k);
        }

        /// <summary>
        /// Mặt phẳng xa (m): đủ xa để sương nhìn ngang đã gần kín (≈ 98 %), không gần hơn luật web FarForFog, trần 700 m.
        /// </summary>
        public static float CameraFar(float fogNear, float fogFar)
        {
            float far = Mathf.Ceil((fogFar * FarFactor + fogNear * 0.35f) / 10f) * 10f;
            return Mathf.Min(MaxCameraFar, Mathf.Max(AtmosphereMath.FarForFog(fogFar), far));
        }

        /// <summary>Tích phân mật độ e^(−(y−gốc)/H) dọc tia: hệ số trung bình trên đoạn có độ dốc dy, dài L.</summary>
        private static float LayerFactor(float startY, float dirY, float length, float baseY, float scale)
        {
            float inv = 1f / Mathf.Max(0.5f, scale);
            // Dưới độ cao gốc mật độ không tăng mãi (kẹp e^1): lòng sông sâu không thành bức tường trắng.
            float start = Mathf.Exp(Mathf.Min(1f, -(startY - baseY) * inv));
            // Tia đi xuống dưới độ cao gốc: kẹp mức tăng (≤ (e²−1)/2) như HLSL.
            float k = Mathf.Max(-2f, dirY * length * inv);
            float avg = Mathf.Abs(k) > 1e-3f ? (1f - Mathf.Exp(-k)) / k : 1f - 0.5f * k;
            return start * avg;
        }

        /// <summary>Độ sâu quang học từ camera tới điểm (hai lớp: sương sát đất + mù khí quyển).</summary>
        public static float OpticalDepth(in FogSettings f, Vector3 cam, Vector3 point)
        {
            Vector3 d = point - cam;
            float dist = d.magnitude;
            if (dist < 1e-4f) return 0f;
            float dirY = d.y / dist;
            float len = Mathf.Max(0f, dist - f.NearOffset);
            if (len <= 0f) return 0f;
            float startY = cam.y + dirY * (dist - len);
            float ground = (1f - f.HazeFraction) * LayerFactor(startY, dirY, len, f.BaseHeight, f.GroundScale);
            float haze = f.HazeFraction * LayerFactor(startY, dirY, len, f.BaseHeight, f.HazeScale);
            return f.Density * len * (ground + haze) * DistanceShape(len, f.InvSpan, f.DistanceCurve);
        }

        /// <summary>Hệ số đường cong theo quãng (len·invSpan)^curve; curve ≤ 0 hoặc chưa có quãng thì 1 (tuyến tính).</summary>
        public static float DistanceShape(float len, float invSpan, float curve)
        {
            if (curve <= 0f || invSpan <= 0f) return 1f;
            return Mathf.Pow(Mathf.Max(1e-4f, len * invSpan), curve);
        }

        /// <summary>Độ đục sương 0–MaxOpacity tại điểm nhìn từ camera.</summary>
        public static float Amount(in FogSettings f, Vector3 cam, Vector3 point)
        {
            // Gần mặt phẳng xa thì kín hẳn (như HLSL): trên đồi sương mỏng nhưng không lộ đường cắt.
            float ratio = Vector3.Distance(cam, point) / Mathf.Max(f.CameraFar, 1f);
            float farFade = AtmosphereMath.Smooth(0.7f, 0.98f, ratio);
            return Mathf.Min(f.MaxOpacity, Mathf.Max(1f - Mathf.Exp(-OpticalDepth(in f, cam, point)), farFade));
        }

        private static readonly int Params0Id = Shader.PropertyToID("_TT_FogParams0");
        private static readonly int Params1Id = Shader.PropertyToID("_TT_FogParams1");
        private static readonly int ColorId = Shader.PropertyToID("_TT_FogColor");
        private static readonly int AerialId = Shader.PropertyToID("_TT_FogAerialColor");
        private static readonly int SunColorId = Shader.PropertyToID("_TT_FogSunColor");
        private static readonly int SunDirId = Shader.PropertyToID("_TT_FogSunDir");
        private static readonly int Params2Id = Shader.PropertyToID("_TT_FogParams2");

        /// <summary>Đẩy thông số sương ra biến toàn cục cho TenTidesFog.hlsl (pass toàn màn hình, nước, trời).</summary>
        public static void PushGlobals(in FogSettings f, bool enabled)
        {
            Shader.SetGlobalVector(Params0Id, new Vector4(f.Density, f.BaseHeight, 1f / Mathf.Max(0.5f, f.GroundScale), 1f / Mathf.Max(0.5f, f.HazeScale)));
            Shader.SetGlobalVector(Params1Id, new Vector4(f.HazeFraction, f.NearOffset, f.MaxOpacity, enabled ? 1f : 0f));
            Shader.SetGlobalColor(ColorId, new Color(f.FogColor.r, f.FogColor.g, f.FogColor.b, f.Aerial));
            Shader.SetGlobalColor(AerialId, f.AerialColor);
            Shader.SetGlobalColor(SunColorId, f.SunScatter);
            Shader.SetGlobalVector(SunDirId, new Vector4(f.SunDir.x, f.SunDir.y, f.SunDir.z, f.CameraFar));
            Shader.SetGlobalVector(Params2Id, new Vector4(f.InvSpan, f.DistanceCurve, 0f, 0f));
        }
    }
}
