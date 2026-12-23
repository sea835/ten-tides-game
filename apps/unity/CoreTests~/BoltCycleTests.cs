// Súng bắn tỉa lên đạn tay: chu trình khoá nòng (Core/Fire/BoltCycle.cs) và tâm ngắm hồi nhanh (FireRecoil.SettleSlowGun).
using System;
using NUnit.Framework;
using TenTides.Core.Audio;
using TenTides.Core.Weapons;

namespace TenTides.Core.Fire.Tests
{
    public class BoltCycleTests
    {
        private static WeaponDef Kar() => new WeaponDef { Id = "kar98k", Class = "sniper", Rpm = 48, Recoil = 0.06, RecoilSide = 0.01, Auto = false };
        private static WeaponDef Awm() => new WeaponDef { Id = "awm", Class = "sniper", Rpm = 40, Recoil = 0.07, RecoilSide = 0.01, Auto = false };
        private static WeaponDef Ar() => new WeaponDef { Id = "m416", Class = "ar", Rpm = 650, Recoil = 0.008, RecoilSide = 0.003, Auto = true };

        [Test]
        public void Applies_OnlyToManualSnipers()
        {
            Assert.IsTrue(BoltCycle.Applies(Kar()));
            Assert.IsTrue(BoltCycle.Applies(Awm()));
            Assert.IsFalse(BoltCycle.Applies(Ar()));
            Assert.IsFalse(BoltCycle.Applies(null));
        }

        [TestCase(48.0)]
        [TestCase(40.0)]
        public void Window_EndsBeforeTheNextShotIsAllowed(double rpm)
        {
            double interval = 60.0 / rpm;
            Assert.AreEqual(interval, BoltCycle.StartDelay + BoltCycle.Window(rpm) + BoltCycle.Margin, 1e-9, "khít nhịp bắn");
            BoltCycle.Evaluate(interval - BoltCycle.Margin + 0.001, rpm, out BoltPose end);
            Assert.AreEqual(0, end.Phase, "trước phát kế tay đã về");
        }

        [Test]
        public void Evaluate_WalksReachLiftPullPushLowerAndReturns()
        {
            double rpm = 48;
            double w = BoltCycle.Window(rpm);
            BoltCycle.Evaluate(0.05, rpm, out BoltPose rest);
            Assert.AreEqual(0, rest.Phase, "đang thúc vai: tay chưa rời");

            int lastPhase = 0;
            float maxLift = 0f, maxPull = 0f;
            bool liftedWhilePulled = false;
            for (double t = BoltCycle.StartDelay; t < BoltCycle.StartDelay + w; t += 0.005)
            {
                BoltCycle.Evaluate(t, rpm, out BoltPose p);
                Assert.GreaterOrEqual(p.Phase, lastPhase, "pha chỉ đi tiến");
                lastPhase = p.Phase;
                maxLift = Math.Max(maxLift, p.Lift);
                maxPull = Math.Max(maxPull, p.Pull);
                if (p.Pull > 0.9f && p.Lift > 0.99f) liftedWhilePulled = true;
                Assert.That(p.Reach, Is.InRange(0f, 1f));
            }

            Assert.AreEqual(7, lastPhase, "đi đủ bảy pha");
            Assert.Greater(maxLift, 0.99f, "nâng hết 75°");
            Assert.Greater(maxPull, 0.99f, "kéo hết hành trình");
            Assert.IsTrue(liftedWhilePulled, "cần vẫn nâng lúc kéo ra sau");
            Assert.AreEqual(75f, BoltCycle.LiftDegrees);
        }

        [Test]
        public void Beats_AreFourAscendingInsideTheCycle_AndEjectComesAtTheStartOfThePull()
        {
            foreach (double rpm in new[] { 48.0, 40.0 })
            {
                var buf = new GunFoleyEvent[4];
                Assert.AreEqual(4, BoltCycle.Beats(rpm, buf));
                double interval = 60.0 / rpm;
                for (int i = 0; i < 4; i++)
                {
                    if (i > 0) Assert.Greater(buf[i].T, buf[i - 1].T);
                    Assert.Less(buf[i].T, interval - BoltCycle.Margin, "xong trước phát kế");
                }

                Assert.AreEqual(buf[1].T, BoltCycle.EjectAt(rpm), 1e-9, "vỏ đạn văng đúng nhịp kéo");
                BoltCycle.Evaluate(buf[1].T + 0.02, rpm, out BoltPose p);
                Assert.AreEqual(3, p.Phase, "nhịp thứ hai rơi vào pha kéo");
                Assert.AreEqual(GunFoleyKind.BoltOpen, buf[0].Kind);
                Assert.AreEqual(GunFoleyKind.BoltClose, buf[2].Kind);
                Assert.AreEqual(0, BoltCycle.Beats(rpm, new GunFoleyEvent[2]), "mảng nhỏ: không ghi");
            }
        }

        private static double PitchOffsetAfter(WeaponDef def, double seconds)
        {
            var s = new FireState();
            var look = new LookState();
            var eff = new AttachmentStats { RecoilV = 1, RecoilH = 1, ProneRecoil = 1 };
            var stance = new FireStance { Aiming = true, Scoped = true, Zoom = 1.5 };
            int n = 0;
            Func<double> rand = () => (n++ % 7) / 7.0;
            double now = 5000, shotAt = now;
            s.Gun.LastShot = now;
            FireRecoil.ApplyShot(s, def, eff, stance, rand);
            double peak = 0;
            const double dt = 1.0 / 120;
            for (int f = 0; f < (int)(seconds / dt); f++)
            {
                now += dt * 1000;
                Func<double, double> clamp = p => p;
                FireRecoil.UpdateFrame(s.Recoil, look, dt, now, shotAt, def.Rpm, clamp);
                FireRecoil.SettleSlowGun(s.Recoil, look, dt, now, shotAt, def.Rpm, clamp);
                peak = Math.Max(peak, Math.Abs(look.Pitch));
            }

            Assert.Greater(peak, 0.002, "vẫn có giật (tâm ngắm có nhích lên)");
            return Math.Abs(look.Pitch);
        }

        [TestCase("kar98k")]
        [TestCase("awm")]
        public void Sniper_AimIsBackWithinHalfADegreeHalfASecondAfterTheShot(string id)
        {
            double off = PitchOffsetAfter(id == "awm" ? Awm() : Kar(), 0.5);
            Assert.Less(off * 180.0 / Math.PI, 0.5, "≤ 0,5° sau 0,5 s");
        }

        [Test]
        public void SettleSlowGun_LeavesFastGunsAndTheFirstNinetyMsAlone()
        {
            var r = new RecoilState { Pitch = 0.05, Yaw = 0.02 };
            var look = new LookState { Pitch = -0.05, Yaw = 0.02 };
            FireRecoil.SettleSlowGun(r, look, 0.016, 1000, 0, Ar().Rpm, p => p);
            Assert.AreEqual(0.05, r.Pitch, "súng tự động: không đụng");

            double rpm = Kar().Rpm;
            FireRecoil.SettleSlowGun(r, look, 0.016, 1050, 1000, rpm, p => p);
            Assert.AreEqual(0.05, r.Pitch, "50 ms sau phát: chưa hồi");
            FireRecoil.SettleSlowGun(r, look, 0.016, 1200, 1000, rpm, p => p);
            Assert.Less(r.Pitch, 0.05, "quá 90 ms: hồi");
        }
    }
}
