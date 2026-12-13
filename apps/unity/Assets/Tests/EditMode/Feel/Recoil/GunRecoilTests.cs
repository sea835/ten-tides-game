using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.CameraSystem;
using TenTides.Core.Fire;
using TenTides.Core.Weapons;
using TenTides.Settings;
using TenTides.UI;
using TenTides.Weapons;
using UnityEngine;

namespace TenTides.Tests.EditMode.Feel
{
    /// <summary>
    /// gun-recoil (wave K): giật súng trên tay (RecoilFeel/RecoilViewSim), camera impulse khi tự bắn (FireJolt, FeelMath), khuếch độ giật
    /// ngắm, rung khi đạn sượt (B-GUN-7) và nín thở giảm lắc camera (B-GUN-6). Số "cũ" lấy từ <see cref="LegacySim"/> (bản sao nguyên văn
    /// bốn lò xo của WeaponViewModel trước wave K) để chứng minh tỉ lệ tăng.
    /// </summary>
    public sealed class GunRecoilTests
    {
        private GameSettingsData _saved;

        [SetUp]
        public void SetUp()
        {
            _saved = GameSettings.Current;
            FeelBus.Reset();
            ScopeBreath.ForgetLatest();
        }

        [TearDown]
        public void TearDown()
        {
            GameSettings.Set(_saved, save: false, applyToEngine: false);
            FeelBus.Reset();
            ScopeBreath.ForgetLatest();
        }

        private static GameSettingsData Def() => GameSettingsData.CreateDefault();

        // ------------------------------------------------------------------ số liệu mẫu theo lớp (id đại diện)

        private static readonly (string cls, string id)[] Classes =
        {
            ("sniper", "awm"), ("sniper", "kar98k"), ("shotgun", "s686"), ("ar", "akm"), ("ar", "m416"),
            ("lmg", "m249"), ("smg", "ump45"), ("pistol", "p92"),
        };

        private static readonly string[] SixClasses = { "sniper", "shotgun", "ar", "lmg", "smg", "pistol" };

        /// <summary>Bản sao bốn lò xo cũ của WeaponViewModel (k, c, hệ số xung, hệ số đổi đơn vị) với Power = punch.Body của lớp.</summary>
        public static class LegacySim
        {
            public struct Peaks
            {
                public float BackMeters, RiseDeg, RollDegTypical;
            }

            private static float PeakOf(float k, float c, float v0, float scale)
            {
                float x = 0f, v = v0, best = 0f;
                const float dt = 1f / 480f;
                for (int i = 0; i < 480; i++)
                {
                    v += (-k * x - c * v) * dt;
                    x += v * dt;
                    best = Mathf.Max(best, Mathf.Abs(x));
                }

                return best * scale;
            }

            public static Peaks Of(string weaponClass)
            {
                float p = (float)FireConst.Punch[weaponClass].Body;
                return new Peaks
                {
                    BackMeters = PeakOf(300f, 24f, 2.4f * p, 0.07f),
                    RiseDeg = PeakOf(220f, 20f, 4.6f * p, 0.11f * Mathf.Rad2Deg),
                    // (rand − 0,5) · 6 · p: độ lớn điển hình ứng với |rand − 0,5| = 0,25.
                    RollDegTypical = PeakOf(170f, 17f, 1.5f * p, 0.07f * Mathf.Rad2Deg),
                };
            }
        }

        private struct Measured
        {
            public float BackPeak, RisePeak, RollPeak, SidePeak;
            public float BackPeakMs;
            public float BackMin;
            public float RecoverMs;
        }

