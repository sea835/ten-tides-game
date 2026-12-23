using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TenTides.Core.Character;

namespace TenTides.Core.Tests
{
    /// <summary>W23 chars: chuyển động thứ cấp của lính (SecondaryMotion): biên độ, nhịp, lệch pha giữa lính, không cấp phát.</summary>
    public class SecondaryMotionTests
    {
        const double Dt = 1.0 / 60;

        static SecondaryIn Stand() => new SecondaryIn { Dt = Dt, Calm = 1 };

        static SecondaryIn Sprint() => new SecondaryIn { Dt = Dt, Speed = 8, LocalVz = 8, Go = 1, RunK = 1 };

        static SecondaryMotion Make(uint seed)
        {
            var s = new SecondaryMotion();
            s.Reset(seed);
            return s;
        }

        static double MeasurePeriod(SecondaryMotion s, double seconds) => MeasurePeriod(s, Stand(), seconds);

        static double MeasurePeriod(SecondaryMotion s, SecondaryIn i, double seconds)
        {
            double prev = s.Breath;
            int ups = 0;
            int frames = (int)(seconds / Dt);
            for (int f = 0; f < frames; f++)
            {
                s.Update(in i);
                if (prev < 0 && s.Breath >= 0) ups++;
                prev = s.Breath;
            }

            return ups == 0 ? double.PositiveInfinity : seconds / ups;
        }

        [Test]
        public void Breath_Standing_PeriodIs3To4Seconds_ForEverySeed()
        {
            for (uint seed = 1; seed <= 24; seed++)
            {
                double p = MeasurePeriod(Make(seed), 60);
                Assert.That(p, Is.InRange(3.0, 4.4), "seed " + seed);
            }
        }

        [Test]
        public void Breath_PhaseDiffersBetweenSoldiers()
        {
            var seen = new HashSet<int>();
            for (uint seed = 1; seed <= 12; seed++) seen.Add((int)Math.Round(Make(seed).Breath * 100));
            Assert.That(seen.Count, Is.GreaterThanOrEqualTo(8), "pha thở phải lệch giữa các lính");
        }

        [Test]
        public void Sprint_BuildsFatigue_BreathGetsFasterAndDeeper_ThenRecovers()
        {
            var s = Make(3);
            double calmAmp = s.BreathAmp;
            SecondaryIn run = Sprint();
            for (int f = 0; f < 60 * 10; f++) s.Update(in run);
            Assert.That(s.Fatigue, Is.GreaterThan(0.8));
            SecondaryIn st = Stand();
            s.Update(in st);
            Assert.That(s.BreathAmp, Is.GreaterThan(calmAmp * 1.7), "mệt thì thở sâu hơn");

            // Chu kỳ ngay sau chạy ngắn hơn rõ rệt so với lúc nghỉ.
            double tired = MeasurePeriod(s, run, 10); // vẫn đang chạy: mệt giữ đầy
            Assert.That(tired, Is.LessThan(MeasurePeriod(Make(3), 30) * 0.6));
            for (int f = 0; f < 60 * 20; f++) s.Update(in st);
            Assert.That(s.Fatigue, Is.LessThan(0.05), "nghỉ ~12 s thì hồi sức");
        }

