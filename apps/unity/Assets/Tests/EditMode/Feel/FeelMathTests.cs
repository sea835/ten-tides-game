using NUnit.Framework;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.Tests.EditMode.Feel
{
    /// <summary>Cài đặt hiệu ứng cảm giác và toán thuần của gun-feel (rung vai, mức bị thương, xung, motion blur, DOF).</summary>
    public sealed class FeelMathTests
    {
        private const string TestKey = "tentides.settings.feel_test";

        private GameSettingsData _saved;

        [SetUp]
        public void SetUp()
        {
            _saved = GameSettings.Current;
        }

        [TearDown]
        public void TearDown()
        {
            PlayerPrefs.DeleteKey(TestKey);
            GameSettings.Set(_saved, save: false, applyToEngine: false);
        }

        private static GameSettingsData Def() => GameSettingsData.CreateDefault();

        // ------------------------------------------------------------------ cài đặt

        [Test]
        public void Defaults_AllSixEffectsOnAtFullAmount()
        {
            GameSettingsData d = Def();
            Assert.IsTrue(d.feelBarrelHeat && d.feelGunKick && d.feelHurt && d.feelChromatic && d.feelMotionBlur && d.feelDof,
                "Chủ dự án quyết 'hiệu ứng mạnh: có thêm': mặc định BẬT cả sáu");
            Assert.AreEqual(1f, d.feelBarrelHeatAmount);
            Assert.AreEqual(1f, d.feelGunKickAmount);
            Assert.AreEqual(1f, d.feelHurtAmount);
            Assert.AreEqual(1f, d.feelChromaticAmount);
            Assert.AreEqual(1f, d.feelMotionBlurAmount);
            Assert.AreEqual(1f, d.feelDofAmount);
        }

        [Test]
        public void OldSavedJson_WithoutFeelFields_LoadsWithEffectsOn()
        {
            // Bản lưu từ trước gun-feel không có trường feel*: phải ra mặc định BẬT, không phải false/0.
            PlayerPrefs.SetString(TestKey, "{\"sensitivity\":1.5,\"fov\":80}");
            GameSettingsData loaded = GameSettings.LoadFromPrefs(TestKey, applyToEngine: false, notify: false);
            Assert.AreEqual(1.5f, loaded.sensitivity, 1e-4f);
            Assert.IsTrue(loaded.feelBarrelHeat && loaded.feelGunKick && loaded.feelHurt && loaded.feelChromatic && loaded.feelMotionBlur && loaded.feelDof);
            Assert.AreEqual(1f, loaded.feelDofAmount, 1e-5f);
        }

        [Test]
        public void SaveAndLoad_RoundTripsFeelFields()
        {
            GameSettingsData d = Def();
            d.feelBarrelHeat = false;
            d.feelGunKickAmount = 0.35f;
            d.feelHurtAmount = 1.5f;
            d.feelChromatic = false;
            d.feelMotionBlurAmount = 0.5f;
            d.feelDof = false;
            GameSettings.SaveToPrefs(TestKey, d, writePrefs: true, applyToEngine: false);
            GameSettingsData loaded = GameSettings.LoadFromPrefs(TestKey, applyToEngine: false, notify: false);
            Assert.IsFalse(loaded.feelBarrelHeat);
            Assert.AreEqual(0.35f, loaded.feelGunKickAmount, 1e-4f);
            Assert.AreEqual(1.5f, loaded.feelHurtAmount, 1e-4f);
            Assert.IsFalse(loaded.feelChromatic);
            Assert.AreEqual(0.5f, loaded.feelMotionBlurAmount, 1e-4f);
            Assert.IsFalse(loaded.feelDof);
            Assert.IsTrue(loaded.feelHurt && loaded.feelGunKick && loaded.feelMotionBlur);
        }

        [Test]
        public void Clamped_KeepsAmountsInRangeAndReplacesNaN()
        {
            GameSettingsData d = Def();
            d.feelDofAmount = 9f;
            d.feelHurtAmount = -3f;
            d.feelGunKickAmount = float.NaN;
            GameSettingsData c = d.Clamped();
            Assert.AreEqual(GameSettings.MaxFeelAmount, c.feelDofAmount, 1e-5f);
            Assert.AreEqual(GameSettings.MinFeelAmount, c.feelHurtAmount, 1e-5f);
            Assert.AreEqual(GameSettings.DefaultFeelAmount, c.feelGunKickAmount, 1e-5f);
        }

        [Test]
        public void Equals_NoticesEveryFeelField()
        {
            GameSettingsData a = Def();
            for (int i = 0; i < 12; i++)
            {
                GameSettingsData b = Def();
                switch (i)
                {
                    case 0: b.feelBarrelHeat = false; break;
                    case 1: b.feelBarrelHeatAmount = 0.5f; break;
                    case 2: b.feelGunKick = false; break;
                    case 3: b.feelGunKickAmount = 0.5f; break;
                    case 4: b.feelHurt = false; break;
                    case 5: b.feelHurtAmount = 0.5f; break;
                    case 6: b.feelChromatic = false; break;
                    case 7: b.feelChromaticAmount = 0.5f; break;
                    case 8: b.feelMotionBlur = false; break;
                    case 9: b.feelMotionBlurAmount = 0.5f; break;
                    case 10: b.feelDof = false; break;
                    default: b.feelDofAmount = 0.5f; break;
                }

                Assert.IsFalse(a.Equals(b), $"trường feel #{i} không vào Equals (Changed sẽ không bắn)");
            }
        }

        // ------------------------------------------------------------------ B-GUN-5: rung vai

        [Test]
        public void FireStrength_HeavyGunsPushHarderThanLightOnes()
        {
            GameSettingsData s = Def();
            float smg = FeelMath.ComputeFireStrength("ump45", "smg", 0f, in s);
            float pistol = FeelMath.ComputeFireStrength("p92", "pistol", 0f, in s);
            float ar = FeelMath.ComputeFireStrength("m416", "ar", 0f, in s);
            float lmg = FeelMath.ComputeFireStrength("m249", "lmg", 0f, in s);
            float dp28 = FeelMath.ComputeFireStrength("dp28", "lmg", 0f, in s);
            float shotgun = FeelMath.ComputeFireStrength("s686", "shotgun", 0f, in s);
            float awm = FeelMath.ComputeFireStrength("awm", "sniper", 0f, in s);

            Assert.Less(smg, 0.08f, "SMG vẫn là nhẹ nhất");
            Assert.GreaterOrEqual(smg, 0.04f, "gun-recoil (wave K): SMG nhẹ nhưng phải cảm nhận được (trước đây < 0,02)");
            Assert.Less(smg, pistol);
            Assert.Less(pistol, ar);
            Assert.Less(ar, lmg);
            Assert.Less(lmg, dp28, "DP-28 mạnh hơn M249");
            Assert.Less(dp28, shotgun);
            Assert.Less(shotgun, awm, "AWM mạnh nhất trong các súng cầm tay");

            // Cùng thứ tự với góc đá lên.
            Assert.Less(FeelMath.ComputeKickDegrees("ump45", "smg", 0f, in s), FeelMath.ComputeKickDegrees("m416", "ar", 0f, in s));
            Assert.Less(FeelMath.ComputeKickDegrees("dp28", "lmg", 0f, in s), FeelMath.ComputeKickDegrees("awm", "sniper", 0f, in s));
        }

        [Test]
        public void FireStrength_IsZero_WhenScreenShakeDisabled_SwitchOff_OrAmountZero()
        {
            GameSettingsData s = Def();
            Assert.Greater(FeelMath.ComputeFireStrength("awm", "sniper", 0f, in s), 0f);

            GameSettingsData noShake = s;
            noShake.screenShakeDisabled = true;
            Assert.AreEqual(0f, FeelMath.ComputeFireStrength("awm", "sniper", 0f, in noShake));
            Assert.AreEqual(0f, FeelMath.ComputeKickDegrees("awm", "sniper", 0f, in noShake));

            GameSettingsData off = s;
            off.feelGunKick = false;
            Assert.AreEqual(0f, FeelMath.ComputeFireStrength("awm", "sniper", 0f, in off));
            Assert.AreEqual(0f, FeelMath.ComputeKickDegrees("awm", "sniper", 0f, in off));

            GameSettingsData zero = s;
            zero.feelGunKickAmount = 0f;
            Assert.AreEqual(0f, FeelMath.ComputeFireStrength("awm", "sniper", 0f, in zero));
        }

        [Test]
        public void FireStrength_ScalesWithAmount_AndAimingSteadiesTheShoulder()
        {
            GameSettingsData s = Def();
            float full = FeelMath.ComputeFireStrength("awm", "sniper", 0f, in s);
            GameSettingsData half = s;
            half.feelGunKickAmount = 0.5f;
            Assert.AreEqual(full * 0.5f, FeelMath.ComputeFireStrength("awm", "sniper", 0f, in half), 1e-5f);
            GameSettingsData strong = s;
            strong.feelGunKickAmount = 1.5f;
            Assert.AreEqual(full * 1.5f, FeelMath.ComputeFireStrength("awm", "sniper", 0f, in strong), 1e-5f);

            float ads = FeelMath.ComputeFireStrength("awm", "sniper", 1f, in s);
            Assert.AreEqual(full * FeelMath.AdsKickScale, ads, 1e-5f);
        }

        [Test]
        public void UnknownClass_StillGetsAModestKick()
        {
            GameSettingsData s = Def();
            GunKickProfile p = FeelMath.GunKickFor("mystery", "ufo");
            Assert.Greater(p.KickDegrees, 0f);
            Assert.Less(p.KickDegrees, 0.5f);
            Assert.Greater(FeelMath.ComputeFireStrength("mystery", "ufo", 0f, in s), 0f);
        }

        [Test]
        public void KickSpring_PeaksNearTheKick_ThenReturnsToRest()
        {
            var spring = new KickSpring();
            spring.Kick(1f, 0f);
            float peak = 0f;
            float peakT = 0f;
            for (int i = 1; i <= 50; i++)
            {
                spring.Step(0.004f, 5f);
                if (spring.PitchDeg > peak)
                {
                    peak = spring.PitchDeg;
                    peakT = i * 0.004f;
                }
            }

            Assert.That(peak, Is.InRange(0.85f, 1.15f), "đỉnh gần bằng góc đá");
            Assert.That(peakT, Is.InRange(0.02f, 0.06f), "đỉnh sau ~33 ms");
            for (int i = 0; i < 100; i++) spring.Step(0.004f, 5f);
            Assert.Less(Mathf.Abs(spring.PitchDeg), 0.02f, "sau 0,6 s đã về");
            for (int i = 0; i < 500; i++) spring.Step(0.004f, 5f);
            Assert.IsTrue(spring.IsResting);
        }

        [Test]
        public void KickSpring_StaysWithinTheClampWhenFiringFast()
        {
            var spring = new KickSpring();
            for (int i = 0; i < 200; i++)
            {
                spring.Kick(1.4f, 0.1f);
                spring.Step(1f / 60f, FeelMath.MaxKickPitchDegrees);
                Assert.LessOrEqual(spring.PitchDeg, FeelMath.MaxKickPitchDegrees + 1e-4f);
            }
        }

        [Test]
        public void KickSpring_SurvivesALongFrame()
        {
            var spring = new KickSpring();
            spring.Kick(1f, 0.2f);
            spring.Step(5f, 5f); // Step tự kẹp dt: không nổ số
            Assert.IsFalse(float.IsNaN(spring.PitchDeg));
            Assert.Less(Mathf.Abs(spring.PitchDeg), 5f);
        }

        // ------------------------------------------------------------------ B-VIS-7: mức hiệu ứng

        [Test]
        public void LowHealth_RisesBetweenFiftyFiveAndFifteenPercent()
        {
            Assert.AreEqual(0f, FeelMath.LowHealthLevel(100f, 100f, true));
            Assert.AreEqual(0f, FeelMath.LowHealthLevel(55f, 100f, true), 1e-5f);
            Assert.AreEqual(1f, FeelMath.LowHealthLevel(15f, 100f, true), 1e-5f);
            Assert.AreEqual(1f, FeelMath.LowHealthLevel(0f, 100f, true), 1e-5f);

            float prev = -1f;
            for (int hp = 100; hp >= 0; hp -= 5)
            {
                float v = FeelMath.LowHealthLevel(hp, 100f, true);
                Assert.GreaterOrEqual(v, prev - 1e-6f, $"hp {hp}");
                prev = v;
            }

            Assert.That(FeelMath.LowHealthLevel(35f, 100f, true), Is.InRange(0.4f, 0.6f));
            Assert.AreEqual(FeelMath.DeadLevel, FeelMath.LowHealthLevel(0f, 100f, false));
            Assert.AreEqual(0f, FeelMath.LowHealthLevel(10f, 0f, true), "maxHp 0: không chia cho 0");
            Assert.AreEqual(0f, FeelMath.LowHealthLevel(float.NaN, 100f, true));
        }

        [Test]
        public void Pulses_GrowWithDamage_AndFadeWithExplosionDistance()
        {
            Assert.AreEqual(0f, FeelMath.PulseFromDamage(0));
            Assert.AreEqual(0f, FeelMath.PulseFromDamage(double.NaN));
            Assert.That(FeelMath.PulseFromDamage(1), Is.InRange(0.25f, 0.3f));
            Assert.Less(FeelMath.PulseFromDamage(20), FeelMath.PulseFromDamage(50));
            Assert.AreEqual(1f, FeelMath.PulseFromDamage(500));

            Assert.AreEqual(1f, FeelMath.PulseFromExplosion(0f), 1e-5f);
            Assert.AreEqual(1f, FeelMath.PulseFromExplosion(3f), 1e-5f);
            Assert.AreEqual(0f, FeelMath.PulseFromExplosion(18f), 1e-5f);
            Assert.AreEqual(0f, FeelMath.PulseFromExplosion(80f));
            Assert.Greater(FeelMath.PulseFromExplosion(6f), FeelMath.PulseFromExplosion(12f));
        }

        [Test]
        public void StunLevel_FromSecondsLeft()
        {
            Assert.AreEqual(0f, FeelMath.StunLevel(0, 0));
            Assert.AreEqual(0.5f, FeelMath.StunLevel(0.75, 0), 1e-5f);
            Assert.AreEqual(1f, FeelMath.StunLevel(0, 4), 1e-5f);
            Assert.AreEqual(0f, FeelMath.StunLevel(-1, -2));
        }

        [Test]
        public void MotionBlur_OnlyWhenRunningHardOrTurningFast_AndNotWhileAiming()
        {
            Assert.AreEqual(0f, FeelMath.MotionBlurLevel(0f, 0f, 0f));
            Assert.AreEqual(0f, FeelMath.MotionBlurLevel(3f, 60f, 0f), "đi bộ, xoay chậm: không nhoè");
            float run = FeelMath.MotionBlurLevel(9f, 0f, 0f);
            Assert.That(run, Is.InRange(0.4f, 0.6f), "chạy nước rút: nhẹ");
            float turn = FeelMath.MotionBlurLevel(0f, 600f, 0f);
            Assert.That(turn, Is.InRange(0.7f, 0.85f), "ngoặt gắt: mạnh hơn chạy");
            Assert.Greater(turn, run);
            Assert.AreEqual(0f, FeelMath.MotionBlurLevel(9f, 600f, 1f), 1e-5f, "ngắm hết: không nhoè");
        }

        [Test]
        public void Dof_NeedsAimingAndAVisibleGun_AndNotAScope()
        {
            Assert.AreEqual(0f, FeelMath.DofLevel(0f, false, true));
            Assert.AreEqual(1f, FeelMath.DofLevel(1f, false, true), 1e-5f);
            Assert.AreEqual(0f, FeelMath.DofLevel(1f, true, true), "ống ngắm phóng đại: không DOF");
            Assert.AreEqual(0f, FeelMath.DofLevel(1f, false, false), "súng không hiện: không có gì để làm mờ");
            Assert.Greater(FeelMath.DofLevel(0.7f, false, true), FeelMath.DofLevel(0.4f, false, true));
        }

        [Test]
        public void QualityLow_DisablesOnlyMotionBlurAndDof()
        {
            foreach (FeelEffect e in new[] { FeelEffect.BarrelHeat, FeelEffect.GunKick, FeelEffect.Hurt, FeelEffect.Chromatic })
            {
                Assert.IsTrue(FeelMath.QualityAllows(e, GraphicsQuality.Low), e.ToString());
            }

            Assert.IsFalse(FeelMath.QualityAllows(FeelEffect.MotionBlur, GraphicsQuality.Low));
            Assert.IsFalse(FeelMath.QualityAllows(FeelEffect.Dof, GraphicsQuality.Low));
            Assert.IsTrue(FeelMath.QualityAllows(FeelEffect.MotionBlur, GraphicsQuality.Medium));
            Assert.IsTrue(FeelMath.QualityAllows(FeelEffect.Dof, GraphicsQuality.High));
        }

        [Test]
        public void Amount_ReadsSwitchAndStrength()
        {
            GameSettingsData s = Def();
            s.feelHurtAmount = 0.4f;
            Assert.AreEqual(0.4f, FeelMath.Amount(in s, FeelEffect.Hurt), 1e-5f);
            s.feelHurt = false;
            Assert.AreEqual(0f, FeelMath.Amount(in s, FeelEffect.Hurt));
        }

        [Test]
        public void FeelBus_ReportsStaleData_AfterHalfASecond()
        {
            FeelBus.Reset();
            FeelBus.PlayerStamp = 10f;
            FeelBus.WeaponStamp = 10f;
            Assert.IsTrue(FeelBus.PlayerFresh(10.3f));
            Assert.IsFalse(FeelBus.PlayerFresh(10.6f));
            Assert.IsFalse(FeelBus.WeaponFresh(11f));

            FeelBus.NotifyPulse(0.3f);
            FeelBus.NotifyPulse(0.8f);
            FeelBus.NotifyPulse(0.5f);
            Assert.AreEqual(0.8f, FeelBus.TakePulse(), 1e-6f);
            Assert.AreEqual(0f, FeelBus.TakePulse());
            FeelBus.Reset();
        }
    }
}