        /// <summary>Một phát từ nghỉ, bước 1 ms trong 1 s: đỉnh, thời điểm đỉnh, quá đà, thời điểm sau đó mọi kênh còn ≤ 1% đỉnh.</summary>
        private static Measured MeasureSingle(string weaponClass, float aim = 0f)
        {
            RecoilProfile p = RecoilFeel.ProfileFor(weaponClass);
            var sim = new RecoilViewSim();
            sim.Fire(in p, aim, 1, 0.5f, 0.9f, 1f);
            var m = new Measured { BackMin = 0f };
            float lastOut = 0f;
            var trace = new List<float[]>();
            for (int i = 1; i <= 1000; i++)
            {
                sim.Step(in p, 0.001f);
                trace.Add(new[] { sim.BackMeters, sim.RiseDeg, sim.RollDeg, sim.SideMeters });
                if (sim.BackMeters > m.BackPeak)
                {
                    m.BackPeak = sim.BackMeters;
                    m.BackPeakMs = i;
                }

                m.BackMin = Mathf.Min(m.BackMin, sim.BackMeters);
                m.RisePeak = Mathf.Max(m.RisePeak, sim.RiseDeg);
                m.RollPeak = Mathf.Max(m.RollPeak, Mathf.Abs(sim.RollDeg));
                m.SidePeak = Mathf.Max(m.SidePeak, Mathf.Abs(sim.SideMeters));
            }

            for (int i = 0; i < trace.Count; i++)
            {
                float[] t = trace[i];
                bool outside = Mathf.Abs(t[0]) > 0.01f * m.BackPeak || Mathf.Abs(t[1]) > 0.01f * m.RisePeak
                    || Mathf.Abs(t[2]) > 0.01f * m.RollPeak || Mathf.Abs(t[3]) > 0.01f * m.SidePeak;
                if (outside) lastOut = i + 1;
            }

            m.RecoverMs = lastOut;
            return m;
        }

        // ------------------------------------------------------------------ 1. tay súng

        [Test]
        public void ViewKick_GrowsByTheRequiredFactorPerClass()
        {
            // sniper/shotgun ≥ 1,8× lùi và ≥ 1,6× nâng; AR/LMG ≥ 1,4×; SMG/pistol ≥ 1,25×.
            var need = new Dictionary<string, (float back, float rise)>
            {
                ["sniper"] = (1.8f, 1.6f), ["shotgun"] = (1.8f, 1.6f), ["ar"] = (1.4f, 1.4f), ["lmg"] = (1.4f, 1.4f),
                ["smg"] = (1.25f, 1.25f), ["pistol"] = (1.25f, 1.25f),
            };
            foreach (string cls in SixClasses)
            {
                Measured now = MeasureSingle(cls);
                LegacySim.Peaks before = LegacySim.Of(cls);
                float backRatio = now.BackPeak / before.BackMeters;
                float riseRatio = now.RisePeak / before.RiseDeg;
                TestContext.WriteLine($"{cls}: lùi {before.BackMeters * 1000f:F1} → {now.BackPeak * 1000f:F1} mm (×{backRatio:F2}), nâng {before.RiseDeg:F2} → {now.RisePeak:F2}° (×{riseRatio:F2})");
                Assert.GreaterOrEqual(backRatio, need[cls].back, $"{cls}: lùi về vai");
                Assert.GreaterOrEqual(riseRatio, need[cls].rise, $"{cls}: nâng nòng");
            }
        }

        [Test]
        public void ViewKick_PushPhasePeaksBetween25And45Ms_PerClass()
        {
            foreach ((string cls, string id) in Classes)
            {
                Measured m = MeasureSingle(cls);
                // Wave L (gun-recoil-vis) cố ý chậm đỉnh của súng nặng tới ~52 ms (đầu nòng đạt đỉnh trên màn hình ở 40–60 ms theo đề): 25–45 → 30–60 ms.
                Assert.That(m.BackPeakMs, Is.InRange(30f, 60f), $"{id} ({cls}): đỉnh lùi vai {m.BackPeakMs} ms");
            }
        }

        [Test]
        public void ViewKick_RecoversToZeroWithin1Percent_InTheDeclaredTime()
        {
            foreach (string cls in SixClasses)
            {
                RecoilProfile p = RecoilFeel.ProfileFor(cls);
                Measured m = MeasureSingle(cls);
                Assert.That(p.RecoverMs, Is.InRange(150f, 350f), $"{cls}: thời gian hồi khai báo");
                Assert.LessOrEqual(m.RecoverMs, p.RecoverMs, $"{cls}: sau {p.RecoverMs} ms mọi kênh còn ≤ 1% đỉnh (đo {m.RecoverMs} ms)");
            }

            Assert.Greater(RecoilFeel.ProfileFor("sniper").RecoverMs, RecoilFeel.ProfileFor("pistol").RecoverMs, "súng nặng hồi chậm hơn");
            Assert.Greater(RecoilFeel.ProfileFor("lmg").RecoverMs, RecoilFeel.ProfileFor("smg").RecoverMs);
        }

