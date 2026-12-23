using NUnit.Framework;
using TenTides.Core.Combat;

namespace TenTides.Core.Tests
{
    /// <summary>W23 hitfx: chọn loại tiếng/dấu, nhịp nghỉ, chuỗi hạ, giật mình khi bị trúng, ù tai, nhịp tim.</summary>
    public class HitFeelTests
    {
        [TestCase("body", false, false, false, false, HitCue.Body)]
        [TestCase("head", true, false, false, false, HitCue.Head)]
        [TestCase("body", false, true, false, false, HitCue.Armor)]
        [TestCase("head", true, true, false, false, HitCue.Armor)]
        [TestCase("kill", false, false, false, false, HitCue.Kill)]
        [TestCase("kill", true, false, false, false, HitCue.KillHead)]
        [TestCase("kill", true, false, false, true, HitCue.KillMelee)]
        [TestCase("kill", true, true, true, false, HitCue.Friendly)]
        [TestCase("head", true, false, true, false, HitCue.Friendly)]
        public void Classify_PicksCue(string kind, bool head, bool armor, bool friendly, bool melee, HitCue expected)
        {
            Assert.AreEqual(expected, HitFeel.Classify(kind, head, armor, friendly, melee));
        }

        [Test]
        public void Kill_NeverRateLimited_MarkersAre()
        {
            Assert.AreEqual(0.0, HitFeel.CooldownMs(HitCue.Kill));
            Assert.AreEqual(0.0, HitFeel.CooldownMs(HitCue.KillHead));
            Assert.Greater(HitFeel.CooldownMs(HitCue.Body), 0.0);
            Assert.Less(HitFeel.CooldownMs(HitCue.Head), HitFeel.CooldownMs(HitCue.Body), "đầu ưu tiên: nghỉ ngắn hơn thân");
            Assert.Less(HitFeel.CooldownMs(HitCue.Body), 200.0, "độ dày: SMG 1100 rpm vẫn nghe được phần lớn phát");
        }

        [Test]
        public void RapidGain_DucksWhenFiringFast_AndIsFullWhenSlow()
        {
            Assert.AreEqual(1f, HitFeel.RapidGain(double.PositiveInfinity));
            Assert.AreEqual(1f, HitFeel.RapidGain(HitFeel.RapidWindowMs));
            Assert.AreEqual(HitFeel.RapidMinGain, HitFeel.RapidGain(0.0), 1e-5f);
            Assert.Less(HitFeel.RapidGain(60.0), HitFeel.RapidGain(150.0));
        }

        [Test]
        public void KillChain_CountsWithinWindow_AndResetsAfter()
        {
            var c = new KillChain();
            Assert.AreEqual(1, c.Register(1000));
            Assert.AreEqual(2, c.Register(1000 + HitFeel.ChainWindowMs));
            Assert.AreEqual(3, c.Register(1000 + HitFeel.ChainWindowMs + 100));
            Assert.AreEqual(1, c.Register(100000), "quá cửa sổ: chuỗi mới");
            Assert.AreEqual(3, c.Register(100100, 2), "nổ xe 2 mạng cộng 2");
        }

        [Test]
        public void KillTier_Escalates_RateAndGainGrow_AndCap()
        {
            Assert.AreEqual(0, HitFeel.KillTier(1));
            Assert.AreEqual(1, HitFeel.KillTier(2));
            Assert.AreEqual(3, HitFeel.KillTier(4));
            Assert.AreEqual(4, HitFeel.KillTier(5));
            Assert.AreEqual(4, HitFeel.KillTier(50));
            Assert.AreEqual(1f, HitFeel.KillRate(1));
            Assert.Greater(HitFeel.KillRate(3), HitFeel.KillRate(2));
            Assert.AreEqual(HitFeel.KillRate(5), HitFeel.KillRate(9));
            Assert.LessOrEqual(HitFeel.KillGain(99), 1.25f);
        }

        [Test]
        public void MarkerScale_PopsToPeakAt30msAndBackIn90ms()
        {
            Assert.AreEqual(1f, HitFeel.MarkerScale(0f), 1e-5f);
            Assert.AreEqual(HitFeel.PopPeakScale, HitFeel.MarkerScale(HitFeel.PopPeakAt), 1e-4f);
            Assert.AreEqual(1f, HitFeel.MarkerScale(HitFeel.PopSeconds), 1e-5f);
            Assert.AreEqual(1f, HitFeel.MarkerScale(0.5f));
            Assert.Greater(HitFeel.MarkerScale(0.015f), 1f);
            Assert.Less(HitFeel.MarkerScale(0.015f), HitFeel.PopPeakScale);
        }

        [Test]
        public void MarkerLineWidth_ThickensWithDamage_ButCapped()
        {
            Assert.AreEqual(2.2f, HitFeel.MarkerLineWidth(2.2f, 0), 1e-5f);
            Assert.Greater(HitFeel.MarkerLineWidth(2.2f, 60), HitFeel.MarkerLineWidth(2.2f, 20));
            Assert.AreEqual(2.2f * 1.5f, HitFeel.MarkerLineWidth(2.2f, 5000), 1e-4f);
        }

        [Test]
        public void KillPose_OvershootsThenSettlesAndStopsRotating()
        {
            HitFeel.KillPose(0f, out float s0, out float r0);
            Assert.Less(s0, 1f);
            Assert.AreEqual(60f, r0, 1e-3f);
            HitFeel.KillPose(0.06f, out float s1, out _);
            Assert.AreEqual(1.5f, s1, 1e-3f);
            HitFeel.KillPose(HitFeel.KillPopSeconds, out float s2, out float r2);
            Assert.AreEqual(1f, s2, 1e-5f);
            Assert.AreEqual(0f, r2, 1e-5f);
        }

