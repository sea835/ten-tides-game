using NUnit.Framework;
using TenTides.Weapons;

namespace TenTides.Tests.EditMode.Weapons
{
    /// <summary>Kiểm logic khựng hình súng trên tay (U3a). TS: runtime.ts dòng 203–229.</summary>
    public sealed class HitStopTests
    {
        private const double T0 = 100000.0;

        private static HitStopClock AfterAwmKill(string weapon = "awm", bool crew = false, double lastShotAgo = 200.0)
        {
            var c = new HitStopClock();
            c.OnServerHit("kill", crew, weapon, T0 - lastShotAgo, T0);
            return c;
        }

        [Test]
        public void AwmKill_Slows015For40msThenBackTo1()
        {
            HitStopClock c = AfterAwmKill();
            Assert.AreEqual(0.15f, c.ScaleAt(T0), 1e-6f);
            Assert.AreEqual(0.15f, c.ScaleAt(T0 + 20), 1e-6f);
            Assert.AreEqual(0.15f, c.ScaleAt(T0 + 39), 1e-6f);
            Assert.AreEqual(1f, c.ScaleAt(T0 + 40), 1e-6f);
            Assert.AreEqual(1f, c.ScaleAt(T0 + 41), 1e-6f);
        }

        [Test]
        public void Kar98kKill_AlsoSlows()
        {
            Assert.AreEqual(0.15f, AfterAwmKill("kar98k").ScaleAt(T0 + 10), 1e-6f);
        }

        [TestCase("ak")]
        [TestCase("m4")]
        [TestCase("akm")]
        [TestCase("")]
        [TestCase(null)]
        public void OtherWeapons_DoNotSlow(string weapon)
        {
            Assert.AreEqual(1f, AfterAwmKill(weapon).ScaleAt(T0 + 10), 1e-6f);
        }

        [Test]
        public void LastShotOlderThan1500ms_DoesNotSlow()
        {
            Assert.AreEqual(1f, AfterAwmKill("awm", false, 1500.0).ScaleAt(T0 + 10), 1e-6f);
            Assert.AreEqual(1f, AfterAwmKill("awm", false, 5000.0).ScaleAt(T0 + 10), 1e-6f);
            Assert.AreEqual(0.15f, AfterAwmKill("awm", false, 1499.0).ScaleAt(T0 + 10), 1e-6f);
        }

        [Test]
        public void KillWithCrew_DoesNotSlow()
        {
            Assert.AreEqual(1f, AfterAwmKill("awm", true).ScaleAt(T0 + 10), 1e-6f);
        }

        [Test]
        public void NonKillHit_DoesNotSlowEvenWithAwm()
        {
            var c = new HitStopClock();
            c.OnServerHit("body", false, "awm", T0 - 100, T0);
            Assert.AreEqual(1f, c.ScaleAt(T0 + 10), 1e-6f);
            Assert.AreEqual(T0 + 45, c.Until, 1e-9);
        }

        [Test]
        public void LighterStopArrivingLater_DoesNotCutRealStop()
        {
            HitStopClock c = AfterAwmKill();
            c.Stop(T0 + 10, 45, 1f);
            Assert.AreEqual(0.15f, c.ScaleAt(T0 + 20), 1e-6f);
            Assert.AreEqual(T0 + 40, c.Until, 1e-9);
        }

        [Test]
        public void KillMarkAfterSniperStop_KeepsSniperStop()
        {
            // OnServerHit ghi khựng 0,15 rồi đánh dấu 90 ms hệ số 1: đánh dấu không được ghi đè.
            HitStopClock c = AfterAwmKill();
            Assert.AreEqual(0.15f, c.StopScale, 1e-6f);
            Assert.AreEqual(T0 + 40, c.Until, 1e-9);
        }

        [Test]
        public void AfterExpiry_NewStopOverwrites()
        {
            HitStopClock c = AfterAwmKill();
            c.Stop(T0 + 100, 45, 1f);
            Assert.AreEqual(1f, c.StopScale, 1e-6f);
            Assert.AreEqual(T0 + 145, c.Until, 1e-9);
            c.Stop(T0 + 110, 40, 0.15f);
            Assert.AreEqual(0.15f, c.ScaleAt(T0 + 120), 1e-6f);
        }

        [Test]
        public void HeadKill_WithAnyGun_StopsBrieflyAndSofterThanSniper()
        {
            var c = new HitStopClock();
            c.OnServerHit("kill", false, "ak", T0 - 100, T0, headKill: true);
            Assert.AreEqual(HitStopClock.HeadKillScale, c.ScaleAt(T0 + 10), 1e-6f);
            Assert.AreEqual(1f, c.ScaleAt(T0 + HitStopClock.HeadKillMs), 1e-6f);
            Assert.Greater(HitStopClock.HeadKillScale, HitStopClock.SniperKillScale);

            var body = new HitStopClock();
            body.OnServerHit("kill", false, "ak", T0 - 100, T0, headKill: false);
            Assert.AreEqual(1f, body.ScaleAt(T0 + 10), 1e-6f, "a body kill only marks (scale 1)");

            var crew = new HitStopClock();
            crew.OnServerHit("kill", true, "ak", T0 - 100, T0, headKill: true);
            Assert.AreEqual(1f, crew.ScaleAt(T0 + 10), 1e-6f, "vehicle blast kills do not freeze");

            Assert.AreEqual(0.15f, AfterAwmKillHead().ScaleAt(T0 + 10), 1e-6f, "a sniper head kill keeps the stronger sniper stop");
        }

        private static HitStopClock AfterAwmKillHead()
        {
            var c = new HitStopClock();
            c.OnServerHit("kill", false, "awm", T0 - 200, T0, headKill: true);
            return c;
        }

        [Test]
        public void ScaledDt_ClampsRawDtThenScales()
        {
            HitStopClock c = AfterAwmKill();
            Assert.AreEqual(0.016f * 0.15f, c.ScaledDt(T0 + 5, 0.016f), 1e-6f);
            Assert.AreEqual(0.05f * 0.15f, c.ScaledDt(T0 + 5, 0.5f), 1e-6f);
            Assert.AreEqual(0.016f, c.ScaledDt(T0 + 50, 0.016f), 1e-6f);
            Assert.AreEqual(0.05f, c.ScaledDt(T0 + 50, 0.5f), 1e-6f);
        }
    }
}
