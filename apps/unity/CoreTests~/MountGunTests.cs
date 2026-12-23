// Cảm giác đại liên gắn xe / trực thăng / ụ súng: hồi tâm sau nhả cò, quá nhiệt kẹt đúng thời lượng, tản đạn theo tốc độ.
using System;
using NUnit.Framework;

namespace TenTides.Core.Vehicles.Tests
{
    public class MountGunTests
    {
        private const double Interval = 60.0 / MountSpec.HmgRpm;
        private const double Dt = 1.0 / 240.0; // mịn để nhịp bắn khớp 560 v/p (khung 60 Hz làm tròn nhịp lên 7 khung)

        /// <summary>Xả liên tục tới `seconds` (hoặc tới khi kẹt); trả giờ lúc dừng.</summary>
        private static double Burst(MountGunState g, double t0, double seconds, out double overheatAt)
        {
            overheatAt = -1;
            double t = t0, nextShot = t0;
            while (t < t0 + seconds)
            {
                g.Tick(t, Dt, out _, out _);
                if (g.CanFire && t >= nextShot)
                {
                    MountShotResult r = g.Fire(t, 0.5, 0.5, 0);
                    nextShot = t + Interval;
                    if (r.Overheated) { overheatAt = t; return t; }
                }
                t += Dt;
            }
            return t;
        }

        [Test]
        public void ContinuousFire_OverheatsBetween5And6Seconds()
        {
            var g = new MountGunState();
            Burst(g, 0, 10, out double at);
            Assert.That(at, Is.InRange(5.0, 6.2));
            Assert.IsTrue(g.Locked);
            Assert.IsFalse(g.CanFire);
        }

        [Test]
        public void ShortBursts_NeverOverheat()
        {
            var g = new MountGunState();
            double t = 0;
            for (int i = 0; i < 6; i++)
            {
                t = Burst(g, t, 1.0, out double at);
                Assert.Less(at, 0);
                t += 1.5; // nghỉ giữa các loạt
                for (double x = 0; x < 1.5; x += Dt) g.Tick(t - 1.5 + x, Dt, out _, out _);
            }
            Assert.IsFalse(g.Locked);
        }

        [Test]
        public void Overheat_LocksForExactlyThreeSeconds_ThenResumesWarm()
        {
            var g = new MountGunState();
            Burst(g, 0, 10, out double at);
            double lockedUntil = g.LockedUntil;
            Assert.AreEqual(at + MountSpec.OverheatLockSeconds, lockedUntil, 1e-9);
            g.Tick(lockedUntil - 0.01, Dt, out _, out _);
            Assert.IsTrue(g.Locked);
            Assert.Greater(g.Heat, MountSpec.HeatResume);
            g.Tick(lockedUntil, Dt, out _, out _);
            Assert.IsFalse(g.Locked);
            Assert.AreEqual(MountSpec.HeatResume, g.Heat, 1e-9);
            Assert.IsTrue(g.CanFire);
        }

        [Test]
        public void Kick_EachShotPushesUpWithinRange_AndRecentersAfterRelease()
        {
            var g = new MountGunState();
            double t = 0, sumPitch = 0;
            for (int i = 0; i < 30; i++)
            {
                g.Tick(t, Dt, out double d0, out _);
                Assert.AreEqual(0, d0, "đang bắn thì chưa hồi tâm");
                MountShotResult r = g.Fire(t, i % 2 == 0 ? 0.0 : 0.999, i % 2 == 0 ? 0.0 : 0.999, 0);
                Assert.That(r.KickPitchDeg, Is.InRange(MountSpec.KickMinDeg - 1e-9, MountSpec.KickMaxDeg + 1e-9));
                Assert.LessOrEqual(Math.Abs(r.KickYawDeg), MountSpec.KickSideDeg + 1e-9);
                sumPitch += r.KickPitchDeg;
                t += Interval;
            }
            Assert.Greater(sumPitch, 10, "băng dài phải đẩy tâm lên nhiều độ: người chơi phải ghì");
            double accum = g.KickPitch;
            double back = 0;
            for (double x = 0; x < 2.0; x += Dt)
            {
                g.Tick(t + x, Dt, out double down, out _);
                back += down;
            }
            Assert.AreEqual(0, g.KickPitch, 0.01, "hồi về sau khi nhả cò");
            Assert.AreEqual(accum * MountSpec.KickRecoverApply, back, 0.02);
        }