        [Test]
        public void ViewKick_OvershootsSlightly_ButNeverRingsLong()
        {
            foreach (string cls in SixClasses)
            {
                Measured m = MeasureSingle(cls);
                Assert.Less(m.BackMin, -0.005f * m.BackPeak, $"{cls}: có quá đà nhẹ");
                Assert.Greater(m.BackMin, -0.25f * m.BackPeak, $"{cls}: quá đà không quá 25% đỉnh");
            }
        }

        [Test]
        public void ViewKick_ThirtyShotBurst_IsClampedAndSettles()
        {
            foreach ((string cls, double rpm) in new[] { ("ar", 650.0), ("lmg", 800.0), ("smg", 900.0), ("pistol", 450.0), ("shotgun", 240.0), ("sniper", 60.0) })
            {
                RecoilProfile p = RecoilFeel.ProfileFor(cls);
                var sim = new RecoilViewSim();
                float intervalMs = (float)(60000.0 / rpm);
                float maxBack = 0f, maxRise = 0f, maxSide = 0f, maxRoll = 0f;
                int rng = 12345;
                float nextShot = 0f;
                int shots = 0;
                float t = 0f;
                for (int i = 0; i < 40000 && (shots < 30 || t < nextShot + 1000f); i++, t += 1f)
                {
                    if (shots < 30 && t >= nextShot)
                    {
                        sim.Fire(in p, 0f, 1, Next(ref rng), Next(ref rng), Next(ref rng));
                        shots++;
                        nextShot += intervalMs;
                    }

                    sim.Step(in p, 0.001f);
                    maxBack = Mathf.Max(maxBack, Mathf.Abs(sim.BackMeters));
                    maxRise = Mathf.Max(maxRise, Mathf.Abs(sim.RiseDeg));
                    maxSide = Mathf.Max(maxSide, Mathf.Abs(sim.SideMeters));
                    maxRoll = Mathf.Max(maxRoll, Mathf.Abs(sim.RollDeg));
                }

                Assert.AreEqual(30, shots);
                Assert.LessOrEqual(maxBack, p.BackMeters * RecoilFeel.BackCapMul + 1e-6f, $"{cls}: lùi bị kẹp");
                Assert.LessOrEqual(maxRise, p.RiseDeg * RecoilFeel.RiseCapMul + 1e-4f, $"{cls}: nâng bị kẹp");
                Assert.LessOrEqual(maxSide, p.SideMeters * RecoilFeel.SideRollCapMul + 1e-6f, $"{cls}: lắc ngang bị kẹp");
                Assert.LessOrEqual(maxRoll, p.RollDeg * RecoilFeel.SideRollCapMul + 1e-4f, $"{cls}: xoay bị kẹp");
                // Liên thanh có tích luỹ thật (quá một phát) với súng bắn nhanh.
                if (rpm >= 650.0) Assert.Greater(maxRise, p.RiseDeg * 1.08f, $"{cls}: liên thanh phải cộng dồn");
                Assert.IsTrue(sim.IsResting, $"{cls}: 1 s sau loạt bắn tay súng về nghỉ (lùi {sim.BackMeters}, nâng {sim.RiseDeg})");
            }
        }

        private static float Next(ref int s)
        {
            s = unchecked(s * 1103515245 + 12345);
            return ((s >> 8) & 0xFFFF) / 65536f;
        }

        [Test]
        public void ViewKick_WhenAiming_KeepsAtLeast45PercentOfTheHipMotion()
        {
            foreach (string cls in SixClasses)
            {
                Measured hip = MeasureSingle(cls, 0f);
                Measured ads = MeasureSingle(cls, 1f);
                Assert.GreaterOrEqual(ads.BackPeak / hip.BackPeak, 0.45f, $"{cls}: lùi khi ngắm");
                Assert.GreaterOrEqual(ads.RisePeak / hip.RisePeak, 0.45f, $"{cls}: nâng khi ngắm");
                Assert.Less(ads.RisePeak, hip.RisePeak, $"{cls}: ngắm vẫn phải nhẹ hơn hông");
            }

            Assert.GreaterOrEqual(RecoilFeel.AdsKeep, 0.45f);
        }