        [Test]
        public void Outputs_AlwaysFinite_AndWithinCaps()
        {
            var rnd = new Random(5);
            var s = Make(9);
            double ampMax = 1 + SecondaryMotion.FatigueAmpBoost;
            for (int f = 0; f < 60 * 90; f++)
            {
                var i = new SecondaryIn
                {
                    Dt = Dt,
                    Speed = rnd.NextDouble() * 9,
                    LocalVx = (rnd.NextDouble() - 0.5) * 18,
                    LocalVz = (rnd.NextDouble() - 0.5) * 18,
                    YawRate = (rnd.NextDouble() - 0.5) * 12,
                    Go = rnd.NextDouble(),
                    RunK = rnd.NextDouble(),
                    Calm = rnd.NextDouble(),
                    Phase = f * 0.2,
                    Strike = rnd.NextDouble() < 0.15,
                };
                if (rnd.NextDouble() < 0.01) s.Stagger(rnd.NextDouble() - 0.5, 1.5);
                if (rnd.NextDouble() < 0.01) s.Glance((rnd.NextDouble() - 0.5) * 8, 1);
                s.Update(in i);
                double[] all =
                {
                    s.Breath, s.ChestPitch, s.ShoulderLift, s.HipTwist, s.ShoulderTwist, s.StopPitch, s.StopDrop, s.StrikeDip, s.SwapShift,
                    s.GunDx, s.GunDy, s.GunDz, s.GunRx, s.GunRy, s.PouchY, s.PouchZ, s.PouchPitch, s.StaggerDrop, s.StaggerPitch,
                    s.StaggerRoll, s.HeadYaw, s.ArmOut, s.ForeLagL, s.ForeLagR,
                };
                foreach (double v in all) Assert.That(double.IsNaN(v) || double.IsInfinity(v), Is.False, "frame " + f);
                Assert.That(Math.Abs(s.ChestPitch), Is.LessThanOrEqualTo(SecondaryMotion.ChestPitchAmp * ampMax + 1e-9));
                Assert.That(Math.Abs(s.ShoulderLift), Is.LessThanOrEqualTo(SecondaryMotion.ShoulderLiftAmp * ampMax + 1e-9));
                Assert.That(Math.Abs(s.HipTwist), Is.LessThanOrEqualTo(SecondaryMotion.TwistBase + SecondaryMotion.TwistRun + 1e-9));
                Assert.That(Math.Abs(s.ShoulderTwist), Is.LessThanOrEqualTo((SecondaryMotion.TwistBase + SecondaryMotion.TwistRun) * 1.2 + 1e-9));
                Assert.That(Math.Abs(s.StopPitch), Is.LessThanOrEqualTo(SecondaryMotion.StopPitchMax + 1e-9));
                Assert.That(s.StrikeDip, Is.InRange(0, 0.02));
                Assert.That(Math.Abs(s.SwapShift), Is.LessThanOrEqualTo(1 + 1e-9));
                Assert.That(Math.Abs(s.GunDx), Is.LessThanOrEqualTo(SecondaryMotion.GunShiftMax + 1e-9));
                Assert.That(Math.Abs(s.GunDy), Is.LessThanOrEqualTo(SecondaryMotion.GunShiftMax + 1e-9));
                Assert.That(Math.Abs(s.GunDz), Is.LessThanOrEqualTo(SecondaryMotion.GunShiftMax + 1e-9));
                Assert.That(Math.Abs(s.GunRx), Is.LessThanOrEqualTo(SecondaryMotion.GunRotMax + 1e-9));
                Assert.That(Math.Abs(s.GunRy), Is.LessThanOrEqualTo(SecondaryMotion.GunRotMax + 1e-9));
                Assert.That(Math.Abs(s.PouchY), Is.LessThanOrEqualTo(SecondaryMotion.PouchMax + 1e-9));
                Assert.That(Math.Abs(s.PouchZ), Is.LessThanOrEqualTo(SecondaryMotion.PouchMax + 1e-9));
                Assert.That(s.StaggerDrop, Is.InRange(0, SecondaryMotion.StagDropMax));
                Assert.That(Math.Abs(s.StaggerPitch), Is.LessThanOrEqualTo(SecondaryMotion.StagPitchMax + 1e-9));
                Assert.That(Math.Abs(s.StaggerRoll), Is.LessThanOrEqualTo(SecondaryMotion.StagRollMax + 1e-9));
                Assert.That(Math.Abs(s.HeadYaw), Is.LessThanOrEqualTo(SecondaryMotion.HeadGlanceMax + 1e-9));
                Assert.That(Math.Abs(s.ArmOut), Is.LessThanOrEqualTo((SecondaryMotion.ArmOutBase + SecondaryMotion.ArmOutRun) * 1.15 + 1e-9));
                Assert.That(s.ForeLagL, Is.InRange(0, SecondaryMotion.ForeLagAmp * 1.15 + 1e-9));
                Assert.That(s.ForeLagR, Is.InRange(0, SecondaryMotion.ForeLagAmp * 1.15 + 1e-9));
            }
        }