        [Test]
        public void Hurt_HeadHeuristic_AndExplicitFlagWins()
        {
            Assert.IsFalse(HurtFeel.IsHeadHit(30f, false));
            Assert.IsTrue(HurtFeel.IsHeadHit(70f, false));
            Assert.IsTrue(HurtFeel.IsHeadHit(40f, true), "mũ làm đầu nhẹ đi: ngưỡng thấp hơn");
            Assert.IsFalse(HurtFeel.IsHeadHit(200f, false, false), "server nói không phải đầu");
            Assert.IsTrue(HurtFeel.IsHeadHit(5f, false, true));
        }

        [Test]
        public void Hurt_CameraKick_ScalesWithDamage_HeadIs3To5Degrees()
        {
            float bodyLight = HurtFeel.CameraKickDeg(HurtFeel.Intensity(15f, false), false);
            float bodyHeavy = HurtFeel.CameraKickDeg(HurtFeel.Intensity(60f, false), false);
            float headLow = HurtFeel.CameraKickDeg(HurtFeel.Intensity(0f, true), true); // đầu nhẹ nhất = 0,7
            float headMax = HurtFeel.CameraKickDeg(HurtFeel.Intensity(300f, true), true);
            Assert.Less(bodyLight, bodyHeavy);
            Assert.Less(bodyHeavy, 2f);
            Assert.AreEqual(3f, headLow, 1e-4f);
            Assert.AreEqual(5f, headMax, 1e-4f);
            Assert.Greater(headLow, bodyHeavy);
            Assert.AreEqual(0.25f, HurtFeel.KickRecoverSeconds);
        }

        [Test]
        public void Tinnitus_OneToTwoSeconds_HoldsThenFadesToZero()
        {
            Assert.AreEqual(1f, HurtFeel.TinnitusSeconds(0.7f, true), 1e-5f);
            Assert.AreEqual(2f, HurtFeel.TinnitusSeconds(1f, true), 1e-5f);
            Assert.AreEqual(0f, HurtFeel.TinnitusSeconds(0.3f, false), "thân nhẹ không ù");
            Assert.Greater(HurtFeel.TinnitusSeconds(0.6f, false), 0f);

            Assert.AreEqual(1f, HurtFeel.TinnitusLevel(0f, 2f));
            Assert.AreEqual(1f, HurtFeel.TinnitusLevel(0.5f, 2f), 1e-5f, "giữ 25% đầu");
            float prev = 1f;
            for (float t = 0.55f; t < 2f; t += 0.1f)
            {
                float v = HurtFeel.TinnitusLevel(t, 2f);
                Assert.LessOrEqual(v, prev + 1e-6f, "chỉ giảm");
                prev = v;
            }

            Assert.AreEqual(0f, HurtFeel.TinnitusLevel(2f, 2f));
            Assert.AreEqual(0f, HurtFeel.TinnitusLevel(1f, 0f));
        }

        [Test]
        public void ShockGate_LimitsHeadShocks_AndDiminishesRepeats()
        {
            var g = new HurtShockGate();
            Assert.AreEqual(HurtShockGate.Shock.Head, g.Allow(10000, true, out float s1));
            Assert.AreEqual(1f, s1);
            // 300 ms sau: đầu bị chặn, nhưng còn qua nhịp thân thì hạ xuống cú thân nhỏ.
            Assert.AreEqual(HurtShockGate.Shock.Body, g.Allow(10300, true, out float s2));
            Assert.AreEqual(HurtShockGate.HeadRepeatScale, s2);
            Assert.AreEqual(HurtShockGate.Shock.None, g.Allow(10350, false, out _), "thân dưới 120 ms");
            Assert.AreEqual(HurtShockGate.Shock.Head, g.Allow(10000 + HurtShockGate.HeadMinGapMs, true, out float s3));
            Assert.AreEqual(HurtShockGate.HeadRepeatScale, s3, "trong 6 s sau cú đầu: giật 60%");
            Assert.AreEqual(HurtShockGate.Shock.Head, g.Allow(10000 + 1200 + HurtShockGate.HeadRepeatWindowMs + 1, true, out float s4));
            Assert.AreEqual(1f, s4);
        }

        [Test]
        public void Heartbeat_QuickensAsHpDrops_AndPulsesTwicePerBeat()
        {
            Assert.AreEqual(60f / 66f, HurtFeel.HeartbeatPeriod(30f), 1e-4f);
            Assert.AreEqual(60f / 130f, HurtFeel.HeartbeatPeriod(5f), 1e-4f);
            Assert.AreEqual(HurtFeel.HeartbeatPeriod(1f), HurtFeel.HeartbeatPeriod(5f));
            Assert.Less(HurtFeel.HeartbeatPeriod(10f), HurtFeel.HeartbeatPeriod(25f));
            Assert.AreEqual(1f, HurtFeel.HeartbeatPulse(0f), 1e-4f);
            Assert.AreEqual(0.6f, HurtFeel.HeartbeatPulse(0.3f), 1e-4f);
            Assert.Less(HurtFeel.HeartbeatPulse(0.15f), 0.1f, "giữa hai nhịp lặng");
            Assert.AreEqual(HurtFeel.HeartbeatPulse(0.2f), HurtFeel.HeartbeatPulse(1.2f), 1e-4f);
        }
    }
}
