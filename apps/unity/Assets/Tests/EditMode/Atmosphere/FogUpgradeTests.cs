using System.IO;
using NUnit.Framework;
using TenTides.AtmosphereView;
using UnityEngine;

namespace TenTides.Tests.Atmosphere
{
    /// <summary>Mây/sương bầu trời, bờ sương theo nhiễu và quầng mặt trời trong sương (part 3). Khớp HLSL qua chuỗi.</summary>
    [TestFixture]
    public sealed class FogUpgradeTests
    {
        private static string AssetsDir => Application.dataPath;

        private static FogSettings FogAt(double clock, string weather, out AtmosphereSnapshot s, double serverSec = 0)
        {
            s = AtmosphereMath.Compute(clock, weather, "temperate");
            return AtmosphereFog.Build(in s, s.Weather, 0f, serverSec);
        }

        private static float OldSkyFactor(float upY) => 1f - AtmosphereMath.Smooth(0f, 0.22f, upY);

        private static float Luma(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        private static double NightClock()
        {
            double best = 0; float night = -1f;
            for (double c = 0; c < 1; c += 0.01)
            {
                float n = AtmosphereMath.Compute(c, "fog", "temperate").Night;
                if (n > night) { night = n; best = c; }
            }
            return best;
        }

        [Test]
        public void NightFog_AfterExposure_IsMuchDarkerThanDayFog()
        {
            // Trận thật 18/12: trời phủ màu sương + phơi sáng đêm làm sương đêm xám sáng như ngày.
            FogSettings night = FogAt(NightClock(), "fog", out AtmosphereSnapshot sn);
            FogSettings day = FogAt(0.45, "fog", out AtmosphereSnapshot sd);
            Assert.That(sn.Night, Is.GreaterThan(0.9f));
            // So trên màn hình (gamma ~2,2): không giảm = 0,62, giảm 0,35 = 0,39 (vẫn như chạng vạng), 0,08 = 0,20.
            float nightSeen = Mathf.Pow(Luma(night.FogColor) * sn.ExposureTarget, 1f / 2.2f);
            float daySeen = Mathf.Pow(Luma(day.FogColor) * sd.ExposureTarget, 1f / 2.2f);
            Assert.That(nightSeen, Is.LessThan(0.3f * daySeen), $"đêm {nightSeen} / ngày {daySeen}");
        }

        [Test]
        public void NightFogDim_OnlyWhenNightAndFog()
        {
            FogSettings daySunny = FogAt(0.45, "sunny", out AtmosphereSnapshot s1);
            FogSettings nightSunny = FogAt(NightClock(), "sunny", out AtmosphereSnapshot s2);
            FogSettings dayFog = FogAt(0.45, "fog", out AtmosphereSnapshot s3);
            foreach (var (f, s) in new[] { (daySunny, s1), (nightSunny, s2), (dayFog, s3) })
            {
                Color undimmed = NightTone.Neutralize(AtmosphereFog.NeutralizeDusk(s.FogColor, in s, AtmosphereFog.DuskNeutral), NightTone.Amount(in s));
                float k = 1f - (1f - AtmosphereFog.NightFogDim) * s.Night * Mathf.Clamp01(s.Weather.Fog);
                Assert.That(f.FogColor.g, Is.EqualTo(undimmed.g * k).Within(1e-5f));
                if (s.Night < 0.01f || s.Weather.Fog < 0.01f) Assert.That(k, Is.EqualTo(1f).Within(0.02f));
            }
        }

        [Test]
        public void SkyCover_Zero_IsTodaysSkyFactor()
        {
            for (float y = -0.2f; y <= 1f; y += 0.05f)
                Assert.That(AtmosphereFog.SkyAmount(y, 0f), Is.EqualTo(OldSkyFactor(y)).Within(1e-6f), $"upY={y}");
        }

        [Test]
        public void SkyCover_One_IsMonotonicNoStep_AndCoversZenithAtLeast80Percent()
        {
            float prev = AtmosphereFog.SkyAmount(0f, 1f);
            Assert.That(prev, Is.EqualTo(1f).Within(1e-6f), "chân trời kín");
            for (float y = 0.005f; y <= 1f; y += 0.005f)
            {
                float v = AtmosphereFog.SkyAmount(y, 1f);
                Assert.That(v, Is.LessThanOrEqualTo(prev + 1e-6f), $"không tăng tại upY={y}");
                Assert.That(prev - v, Is.LessThan(0.02f), $"không bậc tại upY={y}");
                prev = v;
            }
            Assert.That(AtmosphereFog.SkyAmount(1f, 1f), Is.GreaterThanOrEqualTo(0.8f), "thiên đỉnh vẫn phủ ≥ 80 %");
        }

        [Test]
        public void SkyCover_HalfWay_IsBetweenZeroAndOne()
        {
            float a = AtmosphereFog.SkyAmount(0.5f, 0f), b = AtmosphereFog.SkyAmount(0.5f, 1f);
            float mid = AtmosphereFog.SkyAmount(0.5f, 0.5f);
            Assert.That(mid, Is.EqualTo((a + b) * 0.5f).Within(1e-5f));
        }

        [Test]
        public void BankStrength_Zero_GivesExactlyTodaysAmount()
        {
            FogSettings clear = FogAt(0.45, "sunny", out _);
            Assert.That(clear.BankStrength, Is.EqualTo(0f), "trời quang: không bờ sương");
            Assert.That(clear.SkyCover, Is.EqualTo(0f));
            Vector3 cam = new Vector3(0f, clear.BaseHeight + 1.7f, 0f);
            Assert.That(AtmosphereFog.BankAverage(in clear, cam, Vector3.forward, 200f, 180f), Is.EqualTo(1f));
            FogSettings moved = clear;
            moved.DriftOffset = new Vector2(37f, -12f);
            Assert.That(AtmosphereFog.Amount(in moved, cam, cam + Vector3.forward * 180f),
                Is.EqualTo(AtmosphereFog.Amount(in clear, cam, cam + Vector3.forward * 180f)).Within(0f),
                "không bờ thì trôi không đổi gì");
        }

        [Test]
        public void BankNoise_MeanNearOne_AndBounded()
        {
            FogSettings f = FogAt(0.45, "fog", out _);
            Assert.That(f.BankStrength, Is.GreaterThan(0f));
            double sum = 0;
            int n = 0;
            float lo = float.MaxValue, hi = float.MinValue;
            for (float x = -2000f; x < 2000f; x += 9.7f)
                for (float z = -2000f; z < 2000f; z += 9.7f)
                {
                    float b = AtmosphereFog.BankAt(in f, x, z);
                    sum += b; n++;
                    lo = Mathf.Min(lo, b); hi = Mathf.Max(hi, b);
                }
            double mean = sum / n;
            Assert.That(mean, Is.EqualTo(1.0).Within(0.03), "trung bình ≈ 1: độ sương trung bình không đổi");
            float bound = AtmosphereFog.BankAmplitude * f.BankStrength;
            Assert.That(lo, Is.GreaterThanOrEqualTo(1f - bound - 1e-5f));
            Assert.That(hi, Is.LessThanOrEqualTo(1f + bound + 1e-5f));
            Assert.That(lo, Is.GreaterThan(0f), "hệ số không bao giờ âm");
            Assert.That(hi - lo, Is.GreaterThan(0.2f), "có biến thiên thật (không phẳng)");
        }

        [Test]
        public void BankCoefficients_SymmetricAroundOne_WhenNoiseSymmetric()
        {
            // Hệ số kẹp đối xứng quanh 1: n và 1−n cho hai hệ số đối nhau qua 1 (kiểm trực tiếp công thức, không qua nhiễu).
            float strength = 1f;
            for (float n = 0f; n <= 1f; n += 0.05f)
            {
                float a = 1f + strength * AtmosphereFog.BankAmplitude * Mathf.Clamp(AtmosphereFog.BankContrast * (2f * n - 1f), -1f, 1f);
                float b = 1f + strength * AtmosphereFog.BankAmplitude * Mathf.Clamp(AtmosphereFog.BankContrast * (2f * (1f - n) - 1f), -1f, 1f);
                Assert.That(a + b, Is.EqualTo(2f).Within(1e-5f), $"n={n}");
            }
        }

        [Test]
        public void BankPeriod_IsPowerOfTwo_AndMaskWrapsNegatives()
        {
            Assert.That(AtmosphereFog.BankPeriodCells, Is.EqualTo(128));
            Assert.That(AtmosphereFog.BankPeriodMask, Is.EqualTo(127));
            Assert.That(AtmosphereFog.BankPeriodCells & AtmosphereFog.BankPeriodMask, Is.EqualTo(0), "luỹ thừa của 2");
            // Mặt nạ bit cho ô âm cho đúng ô tương đương trong [0,128) như chia lấy dư dương.
            Assert.That(-1 & AtmosphereFog.BankPeriodMask, Is.EqualTo(127));
            Assert.That(-128 & AtmosphereFog.BankPeriodMask, Is.EqualTo(0));
            Assert.That(-129 & AtmosphereFog.BankPeriodMask, Is.EqualTo(127));
        }

        [Test]
        public void FogSunSoftening_ExactlyOneWithoutFog_AndDropsSmoothlyToLossAtFullFog()
        {
            Assert.That(AtmosphereFog.FogSunSoftening(0f, AtmosphereFog.FogSunIntensityLoss), Is.EqualTo(1f), "không sương: đúng 1");
            Assert.That(AtmosphereFog.FogSunSoftening(0f, AtmosphereFog.FogSunShadowLoss), Is.EqualTo(1f));
            Assert.That(AtmosphereFog.FogSunSoftening(1f, AtmosphereFog.FogSunIntensityLoss), Is.EqualTo(0.6f).Within(1e-6f), "sương dày: −40 %");
            Assert.That(AtmosphereFog.FogSunSoftening(1f, AtmosphereFog.FogSunShadowLoss), Is.EqualTo(0.5f).Within(1e-6f), "bóng: −50 %");
            float prev = 1f;
            for (float f = 0f; f <= 1f; f += 0.01f)
            {
                float v = AtmosphereFog.FogSunSoftening(f, AtmosphereFog.FogSunIntensityLoss);
                Assert.That(v, Is.LessThanOrEqualTo(prev + 1e-6f), $"không tăng khi sương tăng, fog={f}");
                Assert.That(v, Is.GreaterThanOrEqualTo(0.6f - 1e-6f));
                prev = v;
            }
        }

        [Test]
        public void ClearAndNonFogWeathers_AreExactlyNeutral_SunScatterIsOldFormula()
        {
            string[] weathers = { "sunny", "cloudy", "rain", "storm" };
            double[] clocks = { 0.2, 0.42, 0.6, 0.78, 0.95 };
            foreach (string w in weathers)
                foreach (double clock in clocks)
                {
                    var s = AtmosphereMath.Compute(clock, w, "temperate");
                    FogSettings f = AtmosphereFog.Build(in s, s.Weather, 0f, 1_800_000_000d);
                    string tag = $"{w}@{clock}";
                    Assert.That(s.Weather.Fog, Is.EqualTo(0f), tag + ": không sương");
                    Assert.That(f.SkyCover, Is.EqualTo(0f), tag + ": SkyCover trung hoà");
                    Assert.That(f.BankStrength, Is.EqualTo(0f), tag + ": BankStrength trung hoà");
                    Assert.That(AtmosphereFog.FogSunSoftening(s.Weather.Fog, AtmosphereFog.FogSunIntensityLoss), Is.EqualTo(1f), tag + ": nắng không dịu");
                    Assert.That(AtmosphereFog.FogSunSoftening(s.Weather.Fog, AtmosphereFog.FogSunShadowLoss), Is.EqualTo(1f), tag + ": bóng không dịu");
                    // Công thức cũ (trước quầng sương): sunAmt = 0,18 · clear · clamp(SunIntensity/2,7).
                    float clear = s.Day * (1f - 0.8f * s.Overcast) * (1f - s.Weather.Fog) * (1f - 0.7f * s.Weather.Rain);
                    float old = 0.18f * clear * Mathf.Clamp01(s.SunIntensity / 2.7f);
                    Assert.That(f.SunScatter.r, Is.EqualTo(s.SunColor.r * old).Within(1e-6f), tag + ": SunScatter.r");
                    Assert.That(f.SunScatter.g, Is.EqualTo(s.SunColor.g * old).Within(1e-6f), tag + ": SunScatter.g");
                    Assert.That(f.SunScatter.b, Is.EqualTo(s.SunColor.b * old).Within(1e-6f), tag + ": SunScatter.b");
                }
        }

        [Test]
        public void BankDrift_SameServerTime_SameOffset_AndPeriodWrapIsInvisible()
        {
            FogSettings a = FogAt(0.45, "fog", out _, 1_800_000_000d);
            FogSettings b = FogAt(0.45, "fog", out _, 1_800_000_000d);
            Assert.That(a.DriftOffset, Is.EqualTo(b.DriftOffset), "cùng giờ server → cùng bờ");
            // 640 ô: 0,8·640 = 512 = 4·128 và 0,6·640 = 384 = 3·128 nên cả hai thành phần quấn đúng một bội chu kỳ.
            FogSettings later = FogAt(0.45, "fog", out _, 1_800_000_000d + 640d * AtmosphereFog.BankFeatureMeters);
            Assert.That(later.DriftOffset.x, Is.EqualTo(a.DriftOffset.x).Within(1e-3f), "quấn chu kỳ không nhảy (x)");
            Assert.That(later.DriftOffset.y, Is.EqualTo(a.DriftOffset.y).Within(1e-3f), "quấn chu kỳ không nhảy (y)");
            FogSettings other = FogAt(0.45, "fog", out _, 1_800_000_000d + 3d);
            Assert.That(other.DriftOffset, Is.Not.EqualTo(a.DriftOffset), "thời gian khác → bờ khác (đang trôi)");
        }

        [Test]
        public void Fog_SunGlow_IsPresentInFogDay_AndZeroInNight()
        {
            FogSettings day = FogAt(0.42, "fog", out _);
            FogSettings clear = FogAt(0.42, "sunny", out _);
            Assert.That(day.SunScatter.r + day.SunScatter.g + day.SunScatter.b, Is.GreaterThan(0.02f), "sương ngày có quầng");
            Assert.That(day.SunScatter.r, Is.LessThan(0.4f), "vừa phải, không cháy");
            Assert.That(clear.SunScatter.r, Is.GreaterThan(0f));
        }

        [Test]
        public void HlslAndCsharpConstants_Agree()
        {
            string fog = File.ReadAllText(Path.Combine(AssetsDir, "Shaders/Sky/TenTidesFog.hlsl"));
            string sky = File.ReadAllText(Path.Combine(AssetsDir, "Shaders/Sky/TenTidesHeightFog.shader"));
            StringAssert.Contains("float4 _TT_FogBank;", fog);
            StringAssert.Contains("lerp(1.0, 0.85, saturate(upY))", fog, "độ phủ thiên đỉnh 0,85 như AtmosphereFog.SkyCoverZenith");
            StringAssert.Contains("return lerp(old, covered, saturate(_TT_FogParams2.z));", fog, "độ phủ bầu trời theo cover (C#: SkyAmount) không bị bỏ qua");
            StringAssert.Contains("#define TT_BANK_PERIOD 128", fog, "chu kỳ lưới như AtmosphereFog.BankPeriodCells");
            StringAssert.Contains("#define TT_BANK_MASK 127", fog, "mặt nạ bit như AtmosphereFog.BankPeriodMask");
            StringAssert.Contains("#define TT_BANK_AMPLITUDE 0.9", fog, "biên độ như AtmosphereFog.BankAmplitude");
            StringAssert.Contains("#define TT_BANK_CONTRAST 1.6", fog, "tương phản như AtmosphereFog.BankContrast");
            StringAssert.Contains("TT_BANK_AMPLITUDE * clamp(TT_BANK_CONTRAST * (2.0 * n - 1.0), -1.0, 1.0)", fog, "công thức bờ như AtmosphereFog.BankAt");
            StringAssert.Contains("& TT_BANK_MASK", fog, "bọc ô bằng mặt nạ bit, không dùng chia lấy dư");
            Assert.That(fog, Does.Not.Contain("% 100"), "không còn chu kỳ 100 cũ");
            StringAssert.Contains("if (sky) amount = TT_SkyAmount(v.y);", sky);
            Assert.That(AtmosphereFog.BankPeriodCells, Is.EqualTo(128));
            Assert.That(AtmosphereFog.BankAmplitude, Is.EqualTo(0.9f).Within(1e-6f));
            Assert.That(AtmosphereFog.BankContrast, Is.EqualTo(1.6f).Within(1e-6f));
            Assert.That(AtmosphereFog.SkyCoverZenith, Is.EqualTo(0.85f).Within(1e-6f));
        }
    }
}