        [Test]
        public void ViewKick_HeavyClassesMoveMoreThanLightOnes()
        {
            Measured sniper = MeasureSingle("sniper"), shotgun = MeasureSingle("shotgun"), lmg = MeasureSingle("lmg");
            Measured ar = MeasureSingle("ar"), pistol = MeasureSingle("pistol"), smg = MeasureSingle("smg");
            Assert.Greater(sniper.BackPeak, lmg.BackPeak);
            Assert.Greater(shotgun.BackPeak, ar.BackPeak);
            Assert.Greater(lmg.BackPeak, smg.BackPeak);
            Assert.Greater(sniper.RisePeak, ar.RisePeak);
            Assert.Greater(sniper.RollPeak, smg.RollPeak);
            Assert.Greater(pistol.RisePeak, ar.RisePeak * 0.9f, "súng ngắn hất nòng lên nhanh");
            Assert.Greater(sniper.BackPeak, 0.015f, "lực đẩy vai của sniper phải ở mức thấy được (> 1,5 cm)");
        }

        [Test]
        public void FeelSpring_SingleKickPeaksAtTheRequestedValue_AndIsStepIndependent()
        {
            var a = new FeelSpring();
            a.Kick(2f, 20f, 28f);
            float peak = 0f;
            for (int i = 0; i < 200; i++)
            {
                a.Step(0.001f, 20f, 28f, 0f);
                peak = Mathf.Max(peak, a.X);
            }

            Assert.AreEqual(2f, peak, 0.02f, "đỉnh đúng giá trị xin");

            // Cùng 100 ms: một bước lớn và 100 bước nhỏ cho cùng kết quả (nghiệm chính xác).
            var big = new FeelSpring();
            var small = new FeelSpring();
            big.Kick(1f, 22f, 29f);
            small.Kick(1f, 22f, 29f);
            big.Step(0.1f, 22f, 29f, 0f);
            for (int i = 0; i < 100; i++) small.Step(0.001f, 22f, 29f, 0f);
            Assert.AreEqual(small.X, big.X, 1e-4f);
        }

        // ------------------------------------------------------------------ 2. camera impulse khi tự bắn

        [Test]
        public void FireStrength_GrowsByClass_SmgLightButStillFelt()
        {
            GameSettingsData s = Def();
            float smg = FeelMath.ComputeFireStrength("ump45", "smg", 0f, in s);
            float pistol = FeelMath.ComputeFireStrength("p92", "pistol", 0f, in s);
            float ar = FeelMath.ComputeFireStrength("m416", "ar", 0f, in s);
            float lmg = FeelMath.ComputeFireStrength("m249", "lmg", 0f, in s);
            float shotgun = FeelMath.ComputeFireStrength("s686", "shotgun", 0f, in s);
            float kar = FeelMath.ComputeFireStrength("kar98k", "sniper", 0f, in s);
            float awm = FeelMath.ComputeFireStrength("awm", "sniper", 0f, in s);

            Assert.GreaterOrEqual(smg, 0.04f, "SMG nhẹ nhưng vẫn cảm nhận");
            Assert.Less(smg, pistol);
            Assert.Less(pistol, ar);
            Assert.Less(ar, lmg);
            Assert.Less(lmg, kar);
            Assert.Less(kar, awm);
            Assert.Greater(shotgun, 2.5f * smg, "shotgun mạnh hơn hẳn SMG");
            Assert.GreaterOrEqual(awm, 1.5f * 0.26f, "AWM ≥ 1,5× mức cũ (0,26)");
            Assert.GreaterOrEqual(kar, 1.5f * 0.16f, "kar98k ≥ 1,5× mức cũ (0,16)");
            Assert.LessOrEqual(awm, 1f);
        }

        [Test]
        public void FireJolt_PitchUpIsShort_AndHigherForHeavierGuns()
        {
            GameSettingsData s = Def();
            float smgPitch = CameraImpulseLogic.ComputeFirePitchUpDeg(FeelMath.ComputeFireStrength("ump45", "smg", 0f, in s), in s);
            float awmPitch = CameraImpulseLogic.ComputeFirePitchUpDeg(FeelMath.ComputeFireStrength("awm", "sniper", 0f, in s), in s);
            Assert.Greater(smgPitch, 0.2f, "SMG vẫn có cú ngóc thấy được");
            Assert.Greater(awmPitch, 2f * smgPitch);
            Assert.LessOrEqual(awmPitch, CameraImpulseLogic.FirePitchMaxDeg);

            var jolt = new FireJolt();
            jolt.Kick(awmPitch, 0f, 1f);
            float peak = 0f, peakMs = 0f;
            float restMs = -1f;
            for (int i = 1; i <= 600; i++)
            {
                jolt.Step(0.001f);
                if (jolt.PitchDeg > peak)
                {
                    peak = jolt.PitchDeg;
                    peakMs = i;
                }

                if (restMs < 0f && i > 50 && Mathf.Abs(jolt.PitchDeg) < 0.02f * peak) restMs = i;
            }

            Assert.AreEqual(awmPitch, peak, awmPitch * 0.03f);
            Assert.That(peakMs, Is.InRange(10f, 40f), "ngóc lên ngắn: đỉnh trong vài chục ms");
            Assert.That(restMs, Is.InRange(1f, 300f), "hồi xong dưới 300 ms");
        }