        [Test]
        public void HardStop_PitchesForwardThenSettles()
        {
            var s = Make(2);
            SecondaryIn i = Sprint();
            for (int f = 0; f < 60; f++) s.Update(in i);
            double peak = 0, drop = 0;
            for (int f = 0; f < 9; f++) // 6 m/s → 0 trong 0,15 s
            {
                double k = 1 - (f + 1) / 9.0;
                i.Speed = 6 * k;
                i.LocalVz = 6 * k;
                s.Update(in i);
                peak = Math.Max(peak, s.StopPitch);
                drop = Math.Max(drop, s.StopDrop);
            }

            i = Stand();
            for (int f = 0; f < 120; f++)
            {
                s.Update(in i);
                peak = Math.Max(peak, s.StopPitch);
                drop = Math.Max(drop, s.StopDrop);
            }

            Assert.That(peak, Is.InRange(0.02, SecondaryMotion.StopPitchMax), "chúi về trước khi khựng");
            Assert.That(drop, Is.GreaterThan(0.002), "hông hạ nhẹ");
            for (int f = 0; f < 120; f++) s.Update(in i);
            Assert.That(Math.Abs(s.StopPitch), Is.LessThan(0.005), "rồi ổn định lại");
        }

        [Test]
        public void SlowStop_BarelyMoves()
        {
            var s = Make(2);
            SecondaryIn i = new SecondaryIn { Dt = Dt, Speed = 1.4, LocalVz = 1.4, Go = 1 };
            for (int f = 0; f < 60; f++) s.Update(in i);
            double peak = 0;
            for (int f = 0; f < 120; f++) // đi chậm dừng dần trong 2 s: không khựng
            {
                double k = 1 - (f + 1) / 120.0;
                i.Speed = 1.4 * k;
                i.LocalVz = 1.4 * k;
                s.Update(in i);
                peak = Math.Max(peak, Math.Abs(s.StopPitch));
            }

            Assert.That(peak, Is.LessThan(0.005));
        }

        [Test]
        public void FootStrike_CompressesKnee_RunHarderThanWalk()
        {
            double Peak(double runK)
            {
                var s = Make(4);
                var i = new SecondaryIn { Dt = Dt, Speed = 5, Go = 1, RunK = runK, Strike = true };
                s.Update(in i);
                i.Strike = false;
                double p = s.StrikeDip;
                for (int f = 0; f < 30; f++)
                {
                    s.Update(in i);
                    p = Math.Max(p, s.StrikeDip);
                }

                return p;
            }

            double walk = Peak(0), run = Peak(1);
            Assert.That(walk, Is.InRange(0.003, 0.02));
            Assert.That(run, Is.InRange(0.01, 0.02));
            Assert.That(run, Is.GreaterThan(walk));
        }

        [Test]
        public void StanceSwap_IntervalIs4To8Seconds_AndSoldiersAreOutOfPhase()
        {
            var firsts = new List<double>();
            for (uint seed = 1; seed <= 8; seed++)
            {
                var s = Make(seed);
                SecondaryIn i = Stand();
                var times = new List<double>();
                int last = s.SwapCount;
                double maxAbs = 0;
                for (int f = 0; f < 60 * 200; f++)
                {
                    s.Update(in i);
                    if (s.SwapCount != last) { times.Add(f * Dt); last = s.SwapCount; }
                    maxAbs = Math.Max(maxAbs, Math.Abs(s.SwapShift));
                }

                Assert.That(times.Count, Is.GreaterThan(15), "seed " + seed);
                for (int k = 1; k < times.Count; k++)
                    Assert.That(times[k] - times[k - 1], Is.InRange(SecondaryMotion.SwapMinSec - 0.05, SecondaryMotion.SwapMaxSec + 0.05), "seed " + seed);
                Assert.That(maxAbs, Is.GreaterThan(0.9), "đổi hẳn sang một chân");
                firsts.Add(times[0]);
            }

            Assert.That(firsts.Max() - firsts.Min(), Is.GreaterThan(0.5), "lần đổi đầu tiên không đồng bộ giữa các lính");
        }

        [Test]
        public void StanceSwap_FadesWhenMoving()
        {
            var s = Make(6);
            SecondaryIn i = Stand();
            for (int f = 0; f < 60 * 12; f++) s.Update(in i);
            i.Calm = 0;
            i.Go = 1;
            i.Speed = 1.4;
            for (int f = 0; f < 60 * 3; f++) s.Update(in i);
            Assert.That(Math.Abs(s.SwapShift), Is.LessThan(0.05));
        }

