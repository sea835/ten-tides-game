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
        /// <summary>Độ phủ mây/sương bầu trời 0–1 (sương thời tiết fog): 0 = như cũ, 1 = trời phủ kín gần chân trời.</summary>
        public float SkyCover;
        /// <summary>Độ mạnh các "bờ" sương theo nhiễu thế giới (0 = đồng nhất như cũ, trung bình ≈ 1).</summary>
        public float BankStrength;
        /// <summary>Độ trôi của nhiễu sương (đơn vị nhiễu, đã chia kích thước đặc trưng).</summary>
        public Vector2 DriftOffset;
        /// <summary>Hệ số nhân màu sương khi nhìn về phía mặt trời (ấm) và phía đối diện (lạnh); trắng = không đổi.</summary>
        public Color WarmTint, CoolTint;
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
        public const float FlightRange = 3f;
        public const float FlightCameraFar = 2600f;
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
        /// <summary>Độ phủ bầu trời ở chân trời (1 = kín) và ở thiên đỉnh khi cover = 1.</summary>
        public const float SkyCoverZenith = 0.85f;
        /// <summary>Kích thước đặc trưng (m) của bờ sương theo nhiễu thế giới.</summary>
        public const float BankFeatureMeters = 40f;
        /// <summary>Độ mạnh tối đa của bờ sương (nhân với độ sương thời tiết fog).</summary>
        public const float BankMaxStrength = 1f;
        /// <summary>Biên độ bờ ở độ mạnh 1: hệ số = 1 ± BankAmplitude (dưới 1 nên không bao giờ âm). Khớp TT_BANK_AMPLITUDE.</summary>
        public const float BankAmplitude = 0.9f;
        /// <summary>Độ tương phản nhiễu quanh 0,5 (đối xứng): tăng để có khoảng hở rõ, bị kẹp ở ±1. Khớp TT_BANK_CONTRAST.</summary>
        public const float BankContrast = 1.6f;
        /// <summary>Màu sương (tuyến tính) lúc đêm hẳn và sương dày nhất còn bấy nhiêu phần: trời phủ màu sương (SkyCover) + phơi sáng
        /// đêm làm cả khung xám sáng như ban ngày (trận thật 18/12). 0,35 mới tối ~30 % trên màn hình (gamma) nên dùng 0,08.</summary>
        public const float NightFogDim = 0.08f;
        /// <summary>Độ suy giảm ánh nắng trực tiếp khi sương dày nhất (fog = 1): 40 %. Khớp với FogSunSoftening.</summary>
        public const float FogSunIntensityLoss = 0.4f;
        /// <summary>Độ suy giảm độ mạnh bóng đổ khi sương dày nhất: 50 %.</summary>
        public const float FogSunShadowLoss = 0.5f;
        /// <summary>Tốc độ trôi (m/s) của các bờ sương.</summary>
        public const float BankDriftSpeed = 1f;
        /// <summary>Hướng trôi (XZ, đã chuẩn hoá) của các bờ sương.</summary>
        public static readonly Vector2 BankDriftDir = new Vector2(0.8f, 0.6f);
        /// <summary>Chu kỳ lưới nhiễu (ô, luỹ thừa của 2): nhiễu lặp đúng sau 128 ô (5,12 km). Khớp TT_BANK_PERIOD.</summary>
        public const int BankPeriodCells = 128;
        /// <summary>Mặt nạ bit thay cho phép chia lấy dư: chỉ đúng khi chu kỳ là luỹ thừa của 2. Khớp TT_BANK_MASK.</summary>
        public const int BankPeriodMask = BankPeriodCells - 1;
        /// <summary>Số đoạn lấy mẫu bờ dọc tia (cố định, không theo màn hình).</summary>
        public const int BankSamples = 4;
        /// <summary>Cường độ quầng sáng mặt trời trong sương (nhân với độ sương ngày/hoàng hôn).</summary>
        public const float FogSunGlow = 0.16f;

        /// <summary>Độ cao đặc trưng (m), phần lớp mù và phần đặc thêm của sương thung lũng buổi sáng.</summary>
        public const float MistScale = 7f;
        public const float MistHazeFraction = 0.3f;
        public const float MistDensityBoost = 0.2f;
        /// <summary>Hệ số màu (tuyến tính) phía mặt trời và phía đối diện khi nắng thấp nhất.</summary>
        public static readonly Color SunSideTint = new Color(1.16f, 1f, 0.84f);
        public static readonly Color AntiSideTint = new Color(0.88f, 0.98f, 1.1f);

        /// <summary>
        /// Màu sương ở mặt phẳng xa khi nhìn ngang (chưa nhân ấm/lạnh, chưa cộng quầng nắng), như TT_FogInscatter: chân trời
        /// của vòm trời dùng đúng màu này nên núi xa và trời không lệch nhau.
        /// </summary>
        public static Color HorizonColor(in FogSettings f)
        {
            float aerial = f.Aerial * (1f - Mathf.Exp(-Mathf.Max(0f, f.CameraFar - f.NearOffset) / AerialDistance));
            return AtmosphereMath.Mix(f.FogColor, f.AerialColor, aerial * 0.6f);
        }

        /// <summary>Thông số sương từ khí quyển của web (FogNear/FogFar/màu) và mức thời tiết đã làm mượt.</summary>
        public static FogSettings Build(in AtmosphereSnapshot s, in WeatherLevels w, float seaLevel, double serverSec = 0)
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

            // Sương thung lũng buổi sáng (mặt trời phía x web dương còn thấp): nằm sát đáy, tan dần theo độ cao.
            float mist = AtmosphereMath.Smooth(0f, 0.5f, s.SunDir.x) * (1f - AtmosphereMath.Smooth(0.3f, 0.65f, s.Elevation))
                * (1f - s.Night) * (1f - rain) * (1f - fog);
            ground = Mathf.Lerp(ground, MistScale, mist);
            hazeFrac = Mathf.Lerp(hazeFrac, MistHazeFraction, mist);
            // Ấm/lạnh theo hướng: rõ khi nắng thấp, nhẹ lúc trưa, tắt khi đêm/mây kín/sương dày.
            float side = (1f - s.Night) * (1f - 0.8f * s.Overcast) * (1f - 0.6f * fog)
                * Mathf.Lerp(0.35f, 1f, 1f - AtmosphereMath.Smooth(0.12f, 0.5f, s.SunDir.y));

            Color aerial = AtmosphereMath.Mix(s.Horizon, AtmosphereMath.Scale(s.Top, 1.25f), 0.55f);
            float sunAmt = 0.18f * clear * Mathf.Clamp01(s.SunIntensity / 2.7f);
            // Sương ngày/hoàng hôn: quầng sáng rộng quanh mặt trời (clear = 0 nên trước đây không có).
            sunAmt += FogSunGlow * fog * Mathf.Clamp01(s.Day + s.Dusk) * Mathf.Clamp01(s.SunIntensity / 2.7f);
            // Trôi theo giờ server (giây Unix) — quấn modulo chu kỳ lưới nên không nhảy và không mất chính xác float.
            double cells = serverSec * BankDriftSpeed / BankFeatureMeters;
            var offset = new Vector2((float)((BankDriftDir.x * cells) % BankPeriodCells), (float)((BankDriftDir.y * cells) % BankPeriodCells));
            Vector3 sunDir = new Vector3(-s.SunDir.x, s.SunDir.y, s.SunDir.z).normalized;

            return new FogSettings
            {
                Density = OpticalDepthAtFogFar / span * (1f + MistDensityBoost * mist),
                BaseHeight = seaLevel + 1.5f,
                GroundScale = ground,
                HazeScale = 140f,
                HazeFraction = hazeFrac,
                NearOffset = near,
                MaxOpacity = 1f,
                Aerial = clear,
                FogColor = AtmosphereMath.Scale(NightTone.Neutralize(NeutralizeDusk(s.FogColor, in s, DuskNeutral), NightTone.Amount(in s)),
                    1f - (1f - NightFogDim) * s.Night * fog),
                AerialColor = aerial,
                SunScatter = new Color(s.SunColor.r * sunAmt, s.SunColor.g * sunAmt, s.SunColor.b * sunAmt, 1f),
                SunDir = sunDir,
                CameraFar = CameraFar(s.FogNear, s.FogFar),
                InvSpan = 1f / span,
                DistanceCurve = ClearDistanceCurve * (1f - 0.75f * murk),
                SkyCover = fog,
                BankStrength = BankMaxStrength * fog,
                DriftOffset = offset,
                WarmTint = AtmosphereMath.Mix(Color.white, SunSideTint, side),
                CoolTint = AtmosphereMath.Mix(Color.white, AntiSideTint, side),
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

        /// <summary>Ngồi máy bay: tầm sương và mặt phẳng xa nhân FlightRange (k 0..1) để thấy vành núi xa.</summary>
        public static void Widen(ref FogSettings f, float k)
        {
            float range = Mathf.Lerp(1f, FlightRange, k);
            f.Density /= range;
            f.InvSpan /= range;
            f.CameraFar = Mathf.Max(f.CameraFar, Mathf.Min(FlightCameraFar, f.CameraFar * range));
        }

        /// <summary>
        /// Mặt phẳng xa (m): đủ xa để sương nhìn ngang đã gần kín (≈ 98 %), không gần hơn luật web FarForFog, trần 700 m.
        /// </summary>
        public static float CameraFar(float fogNear, float fogFar)
        {
            float far = Mathf.Ceil((fogFar * FarFactor + fogNear * 0.35f) / 10f) * 10f;
            return Mathf.Min(MaxCameraFar, Mathf.Max(AtmosphereMath.FarForFog(fogFar), far));
        }

        /// <summary>
        /// Độ đục bầu trời theo độ cao nhìn (upY): cover 0 = như cũ (fade ở chân trời 0–0,22); cover 1 = phủ gần kín ở
        /// chân trời, nhạt dần tới <see cref="SkyCoverZenith"/> ở thiên đỉnh. Khớp TT_SkyAmount trong TenTidesFog.hlsl.
        /// </summary>
        public static float SkyAmount(float upY, float cover)
        {
            float old = 1f - AtmosphereMath.Smooth(0f, 0.22f, upY);
            float covered = Mathf.Lerp(1f, SkyCoverZenith, Mathf.Clamp01(upY));
            return Mathf.Lerp(old, covered, Mathf.Clamp01(cover));
        }

        /// <summary>Hash nguyên → [0,1] (cùng bit với TT_BankHash trong HLSL; đầu vào đã quấn theo chu kỳ).</summary>
        public static float BankHash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)x * 374761393u + (uint)y * 668265263u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xffffffu) / 16777215f;
            }
        }

        /// <summary>Nhiễu giá trị 2D (nội suy smoothstep), giá trị trung bình ≈ 0,5.</summary>
        public static float BankNoise(float x, float y)
        {
            float fx = Mathf.Floor(x), fy = Mathf.Floor(y);
            // Mặt nạ bit cho số âm cũng ra [0, chu kỳ) (bù hai), không cần cộng chu kỳ rồi chia lấy dư.
            int ix = (int)fx & BankPeriodMask;
            int iy = (int)fy & BankPeriodMask;
            int jx = (ix + 1) & BankPeriodMask, jy = (iy + 1) & BankPeriodMask;
            float tx = x - fx, ty = y - fy;
            tx = tx * tx * (3f - 2f * tx);
            ty = ty * ty * (3f - 2f * ty);
            float a = BankHash(ix, iy), b = BankHash(jx, iy);
            float c = BankHash(ix, jy), d = BankHash(jx, jy);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }

        /// <summary>
        /// Hệ số bờ sương tại (x,z) thế giới: 1 + strength·A·kẹp(C·(2n−1), −1, 1), A = BankAmplitude, C = BankContrast.
        /// Đối xứng quanh n = 0,5 nên trung bình ≈ 1; A dưới 1 nên không âm. Khớp TT_BankAt trong HLSL.
        /// </summary>
        public static float BankAt(in FogSettings f, float x, float z)
        {
            float inv = 1f / BankFeatureMeters;
            float n = BankNoise(x * inv + f.DriftOffset.x, z * inv + f.DriftOffset.y);
            return 1f + f.BankStrength * BankAmplitude * Mathf.Clamp(BankContrast * (2f * n - 1f), -1f, 1f);
        }

        /// <summary>
        /// Hệ số nhân ánh nắng (hoặc bóng) khi trời có sương: 1 khi không sương, giảm mượt (smoothstep) tới (1 − maxLoss) khi sương dày nhất.
        /// Dùng cho độ sáng trực tiếp (FogSunIntensityLoss) và độ mạnh bóng (FogSunShadowLoss); sét không đi qua hệ số này.
        /// </summary>
        public static float FogSunSoftening(float fog, float maxLoss)
        {
            return 1f - maxLoss * AtmosphereMath.Smooth(0f, 1f, Mathf.Clamp01(fog));
        }

        /// <summary>Trung bình hệ số bờ dọc đoạn sương (BankSamples điểm cách đều, nằm trong đoạn): 1 khi tắt.</summary>
        public static float BankAverage(in FogSettings f, Vector3 cam, Vector3 dir, float dist, float len)
        {
            if (f.BankStrength <= 0f) return 1f;
            float sum = 0f;
            for (int k = 0; k < BankSamples; k++)
            {
                float t = dist - len + len * (k + 0.5f) / BankSamples;
                Vector3 p = cam + dir * t;
                sum += BankAt(in f, p.x, p.z);
            }
            return sum / BankSamples;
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
            float ground = (1f - f.HazeFraction) * LayerFactor(startY, dirY, len, f.BaseHeight, f.GroundScale)
                * BankAverage(in f, cam, d / dist, dist, len);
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
        private static readonly int BankId = Shader.PropertyToID("_TT_FogBank");
        private static readonly int WarmId = Shader.PropertyToID("_TT_FogWarm");
        private static readonly int CoolId = Shader.PropertyToID("_TT_FogCool");

        /// <summary>Đẩy thông số sương ra biến toàn cục cho TenTidesFog.hlsl (pass toàn màn hình, nước, trời).</summary>
        public static void PushGlobals(in FogSettings f, bool enabled)
        {
            Shader.SetGlobalVector(Params0Id, new Vector4(f.Density, f.BaseHeight, 1f / Mathf.Max(0.5f, f.GroundScale), 1f / Mathf.Max(0.5f, f.HazeScale)));
            Shader.SetGlobalVector(Params1Id, new Vector4(f.HazeFraction, f.NearOffset, f.MaxOpacity, enabled ? 1f : 0f));
            Shader.SetGlobalColor(ColorId, new Color(f.FogColor.r, f.FogColor.g, f.FogColor.b, f.Aerial));
            Shader.SetGlobalColor(AerialId, f.AerialColor);
            Shader.SetGlobalColor(SunColorId, f.SunScatter);
            Shader.SetGlobalVector(SunDirId, new Vector4(f.SunDir.x, f.SunDir.y, f.SunDir.z, f.CameraFar));
            Shader.SetGlobalVector(Params2Id, new Vector4(f.InvSpan, f.DistanceCurve, f.SkyCover, 0f));
            Shader.SetGlobalVector(BankId, new Vector4(f.DriftOffset.x, f.DriftOffset.y, f.BankStrength, 1f / BankFeatureMeters));
            // SetGlobalVector: hệ số tuyến tính, không đổi sRGB.
            Shader.SetGlobalVector(WarmId, f.WarmTint);
            Shader.SetGlobalVector(CoolId, f.CoolTint);
        }
    }
}