        [Test]
        public void FireJolt_HighFrequencyBuzz_DiesOutInAFewMs_AndStackingIsClamped()
        {
            var jolt = new FireJolt();
            jolt.Kick(0f, 0.3f, 1f);
            float maxEarly = 0f, maxLate = 0f;
            int signChanges = 0;
            float prev = 0f;
            for (int i = 1; i <= 300; i++)
            {
                jolt.Step(0.001f);
                float v = jolt.PitchDeg;
                if (i <= 40) maxEarly = Mathf.Max(maxEarly, Mathf.Abs(v));
                if (i > 150) maxLate = Mathf.Max(maxLate, Mathf.Abs(v));
                if (i <= 60 && prev * v < 0f) signChanges++;
                prev = v;
            }

            Assert.Greater(maxEarly, 0.1f, "rung có biên độ thấy được");
            Assert.Less(maxLate, 0.005f, "tắt sau ~150 ms");
            Assert.GreaterOrEqual(signChanges, 3, "tần số cao: đổi chiều nhiều lần trong 60 ms");

            for (int i = 0; i < 60; i++)
            {
                jolt.Kick(CameraImpulseLogic.FirePitchMaxDeg, 1f, 1f);
                jolt.Step(1f / 120f);
                Assert.LessOrEqual(Mathf.Abs(jolt.PitchDeg), FireJolt.MaxPitchDeg * 2f + 1e-3f, "cộng dồn không vượt biên");
            }
        }

        [Test]
        public void FireImpulse_IsZero_WhenScreenShakeDisabled()
        {
            GameSettingsData s = Def();
            s.screenShakeDisabled = true;
            Assert.AreEqual(0f, FeelMath.ComputeFireStrength("awm", "sniper", 0f, in s));
            Assert.AreEqual(0f, CameraImpulseLogic.ComputeFirePitchUpDeg(0.42f, in s));
            Assert.AreEqual(0f, CameraImpulseLogic.ComputeFireBuzzDeg(0.42f, in s));

            // Qua CameraDirector: tắt rung thì cú ngóc không có, bật thì có.
            var camGo = new GameObject("RecoilCam");
            var dirGo = new GameObject("RecoilDirector");
            try
            {
                var cam = camGo.AddComponent<Camera>();
                var director = dirGo.AddComponent<CameraDirector>();
                director.SetReferences(cam, null);
                director.EnsureSetup(activateForRuntime: true);
                GameSettings.Set(s, save: false, applyToEngine: false);
                director.EmitFire(0.42f);
                director.FireJoltState.Step(0.02f);
                Assert.AreEqual(0f, director.FireJoltState.PitchDeg, 1e-6f, "tắt rung: không ngóc");

                GameSettings.Set(Def(), save: false, applyToEngine: false);
                director.EmitFire(0.42f);
                director.FireJoltState.Step(0.02f);
                Assert.Greater(Mathf.Abs(director.FireJoltState.PitchDeg), 0.1f, "bật rung: có ngóc");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(dirGo);
                UnityEngine.Object.DestroyImmediate(camGo);
            }
        }

        // ------------------------------------------------------------------ 3. độ giật ngắm

        [Test]
        public void AimKick_ExtraIsExactlyTheClassGainMinusOne_AndSniperHitsHarderThanSmg()
        {
            foreach (string cls in SixClasses)
            {
                float g = RecoilFeel.ProfileFor(cls).AimKickUp;
                Assert.GreaterOrEqual(g, 1.3f, $"{cls}: khuếch rõ");
                Assert.AreEqual(0.01 * (g - 1.0), RecoilFeel.AimKickExtraUp(0.01, 0.0, cls), 1e-9, $"{cls}: cộng đúng (g−1)");
            }

            Assert.Greater(RecoilFeel.ProfileFor("sniper").AimKickUp, RecoilFeel.ProfileFor("smg").AimKickUp);
            Assert.AreEqual(0.0, RecoilFeel.AimKickExtraUp(0.01, RecoilFeel.AimKickMaxAccumRad, "ar"), "đã chạm trần tích luỹ thì không cộng thêm");
            Assert.AreEqual(0.0, RecoilFeel.AimKickExtraUp(0.0, 0.0, "ar"));
            Assert.Less(RecoilFeel.AimKickExtraUp(0.01, RecoilFeel.AimKickMaxAccumRad - 0.001, "ar"), 0.0011);
        }