        [Test]
        public void Stagger_DropsHipsAndLeansToTheHitSide_ThenRecovers()
        {
            foreach (double side in new[] { 1.0, -1.0 })
            {
                var s = Make(1);
                s.Stagger(side, 1);
                SecondaryIn i = Stand();
                double drop = 0, roll = 0, pitch = 0;
                for (int f = 0; f < 60; f++)
                {
                    s.Update(in i);
                    drop = Math.Max(drop, s.StaggerDrop);
                    if (Math.Abs(s.StaggerRoll) > Math.Abs(roll)) roll = s.StaggerRoll;
                    pitch = Math.Max(pitch, s.StaggerPitch);
                }

                Assert.That(drop, Is.InRange(0.03, SecondaryMotion.StagDropMax));
                Assert.That(Math.Abs(roll), Is.InRange(0.05, SecondaryMotion.StagRollMax));
                Assert.That(Math.Sign(roll), Is.EqualTo((int)side));
                Assert.That(pitch, Is.GreaterThan(0.05), "chúi về trước");
                for (int f = 0; f < 180; f++) s.Update(in i);
                Assert.That(s.StaggerDrop, Is.LessThan(0.01));
                Assert.That(Math.Abs(s.StaggerRoll), Is.LessThan(0.01));
            }
        }

        [Test]
        public void GunLag_ShiftsAgainstAcceleration_AndStaysSmall()
        {
            var s = Make(2);
            var i = new SecondaryIn { Dt = Dt, Go = 1, Speed = 3 };
            for (int f = 0; f < 60; f++)
            {
                i.LocalVz = 5.0 * f * Dt; // gia tốc 5 m/s² về trước
                s.Update(in i);
            }

            Assert.That(s.GunDz, Is.InRange(0.002, SecondaryMotion.GunShiftMax));
        }

        [Test]
        public void Glance_TurnsHeadTowardSource_AndReleases()
        {
            foreach (double yaw in new[] { 0.8, -0.8 })
            {
                var s = Make(1);
                s.Glance(yaw, 1);
                SecondaryIn i = Stand();
                for (int f = 0; f < 60; f++) s.Update(in i);
                Assert.That(Math.Sign(s.HeadYaw), Is.EqualTo(Math.Sign(yaw)));
                Assert.That(Math.Abs(s.HeadYaw), Is.InRange(0.5, SecondaryMotion.HeadGlanceMax));
                for (int f = 0; f < 60 * 4; f++) s.Update(in i);
                Assert.That(Math.Abs(s.HeadYaw), Is.LessThan(0.05));
            }

            var far = Make(1);
            far.Glance(3.0, 1);
            SecondaryIn st = Stand();
            for (int f = 0; f < 60; f++) far.Update(in st);
            Assert.That(far.HeadYaw, Is.LessThanOrEqualTo(SecondaryMotion.HeadGlanceMax));
        }

        [Test]
        public void SameSeed_SameSequence()
        {
            SecondaryMotion a = Make(77), b = Make(77);
            SecondaryIn i = Sprint();
            for (int f = 0; f < 600; f++)
            {
                i.Phase = f * 0.3;
                i.Strike = f % 20 == 0;
                a.Update(in i);
                b.Update(in i);
            }

            Assert.That(a.Breath, Is.EqualTo(b.Breath));
            Assert.That(a.GunDy, Is.EqualTo(b.GunDy));
            Assert.That(a.SwapCount, Is.EqualTo(b.SwapCount));
        }

        [Test]
        public void Update_AllocatesNothing()
        {
            var s = Make(5);
            SecondaryIn i = Sprint();
            for (int f = 0; f < 500; f++)
            {
                i.Phase = f * 0.3;
                i.Strike = f % 20 == 0;
                s.Update(in i);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 20000; f++)
            {
                i.Phase = f * 0.3;
                i.Strike = f % 20 == 0;
                s.Update(in i);
                if (f % 500 == 0) { s.Stagger(1, 1); s.Glance(0.5, 1); }
            }

            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0));
        }
    }
}