        [Test]
        public void Spread_GrowsWhenMoving_AndStaysInCone()
        {
            var g = new MountGunState();
            double still = g.Fire(0, 0.5, 0.5, 0).SpreadRad;
            double fast = g.Fire(1, 0.5, 0.5, 21).SpreadRad;
            Assert.Greater(fast, still * 2);
            var d = new V3(0.3, 0.2, 0.9);
            double l = d.Length;
            d = new V3(d.X / l, d.Y / l, d.Z / l);
            for (int i = 0; i < 50; i++)
            {
                V3 s = MountGunState.Spread(d, fast, i / 50.0, (i * 7 % 50) / 50.0);
                Assert.AreEqual(1.0, s.Length, 1e-9);
                double ang = Math.Acos(Math.Min(1, d.X * s.X + d.Y * s.Y + d.Z * s.Z));
                Assert.LessOrEqual(ang, fast + 1e-9);
            }
        }

        [Test]
        public void Tracer_EveryThirdShot_AndHudBusGoesStale()
        {
            var g = new MountGunState();
            int tracers = 0;
            for (int i = 0; i < 9; i++) if (g.Fire(i * Interval, 0.5, 0.5, 0).Tracer) tracers++;
            Assert.AreEqual(3, tracers);
            MountHudBus.Set(10.0, 0.5f, false, true, 0.5f, 0.5f);
            Assert.IsTrue(MountHudBus.IsLive(10.1));
            Assert.IsFalse(MountHudBus.IsLive(10.5));
            MountHudBus.ServerHeat = 0.9f;
            Assert.AreEqual(0.9f, MountHudBus.EffectiveHeat);
            MountHudBus.Clear();
            Assert.IsFalse(MountHudBus.IsLive(10.1));
        }

        [Test]
        public void SyncServer_TakesServerHeatAndJam_ClientNeitherHeatsLocksNorCools()
        {
            var g = new MountGunState();
            Assert.IsFalse(g.SyncServer(10.0, 0.4, false));
            Assert.IsTrue(g.ServerDriven);
            for (int i = 0; i < 80; i++) g.Fire(10.0 + i * Interval, 0.5, 0.5, 0);
            Assert.AreEqual(0.4, g.Heat, 1e-9, "bắn nhiều viên cũng không tự cộng nhiệt");
            Assert.IsFalse(g.Locked, "không tự khoá khi server chưa báo kẹt");
            g.Tick(20.0, 1.0, out _, out _);
            Assert.AreEqual(0.4, g.Heat, 1e-9, "không tự nguội");
            Assert.IsTrue(g.SyncServer(21.0, 1.0, true), "báo đúng lần vừa kẹt");
            Assert.IsTrue(g.Locked);
            Assert.IsFalse(g.CanFire);
            g.Tick(30.0, 0.016, out _, out _);
            Assert.IsTrue(g.Locked, "hết 3 s của client vẫn kẹt tới khi server nhả");
            Assert.IsFalse(g.SyncServer(30.0, 1.0, true), "kẹt tiếp không báo lại");
            g.SyncServer(31.0, 0.45, false);
            Assert.IsTrue(g.CanFire);
            Assert.AreEqual(0.45, g.Heat, 1e-9);
        }

        [Test]
        public void SyncServer_DropsClientSpread_ServerAlreadyScattersByHeat()
        {
            var g = new MountGunState();
            Assert.Greater(g.Fire(0, 0.5, 0.5, 20).SpreadRad, 0, "chưa có số server: giữ tản đạn client");
            g.SyncServer(1.0, 0.5, false);
            Assert.AreEqual(0.0, g.Fire(1.1, 0.5, 0.5, 20).SpreadRad, "có số server: không toả đôi");
            Assert.Greater(g.Fire(1.2, 0.5, 0.5, 20).KickPitchDeg, 0, "giật tâm ngắm vẫn còn");
            g.Reset();
            Assert.IsFalse(g.ServerDriven);
        }
    }
}