        [Test]
        public void AimKick_AmplifiesAnAutoBurst_AndStillReturnsToCentre()
        {
            var def = new WeaponDef { Id = "test_ar", Class = "ar", Auto = true, Rpm = 650, Recoil = 0.008, RecoilSide = 0.003 };

            // 10 phát: dưới trần tích luỹ nên tỉ lệ đúng hệ số lớp.
            double baseline = RunBurst(def, 10, amplify: false, out double baseResidual);
            double boosted = RunBurst(def, 10, amplify: true, out double boostResidual);
            double ratio = boosted / baseline;
            TestContext.WriteLine($"AR liên thanh 10 phát: ngẩng cực đại {baseline * Mathf.Rad2Deg:F2}° → {boosted * Mathf.Rad2Deg:F2}° (×{ratio:F2})");
            Assert.Greater(ratio, 1.3, "tâm ngắm bị đẩy lên mạnh hơn rõ");
            Assert.Less(ratio, 1.6, "không quá hệ số lớp");
            Assert.Less(Math.Abs(baseResidual), 0.002, "bản gốc hồi về tâm");
            Assert.Less(Math.Abs(boostResidual), 0.002, "bản khuếch cũng hồi về tâm (≤ 0,11°): không trôi lên mãi");

            // 30 phát: chạm trần tích luỹ, vẫn về tâm sau loạt.
            double longBase = RunBurst(def, 30, amplify: false, out _);
            double longBoost = RunBurst(def, 30, amplify: true, out double longResidual);
            TestContext.WriteLine($"AR liên thanh 30 phát: {longBase * Mathf.Rad2Deg:F1}° → {longBoost * Mathf.Rad2Deg:F1}°, còn lại {longResidual * Mathf.Rad2Deg:F3}°");
            Assert.Greater(longBoost, longBase);
            Assert.Less(Math.Abs(longResidual), 0.002, "sau 30 phát vẫn hồi về tâm");
        }

        /// <summary>Bắn <paramref name="count"/> phát với Core thật; trả độ ngẩng cực đại (rad) và độ lệch còn lại sau khi thả cò (5 s).</summary>
        private static double RunBurst(WeaponDef def, int count, bool amplify, out double residual)
        {
            var fs = new FireState();
            var look = new LookState();
            var eff = new AttachmentStats { RecoilV = 1, RecoilH = 1, ProneRecoil = 1 };
            var stance = new FireStance { FirstPerson = true };
            int rng = 7;
            Func<double> rand = () => Next(ref rng);
            double interval = 60000.0 / def.Rpm;
            double now = 1000, nextShot = now, maxUp = 0;
            int shots = 0;
            const double dt = 1.0 / 120.0;
            for (int f = 0; f < 120 * 9; f++)
            {
                now += dt * 1000.0;
                if (shots < count && now >= nextShot)
                {
                    ShotKick k = FireRecoil.ApplyShot(fs, def, eff, stance, rand);
                    if (amplify) RecoilFeel.AmplifyAimKick(fs.Recoil, k, def.Class);
                    fs.Gun.LastShot = now;
                    shots++;
                    nextShot += interval;
                }

                FireRecoil.UpdateFrame(fs.Recoil, look, dt, now, fs.Gun.LastShot, def.Rpm, p => Math.Clamp(p, -1.35, 1.35));
                maxUp = Math.Max(maxUp, -look.Pitch);
            }

            residual = look.Pitch;
            return maxUp;
        }

        // ------------------------------------------------------------------ 4. rung khi đạn sượt

        [Test]
        public void Whiz_SnapAdds016_CappedAt05_OnlyWhileAlive()
        {
            GameSettingsData s = Def();
            float d = FeelMath.WhizShakeFor(snap: true, whiz: false, 0.5f, true, in s, out float cap);
            Assert.AreEqual(0.16f, d, 1e-6f);
            Assert.AreEqual(0.5f, cap, 1e-6f);

            var bank = new ShakeBank();
            float total = 0f;
            for (int i = 0; i < 10; i++) total += bank.Add(d, cap);
            Assert.AreEqual(0.5f, bank.Amount, 1e-5f, "cộng dồn bị kẹp 0,5");
            Assert.AreEqual(0.5f, total, 1e-5f, "tổng phần đã cộng đúng bằng phần tới trần");

            Assert.AreEqual(0f, FeelMath.WhizShakeFor(true, false, 0.5f, alive: false, in s, out _), "đã chết thì không rung");
        }

        [Test]
        public void Whiz_NearMissUnder2m_Adds004_CappedAt04_FarOnesDoNothing()
        {
            GameSettingsData s = Def();
            float d = FeelMath.WhizShakeFor(false, true, 1.5f, true, in s, out float cap);
            Assert.AreEqual(0.04f, d, 1e-6f);
            Assert.AreEqual(0.4f, cap, 1e-6f);
            Assert.AreEqual(0f, FeelMath.WhizShakeFor(false, true, 2.5f, true, in s, out _), "rít ở 2,5 m: không rung");
            Assert.AreEqual(0f, FeelMath.WhizShakeFor(false, true, 1.5f, false, in s, out _), "đã chết");
            Assert.AreEqual(0f, FeelMath.WhizShakeFor(false, false, 0.5f, true, in s, out _), "zone khác (crack): không rung");

            var bank = new ShakeBank();
            for (int i = 0; i < 40; i++) bank.Add(d, cap);
            Assert.AreEqual(0.4f, bank.Amount, 1e-5f);

            // Tan theo e^(−7t): sau 0,5 s còn ~3%.
            for (int i = 0; i < 50; i++) bank.Step(0.01f);
            Assert.Less(bank.Amount, 0.4f * Mathf.Exp(-3.5f) * 1.05f);
        }

        [Test]
        public void Whiz_IsZero_WhenScreenShakeDisabled()
        {
            GameSettingsData s = Def();
            s.screenShakeDisabled = true;
            Assert.AreEqual(0f, FeelMath.WhizShakeFor(true, false, 0.5f, true, in s, out _));
            Assert.AreEqual(0f, FeelMath.WhizShakeFor(false, true, 1f, true, in s, out _));
        }

        [Test]
        public void Whiz_Queue_FiresOnlyWhenTheCrackArrives()
        {
            FeelBus.NotifyWhizShake(0.16f, 0.5f, 0.12f);
            Assert.AreEqual(1, FeelBus.PendingWhizCount);
            FeelBus.AdvanceWhiz(0.1f);
            Assert.IsFalse(FeelBus.TryPopDueWhiz(out _, out _), "tiếng nứt chưa tới");
            FeelBus.AdvanceWhiz(0.03f);
            Assert.IsTrue(FeelBus.TryPopDueWhiz(out float a, out float cap), "đã tới lúc");
            Assert.AreEqual(0.16f, a, 1e-6f);
            Assert.AreEqual(0.5f, cap, 1e-6f);
            Assert.AreEqual(0, FeelBus.PendingWhizCount);

            FeelBus.NotifyWhizShake(0.04f, 0.4f, 0f);
            FeelBus.Reset();
            Assert.AreEqual(0, FeelBus.PendingWhizCount, "Reset xoá hàng đợi");
        }

        [Test]
        public void Whiz_CameraDirector_EmitsAnImpulseOnce_AndHonoursTheCap_AndTheSetting()
        {
            var camGo = new GameObject("WhizCam");
            var dirGo = new GameObject("WhizDirector");
            try
            {
                var cam = camGo.AddComponent<Camera>();
                var director = dirGo.AddComponent<CameraDirector>();
                director.SetReferences(cam, null);
                director.EnsureSetup(activateForRuntime: true);
                GameSettings.Set(Def(), save: false, applyToEngine: false);

                int before = director.ImpulseCount;
                director.EmitWhizShake(0.16f, 0.5f);
                Assert.AreEqual(before + 1, director.ImpulseCount);
                Assert.AreEqual(1, director.WhizImpulseCount);
                Assert.AreEqual(0.16f, director.WhizShakeAmount, 1e-5f);

                for (int i = 0; i < 6; i++) director.EmitWhizShake(0.16f, 0.5f);
                Assert.AreEqual(0.5f, director.WhizShakeAmount, 1e-5f, "kẹp 0,5");
                int count = director.WhizImpulseCount;
                director.EmitWhizShake(0.16f, 0.5f);
                Assert.AreEqual(count, director.WhizImpulseCount, "đã ở trần thì không phát thêm");

                GameSettingsData off = Def();
                off.screenShakeDisabled = true;
                GameSettings.Set(off, save: false, applyToEngine: false);
                int c2 = director.ImpulseCount;
                director.EmitWhizShake(0.04f, 0.4f);
                Assert.AreEqual(c2, director.ImpulseCount, "tắt rung: không phát");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(dirGo);
                UnityEngine.Object.DestroyImmediate(camGo);
            }
        }

        // ------------------------------------------------------------------ 5. nín thở

        [Test]
        public void HoldBreath_CutsSwayToAtMostAQuarter_AndExhaustedBreathShakesMoreThanNormal()
        {
            var breath = new ScopeBreath();
            float normal = ScopeSway.Amplitude(1f, false, false, false);

            // Chưa giữ phím: 1 (bình thường).
            for (int i = 0; i < 30; i++) breath.Step(1f / 60f, true, false);
            Assert.AreEqual(1f, breath.SwayK, 0.01f);

            // Giữ 1 giây: hệ số trộn về 0,12.
            for (int i = 0; i < 60; i++) breath.Step(1f / 60f, true, true);
            Assert.IsTrue(breath.Holding);
            float held = ScopeSway.Amplitude(breath.SwayK, false, false, false);
            Assert.LessOrEqual(held, 0.25f * normal, $"nín thở: lắc {held / normal:P0} so với bình thường");

            // Giữ tiếp tới cạn hơi (4 s): thở dốc, lắc mạnh hơn bình thường.
            for (int i = 0; i < 60 * 4; i++) breath.Step(1f / 60f, true, true);
            Assert.IsTrue(breath.Exhausted);
            Assert.Greater(ScopeSway.Amplitude(breath.SwayK, false, false, false), 1.4f * normal, "cạn hơi: lắc mạnh hơn bình thường");

            // Thả phím, hồi đủ 40% thì hết thở dốc.
            for (int i = 0; i < 60 * 6; i++) breath.Step(1f / 60f, true, false);
            Assert.IsFalse(breath.Exhausted);
            Assert.AreEqual(1f, breath.SwayK, 0.05f);
        }

        [Test]
        public void HoldBreath_CurrentSwayK_IsSharedWithTheCameraSide_AndGoesStale()
        {
            var breath = new ScopeBreath();
            int frame = Time.frameCount;
            for (int i = 0; i < 60; i++) breath.Step(1f / 60f, true, true);
            Assert.LessOrEqual(ScopeBreath.CurrentSwayK(frame), 0.25f);
            Assert.AreEqual(1f, ScopeBreath.CurrentSwayK(frame + 100), "HUD ngừng cập nhật thì về 1");
            ScopeBreath.ForgetLatest();
            Assert.AreEqual(1f, ScopeBreath.CurrentSwayK(frame));
        }

        [Test]
        public void ScopeSway_FollowsTheWebPostureFactors_AndStaysInsideItsEnvelope()
        {
            float stand = ScopeSway.Amplitude(1f, false, false, false);
            Assert.AreEqual(0.0014f, stand, 1e-7f);
            Assert.AreEqual(stand * 0.3f, ScopeSway.Amplitude(1f, true, false, false), 1e-7f);
            Assert.AreEqual(stand * 0.65f, ScopeSway.Amplitude(1f, false, true, false), 1e-7f);
            Assert.AreEqual(stand * 2.2f, ScopeSway.Amplitude(1f, false, false, true), 1e-7f);
            Assert.AreEqual(stand * 0.12f, ScopeSway.Amplitude(ScopeBreath.SwayHeld, false, false, false), 1e-7f);

            float maxYaw = 0f, maxPitch = 0f;
            for (int i = 0; i < 4000; i++)
            {
                ScopeSway.Angles(i * 0.01f, stand, out float yaw, out float pitch);
                maxYaw = Mathf.Max(maxYaw, Mathf.Abs(yaw));
                maxPitch = Mathf.Max(maxPitch, Mathf.Abs(pitch));
            }

            Assert.LessOrEqual(maxYaw, stand * 1.45f + 1e-7f);
            Assert.LessOrEqual(maxPitch, stand * 1.30f + 1e-7f);
            Assert.Greater(maxYaw, stand * 0.8f, "lắc có thật");
        }
    }
}
